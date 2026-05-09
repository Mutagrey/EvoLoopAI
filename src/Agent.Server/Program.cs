using System.Security.Cryptography;
using System.Text.Json;
using Agent.Core.Approvals;
using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Server;
using Agent.Core.Sessions;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Storage.Configuration;
using Agent.Storage.Resources;
using Agent.Storage.Sessions;
using Agent.Tools;
using Agent.Tools.Approvals;
using Microsoft.Extensions.FileProviders;

return await AgentServerProgram.RunAsync(args);

public static class AgentServerProgram
{
    public static async Task<int> RunAsync(string[] args)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ".";
        var listenUrl = ReadOption(args, "--listen") ?? "http://127.0.0.1:5057";

        if (!LocalhostBinding.TryParse(listenUrl, out var binding, out var bindingError) || binding is null)
        {
            Console.Error.WriteLine(bindingError);
            return 2;
        }

        var workspace = WorkspaceSelector.Select(workspacePath);
        if (!workspace.Exists)
        {
            Console.Error.WriteLine(workspace.Warning);
            Console.Error.WriteLine($"Requested workspace: {workspace.RootPath}");
            return 2;
        }

        var paths = AppDataDirectory.Resolve();

        try
        {
            AppStorageInitializer.EnsureCreated(paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot initialize local app data directory: {paths.RootDirectory}");
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Set LOCAL_CODING_AGENT_HOME to a writable directory to override the default path.");
            return 3;
        }

        var configurationResult = new JsonConfigurationStore().Load(paths);
        var token = CreateToken();
        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.UseUrls(binding.Url.ToString());

        var app = builder.Build();
        var approvalStore = new ApprovalStore(paths);
        var auditLog = new AuditLog(paths);
        var sessionStore = new JsonlSessionStore(paths);
        var executionMode = configurationResult.Configuration.DefaultExecutionMode;
        var approvalMode = configurationResult.Configuration.DefaultApprovalMode;

        app.UseDefaultFiles();
        app.UseStaticFiles();
        var vendorRoot = FindVendorRoot();
        if (vendorRoot is not null)
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(vendorRoot),
                RequestPath = "/vendor"
            });
        }

        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api")
                && !HasValidToken(context, token))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync("Missing or invalid local server token.");
                return;
            }

            await next();
        });

        app.MapGet("/health", () => Results.Json(new
        {
            status = "ok",
            loopbackOnly = true
        }));

        app.MapGet("/api/status", () =>
        {
            var pending = approvalStore.ListPending(workspace.RootPath);
            return Results.Json(new
            {
                appData = paths.RootDirectory,
                workspaceRoot = workspace.RootPath,
                configExists = configurationResult.Exists,
                configWarning = configurationResult.Warning,
                configSchema = configurationResult.Configuration.SchemaVersion,
                model = DisplayValue(configurationResult.Configuration.DefaultModel),
                executionMode,
                approvalMode,
                pendingApprovalCount = pending.Count
            });
        });

        app.MapGet("/api/sessions", () =>
        {
            var sessions = sessionStore.ReadSessions()
                .Where(session => string.Equals(session.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
                .OrderByDescending(session => session.CreatedAtUtc)
                .Select(session => new
                {
                    session.Id,
                    session.CreatedAtUtc,
                    session.Title
                })
                .ToArray();

            return Results.Json(sessions);
        });

        app.MapGet("/api/sessions/{id}/events", (string id) =>
        {
            var session = sessionStore.ReadSession(id);
            if (session is null || !BelongsToWorkspace(session, workspace))
            {
                return Results.NotFound();
            }

            return Results.Json(sessionStore.ReadEvents(id));
        });

        app.MapPost("/api/chat", async (ServerChatRequest request, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Message))
            {
                return Results.BadRequest(new { error = "Missing message." });
            }

            if (string.IsNullOrWhiteSpace(configurationResult.Configuration.DefaultModel))
            {
                return Results.BadRequest(new { error = "Default model is not configured." });
            }

            var sessionId = request.SessionId;
            SessionRecord? session = null;

            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                session = sessionStore.ReadSession(sessionId);
                if (session is null || !BelongsToWorkspace(session, workspace))
                {
                    return Results.NotFound();
                }
            }
            else
            {
                sessionId = NewSessionId();
                session = new SessionRecord(
                    Id: sessionId,
                    ParentSessionId: null,
                    CreatedAtUtc: DateTimeOffset.UtcNow,
                    WorkspaceRoot: workspace.RootPath,
                    Title: null);
                sessionStore.AppendSession(session);
            }

            var resourceContext = new ResourceLoader().Load(paths, workspace);
            var toolExecutor = CreateToolExecutor(
                paths,
                configurationResult.Configuration,
                workspace,
                executionMode,
                approvalMode,
                session.Id);
            var history = BuildHistory(
                sessionStore,
                resourceContext,
                session.Id,
                request.BranchEntryId,
                executionMode,
                approvalMode,
                toolExecutor.GetToolDefinitions(),
                workspace.RootPath);
            var activeParentEntryId = request.BranchEntryId ?? new SessionTree(sessionStore.ReadEntries(session.Id)).FindLatestLeaf();
            var userEntryId = AppendEntry(sessionStore, session.Id, activeParentEntryId, "user", request.Message);
            AppendMessageEvent(sessionStore, session.Id, "user", request.Message);

            var runtime = new AgentRuntime(
                new OpenAiChatCompletionsClient(new HttpClient(), configurationResult.Configuration),
                configurationResult.Configuration.DefaultModel,
                toolExecutor,
                AgentRuntimeOptions.ForMode(executionMode));

            var assistantText = "";

            await foreach (var runtimeEvent in runtime.RunTurnAsync(history, request.Message, cancellationToken))
            {
                switch (runtimeEvent)
                {
                    case AgentTurnStarted startedTurn:
                        AppendRuntimeEvent(sessionStore, session.Id, "turn_started", new
                        {
                            startedTurn.MaxToolTurns
                        });
                        break;

                    case AgentToolLoopIteration iteration:
                        AppendRuntimeEvent(sessionStore, session.Id, "tool_loop_iteration", new
                        {
                            iteration.TurnIndex,
                            iteration.MaxToolTurns
                        });
                        break;

                    case AgentAssistantTextDelta delta:
                        assistantText += delta.Text;
                        break;

                    case AgentToolCallObserved toolCall:
                        AppendRuntimeEvent(sessionStore, session.Id, "tool_call_observed", new
                        {
                            toolCall.Index,
                            toolCall.Id,
                            toolCall.Name,
                            toolCall.ArgumentsDelta
                        });
                        break;

                    case AgentToolCallStarted started:
                        AppendRuntimeEvent(sessionStore, session.Id, "tool_call_started", new
                        {
                            started.Id,
                            started.Name,
                            started.ArgumentsJson
                        });
                        break;

                    case AgentToolCallCompleted completedTool:
                        AppendRuntimeEvent(sessionStore, session.Id, "tool_result", new
                        {
                            completedTool.Id,
                            completedTool.Name,
                            completedTool.Success,
                            completedTool.Content
                        });
                        break;

                    case AgentApprovalCreated approval:
                        AppendRuntimeEvent(sessionStore, session.Id, "approval_created", new
                        {
                            approval.ApprovalId,
                            approval.OperationType
                        });
                        break;

                    case AgentTurnCompleted completed:
                        assistantText = completed.AssistantMessage;
                        if (!string.IsNullOrWhiteSpace(assistantText))
                        {
                            AppendMessageEvent(sessionStore, session.Id, "assistant", assistantText);
                            AppendEntry(sessionStore, session.Id, userEntryId, "assistant", assistantText);
                        }
                        AppendRuntimeEvent(sessionStore, session.Id, "turn_completed", new
                        {
                            completed.StopReason
                        });
                        return Results.Json(new
                        {
                            sessionId = session.Id,
                            assistantMessage = assistantText,
                            stopReason = completed.StopReason
                        });

                    case AgentRuntimeError runtimeError:
                        AppendRuntimeEvent(sessionStore, session.Id, "model_error", new
                        {
                            runtimeError.Message,
                            runtimeError.StatusCode
                        });
                        return Results.Json(
                            new { error = runtimeError.Message, statusCode = runtimeError.StatusCode },
                            statusCode: StatusCodes.Status502BadGateway);
                }
            }

            return Results.Json(new { error = "Model stream ended before completion." }, statusCode: StatusCodes.Status502BadGateway);
        });

        app.MapGet("/api/approvals", () =>
        {
            var approvals = approvalStore.ListPending(workspace.RootPath)
                .Select(ToApprovalSummary)
                .ToArray();

            return Results.Json(approvals);
        });

        app.MapGet("/api/approvals/{id}", (string id) =>
        {
            var approval = approvalStore.Load(id);
            if (approval is null || !BelongsToWorkspace(approval, workspace))
            {
                return Results.NotFound();
            }

            return Results.Json(new
            {
                approval.Id,
                approval.OperationType,
                approval.Status,
                approval.TargetPaths,
                approval.Diff,
                approval.RiskLevel,
                approval.CreatedAtUtc,
                approval.SessionId
            });
        });

        app.MapPost("/api/approvals/{id}/approve", (string id) =>
        {
            var result = new ApprovalWorkflow(approvalStore, auditLog).ApprovePatch(workspace, id);
            return result.Success
                ? Results.Json(new { status = "applied", message = result.Message })
                : Results.BadRequest(new { error = result.Message });
        });

        app.MapPost("/api/approvals/{id}/reject", (string id) =>
        {
            var result = new ApprovalWorkflow(approvalStore, auditLog).Reject(workspace, id);
            return result.Success
                ? Results.Json(new { status = "rejected", message = result.Message })
                : Results.BadRequest(new { error = result.Message });
        });

        Console.WriteLine($"Local Coding Agent server listening on {binding.Url}");
        Console.WriteLine($"Workspace: {workspace.RootPath}");
        Console.WriteLine($"API token: {token}");
        Console.WriteLine("Pass the token as X-Local-Agent-Token or Authorization: Bearer <token>.");

        await app.RunAsync();
        return 0;
    }

    private static object ToApprovalSummary(ApprovalRequest approval)
    {
        return new
        {
            approval.Id,
            approval.OperationType,
            approval.Status,
            approval.TargetPaths,
            approval.RiskLevel,
            approval.CreatedAtUtc,
            approval.SessionId
        };
    }

    private static bool BelongsToWorkspace(ApprovalRequest approval, WorkspaceContext workspace)
    {
        return string.Equals(approval.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal);
    }

    private static bool BelongsToWorkspace(SessionRecord session, WorkspaceContext workspace)
    {
        return string.Equals(session.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal);
    }

    private static List<ChatMessage> BuildHistory(
        JsonlSessionStore sessionStore,
        AgentContextBundle resourceContext,
        string sessionId,
        string? branchEntryId,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        IReadOnlyList<AgentToolDefinition> toolDefinitions,
        string workspaceRoot)
    {
        var history = new List<ChatMessage>();
        var systemPrompt = resourceContext.BuildSystemPrompt(
            executionMode,
            approvalMode,
            toolDefinitions,
            workspaceRoot);

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            history.Add(new ChatMessage("system", systemPrompt));
        }

        var entries = sessionStore.ReadEntries(sessionId);
        var tree = new SessionTree(entries);
        var leaf = branchEntryId ?? tree.FindLatestLeaf();
        history.AddRange(tree.ToMessages(leaf));
        return history;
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

    private static void AppendMessageEvent(
        JsonlSessionStore sessionStore,
        string sessionId,
        string role,
        string content)
    {
        AppendRuntimeEvent(sessionStore, sessionId, "message", new
        {
            role,
            content
        });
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

    private static bool HasValidToken(HttpContext context, string token)
    {
        context.Request.Headers.TryGetValue("X-Local-Agent-Token", out var header);
        var authorization = context.Request.Headers.Authorization.ToString();
        return LocalServerTokenValidator.IsValid(header.ToString(), authorization, token);
    }

    private static string CreateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string DisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(not set)" : value;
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

    private static string? FindVendorRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);

            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "vendor");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }
}

public sealed record ServerChatRequest(
    string? SessionId,
    string Message,
    string? BranchEntryId);
