using System.Text.Json;
using System.Text.Json.Serialization;
using Agent.Core.Configuration;

namespace Agent.Storage.Configuration;

public sealed class JsonConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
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

    public void Save(AppDataPaths paths, AgentConfiguration configuration)
    {
        AppStorageInitializer.EnsureCreated(paths);

        configuration.SchemaVersion = AgentConfiguration.CurrentSchemaVersion;

        var json = JsonSerializer.Serialize(configuration, SerializerOptions);
        var tempPath = Path.Combine(
            paths.RootDirectory,
            $"{Path.GetFileName(paths.ConfigFilePath)}.{Guid.NewGuid():N}.tmp");

        File.WriteAllText(tempPath, json);

        if (File.Exists(paths.ConfigFilePath))
        {
            ReplaceExistingFile(tempPath, paths.ConfigFilePath);
            return;
        }

        File.Move(tempPath, paths.ConfigFilePath);
    }

    private static void ReplaceExistingFile(string sourceFileName, string destinationFileName)
    {
        try
        {
            File.Replace(sourceFileName, destinationFileName, null);
        }
        catch (PlatformNotSupportedException)
        {
            File.Move(sourceFileName, destinationFileName, overwrite: true);
        }
    }
}
