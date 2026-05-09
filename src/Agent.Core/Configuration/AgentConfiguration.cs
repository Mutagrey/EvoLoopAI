namespace Agent.Core.Configuration;

using Agent.Core.Tools;

public sealed class AgentConfiguration
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string? ApiBaseUrl { get; set; }

    public string? ApiKeyEnvironmentVariable { get; set; }

    public string? DefaultModel { get; set; }

    public List<string> RecentWorkspaces { get; set; } = new();

    public ExecutionMode DefaultExecutionMode { get; set; } = ExecutionMode.Run;

    public ApprovalMode DefaultApprovalMode { get; set; } = ApprovalMode.Balanced;

    public Dictionary<string, string> ToolPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
