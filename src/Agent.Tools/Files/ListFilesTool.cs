using Agent.Core.Workspaces;

namespace Agent.Tools.Files;

public sealed class ListFilesTool
{
    public FileToolResult<IReadOnlyList<FileEntry>> List(
        WorkspaceContext workspace,
        string? path = null,
        bool recursive = false,
        int maxEntries = FileToolDefaults.MaxListEntries)
    {
        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveExistingPath(path, allowFile: false, allowDirectory: true);

        if (!resolution.IsAllowed)
        {
            return new FileToolResult<IReadOnlyList<FileEntry>>(false, null, resolution.DenialReason);
        }

        var entries = new List<FileEntry>();
        var truncated = false;

        foreach (var fileSystemInfo in Enumerate(resolution.FullPath, recursive))
        {
            if (entries.Count >= maxEntries)
            {
                truncated = true;
                break;
            }

            var kind = fileSystemInfo is DirectoryInfo ? "directory" : "file";
            long? size = fileSystemInfo is FileInfo file ? file.Length : null;

            entries.Add(new FileEntry(
                policy.ToWorkspaceRelativePath(fileSystemInfo.FullName),
                kind,
                size));
        }

        return new FileToolResult<IReadOnlyList<FileEntry>>(true, entries, null, truncated);
    }

    private static IEnumerable<FileSystemInfo> Enumerate(string directoryPath, bool recursive)
    {
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(directoryPath));

        while (pending.Count > 0)
        {
            var directory = pending.Pop();

            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                if (ShouldSkip(item))
                {
                    continue;
                }

                yield return item;

                if (recursive && item is DirectoryInfo childDirectory)
                {
                    pending.Push(childDirectory);
                }
            }
        }
    }

    private static bool ShouldSkip(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
        {
            return true;
        }

        return item is DirectoryInfo
            && FileToolDefaults.IgnoredDirectoryNames.Contains(item.Name);
    }
}
