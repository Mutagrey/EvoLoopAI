using Agent.Core.Workspaces;

namespace Agent.Tools.Files;

public sealed class SearchFilesTool
{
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
