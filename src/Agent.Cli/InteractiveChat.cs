using System.Text.Json;
using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Sessions;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Storage.Resources;
using Agent.Storage.Sessions;

namespace Agent.Cli;

public sealed class InteractiveChat
{
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly TextWriter _error;

    public InteractiveChat(TextReader input, TextWriter output, TextWriter error)
    {
        _input = input;
        _output = output;
        _error = error;
    }

    public async Task<int> RunAsync(
        AppDataPaths paths,
        AgentConfiguration configuration,
        WorkspaceContext workspace,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.DefaultModel))
        {
            _error.WriteLine("Default model is not configured.");
            _error.WriteLine("Run `agent configure --api-base-url <url> --api-key-env <name> --model <model>` first.");
            return 4;
        }

        var sessionId = $"session-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var sessionStore = new JsonlSessionStore(paths);
        sessionStore.AppendSession(new SessionRecord(
            Id: sessionId,
            ParentSessionId: null,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            WorkspaceRoot: workspace.RootPath,
            Title: null));

        var context = new ResourceLoader().Load(paths, workspace);
        var history = new List<ChatMessage>();
        var systemPrompt = context.BuildSystemPrompt();

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            history.Add(new ChatMessage("system", systemPrompt));
        }

        var runtime = new AgentRuntime(
            new OpenAiChatCompletionsClient(new HttpClient(), configuration),
            configuration.DefaultModel);

        _output.WriteLine("Local Coding Agent chat");
        _output.WriteLine($"Session: {sessionId}");
        _output.WriteLine($"Workspace: {workspace.RootPath}");
        _output.WriteLine("Commands: /help, /status, /skills, /skill <name>, /prompts, /diff, /quit");

        while (true)
        {
            _output.Write("> ");
            var line = await _input.ReadLineAsync();

            if (line is null)
            {
                return 0;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (line.StartsWith("/", StringComparison.Ordinal))
            {
                if (HandleCommand(line, sessionId, workspace, configuration, history, context, paths, _output, _error))
                {
                    continue;
                }

                if (string.Equals(line, "/quit", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(line, "/exit", StringComparison.OrdinalIgnoreCase))
                {
                    return 0;
                }

                _error.WriteLine($"Unknown command: {line}");
                continue;
            }

            AppendMessageEvent(sessionStore, sessionId, "user", line);

            var assistantText = "";

            await foreach (var runtimeEvent in runtime.RunTurnAsync(history, line, cancellationToken))
            {
                switch (runtimeEvent)
                {
                    case AgentAssistantTextDelta delta:
                        _output.Write(delta.Text);
                        assistantText += delta.Text;
                        break;

                    case AgentToolCallObserved toolCall:
                        _output.WriteLine();
                        _output.WriteLine($"[tool call observed but tools are not implemented: {toolCall.Name ?? "unknown"}]");
                        break;

                    case AgentTurnCompleted completed:
                        _output.WriteLine();
                        assistantText = completed.AssistantMessage;
                        history.Add(new ChatMessage("user", line));
                        history.Add(new ChatMessage("assistant", assistantText));
                        AppendMessageEvent(sessionStore, sessionId, "assistant", assistantText);
                        break;

                    case AgentRuntimeError runtimeError:
                        _output.WriteLine();
                        _error.WriteLine($"Model error: {runtimeError.Message}");
                        AppendErrorEvent(sessionStore, sessionId, runtimeError.Message, runtimeError.StatusCode);
                        break;
                }
            }
        }
    }

    private static bool HandleCommand(
        string command,
        string sessionId,
        WorkspaceContext workspace,
        AgentConfiguration configuration,
        List<ChatMessage> history,
        AgentContextBundle context,
        AppDataPaths paths,
        TextWriter output,
        TextWriter error)
    {
        var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        switch (parts[0].ToLowerInvariant())
        {
            case "/help":
                output.WriteLine("Commands:");
                output.WriteLine("  /help   Show commands");
                output.WriteLine("  /status Show session status");
                output.WriteLine("  /skills List available skills");
                output.WriteLine("  /skill <name> Inject full skill content");
                output.WriteLine("  /prompts List prompt templates");
                output.WriteLine("  /prompt <name> [key=value] Expand prompt template");
                output.WriteLine("  /diff   Show pending patch proposals");
                output.WriteLine("  /approve <id> Approve and apply a pending patch");
                output.WriteLine("  /reject <id>  Reject a pending patch");
                output.WriteLine("  /quit   Exit chat");
                return true;

            case "/status":
                output.WriteLine($"Session: {sessionId}");
                output.WriteLine($"Workspace: {workspace.RootPath}");
                output.WriteLine($"Model: {configuration.DefaultModel}");
                output.WriteLine($"Messages in memory: {history.Count}");
                output.WriteLine($"Instruction files: {context.Instructions.Files.Count}");
                output.WriteLine($"Skills: {context.Skills.Count}");
                output.WriteLine($"Prompts: {context.Prompts.Count}");
                return true;

            case "/skills":
                if (context.Skills.Count == 0)
                {
                    output.WriteLine("No skills found.");
                    return true;
                }

                foreach (var skill in context.Skills)
                {
                    output.WriteLine($"{skill.Name}: {skill.Description}");
                }

                return true;

            case "/skill":
                InjectSkill(parts, context, history, output, error);
                return true;

            case "/prompts":
                if (context.Prompts.Count == 0)
                {
                    output.WriteLine("No prompt templates found.");
                    return true;
                }

                foreach (var prompt in context.Prompts)
                {
                    output.WriteLine(prompt.Name);
                }

                return true;

            case "/prompt":
                ExpandPrompt(parts, context, output, error);
                return true;

            case "/diff":
                var id = parts.Length > 1 ? parts[1] : null;
                DiffCommand.Show(new ApprovalStore(paths), workspace, id, output, error);
                return true;

            case "/approve":
                ApprovalCommand.Approve(
                    new ApprovalStore(paths),
                    new AuditLog(paths),
                    workspace,
                    parts.Length > 1 ? parts[1] : null,
                    output,
                    error);
                return true;

            case "/reject":
                ApprovalCommand.Reject(
                    new ApprovalStore(paths),
                    new AuditLog(paths),
                    workspace,
                    parts.Length > 1 ? parts[1] : null,
                    output,
                    error);
                return true;

            default:
                return false;
        }
    }

    private static void InjectSkill(
        string[] parts,
        AgentContextBundle context,
        List<ChatMessage> history,
        TextWriter output,
        TextWriter error)
    {
        if (parts.Length < 2)
        {
            error.WriteLine("Missing skill name.");
            return;
        }

        var skill = context.Skills.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, parts[1], StringComparison.OrdinalIgnoreCase));

        if (skill is null)
        {
            error.WriteLine($"Skill not found: {parts[1]}");
            return;
        }

        history.Add(new ChatMessage("system", $"Skill {skill.Name}:\n{skill.Content}"));
        output.WriteLine($"Injected skill: {skill.Name}");
    }

    private static void ExpandPrompt(
        string[] parts,
        AgentContextBundle context,
        TextWriter output,
        TextWriter error)
    {
        if (parts.Length < 2)
        {
            error.WriteLine("Missing prompt name.");
            return;
        }

        var prompt = context.Prompts.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, parts[1], StringComparison.OrdinalIgnoreCase));

        if (prompt is null)
        {
            error.WriteLine($"Prompt template not found: {parts[1]}");
            return;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var assignment in parts.Skip(2))
        {
            var separator = assignment.IndexOf('=');

            if (separator <= 0)
            {
                continue;
            }

            values[assignment[..separator]] = assignment[(separator + 1)..];
        }

        output.WriteLine(prompt.Expand(values));
    }

    private static void AppendMessageEvent(
        JsonlSessionStore sessionStore,
        string sessionId,
        string role,
        string content)
    {
        var payload = JsonSerializer.Serialize(new
        {
            role,
            content
        });

        sessionStore.AppendEvent(new SessionEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            SessionId: sessionId,
            TimestampUtc: DateTimeOffset.UtcNow,
            Kind: "message",
            PayloadJson: payload));
    }

    private static void AppendErrorEvent(
        JsonlSessionStore sessionStore,
        string sessionId,
        string message,
        int? statusCode)
    {
        var payload = JsonSerializer.Serialize(new
        {
            message,
            statusCode
        });

        sessionStore.AppendEvent(new SessionEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            SessionId: sessionId,
            TimestampUtc: DateTimeOffset.UtcNow,
            Kind: "model_error",
            PayloadJson: payload));
    }
}
