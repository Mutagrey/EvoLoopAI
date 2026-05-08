namespace Agent.Core.Workspaces;

public sealed class WorkspacePathPolicy
{
    private readonly string _rootPath;
    private readonly string _rootPathWithSeparator;
    private readonly StringComparison _pathComparison;

    public WorkspacePathPolicy(WorkspaceContext workspace)
        : this(workspace.RootPath)
    {
    }

    public WorkspacePathPolicy(string rootPath)
    {
        _rootPath = Path.GetFullPath(rootPath);
        _rootPathWithSeparator = EnsureTrailingSeparator(_rootPath);
        _pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
    }

    public WorkspacePathResolution ResolveExistingPath(
        string? requestedPath,
        bool allowFile,
        bool allowDirectory)
    {
        var fullPath = ResolveFullPath(requestedPath);

        if (!IsInsideWorkspace(fullPath))
        {
            return WorkspacePathResolution.Denied(fullPath, "Path is outside the workspace root.");
        }

        var fileExists = File.Exists(fullPath);
        var directoryExists = Directory.Exists(fullPath);

        if ((!allowFile || !fileExists) && (!allowDirectory || !directoryExists))
        {
            return WorkspacePathResolution.Denied(fullPath, "Path does not exist or has the wrong type.");
        }

        if (HasReparsePointInPath(fullPath))
        {
            return WorkspacePathResolution.Denied(fullPath, "Path contains a symlink or reparse point.");
        }

        return WorkspacePathResolution.Allowed(fullPath);
    }

    public WorkspacePathResolution ResolveWritableFileTarget(string requestedPath)
    {
        if (string.IsNullOrWhiteSpace(requestedPath))
        {
            return WorkspacePathResolution.Denied(_rootPath, "Path is empty.");
        }

        var fullPath = ResolveFullPath(requestedPath);

        if (!IsInsideWorkspace(fullPath))
        {
            return WorkspacePathResolution.Denied(fullPath, "Path is outside the workspace root.");
        }

        if (Directory.Exists(fullPath))
        {
            return WorkspacePathResolution.Denied(fullPath, "Patch target is a directory.");
        }

        var parent = Directory.GetParent(fullPath);

        if (parent is null || !Directory.Exists(parent.FullName))
        {
            return WorkspacePathResolution.Denied(fullPath, "Patch target parent directory does not exist.");
        }

        if (!IsInsideWorkspace(parent.FullName))
        {
            return WorkspacePathResolution.Denied(fullPath, "Patch target parent is outside the workspace root.");
        }

        if (HasReparsePointInPath(File.Exists(fullPath) ? fullPath : parent.FullName))
        {
            return WorkspacePathResolution.Denied(fullPath, "Patch target path contains a symlink or reparse point.");
        }

        return WorkspacePathResolution.Allowed(fullPath);
    }

    public string ToWorkspaceRelativePath(string fullPath)
    {
        var normalized = Path.GetFullPath(fullPath);

        if (string.Equals(normalized, _rootPath, _pathComparison))
        {
            return ".";
        }

        return normalized.StartsWith(_rootPathWithSeparator, _pathComparison)
            ? normalized[_rootPathWithSeparator.Length..]
            : normalized;
    }

    private string ResolveFullPath(string? requestedPath)
    {
        var path = string.IsNullOrWhiteSpace(requestedPath)
            ? "."
            : requestedPath;

        return Path.GetFullPath(Path.IsPathRooted(path)
            ? path
            : Path.Combine(_rootPath, path));
    }

    private bool IsInsideWorkspace(string fullPath)
    {
        return string.Equals(fullPath, _rootPath, _pathComparison)
            || fullPath.StartsWith(_rootPathWithSeparator, _pathComparison);
    }

    private bool HasReparsePointInPath(string fullPath)
    {
        var current = File.Exists(fullPath)
            ? new FileInfo(fullPath).FullName
            : new DirectoryInfo(fullPath).FullName;

        while (true)
        {
            if (HasReparsePoint(current))
            {
                return true;
            }

            if (string.Equals(current, _rootPath, _pathComparison))
            {
                return false;
            }

            var parent = Directory.GetParent(current);

            if (parent is null || !IsInsideWorkspace(parent.FullName))
            {
                return false;
            }

            current = parent.FullName;
        }
    }

    private static bool HasReparsePoint(string path)
    {
        var attributes = File.GetAttributes(path);
        return (attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;
    }

    private static string EnsureTrailingSeparator(string path)
    {
        return path.EndsWith(Path.DirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;
    }
}
