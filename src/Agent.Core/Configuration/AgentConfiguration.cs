namespace Agent.Core.Configuration;

public sealed class AgentConfiguration
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string? ApiBaseUrl { get; set; }

    public string? ApiKeyEnvironmentVariable { get; set; }

    public string? DefaultModel { get; set; }

    public List<string> RecentWorkspaces { get; set; } = new();
}
