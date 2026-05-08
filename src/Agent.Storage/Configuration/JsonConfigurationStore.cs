using System.Text.Json;
using Agent.Core.Configuration;

namespace Agent.Storage.Configuration;

public sealed class JsonConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public ConfigurationLoadResult Load(AppDataPaths paths)
    {
        if (!File.Exists(paths.ConfigFilePath))
        {
            return new ConfigurationLoadResult(
                new AgentConfiguration(),
                paths.ConfigFilePath,
                Exists: false,
                Warning: "Configuration file has not been created yet.");
        }

        try
        {
            var json = File.ReadAllText(paths.ConfigFilePath);
            var configuration = JsonSerializer.Deserialize<AgentConfiguration>(json, SerializerOptions)
                ?? new AgentConfiguration();

            return new ConfigurationLoadResult(configuration, paths.ConfigFilePath, Exists: true, Warning: null);
        }
        catch (JsonException ex)
        {
            return new ConfigurationLoadResult(
                new AgentConfiguration(),
                paths.ConfigFilePath,
                Exists: true,
                Warning: $"Configuration JSON is invalid: {ex.Message}");
        }
    }
}
