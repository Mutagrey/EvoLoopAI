using Agent.Core.Configuration;
using Agent.Core.Workspaces;
using Agent.Storage;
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

        try
        {
            AppStorageInitializer.EnsureCreated(paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Cannot initialize local app data directory: {paths.RootDirectory}");
            error.WriteLine(ex.Message);
            error.WriteLine("Set LOCAL_CODING_AGENT_HOME to a writable directory to override the default path.");
            return 3;
        }

        var configurationStore = new JsonConfigurationStore();
        var configurationResult = configurationStore.Load(paths);

        return args[0].ToLowerInvariant() switch
        {
            "status" => ShowStatus(paths, configurationResult, output),
            "chat" => StartChatPlaceholder(args.Skip(1).ToArray(), paths, configurationResult, output, error),
            "configure" => Configure(args.Skip(1).ToArray(), paths, configurationStore, configurationResult, output, error),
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
        output.WriteLine("Model calls, tools, patching, and approvals are not implemented yet.");
        return 0;
    }

    private static int Configure(
        string[] args,
        AppDataPaths paths,
        JsonConfigurationStore configurationStore,
        ConfigurationLoadResult configurationResult,
        TextWriter output,
        TextWriter error)
    {
        var apiBaseUrl = ReadOption(args, "--api-base-url");
        var apiKeyEnv = ReadOption(args, "--api-key-env");
        var model = ReadOption(args, "--model");

        if (args.Any(arg => string.Equals(arg, "--init", StringComparison.OrdinalIgnoreCase)))
        {
            configurationStore.Save(paths, configurationResult.Configuration);
            output.WriteLine("Configuration initialized.");
            output.WriteLine($"Config file path: {paths.ConfigFilePath}");
            return 0;
        }

        if (apiBaseUrl is not null || apiKeyEnv is not null || model is not null)
        {
            if (apiBaseUrl is not null && !Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out _))
            {
                error.WriteLine("Invalid --api-base-url. Use an absolute URL such as https://api.example.com/v1.");
                return 2;
            }

            var configuration = configurationResult.Configuration;
            configuration.ApiBaseUrl = apiBaseUrl ?? configuration.ApiBaseUrl;
            configuration.ApiKeyEnvironmentVariable = apiKeyEnv ?? configuration.ApiKeyEnvironmentVariable;
            configuration.DefaultModel = model ?? configuration.DefaultModel;

            configurationStore.Save(paths, configuration);
            output.WriteLine("Configuration updated.");
            WriteModelConfiguration(configuration, output);
            return 0;
        }

        output.WriteLine("Configuration");
        output.WriteLine($"Config file path: {paths.ConfigFilePath}");
        output.WriteLine($"Config exists: {configurationResult.Exists}");
        output.WriteLine($"Schema version: {configurationResult.Configuration.SchemaVersion}");
        WriteModelConfiguration(configurationResult.Configuration, output);

        if (!string.IsNullOrWhiteSpace(configurationResult.Warning))
        {
            output.WriteLine($"Warning: {configurationResult.Warning}");
        }

        output.WriteLine("Run `agent configure --init` to create the default local config file.");
        output.WriteLine("Run `agent configure --api-base-url <url> --api-key-env <name> --model <model>` to configure model access.");
        return 0;
    }

    private static void WriteModelConfiguration(AgentConfiguration configuration, TextWriter output)
    {
        output.WriteLine($"API base URL: {DisplayValue(configuration.ApiBaseUrl)}");
        output.WriteLine($"API key env var: {DisplayValue(configuration.ApiKeyEnvironmentVariable)}");
        output.WriteLine($"Default model: {DisplayValue(configuration.DefaultModel)}");
    }

    private static string DisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(not set)" : value;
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
        output.WriteLine("  agent configure [--init]");
        output.WriteLine("  agent configure --api-base-url <url> --api-key-env <name> --model <model>");
        output.WriteLine("  agent chat --workspace <path>");
        output.WriteLine();
        output.WriteLine("Phase 3 includes OpenAI-compatible chat-completions client configuration.");
    }
}
