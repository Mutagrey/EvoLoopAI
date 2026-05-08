using Agent.Core.Configuration;
using Agent.Core.Workspaces;
using Agent.Storage.Configuration;

var failures = new List<string>();

var paths = AppDataDirectory.Resolve();
if (string.IsNullOrWhiteSpace(paths.RootDirectory))
{
    failures.Add("App data root should resolve to a non-empty path.");
}

var workspace = WorkspaceSelector.Select(".");
if (!workspace.Exists)
{
    failures.Add("Current directory should resolve as an existing workspace.");
}

var configuration = new JsonConfigurationStore().Load(paths);
if (configuration.Configuration.SchemaVersion != AgentConfiguration.CurrentSchemaVersion)
{
    failures.Add("Default configuration schema version is incorrect.");
}

if (failures.Count == 0)
{
    Console.WriteLine("Skeleton smoke checks passed.");
    return 0;
}

foreach (var failure in failures)
{
    Console.Error.WriteLine(failure);
}

return 1;
