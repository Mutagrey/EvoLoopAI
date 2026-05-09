namespace Agent.Core.Workspaces;

public sealed class WorkspacePathPolicy
{
    private static readonly string[] WindowsReservedNames =
    {
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9"
    };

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
        if (TryRejectUnsafePathSyntax(requestedPath, out var unsafeReason))
        {
            return WorkspacePathResolution.Denied(_rootPath, unsafeReason);
        }

        if (!TryResolveFullPath(requestedPath, out var fullPath, out var resolveError))
        {
            return WorkspacePathResolution.Denied(_rootPath, resolveError);
        }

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

        if (TryRejectUnsafePathSyntax(requestedPath, out var unsafeReason))
        {
            return WorkspacePathResolution.Denied(_rootPath, unsafeReason);
        }

        if (!TryResolveFullPath(requestedPath, out var fullPath, out var resolveError))
        {
            return WorkspacePathResolution.Denied(_rootPath, resolveError);
        }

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

    private bool TryResolveFullPath(string? requestedPath, out string fullPath, out string error)
    {
        try
        {
            fullPath = ResolveFullPath(requestedPath);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            fullPath = _rootPath;
            error = "Path is malformed.";
            return false;
        }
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

    private static bool TryRejectUnsafePathSyntax(string? requestedPath, out string reason)
    {
        reason = "";

        if (string.IsNullOrWhiteSpace(requestedPath))
        {
            return false;
        }

        var path = requestedPath.Trim();

        if (path.IndexOf('\0') >= 0)
        {
            reason = "Path contains a null character.";
            return true;
        }

        var normalized = path.Replace('\\', '/');

        if (normalized.StartsWith("//?/", StringComparison.Ordinal)
            || normalized.StartsWith("//./", StringComparison.Ordinal))
        {
            reason = "Device paths are not allowed.";
            return true;
        }

        if (normalized.StartsWith("//", StringComparison.Ordinal))
        {
            reason = "UNC paths are not allowed.";
            return true;
        }

        if (IsDriveRelativePath(normalized))
        {
            reason = "Drive-relative paths are not allowed.";
            return true;
        }

        if (ContainsAlternateDataStreamSyntax(normalized))
        {
            reason = "Alternate data stream syntax is not allowed.";
            return true;
        }

        if (ContainsWindowsReservedName(normalized))
        {
            reason = "Windows reserved device names are not allowed in paths.";
            return true;
        }

        return false;
    }

    private static bool IsDriveRelativePath(string path)
    {
        return path.Length >= 2
               && IsAsciiLetter(path[0])
               && path[1] == ':'
               && (path.Length == 2 || path[2] != '/');
    }

    private static bool ContainsAlternateDataStreamSyntax(string path)
    {
        var startIndex = path.Length >= 3
                         && IsAsciiLetter(path[0])
                         && path[1] == ':'
                         && path[2] == '/'
            ? 2
            : 0;

        return path.IndexOf(':', startIndex) >= 0;
    }

    private static bool ContainsWindowsReservedName(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        foreach (var segment in segments)
        {
            var trimmed = segment.TrimEnd(' ', '.');
            var dotIndex = trimmed.IndexOf('.');
            var baseName = dotIndex >= 0 ? trimmed[..dotIndex] : trimmed;

            if (WindowsReservedNames.Contains(baseName, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAsciiLetter(char value)
    {
        return value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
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
