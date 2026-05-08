namespace Agent.Core.Workspaces;

public sealed record WorkspaceContext(
    string RootPath,
    bool Exists,
    string? Warning);

public static class WorkspaceSelector
{
    public static WorkspaceContext Select(string? requestedPath)
    {
        var path = string.IsNullOrWhiteSpace(requestedPath)
            ? Environment.CurrentDirectory
            : requestedPath;

        var fullPath = Path.GetFullPath(path);
        var exists = Directory.Exists(fullPath);
        var warning = exists ? null : "Workspace directory does not exist.";

        return new WorkspaceContext(fullPath, exists, warning);
    }
}
