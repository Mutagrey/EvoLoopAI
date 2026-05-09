using Agent.Cli;
using Agent.Core.Configuration;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Storage.Configuration;
using Agent.Storage.Sessions;
using Agent.Tools.Patches;
using System.Reflection;

if (System.Diagnostics.Process.GetCurrentProcess().ProcessName.Contains("agent-cli", StringComparison.OrdinalIgnoreCase)
    || args.Length > 0)
{
    var exitCode = await CliProgram.RunAsync(args, Console.In, Console.Out, Console.Error);
    return exitCode;
}

Console.Out.WriteLine("Run `agent` for the TUI or `agent-cli --help` for command-line usage.");
return 0;

public static class CliProgram
{
    public static async Task<int> RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error)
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
            "chat" => await StartChatAsync(args.Skip(1).ToArray(), input, paths, configurationResult, output, error),
            "sessions" => ShowSessions(args.Skip(1).ToArray(), paths, output, error),
            "resume" => await ResumeChatAsync(args.Skip(1).ToArray(), input, paths, configurationResult, output, error),
            "configure" => Configure(args.Skip(1).ToArray(), paths, configurationStore, configurationResult, output, error),
            "propose-patch" => ProposePatch(args.Skip(1).ToArray(), paths, output, error),
            "diff" => ShowDiff(args.Skip(1).ToArray(), paths, output, error),
            "approve" => Approve(args.Skip(1).ToArray(), paths, output, error),
            "reject" => Reject(args.Skip(1).ToArray(), paths, output, error),
            "version" => ShowVersion(output),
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

    private static int ShowVersion(TextWriter output)
    {
        var version = typeof(CliProgram).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        output.WriteLine(string.IsNullOrWhiteSpace(version) ? "0.0.0" : version);
        return 0;
    }

    private static async Task<int> StartChatAsync(
        string[] args,
        TextReader input,
        AppDataPaths paths,
        ConfigurationLoadResult configurationResult,
        TextWriter output,
        TextWriter error)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        var resumeSessionId = ReadOption(args, "--resume");
        var branchEntryId = ReadOption(args, "--branch");
        var executionMode = ReadExecutionMode(args, configurationResult.Configuration.DefaultExecutionMode, error);
        var approvalMode = ReadApprovalMode(args, configurationResult.Configuration.DefaultApprovalMode, error);

        if (executionMode is null || approvalMode is null)
        {
            return 2;
        }

        var workspace = WorkspaceSelector.Select(workspacePath);

        if (!workspace.Exists)
        {
            error.WriteLine(workspace.Warning);
            error.WriteLine($"Requested workspace: {workspace.RootPath}");
            return 2;
        }

        if (string.Equals(resumeSessionId, "last", StringComparison.OrdinalIgnoreCase))
        {
            resumeSessionId = FindLatestSessionId(paths, workspace);
            if (resumeSessionId is null)
            {
                output.WriteLine("No existing session found for this workspace. Starting a new session.");
            }
        }

        var chat = new InteractiveChat(input, output, error);
        return await chat.RunAsync(
            paths,
            configurationResult.Configuration,
            workspace,
            resumeSessionId,
            branchEntryId,
            executionMode.Value,
            approvalMode.Value,
            CancellationToken.None);
    }

    private static async Task<int> ResumeChatAsync(
        string[] args,
        TextReader input,
        AppDataPaths paths,
        ConfigurationLoadResult configurationResult,
        TextWriter output,
        TextWriter error)
    {
        var sessionId = ReadFirstPositional(args, "--workspace", "-w", "--branch");

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            error.WriteLine("Missing session id.");
            return 2;
        }

        var branchEntryId = ReadOption(args, "--branch");
        var executionMode = ReadExecutionMode(args, configurationResult.Configuration.DefaultExecutionMode, error);
        var approvalMode = ReadApprovalMode(args, configurationResult.Configuration.DefaultApprovalMode, error);

        if (executionMode is null || approvalMode is null)
        {
            return 2;
        }

        var session = new JsonlSessionStore(paths).ReadSession(sessionId);

        if (session is null)
        {
            error.WriteLine($"Session not found: {sessionId}");
            return 2;
        }

        var workspace = WorkspaceSelector.Select(session.WorkspaceRoot);
        var chat = new InteractiveChat(input, output, error);
        return await chat.RunAsync(
            paths,
            configurationResult.Configuration,
            workspace,
            sessionId,
            branchEntryId,
            executionMode.Value,
            approvalMode.Value,
            CancellationToken.None);
    }

    private static int ShowSessions(string[] args, AppDataPaths paths, TextWriter output, TextWriter error)
    {
        var workspace = ReadWorkspace(args, error);

        if (workspace is null)
        {
            return 2;
        }

        var sessions = new JsonlSessionStore(paths)
            .ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc)
            .ToArray();

        if (sessions.Length == 0)
        {
            output.WriteLine("No sessions found.");
            return 0;
        }

        foreach (var session in sessions)
        {
            output.WriteLine($"{session.Id}  {session.CreatedAtUtc:O}  {session.Title ?? "(untitled)"}");
        }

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
        var executionMode = ReadExecutionMode(args, configurationResult.Configuration.DefaultExecutionMode, error);
        var approvalMode = ReadApprovalMode(args, configurationResult.Configuration.DefaultApprovalMode, error);

        if (executionMode is null || approvalMode is null)
        {
            return 2;
        }

        if (args.Any(arg => string.Equals(arg, "--init", StringComparison.OrdinalIgnoreCase)))
        {
            configurationStore.Save(paths, configurationResult.Configuration);
            output.WriteLine("Configuration initialized.");
            output.WriteLine($"Config file path: {paths.ConfigFilePath}");
            return 0;
        }

        if (apiBaseUrl is not null || apiKeyEnv is not null || model is not null
            || ReadOption(args, "--mode") is not null || ReadOption(args, "--approval") is not null)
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
            configuration.DefaultExecutionMode = executionMode.Value;
            configuration.DefaultApprovalMode = approvalMode.Value;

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
        output.WriteLine("Run `agent configure --approval balanced|approval-first|read-only|danger-full-access --mode run|plan|review` to set defaults.");
        return 0;
    }

    private static int ProposePatch(string[] args, AppDataPaths paths, TextWriter output, TextWriter error)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        var targetPath = ReadOption(args, "--path");
        var content = ReadOption(args, "--content");

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            error.WriteLine("Missing --path.");
            return 2;
        }

        if (content is null)
        {
            error.WriteLine("Missing --content.");
            return 2;
        }

        var workspace = WorkspaceSelector.Select(workspacePath);

        if (!workspace.Exists)
        {
            error.WriteLine(workspace.Warning);
            error.WriteLine($"Requested workspace: {workspace.RootPath}");
            return 2;
        }

        var service = new PatchProposalService(new ApprovalStore(paths));
        var result = service.ProposeFileReplacement(workspace, targetPath, content);

        if (!result.Success || result.Approval is null)
        {
            error.WriteLine(result.Error);
            return 2;
        }

        output.WriteLine($"Patch proposal created: {result.Approval.Id}");
        output.WriteLine("Run `agent diff` to review pending proposals.");
        return 0;
    }

    private static int ShowDiff(string[] args, AppDataPaths paths, TextWriter output, TextWriter error)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        var id = ReadFirstPositional(args, "--workspace", "-w");
        var workspace = WorkspaceSelector.Select(workspacePath);

        if (!workspace.Exists)
        {
            error.WriteLine(workspace.Warning);
            error.WriteLine($"Requested workspace: {workspace.RootPath}");
            return 2;
        }

        return DiffCommand.Show(new ApprovalStore(paths), workspace, id, output, error);
    }

    private static int Approve(string[] args, AppDataPaths paths, TextWriter output, TextWriter error)
    {
        var workspace = ReadWorkspace(args, error);

        if (workspace is null)
        {
            return 2;
        }

        var id = ReadFirstPositional(args, "--workspace", "-w");
        return ApprovalCommand.Approve(new ApprovalStore(paths), new AuditLog(paths), workspace, id, output, error);
    }

    private static int Reject(string[] args, AppDataPaths paths, TextWriter output, TextWriter error)
    {
        var workspace = ReadWorkspace(args, error);

        if (workspace is null)
        {
            return 2;
        }

        var id = ReadFirstPositional(args, "--workspace", "-w");
        return ApprovalCommand.Reject(new ApprovalStore(paths), new AuditLog(paths), workspace, id, output, error);
    }

    private static void WriteModelConfiguration(AgentConfiguration configuration, TextWriter output)
    {
        output.WriteLine($"API base URL: {DisplayValue(configuration.ApiBaseUrl)}");
        output.WriteLine($"API key env var: {DisplayValue(configuration.ApiKeyEnvironmentVariable)}");
        output.WriteLine($"Default model: {DisplayValue(configuration.DefaultModel)}");
        output.WriteLine($"Default mode: {configuration.DefaultExecutionMode}");
        output.WriteLine($"Default approval: {configuration.DefaultApprovalMode}");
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

    private static WorkspaceContext? ReadWorkspace(string[] args, TextWriter error)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        var workspace = WorkspaceSelector.Select(workspacePath);

        if (workspace.Exists)
        {
            return workspace;
        }

        error.WriteLine(workspace.Warning);
        error.WriteLine($"Requested workspace: {workspace.RootPath}");
        return null;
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

    private static string? ReadFirstPositional(string[] args, params string[] optionsWithValues)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (optionsWithValues.Any(option => string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase)))
            {
                i++;
                continue;
            }

            if (!args[i].StartsWith("-", StringComparison.Ordinal))
            {
                return args[i];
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
        output.WriteLine("  agent version");
        output.WriteLine("  agent configure [--init]");
        output.WriteLine("  agent configure --api-base-url <url> --api-key-env <name> --model <model>");
        output.WriteLine("  agent tui [--workspace <path>]");
        output.WriteLine("  agent chat --workspace <path> [--resume <sessionId>] [--branch <entryId>] [--approval balanced|approval-first|read-only|danger-full-access] [--mode run|plan|review]");
        output.WriteLine("  agent chat --workspace <path> --resume last");
        output.WriteLine("  agent server --workspace <path> [--listen http://127.0.0.1:5057]");
        output.WriteLine("  agent sessions --workspace <path>");
        output.WriteLine("  agent resume <sessionId> [--branch <entryId>]");
        output.WriteLine("  agent propose-patch --workspace <path> --path <file> --content <text>");
        output.WriteLine("  agent diff [id] --workspace <path>");
        output.WriteLine("  agent approve <id> --workspace <path>");
        output.WriteLine("  agent reject <id> --workspace <path>");
        output.WriteLine();
        output.WriteLine("Phase 9 includes branchable session tree storage and resume commands.");
    }

    private static ExecutionMode? ReadExecutionMode(string[] args, ExecutionMode fallback, TextWriter error)
    {
        var value = ReadOption(args, "--mode");
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return Normalize(value) switch
        {
            "run" => ExecutionMode.Run,
            "plan" => ExecutionMode.Plan,
            "review" => ExecutionMode.Review,
            _ => InvalidExecutionMode(value, error)
        };
    }

    private static ApprovalMode? ReadApprovalMode(string[] args, ApprovalMode fallback, TextWriter error)
    {
        var value = ReadOption(args, "--approval");
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return Normalize(value) switch
        {
            "readonly" => ApprovalMode.ReadOnly,
            "read-only" => ApprovalMode.ReadOnly,
            "balanced" => ApprovalMode.Balanced,
            "approvalfirst" => ApprovalMode.ApprovalFirst,
            "approval-first" => ApprovalMode.ApprovalFirst,
            "dangerfullaccess" => ApprovalMode.DangerFullAccess,
            "danger-full-access" => ApprovalMode.DangerFullAccess,
            _ => InvalidApprovalMode(value, error)
        };
    }

    private static ExecutionMode? InvalidExecutionMode(string value, TextWriter error)
    {
        error.WriteLine($"Invalid --mode: {value}");
        return null;
    }

    private static ApprovalMode? InvalidApprovalMode(string value, TextWriter error)
    {
        error.WriteLine($"Invalid --approval: {value}");
        return null;
    }

    private static string Normalize(string value)
    {
        return value.Trim().ToLowerInvariant();
    }

    private static string? FindLatestSessionId(AppDataPaths paths, WorkspaceContext workspace)
    {
        return new JsonlSessionStore(paths)
            .ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc)
            .FirstOrDefault()
            ?.Id;
    }
}
