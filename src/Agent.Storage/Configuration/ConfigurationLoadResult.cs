using Agent.Core.Configuration;

namespace Agent.Storage.Configuration;

public sealed record ConfigurationLoadResult(
    AgentConfiguration Configuration,
    string ConfigFilePath,
    bool Exists,
    string? Warning);
