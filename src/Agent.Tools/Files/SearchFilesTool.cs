using Agent.Core.Workspaces;
using Agent.Tools.Tooling;

namespace Agent.Tools.Files;

public sealed class SearchFilesTool
{
    private readonly BundledToolResolver? _toolResolver;

    public SearchFilesTool(BundledToolResolver? toolResolver = null)
    {
        _toolResolver = toolResolver;
    }

    public async Task<FileToolResult<IReadOnlyList<SearchMatch>>> SearchAsync(
        WorkspaceContext workspace,
        string query,
        string? path = null,
        int maxMatches = FileToolDefaults.MaxSearchMatches,
        CancellationToken cancellationToken = default)
    {
        if (_toolResolver?.Resolve("rg") is { } ripgrepPath)
        {
            var rgResult = await SearchWithRipgrepAsync(
                workspace,
                query,
                path,
                maxMatches,
                ripgrepPath,
                cancellationToken);

            if (rgResult.Success)
            {
                return rgResult;
            }
        }

        return Search(workspace, query, path, maxMatches);
    }

    public FileToolResult<IReadOnlyList<SearchMatch>> Search(
        WorkspaceContext workspace,
        string query,
        string? path = null,
        int maxMatches = FileToolDefaults.MaxSearchMatches)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new FileToolResult<IReadOnlyList<SearchMatch>>(false, null, "Search query is empty.");
        }

        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveExistingPath(path, allowFile: false, allowDirectory: true);

        if (!resolution.IsAllowed)
        {
            return new FileToolResult<IReadOnlyList<SearchMatch>>(false, null, resolution.DenialReason);
        }

        var matches = new List<SearchMatch>();
        var truncated = false;

        foreach (var file in EnumerateCandidateFiles(resolution.FullPath))
        {
            if (matches.Count >= maxMatches)
            {
                truncated = true;
                break;
            }

            AddMatches(file, query, policy, matches, maxMatches);
        }

        return new FileToolResult<IReadOnlyList<SearchMatch>>(true, matches, null, truncated || matches.Count >= maxMatches);
    }

    private static async Task<FileToolResult<IReadOnlyList<SearchMatch>>> SearchWithRipgrepAsync(
        WorkspaceContext workspace,
        string query,
        string? path,
        int maxMatches,
        string ripgrepPath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new FileToolResult<IReadOnlyList<SearchMatch>>(false, null, "Search query is empty.");
        }

        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveExistingPath(path, allowFile: false, allowDirectory: true);

        if (!resolution.IsAllowed)
        {
            return new FileToolResult<IReadOnlyList<SearchMatch>>(false, null, resolution.DenialReason);
        }

        var relativeSearchRoot = policy.ToWorkspaceRelativePath(resolution.FullPath);
        var args = new List<string>
        {
            "--line-number",
            "--no-heading",
            "--color",
            "never",
            "--smart-case",
            query,
            relativeSearchRoot == "." ? "." : relativeSearchRoot
        };

        var result = await ProcessRunner.RunAsync(
            ripgrepPath,
            args,
            workspace.RootPath,
            TimeSpan.FromSeconds(20),
            FileToolDefaults.MaxReadBytes,
            cancellationToken);

        if (!result.Success && string.IsNullOrWhiteSpace(result.StdOut))
        {
            return new FileToolResult<IReadOnlyList<SearchMatch>>(false, null, result.StdErr);
        }

        var matches = result.StdOut
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(ParseRipgrepLine)
            .Where(match => match is not null)
            .Cast<SearchMatch>()
            .Take(maxMatches)
            .ToArray();

        return new FileToolResult<IReadOnlyList<SearchMatch>>(
            true,
            matches,
            null,
            result.StdOut.Contains("[truncated]", StringComparison.Ordinal) || matches.Length >= maxMatches);
    }

    private static SearchMatch? ParseRipgrepLine(string line)
    {
        var firstSeparator = line.IndexOf(':');
        if (firstSeparator <= 0)
        {
            return null;
        }

        var secondSeparator = line.IndexOf(':', firstSeparator + 1);
        if (secondSeparator <= firstSeparator)
        {
            return null;
        }

        if (!int.TryParse(line[(firstSeparator + 1)..secondSeparator], out var lineNumber))
        {
            return null;
        }

        return new SearchMatch(
            line[..firstSeparator],
            lineNumber,
            line[(secondSeparator + 1)..]);
    }

    private static IEnumerable<FileInfo> EnumerateCandidateFiles(string directoryPath)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(directoryPath));

        while (pending.Count > 0)
        {
            var directory = pending.Pop();

            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                if (item is DirectoryInfo childDirectory)
                {
                    if (!ShouldSkipDirectory(childDirectory))
                    {
                        pending.Push(childDirectory);
                    }

                    continue;
                }

                if (item is FileInfo file && !ShouldSkipFile(file))
                {
                    yield return file;
                }
            }
        }
    }

    private static bool ShouldSkipDirectory(DirectoryInfo directory)
    {
        if ((directory.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
        {
            return true;
        }

        return FileToolDefaults.IgnoredDirectoryNames.Contains(directory.Name);
    }

    private static bool ShouldSkipFile(FileInfo file)
    {
        if ((file.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
        {
            return true;
        }

        if (file.Length > FileToolDefaults.MaxSearchFileBytes)
        {
            return true;
        }

        return false;
    }

    private static void AddMatches(
        FileInfo file,
        string query,
        WorkspacePathPolicy policy,
        List<SearchMatch> matches,
        int maxMatches)
    {
        var lineNumber = 0;

        foreach (var line in File.ReadLines(file.FullName))
        {
            lineNumber++;

            if (!line.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matches.Add(new SearchMatch(policy.ToWorkspaceRelativePath(file.FullName), lineNumber, line));

            if (matches.Count >= maxMatches)
            {
                return;
            }
        }
    }
}
