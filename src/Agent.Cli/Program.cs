using Agent.Core.Configuration;
using Agent.Core.Workspaces;
using Agent.Storage.Configuration;

var exitCode = CliProgram.Run(args, Console.Out, Console.Error);
return exitCode;

internal static class CliProgram
{
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            WriteHelp(output);
            return 0;
        }

        var paths = AppDataDirectory.Resolve();
        var configurationStore = new JsonConfigurationStore();
        var configurationResult = configurationStore.Load(paths);

        return args[0].ToLowerInvariant() switch
        {
            "status" => ShowStatus(paths, configurationResult, output),
            "chat" => StartChatPlaceholder(args.Skip(1).ToArray(), paths, configurationResult, output, error),
            "configure" => ShowConfigurePlaceholder(paths, output),
            _ => UnknownCommand(args[0], error)
        };
    }

    private static bool IsHelp(string value)
    {
        return value is "-h" or "--help" or "help";
    }

    private static int ShowStatus(AppDataPaths paths, ConfigurationLoadResult configurationResult, TextWriter output)
    {
        output.WriteLine("Local Coding Agent");
        output.WriteLine($"App data: {paths.RootDirectory}");
        output.WriteLine($"Config: {configurationResult.ConfigFilePath}");
        output.WriteLine($"Config exists: {configurationResult.Exists}");
        output.WriteLine($"Config schema: {configurationResult.Configuration.SchemaVersion}");

        if (!string.IsNullOrWhiteSpace(configurationResult.Warning))
        {
            output.WriteLine($"Config warning: {configurationResult.Warning}");
        }

        return 0;
    }

    private static int StartChatPlaceholder(
        string[] args,
        AppDataPaths paths,
        ConfigurationLoadResult configurationResult,
        TextWriter output,
        TextWriter error)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        var workspace = WorkspaceSelector.Select(workspacePath);

        if (!workspace.Exists)
        {
            error.WriteLine(workspace.Warning);
            error.WriteLine($"Requested workspace: {workspace.RootPath}");
            return 2;
        }

        output.WriteLine("CLI chat placeholder");
        output.WriteLine($"Workspace: {workspace.RootPath}");
        output.WriteLine($"App data: {paths.RootDirectory}");
        output.WriteLine($"Config loaded: {configurationResult.Exists}");
        output.WriteLine("Model calls, tools, patching, and approvals are not implemented in Phase 1.");
        return 0;
    }

    private static int ShowConfigurePlaceholder(AppDataPaths paths, TextWriter output)
    {
        output.WriteLine("Configuration placeholder");
        output.WriteLine($"Config file path: {paths.ConfigFilePath}");
        output.WriteLine("Configuration writing is planned for Phase 2.");
        return 0;
    }

    private static int UnknownCommand(string command, TextWriter error)
    {
        error.WriteLine($"Unknown command: {command}");
        error.WriteLine("Run `agent --help` for usage.");
        return 1;
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void WriteHelp(TextWriter output)
    {
        output.WriteLine("Local Coding Agent");
        output.WriteLine();
        output.WriteLine("Usage:");
        output.WriteLine("  agent status");
        output.WriteLine("  agent configure");
        output.WriteLine("  agent chat --workspace <path>");
        output.WriteLine();
        output.WriteLine("Phase 1 includes only CLI skeleton, configuration loading placeholder, app-data path resolution, and workspace selection placeholder.");
    }
}
