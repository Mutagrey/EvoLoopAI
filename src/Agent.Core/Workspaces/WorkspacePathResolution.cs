namespace Agent.Core.Workspaces;

public sealed record WorkspacePathResolution(
    bool IsAllowed,
    string FullPath,
    string? DenialReason)
{
    public static WorkspacePathResolution Allowed(string fullPath)
    {
        return new WorkspacePathResolution(true, fullPath, null);
    }

    public static WorkspacePathResolution Denied(string fullPath, string reason)
    {
        return new WorkspacePathResolution(false, fullPath, reason);
    }
}
