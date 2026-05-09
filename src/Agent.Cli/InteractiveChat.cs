using System.Text.Json;
using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Sessions;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Storage.Resources;
using Agent.Storage.Sessions;
using Agent.Tools;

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
        string? resumeSessionId,
        string? branchEntryId,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.DefaultModel))
        {
            _error.WriteLine("Default model is not configured.");
            _error.WriteLine("Run `agent configure --api-base-url <url> --api-key-env <name> --model <model>` first.");
            return 4;
        }

        var sessionStore = new JsonlSessionStore(paths);
        var context = new ResourceLoader().Load(paths, workspace);
        var history = new List<ChatMessage>();
        var toolDefinitions = CreateToolExecutor(
                paths,
                configuration,
                workspace,
                executionMode,
                approvalMode,
                sessionId: null)
            .GetToolDefinitions();
        var systemPrompt = context.BuildSystemPrompt(
            executionMode,
            approvalMode,
            toolDefinitions,
            workspace.RootPath);

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            history.Add(new ChatMessage("system", systemPrompt));
        }

        var sessionId = StartOrResumeSession(sessionStore, workspace, resumeSessionId, _error);
        if (sessionId is null)
        {
            return 2;
        }

        var state = new ChatState(sessionId, RestoreBranch(sessionStore, sessionId, branchEntryId, history, _error));

        _output.WriteLine("Local Coding Agent chat");
        _output.WriteLine($"Session: {state.SessionId}");
        _output.WriteLine($"Workspace: {workspace.RootPath}");
        _output.WriteLine($"Mode: {executionMode}; approval: {approvalMode}");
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
                if (HandleCommand(line, state, workspace, configuration, history, context, paths, executionMode, approvalMode, _output, _error))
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

            AppendMessageEvent(sessionStore, state.SessionId, "user", line);
            var userEntryId = AppendEntry(sessionStore, state.SessionId, state.ActiveParentEntryId, "user", line);

            var assistantText = "";
            var runtime = new AgentRuntime(
                new OpenAiChatCompletionsClient(new HttpClient(), configuration),
                configuration.DefaultModel,
                CreateToolExecutor(
                    paths,
                    configuration,
                    workspace,
                    executionMode,
                    approvalMode,
                    state.SessionId),
                AgentRuntimeOptions.ForMode(executionMode));

            await foreach (var runtimeEvent in runtime.RunTurnAsync(history, line, cancellationToken))
            {
                switch (runtimeEvent)
                {
                    case AgentTurnStarted startedTurn:
                        AppendRuntimeEvent(sessionStore, state.SessionId, "turn_started", new
                        {
                            startedTurn.MaxToolTurns
                        });
                        break;

                    case AgentToolLoopIteration iteration:
                        AppendRuntimeEvent(sessionStore, state.SessionId, "tool_loop_iteration", new
                        {
                            iteration.TurnIndex,
                            iteration.MaxToolTurns
                        });
                        break;

                    case AgentAssistantTextDelta delta:
                        _output.Write(delta.Text);
                        assistantText += delta.Text;
                        break;

                    case AgentToolCallObserved toolCall:
                        _output.WriteLine();
                        _output.WriteLine($"[tool call: {toolCall.Name ?? "unknown"}]");
                        break;

                    case AgentToolCallStarted started:
                        _output.WriteLine();
                        _output.WriteLine($"[running tool: {started.Name}]");
                        break;

                    case AgentToolCallCompleted completedTool:
                        _output.WriteLine($"[tool result: {completedTool.Name}, success={completedTool.Success}]");
                        AppendRuntimeEvent(sessionStore, state.SessionId, "tool_result", new
                        {
                            completedTool.Id,
                            completedTool.Name,
                            completedTool.Success,
                            completedTool.Content
                        });
                        break;

                    case AgentApprovalCreated approval:
                        _output.WriteLine($"[waiting for approval: {approval.ApprovalId}]");
                        AppendRuntimeEvent(sessionStore, state.SessionId, "approval_created", new
                        {
                            approval.ApprovalId,
                            approval.OperationType
                        });
                        break;

                    case AgentTurnCompleted completed:
                        _output.WriteLine();
                        assistantText = completed.AssistantMessage;
                        if (!string.IsNullOrWhiteSpace(assistantText))
                        {
                            history.Add(new ChatMessage("user", line));
                            history.Add(new ChatMessage("assistant", assistantText));
                            AppendMessageEvent(sessionStore, state.SessionId, "assistant", assistantText);
                            state.ActiveParentEntryId = AppendEntry(sessionStore, state.SessionId, userEntryId, "assistant", assistantText);
                        }
                        AppendRuntimeEvent(sessionStore, state.SessionId, "turn_completed", new
                        {
                            completed.StopReason
                        });
                        break;

                    case AgentRuntimeError runtimeError:
                        _output.WriteLine();
                        _error.WriteLine($"Model error: {runtimeError.Message}");
                        AppendErrorEvent(sessionStore, state.SessionId, runtimeError.Message, runtimeError.StatusCode);
                        break;
                }
            }
        }
    }

    private static string? StartOrResumeSession(
        JsonlSessionStore sessionStore,
        WorkspaceContext workspace,
        string? resumeSessionId,
        TextWriter error)
    {
        if (!string.IsNullOrWhiteSpace(resumeSessionId))
        {
            var existing = sessionStore.ReadSession(resumeSessionId);

            if (existing is null)
            {
                error.WriteLine($"Session not found: {resumeSessionId}");
                return null;
            }

            if (!string.Equals(existing.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
            {
                error.WriteLine("Session belongs to a different workspace.");
                return null;
            }

            return existing.Id;
        }

        var sessionId = NewSessionId();
        sessionStore.AppendSession(new SessionRecord(
            Id: sessionId,
            ParentSessionId: null,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            WorkspaceRoot: workspace.RootPath,
            Title: null));

        return sessionId;
    }

    private static string? RestoreBranch(
        JsonlSessionStore sessionStore,
        string sessionId,
        string? branchEntryId,
        List<ChatMessage> history,
        TextWriter error)
    {
        var entries = sessionStore.ReadEntries(sessionId);
        var tree = new SessionTree(entries);
        var leaf = branchEntryId ?? tree.FindLatestLeaf();

        if (!string.IsNullOrWhiteSpace(branchEntryId) && entries.All(entry => entry.EntryId != branchEntryId))
        {
            error.WriteLine($"Branch entry not found: {branchEntryId}");
            return null;
        }

        history.AddRange(tree.ToMessages(leaf));
        return leaf;
    }

    private static bool HandleCommand(
        string command,
        ChatState state,
        WorkspaceContext workspace,
        AgentConfiguration configuration,
        List<ChatMessage> history,
        AgentContextBundle context,
        AppDataPaths paths,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        TextWriter output,
        TextWriter error)
    {
        var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sessionStore = new JsonlSessionStore(paths);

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
                output.WriteLine("  /sessions List sessions");
                output.WriteLine("  /new Start a new session");
                output.WriteLine("  /resume <id> Resume a session");
                output.WriteLine("  /branch <entryId> Rebuild context from an entry");
                output.WriteLine("  /diff   Show pending patch proposals");
                output.WriteLine("  /approve <id> Approve and apply a pending patch");
                output.WriteLine("  /reject <id>  Reject a pending patch");
                output.WriteLine("  /quit   Exit chat");
                return true;

            case "/status":
                output.WriteLine($"Session: {state.SessionId}");
                output.WriteLine($"Workspace: {workspace.RootPath}");
                output.WriteLine($"Model: {configuration.DefaultModel}");
                output.WriteLine($"Mode: {executionMode}");
                output.WriteLine($"Approval: {approvalMode}");
                output.WriteLine($"Messages in memory: {history.Count}");
                output.WriteLine($"Instruction files: {context.Instructions.Files.Count}");
                output.WriteLine($"Skills: {context.Skills.Count}");
                output.WriteLine($"Prompts: {context.Prompts.Count}");
                return true;

            case "/sessions":
                WriteSessions(sessionStore, workspace, output);
                return true;

            case "/new":
                history.Clear();
                state.SessionId = NewSessionId();
                state.ActiveParentEntryId = null;
                AddSystemPrompt(history, context, paths, configuration, workspace, executionMode, approvalMode, state.SessionId);
                sessionStore.AppendSession(new SessionRecord(
                    Id: state.SessionId,
                    ParentSessionId: null,
                    CreatedAtUtc: DateTimeOffset.UtcNow,
                    WorkspaceRoot: workspace.RootPath,
                    Title: null));
                output.WriteLine($"Started session: {state.SessionId}");
                return true;

            case "/resume":
                if (parts.Length < 2)
                {
                    error.WriteLine("Missing session id.");
                    return true;
                }

                var resumed = sessionStore.ReadSession(parts[1]);
                if (resumed is null || !string.Equals(resumed.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
                {
                    error.WriteLine("Session not found for this workspace.");
                    return true;
                }

                history.Clear();
                AddSystemPrompt(history, context, paths, configuration, workspace, executionMode, approvalMode, resumed.Id);
                var resumedEntries = sessionStore.ReadEntries(resumed.Id);
                var resumedTree = new SessionTree(resumedEntries);
                state.SessionId = resumed.Id;
                state.ActiveParentEntryId = resumedTree.FindLatestLeaf();
                history.AddRange(resumedTree.ToMessages(state.ActiveParentEntryId));
                output.WriteLine($"Resumed context from session: {resumed.Id}");
                return true;

            case "/branch":
                if (parts.Length < 2)
                {
                    error.WriteLine("Missing entry id.");
                    return true;
                }

                var tree = new SessionTree(sessionStore.ReadEntries(state.SessionId));
                var branch = tree.BuildBranch(parts[1]);
                if (branch.Count == 0)
                {
                    error.WriteLine($"Branch entry not found: {parts[1]}");
                    return true;
                }

                history.Clear();
                AddSystemPrompt(history, context, paths, configuration, workspace, executionMode, approvalMode, state.SessionId);
                history.AddRange(branch.Select(entry => new ChatMessage(entry.Role, entry.Content)));
                state.ActiveParentEntryId = parts[1];
                output.WriteLine($"Branched context at entry: {parts[1]}");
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

    private static void AddSystemPrompt(
        List<ChatMessage> history,
        AgentContextBundle context,
        AppDataPaths paths,
        AgentConfiguration configuration,
        WorkspaceContext workspace,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        string? sessionId)
    {
        var toolDefinitions = CreateToolExecutor(
                paths,
                configuration,
                workspace,
                executionMode,
                approvalMode,
                sessionId)
            .GetToolDefinitions();
        var systemPrompt = context.BuildSystemPrompt(executionMode, approvalMode, toolDefinitions, workspace.RootPath);

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            history.Add(new ChatMessage("system", systemPrompt));
        }
    }

    private static WorkspaceToolExecutor CreateToolExecutor(
        AppDataPaths paths,
        AgentConfiguration configuration,
        WorkspaceContext workspace,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        string? sessionId)
    {
        return new WorkspaceToolExecutor(
            workspace,
            configuration,
            new ApprovalStore(paths),
            new AuditLog(paths),
            executionMode,
            approvalMode,
            sessionId);
    }

    private static void WriteSessions(JsonlSessionStore sessionStore, WorkspaceContext workspace, TextWriter output)
    {
        var sessions = sessionStore.ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc)
            .ToArray();

        if (sessions.Length == 0)
        {
            output.WriteLine("No sessions found.");
            return;
        }

        foreach (var session in sessions)
        {
            output.WriteLine($"{session.Id}  {session.CreatedAtUtc:O}  {session.Title ?? "(untitled)"}");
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

    private static string AppendEntry(
        JsonlSessionStore sessionStore,
        string sessionId,
        string? parentEntryId,
        string role,
        string content)
    {
        var entryId = $"entry-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        sessionStore.AppendEntry(new SessionEntryRecord(
            EntryId: entryId,
            ParentEntryId: parentEntryId,
            SessionId: sessionId,
            TimestampUtc: DateTimeOffset.UtcNow,
            Role: role,
            Content: content));

        return entryId;
    }

    private static string NewSessionId()
    {
        return $"session-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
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

    private static void AppendRuntimeEvent(
        JsonlSessionStore sessionStore,
        string sessionId,
        string kind,
        object payload)
    {
        sessionStore.AppendEvent(new SessionEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            SessionId: sessionId,
            TimestampUtc: DateTimeOffset.UtcNow,
            Kind: kind,
            PayloadJson: JsonSerializer.Serialize(payload)));
    }

    private sealed class ChatState
    {
        public ChatState(string sessionId, string? activeParentEntryId)
        {
            SessionId = sessionId;
            ActiveParentEntryId = activeParentEntryId;
        }

        public string SessionId { get; set; }

        public string? ActiveParentEntryId { get; set; }
    }
}
