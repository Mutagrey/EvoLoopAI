using System.Net;
using Agent.Cli;
using Agent.Core.Approvals;
using Agent.Core.Audit;
using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Server;
using Agent.Core.Sessions;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage.Audit;
using Agent.Storage.Approvals;
using Agent.Storage.Configuration;
using Agent.Storage.Resources;
using Agent.Storage.Sessions;
using Agent.Tools.Files;
using Agent.Tools.Patches;
using Agent.Tools;
using Agent.Tools.Tooling;
using System.Runtime.InteropServices;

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

var tempRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.Tests", Guid.NewGuid().ToString("N"));
var testPaths = new AppDataPaths(
    RootDirectory: tempRoot,
    ConfigFilePath: Path.Combine(tempRoot, "config.json"),
    SessionsDirectory: Path.Combine(tempRoot, "sessions"),
    ApprovalsDirectory: Path.Combine(tempRoot, "approvals"),
    AuditLogDirectory: Path.Combine(tempRoot, "audit"));

var configStore = new JsonConfigurationStore();
var defaultConfig = new AgentConfiguration
{
    ApiBaseUrl = "https://example.invalid/v1",
    ApiKeyEnvironmentVariable = "LOCAL_AGENT_API_KEY",
    DefaultModel = "placeholder-model"
};

configStore.Save(testPaths, defaultConfig);

var savedConfig = configStore.Load(testPaths);
if (!savedConfig.Exists || savedConfig.Warning is not null)
{
    failures.Add("Saved configuration should load without warnings.");
}

if (savedConfig.Configuration.SchemaVersion != AgentConfiguration.CurrentSchemaVersion)
{
    failures.Add("Saved configuration schema version should be current.");
}

File.WriteAllText(testPaths.ConfigFilePath, "{ invalid json");
var invalidConfig = configStore.Load(testPaths);
if (string.IsNullOrWhiteSpace(invalidConfig.Warning))
{
    failures.Add("Invalid configuration JSON should report a warning.");
}

var sessionStore = new JsonlSessionStore(testPaths);
var session = new SessionRecord(
    Id: "session-1",
    ParentSessionId: null,
    CreatedAtUtc: DateTimeOffset.UtcNow,
    WorkspaceRoot: workspace.RootPath,
    Title: "Smoke test");

sessionStore.AppendSession(session);
sessionStore.AppendEvent(new SessionEventRecord(
    Id: "event-1",
    SessionId: session.Id,
    TimestampUtc: DateTimeOffset.UtcNow,
    Kind: "test",
    PayloadJson: "{}"));

if (sessionStore.ReadSessions().Count != 1)
{
    failures.Add("Session index JSONL should contain one record.");
}

if (sessionStore.ReadEvents(session.Id).Count != 1)
{
    failures.Add("Session event JSONL should contain one record.");
}

var auditLog = new AuditLog(testPaths);
auditLog.Append(new AuditEventRecord(
    Id: "audit-1",
    TimestampUtc: DateTimeOffset.UtcNow,
    Category: "test",
    Action: "append",
    Outcome: "ok",
    Details: null));

if (auditLog.ReadAll().Count != 1)
{
    failures.Add("Audit JSONL should contain one record.");
}

await VerifyModelStreaming(failures);
await VerifyModelHttpError(failures);
await VerifyModelCancellation(failures);
await VerifyAgentRuntime(failures);
await VerifyAgentRuntimeToolExecution(failures);
await VerifyAgentRuntimeWaitingApproval(failures);
VerifyAgentRuntimeOptions(failures);
VerifyToolPolicy(failures);
VerifyReadOnlyFileTools(failures);
VerifyWorkspacePathPolicyHardening(failures);
VerifyPatchProposalWorkflow(failures);
VerifyApprovalGates(failures);
await VerifyWorkspaceToolExecutor(failures);
VerifyResourceLoading(failures);
VerifySessionTree(failures);
VerifyLocalhostBinding(failures);
VerifyLocalServerTokenValidator(failures);
VerifyBundledToolResolver(failures);

if (failures.Count == 0)
{
    Console.WriteLine("Storage, model, runtime, file tool, patch proposal, approval, resource, session tree, and server binding smoke checks passed.");
    return 0;
}

foreach (var failure in failures)
{
    Console.Error.WriteLine(failure);
}

return 1;

static async Task VerifyModelStreaming(List<string> failures)
{
    var content = string.Join(
        Environment.NewLine,
        "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"}}]}",
        "",
        "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_1\",\"function\":{\"name\":\"read_file\",\"arguments\":\"{\\\"path\\\":\"}}]}}]}",
        "",
        "data: [DONE]",
        "");

    using var client = new HttpClient(new FakeHandler((_, _) =>
        new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(content)
        }));

    var modelClient = new OpenAiChatCompletionsClient(client, new AgentConfiguration
    {
        ApiBaseUrl = "https://example.invalid/v1"
    });

    var events = await CollectAsync(modelClient.StreamChatAsync(
        new ChatCompletionRequest("test-model", new[] { new ChatMessage("user", "Hi") }),
        CancellationToken.None));

    if (!events.OfType<ModelTextDelta>().Any(delta => delta.Text == "Hello"))
    {
        failures.Add("Streaming client should parse text deltas.");
    }

    if (!events.OfType<ModelToolCallDelta>().Any(delta => delta.Name == "read_file"))
    {
        failures.Add("Streaming client should parse tool-call deltas.");
    }

    if (!events.OfType<ModelCompleted>().Any())
    {
        failures.Add("Streaming client should emit completion event.");
    }
}

static async Task VerifyModelHttpError(List<string> failures)
{
    using var client = new HttpClient(new FakeHandler((_, _) =>
        new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"error\":\"bad request\"}")
        }));

    var modelClient = new OpenAiChatCompletionsClient(client, new AgentConfiguration
    {
        ApiBaseUrl = "https://example.invalid/v1"
    });

    var events = await CollectAsync(modelClient.StreamChatAsync(
        new ChatCompletionRequest("test-model", new[] { new ChatMessage("user", "Hi") }),
        CancellationToken.None));

    var error = events.OfType<ModelError>().SingleOrDefault();

    if (error?.StatusCode != 400)
    {
        failures.Add("Streaming client should emit non-2xx errors.");
    }
}

static async Task VerifyModelCancellation(List<string> failures)
{
    using var client = new HttpClient(new FakeHandler((_, cancellationToken) =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new HttpResponseMessage(HttpStatusCode.OK);
    }));

    var modelClient = new OpenAiChatCompletionsClient(client, new AgentConfiguration
    {
        ApiBaseUrl = "https://example.invalid/v1"
    });

    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();

    try
    {
        await CollectAsync(modelClient.StreamChatAsync(
            new ChatCompletionRequest("test-model", new[] { new ChatMessage("user", "Hi") }),
            cancellation.Token));

        failures.Add("Streaming client should honor cancellation.");
    }
    catch (OperationCanceledException)
    {
    }
}

static async Task<List<ModelStreamEvent>> CollectAsync(IAsyncEnumerable<ModelStreamEvent> events)
{
    var collected = new List<ModelStreamEvent>();

    await foreach (var streamEvent in events)
    {
        collected.Add(streamEvent);
    }

    return collected;
}

static async Task VerifyAgentRuntime(List<string> failures)
{
    var runtime = new AgentRuntime(new FakeModelClient(), "test-model");
    var events = new List<AgentRuntimeEvent>();

    await foreach (var runtimeEvent in runtime.RunTurnAsync(Array.Empty<ChatMessage>(), "Hi", CancellationToken.None))
    {
        events.Add(runtimeEvent);
    }

    var text = string.Concat(events.OfType<AgentAssistantTextDelta>().Select(delta => delta.Text));
    var started = events.OfType<AgentTurnStarted>().SingleOrDefault();
    var completed = events.OfType<AgentTurnCompleted>().SingleOrDefault();

    if (text != "Hello")
    {
        failures.Add("Agent runtime should stream assistant text deltas.");
    }

    if (completed?.AssistantMessage != "Hello")
    {
        failures.Add("Agent runtime should emit final assistant message.");
    }

    if (started?.MaxToolTurns != 32)
    {
        failures.Add("Agent runtime should default to the Run-mode tool-loop budget.");
    }
}

static async Task VerifyAgentRuntimeToolExecution(List<string> failures)
{
    var runtime = new AgentRuntime(new ToolCallingModelClient(), "test-model", new FakeToolExecutor());
    var events = new List<AgentRuntimeEvent>();

    await foreach (var runtimeEvent in runtime.RunTurnAsync(Array.Empty<ChatMessage>(), "Use a tool", CancellationToken.None))
    {
        events.Add(runtimeEvent);
    }

    if (!events.OfType<AgentToolCallCompleted>().Any(result => result.Name == "read_file" && result.Success))
    {
        failures.Add("Agent runtime should execute observed tool calls.");
    }

    var completed = events.OfType<AgentTurnCompleted>().SingleOrDefault();
    if (completed?.AssistantMessage != "Tool result handled")
    {
        failures.Add("Agent runtime should continue after tool results and emit final assistant message.");
    }

    if (!events.OfType<AgentToolLoopIteration>().Any(iteration => iteration.MaxToolTurns == 32))
    {
        failures.Add("Agent runtime should emit tool-loop iteration events with the configured budget.");
    }
}

static async Task VerifyAgentRuntimeWaitingApproval(List<string> failures)
{
    var runtime = new AgentRuntime(new PendingApprovalModelClient(), "test-model", new PendingApprovalToolExecutor());
    var events = new List<AgentRuntimeEvent>();

    await foreach (var runtimeEvent in runtime.RunTurnAsync(Array.Empty<ChatMessage>(), "Edit a file", CancellationToken.None))
    {
        events.Add(runtimeEvent);
    }

    var approval = events.OfType<AgentApprovalCreated>().SingleOrDefault();
    var completed = events.OfType<AgentTurnCompleted>().SingleOrDefault();

    if (approval?.ApprovalId != "approval-1")
    {
        failures.Add("Agent runtime should emit approval-created events for pending approval tool results.");
    }

    if (completed?.StopReason != AgentStopReason.WaitingApproval)
    {
        failures.Add("Agent runtime should stop with waiting_approval when a tool creates a pending approval.");
    }

    if (events.OfType<AgentToolLoopIteration>().Count() != 1)
    {
        failures.Add("Agent runtime should not continue tool-loop turns after a pending approval.");
    }
}

static void VerifyAgentRuntimeOptions(List<string> failures)
{
    if (AgentRuntimeOptions.ForMode(ExecutionMode.Run).MaxToolTurns != 32
        || AgentRuntimeOptions.ForMode(ExecutionMode.Plan).MaxToolTurns != 16
        || AgentRuntimeOptions.ForMode(ExecutionMode.Review).MaxToolTurns != 24)
    {
        failures.Add("AgentRuntimeOptions should map execution modes to expected tool-loop budgets.");
    }
}

static void VerifyToolPolicy(List<string> failures)
{
    var policy = new ToolPolicyEngine();
    var read = new ToolOperation("read_file", ToolOperationKind.Read, ToolRisk.Low, MutatesWorkspace: false);
    var write = new ToolOperation("write_file", ToolOperationKind.Write, ToolRisk.Medium, MutatesWorkspace: true);
    var shell = new ToolOperation("propose_shell_command", ToolOperationKind.Shell, ToolRisk.Critical, MutatesWorkspace: false);

    if (policy.Evaluate(read, ExecutionMode.Run, ApprovalMode.ReadOnly).Kind != ToolPolicyDecisionKind.Allow)
    {
        failures.Add("ReadOnly mode should allow read operations.");
    }

    if (policy.Evaluate(write, ExecutionMode.Run, ApprovalMode.ReadOnly).Kind != ToolPolicyDecisionKind.Deny)
    {
        failures.Add("ReadOnly mode should deny writes.");
    }

    if (policy.Evaluate(write, ExecutionMode.Run, ApprovalMode.Balanced).Kind != ToolPolicyDecisionKind.Allow)
    {
        failures.Add("Balanced mode should allow standard workspace writes.");
    }

    if (policy.Evaluate(write, ExecutionMode.Run, ApprovalMode.ApprovalFirst).Kind != ToolPolicyDecisionKind.RequireApproval)
    {
        failures.Add("ApprovalFirst mode should require approval for writes.");
    }

    if (policy.Evaluate(shell, ExecutionMode.Run, ApprovalMode.Balanced).Kind != ToolPolicyDecisionKind.RequireApproval)
    {
        failures.Add("Balanced mode should require approval for shell commands.");
    }

    if (policy.Evaluate(shell, ExecutionMode.Run, ApprovalMode.DangerFullAccess).Kind != ToolPolicyDecisionKind.Allow)
    {
        failures.Add("DangerFullAccess mode should allow supported shell commands after command policy checks.");
    }

    if (policy.Evaluate(write, ExecutionMode.Plan, ApprovalMode.DangerFullAccess).Kind != ToolPolicyDecisionKind.Deny)
    {
        failures.Add("Plan mode should deny mutations even with DangerFullAccess approval mode.");
    }
}

static void VerifyReadOnlyFileTools(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.FileTools", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    Directory.CreateDirectory(Path.Combine(root, "src"));
    Directory.CreateDirectory(Path.Combine(root, ".git"));

    File.WriteAllText(Path.Combine(root, "README.md"), "hello workspace");
    File.WriteAllText(Path.Combine(root, "src", "Program.cs"), "namespace Demo;\n// needle\n");
    File.WriteAllText(Path.Combine(root, ".git", "config"), "needle should be ignored");
    File.WriteAllText(Path.Combine(root, "large.txt"), new string('x', FileToolDefaults.MaxReadBytes + 20));

    var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():N}.txt");
    File.WriteAllText(outside, "outside");

    var workspace = WorkspaceSelector.Select(root);
    var listTool = new ListFilesTool();
    var readTool = new ReadFileTool();
    var searchTool = new SearchFilesTool();

    var read = readTool.Read(workspace, "README.md");
    if (!read.Success || read.Value?.Content != "hello workspace")
    {
        failures.Add("ReadFileTool should read files inside workspace.");
    }

    var traversal = readTool.Read(workspace, Path.Combine("..", Path.GetFileName(outside)));
    if (traversal.Success)
    {
        failures.Add("ReadFileTool should deny traversal outside workspace.");
    }

    var truncated = readTool.Read(workspace, "large.txt");
    if (!truncated.Success || !truncated.Truncated)
    {
        failures.Add("ReadFileTool should truncate large files.");
    }

    var listed = listTool.List(workspace, ".", recursive: true);
    if (!listed.Success || listed.Value is null || listed.Value.All(entry => entry.RelativePath != Path.Combine("src", "Program.cs")))
    {
        failures.Add("ListFilesTool should list recursive workspace files.");
    }

    if (listed.Value?.Any(entry => entry.RelativePath.Contains(".git", StringComparison.OrdinalIgnoreCase)) == true)
    {
        failures.Add("ListFilesTool should ignore service directories.");
    }

    var searched = searchTool.Search(workspace, "needle");
    if (!searched.Success || searched.Value is null || searched.Value.Count != 1)
    {
        failures.Add($"SearchFilesTool should find matches outside ignored directories only. Success={searched.Success}, Count={searched.Value?.Count}, Error={searched.Error}");
    }

    VerifySymlinkDenied(root, workspace, readTool, failures);
}

static void VerifyPatchProposalWorkflow(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.Patches", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    File.WriteAllText(Path.Combine(root, "note.txt"), "old\n");

    var appRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.PatchStore", Guid.NewGuid().ToString("N"));
    var paths = new AppDataPaths(
        RootDirectory: appRoot,
        ConfigFilePath: Path.Combine(appRoot, "config.json"),
        SessionsDirectory: Path.Combine(appRoot, "sessions"),
        ApprovalsDirectory: Path.Combine(appRoot, "approvals"),
        AuditLogDirectory: Path.Combine(appRoot, "audit"));

    var workspace = WorkspaceSelector.Select(root);
    var store = new ApprovalStore(paths);
    var service = new PatchProposalService(store);
    var result = service.ProposeFileReplacement(workspace, "note.txt", "new\n");

    if (!result.Success || result.Approval is null)
    {
        failures.Add($"Patch proposal should succeed for workspace file. Error={result.Error}");
        return;
    }

    if (File.ReadAllText(Path.Combine(root, "note.txt")) != "old\n")
    {
        failures.Add("Patch proposal must not modify target file.");
    }

    if (!result.Approval.Diff.Contains("-old", StringComparison.Ordinal)
        || !result.Approval.Diff.Contains("+new", StringComparison.Ordinal))
    {
        failures.Add("Patch proposal should create a unified diff.");
    }

    if (store.ListPending(workspace.RootPath).Count != 1)
    {
        failures.Add("Patch proposal should persist one pending approval.");
    }

    var denied = service.ProposeFileReplacement(workspace, "../outside.txt", "bad");
    if (denied.Success)
    {
        failures.Add("Patch proposal should deny targets outside workspace.");
    }
}

static void VerifyWorkspacePathPolicyHardening(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.PathPolicy", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    Directory.CreateDirectory(Path.Combine(root, "folder"));
    File.WriteAllText(Path.Combine(root, "note.txt"), "ok");

    var workspace = WorkspaceSelector.Select(root);
    var policy = new WorkspacePathPolicy(workspace);
    var unsafePaths = new[]
    {
        @"\\?\C:\temp\note.txt",
        @"\\.\C:\temp\note.txt",
        @"\\server\share\note.txt",
        "C:relative.txt",
        "note.txt:secret",
        "CON",
        "folder/NUL.txt"
    };

    foreach (var unsafePath in unsafePaths)
    {
        if (policy.ResolveWritableFileTarget(unsafePath).IsAllowed)
        {
            failures.Add($"WorkspacePathPolicy should reject unsafe path syntax for writes: {unsafePath}");
        }
    }

    if (policy.ResolveExistingPath(@"\\server\share\note.txt", allowFile: true, allowDirectory: false).IsAllowed)
    {
        failures.Add("WorkspacePathPolicy should reject UNC path syntax for reads.");
    }
}

static void VerifyApprovalGates(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.Approvals", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var filePath = Path.Combine(root, "note.txt");
    File.WriteAllText(filePath, "old\n");

    var appRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.ApprovalStore", Guid.NewGuid().ToString("N"));
    var paths = new AppDataPaths(
        RootDirectory: appRoot,
        ConfigFilePath: Path.Combine(appRoot, "config.json"),
        SessionsDirectory: Path.Combine(appRoot, "sessions"),
        ApprovalsDirectory: Path.Combine(appRoot, "approvals"),
        AuditLogDirectory: Path.Combine(appRoot, "audit"));

    var workspace = WorkspaceSelector.Select(root);
    var store = new ApprovalStore(paths);
    var audit = new AuditLog(paths);
    var service = new PatchProposalService(store);
    var output = new StringWriter();
    var error = new StringWriter();

    var approval = service.ProposeFileReplacement(workspace, "note.txt", "new\n").Approval;
    if (approval is null)
    {
        failures.Add("Approval gate test could not create approval.");
        return;
    }

    var approveExitCode = ApprovalCommand.Approve(store, audit, workspace, approval.Id, output, error);
    if (approveExitCode != 0 || File.ReadAllText(filePath) != "new\n")
    {
        failures.Add($"Approve should apply patch. Exit={approveExitCode}, Error={error}");
    }

    if (store.Load(approval.Id)?.Status != ApprovalStatus.Approved)
    {
        failures.Add("Approve should mark approval as approved.");
    }

    var rejected = service.ProposeFileReplacement(workspace, "note.txt", "rejected\n").Approval;
    if (rejected is null)
    {
        failures.Add("Reject gate test could not create approval.");
        return;
    }

    var rejectExitCode = ApprovalCommand.Reject(store, audit, workspace, rejected.Id, output, error);
    if (rejectExitCode != 0 || store.Load(rejected.Id)?.Status != ApprovalStatus.Rejected)
    {
        failures.Add($"Reject should mark approval as rejected. Exit={rejectExitCode}, Error={error}");
    }

    var rejectedApply = new ApprovedPatchApplier(store).Apply(workspace, rejected.Id);
    if (rejectedApply.Success || File.ReadAllText(filePath) != "new\n")
    {
        failures.Add("Rejected approval should not apply.");
    }

    var stale = service.ProposeFileReplacement(workspace, "note.txt", "stale\n").Approval;
    if (stale is null)
    {
        failures.Add("Stale gate test could not create approval.");
        return;
    }

    File.WriteAllText(filePath, "changed after proposal\n");
    var staleExitCode = ApprovalCommand.Approve(store, audit, workspace, stale.Id, output, error);
    if (staleExitCode == 0 || File.ReadAllText(filePath) != "changed after proposal\n")
    {
        failures.Add("Stale approval should fail safely without changing file.");
    }

    if (audit.ReadAll().Count < 3)
    {
        failures.Add("Approval decisions and outcomes should be audited.");
    }
}

static async Task VerifyWorkspaceToolExecutor(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.WorkspaceTools", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    File.WriteAllText(Path.Combine(root, "note.txt"), "old\n");

    var appRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.WorkspaceToolStore", Guid.NewGuid().ToString("N"));
    var paths = new AppDataPaths(
        RootDirectory: appRoot,
        ConfigFilePath: Path.Combine(appRoot, "config.json"),
        SessionsDirectory: Path.Combine(appRoot, "sessions"),
        ApprovalsDirectory: Path.Combine(appRoot, "approvals"),
        AuditLogDirectory: Path.Combine(appRoot, "audit"));

    var workspace = WorkspaceSelector.Select(root);
    var configuration = new AgentConfiguration();
    var approvalStore = new ApprovalStore(paths);
    var audit = new AuditLog(paths);

    var balanced = new WorkspaceToolExecutor(
        workspace,
        configuration,
        approvalStore,
        audit,
        ExecutionMode.Run,
        ApprovalMode.Balanced,
        "session-tools");

    var write = await balanced.ExecuteAsync(
        new AgentToolInvocation("call-write", "write_file", "{\"path\":\"note.txt\",\"content\":\"new\\n\"}"),
        CancellationToken.None);

    if (!write.Success || File.ReadAllText(Path.Combine(root, "note.txt")) != "new\n")
    {
        failures.Add($"Balanced write_file should apply text edits immediately. Result={write.Content}");
    }

    if (audit.ReadAll().All(evt => evt.Action != "file_write" || evt.Outcome != "auto_applied"))
    {
        failures.Add("Balanced write_file should audit auto-applied edits.");
    }

    var approvalFirst = new WorkspaceToolExecutor(
        workspace,
        configuration,
        approvalStore,
        audit,
        ExecutionMode.Run,
        ApprovalMode.ApprovalFirst,
        "session-tools");

    var pendingWrite = await approvalFirst.ExecuteAsync(
        new AgentToolInvocation("call-pending", "write_file", "{\"path\":\"note.txt\",\"content\":\"pending\\n\"}"),
        CancellationToken.None);

    if (!pendingWrite.Success
        || File.ReadAllText(Path.Combine(root, "note.txt")) != "new\n"
        || approvalStore.ListPending(workspace.RootPath).All(request => request.OperationType != "patch"))
    {
        failures.Add("ApprovalFirst write_file should create a pending patch approval without changing the file.");
    }

    var denied = await balanced.ExecuteAsync(
        new AgentToolInvocation("call-denied", "write_file", "{\"path\":\"../outside.txt\",\"content\":\"bad\"}"),
        CancellationToken.None);

    if (denied.Success)
    {
        failures.Add("Workspace tool executor should deny writes outside the workspace.");
    }

    var shellPending = await balanced.ExecuteAsync(
        new AgentToolInvocation("call-shell", "propose_shell_command", "{\"command\":\"echo shell-ok\"}"),
        CancellationToken.None);

    if (!shellPending.Success || approvalStore.ListPending(workspace.RootPath).All(request => request.OperationType != "shell"))
    {
        failures.Add("Balanced shell command should create a pending approval.");
    }

    var danger = new WorkspaceToolExecutor(
        workspace,
        configuration,
        approvalStore,
        audit,
        ExecutionMode.Run,
        ApprovalMode.DangerFullAccess,
        "session-tools");

    var shellRun = await danger.ExecuteAsync(
        new AgentToolInvocation("call-shell-run", "propose_shell_command", "{\"command\":\"echo shell-ok\"}"),
        CancellationToken.None);

    if (!shellRun.Success || !shellRun.Content.Contains("shell-ok", StringComparison.OrdinalIgnoreCase))
    {
        failures.Add($"DangerFullAccess shell command should execute with captured output. Result={shellRun.Content}");
    }

    var blockedShell = await danger.ExecuteAsync(
        new AgentToolInvocation("call-shell-blocked", "propose_shell_command", "{\"command\":\"rm -rf temp\"}"),
        CancellationToken.None);

    if (blockedShell.Success)
    {
        failures.Add("Blocked shell patterns should be denied even in DangerFullAccess mode.");
    }
}

static void VerifyResourceLoading(List<string> failures)
{
    var appRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.Resources.App", Guid.NewGuid().ToString("N"));
    var workspaceRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.Resources.Workspace", Guid.NewGuid().ToString("N"));

    Directory.CreateDirectory(appRoot);
    Directory.CreateDirectory(workspaceRoot);
    Directory.CreateDirectory(Path.Combine(appRoot, "skills", "global"));
    Directory.CreateDirectory(Path.Combine(workspaceRoot, ".agent", "skills", "review"));
    Directory.CreateDirectory(Path.Combine(workspaceRoot, ".agent", "prompts"));
    Directory.CreateDirectory(Path.Combine(workspaceRoot, ".pi", "skills", "review"));
    Directory.CreateDirectory(Path.Combine(workspaceRoot, ".pi", "prompts"));

    File.WriteAllText(Path.Combine(appRoot, "AGENTS.md"), "global instructions");
    File.WriteAllText(Path.Combine(workspaceRoot, "AGENTS.md"), "workspace instructions");
    File.WriteAllText(Path.Combine(appRoot, "skills", "global", "SKILL.md"), "description: global skill\nbody");
    File.WriteAllText(Path.Combine(workspaceRoot, ".agent", "skills", "review", "SKILL.md"), "description: review code\nbody");
    File.WriteAllText(Path.Combine(workspaceRoot, ".pi", "skills", "review", "SKILL.md"), "description: pi review\nbody");
    File.WriteAllText(Path.Combine(workspaceRoot, ".agent", "prompts", "fix.md"), "Fix {{target}} with {{constraint}}.");
    File.WriteAllText(Path.Combine(workspaceRoot, ".pi", "prompts", "fix.md"), "PI fix {{target}} with {{constraint}}.");
    File.WriteAllText(Path.Combine(workspaceRoot, ".pi", "SYSTEM.md"), "PI system prompt");
    File.WriteAllText(Path.Combine(workspaceRoot, ".pi", "APPEND_SYSTEM.md"), "PI appended prompt");

    var paths = new AppDataPaths(
        RootDirectory: appRoot,
        ConfigFilePath: Path.Combine(appRoot, "config.json"),
        SessionsDirectory: Path.Combine(appRoot, "sessions"),
        ApprovalsDirectory: Path.Combine(appRoot, "approvals"),
        AuditLogDirectory: Path.Combine(appRoot, "audit"));

    var workspace = WorkspaceSelector.Select(workspaceRoot);
    var bundle = new ResourceLoader().Load(paths, workspace);

    if (bundle.Instructions.Files.Count != 2
        || bundle.Instructions.Files[0].Scope != "global"
        || bundle.Instructions.Files[1].Scope != "workspace")
    {
        failures.Add("AGENTS.md loading order should be deterministic: global then workspace.");
    }

    if (bundle.Skills.Count != 2 || bundle.Skills.SingleOrDefault(skill => skill.Name == "review")?.Description != "pi review")
    {
        failures.Add("ResourceLoader should load skills with .pi overriding duplicate .agent names.");
    }

    var systemPrompt = bundle.BuildSystemPrompt();
    if (!systemPrompt.Contains("global instructions", StringComparison.Ordinal)
        || !systemPrompt.StartsWith("PI system prompt", StringComparison.Ordinal)
        || !systemPrompt.Contains("PI appended prompt", StringComparison.Ordinal)
        || !systemPrompt.Contains("review: pi review", StringComparison.Ordinal))
    {
        failures.Add("System prompt should include .pi system prompt, append prompt, AGENTS.md content, and skill metadata.");
    }

    var prompt = bundle.Prompts.SingleOrDefault(candidate => candidate.Name == "fix");
    var expanded = prompt?.Expand(new Dictionary<string, string>
    {
        ["target"] = "bug",
        ["constraint"] = "tests"
    });

    if (expanded != "PI fix bug with tests.")
    {
        failures.Add("Prompt template expansion should use .pi precedence and replace provided placeholders.");
    }
}

static void VerifySessionTree(List<string> failures)
{
    var appRoot = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.SessionTree", Guid.NewGuid().ToString("N"));
    var paths = new AppDataPaths(
        RootDirectory: appRoot,
        ConfigFilePath: Path.Combine(appRoot, "config.json"),
        SessionsDirectory: Path.Combine(appRoot, "sessions"),
        ApprovalsDirectory: Path.Combine(appRoot, "approvals"),
        AuditLogDirectory: Path.Combine(appRoot, "audit"));

    var store = new JsonlSessionStore(paths);
    var session = new SessionRecord(
        Id: "session-tree",
        ParentSessionId: null,
        CreatedAtUtc: DateTimeOffset.UtcNow,
        WorkspaceRoot: "/workspace",
        Title: "tree");
    store.AppendSession(session);

    store.AppendEntry(new SessionEntryRecord("u1", null, session.Id, DateTimeOffset.UtcNow, SessionEntryRole.User, "one"));
    store.AppendEntry(new SessionEntryRecord("a1", "u1", session.Id, DateTimeOffset.UtcNow, SessionEntryRole.Assistant, "two"));
    store.AppendEntry(new SessionEntryRecord("stop1", "a1", session.Id, DateTimeOffset.UtcNow, SessionEntryRole.Event, "turn stopped: completed"));
    store.AppendEntry(new SessionEntryRecord("u2", "stop1", session.Id, DateTimeOffset.UtcNow, SessionEntryRole.User, "three"));
    store.AppendEntry(new SessionEntryRecord("branch", "u1", session.Id, DateTimeOffset.UtcNow, SessionEntryRole.User, "branch"));

    var entries = store.ReadEntries(session.Id);
    var tree = new SessionTree(entries);
    var main = tree.BuildBranch("u2");
    var branch = tree.ToMessages("branch");

    if (store.ReadSession(session.Id)?.Id != session.Id)
    {
        failures.Add("Session store should read session records by id.");
    }

    if (main.Select(entry => entry.EntryId).SequenceEqual(new[] { "u1", "a1", "stop1", "u2" }) == false)
    {
        failures.Add("SessionTree should reconstruct parent entry chains.");
    }

    var messages = tree.ToMessages("u2");
    if (messages.Count != 3 || messages[0].Content != "one" || messages[1].Content != "two" || messages[2].Content != "three")
    {
        failures.Add("SessionTree should skip non-model event entries when rebuilding model context.");
    }

    if (branch.Count != 2 || branch[0].Content != "one" || branch[1].Content != "branch")
    {
        failures.Add("SessionTree should reconstruct branch message context.");
    }
}

static void VerifyLocalhostBinding(List<string> failures)
{
    if (!LocalhostBinding.TryParse("http://127.0.0.1:5057", out _, out _))
    {
        failures.Add("Server binding should allow 127.0.0.1.");
    }

    if (!LocalhostBinding.TryParse("http://localhost:5057", out _, out _))
    {
        failures.Add("Server binding should allow localhost.");
    }

    if (LocalhostBinding.TryParse("http://0.0.0.0:5057", out _, out _))
    {
        failures.Add("Server binding should reject non-loopback wildcard addresses.");
    }

    if (LocalhostBinding.TryParse("http://example.com:5057", out _, out _))
    {
        failures.Add("Server binding should reject non-loopback hostnames.");
    }
}

static void VerifyLocalServerTokenValidator(List<string> failures)
{
    const string token = "0123456789abcdef";

    if (!LocalServerTokenValidator.IsValid(token, null, token))
    {
        failures.Add("LocalServerTokenValidator should accept X-Local-Agent-Token.");
    }

    if (!LocalServerTokenValidator.IsValid(null, $"Bearer {token}", token))
    {
        failures.Add("LocalServerTokenValidator should accept Authorization bearer token.");
    }

    if (LocalServerTokenValidator.IsValid("wrong", null, token)
        || LocalServerTokenValidator.IsValid(null, "Bearer wrong", token)
        || LocalServerTokenValidator.IsValid(null, null, token)
        || LocalServerTokenValidator.IsValid(token, null, ""))
    {
        failures.Add("LocalServerTokenValidator should reject missing, wrong, or empty expected tokens.");
    }
}

static void VerifyBundledToolResolver(List<string> failures)
{
    var root = Path.Combine(Path.GetTempPath(), "LocalCodingAgent.ToolResolver", Guid.NewGuid().ToString("N"));
    var rid = GetCurrentRuntimeId();
    var toolDirectory = Path.Combine(root, "tools", rid);
    Directory.CreateDirectory(toolDirectory);

    var toolFileName = OperatingSystem.IsWindows() ? "rg.exe" : "rg";
    var bundledTool = Path.Combine(toolDirectory, toolFileName);
    File.WriteAllText(bundledTool, "fake");

    var resolver = new BundledToolResolver(new AgentConfiguration(), root);
    if (!string.Equals(resolver.Resolve("rg"), bundledTool, StringComparison.Ordinal))
    {
        failures.Add("BundledToolResolver should find bundled tools for the current runtime id.");
    }

    var configured = Path.Combine(root, "configured-rg");
    File.WriteAllText(configured, "fake");
    var configuredResolver = new BundledToolResolver(new AgentConfiguration
    {
        ToolPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rg"] = configured
        }
    }, root);

    if (!string.Equals(configuredResolver.Resolve("rg"), configured, StringComparison.Ordinal))
    {
        failures.Add("BundledToolResolver should prefer configured tool paths over bundled tools.");
    }

    if (resolver.Resolve($"missing-{Guid.NewGuid():N}") is not null)
    {
        failures.Add("BundledToolResolver should return null for missing tools that are not on PATH.");
    }
}

static string GetCurrentRuntimeId()
{
    var arch = RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.Arm64 => "arm64",
        Architecture.X64 => "x64",
        Architecture.X86 => "x86",
        _ => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()
    };

    if (OperatingSystem.IsWindows())
    {
        return $"win-{arch}";
    }

    if (OperatingSystem.IsMacOS())
    {
        return $"osx-{arch}";
    }

    if (OperatingSystem.IsLinux())
    {
        return $"linux-{arch}";
    }

    return $"{RuntimeInformation.OSDescription.ToLowerInvariant()}-{arch}";
}

static void VerifySymlinkDenied(
    string root,
    WorkspaceContext workspace,
    ReadFileTool readTool,
    List<string> failures)
{
    var target = Path.Combine(root, "README.md");
    var link = Path.Combine(root, "README.link");

    try
    {
        File.CreateSymbolicLink(link, target);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
    {
        return;
    }

    var readLink = readTool.Read(workspace, "README.link");
    if (readLink.Success)
    {
        failures.Add("ReadFileTool should deny symlink/reparse point reads.");
    }
}

internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _send;

    public FakeHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> send)
    {
        _send = send;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(_send(request, cancellationToken));
    }
}

internal sealed class FakeModelClient : IModelClient
{
    public async IAsyncEnumerable<ModelStreamEvent> StreamChatAsync(
        ChatCompletionRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        yield return new ModelTextDelta("Hel");
        yield return new ModelTextDelta("lo");
        yield return new ModelCompleted();
    }
}

internal sealed class ToolCallingModelClient : IModelClient
{
    public async IAsyncEnumerable<ModelStreamEvent> StreamChatAsync(
        ChatCompletionRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();

        if (request.Messages.Any(message => message.Role == "tool"))
        {
            yield return new ModelTextDelta("Tool result handled");
            yield return new ModelCompleted();
            yield break;
        }

        yield return new ModelToolCallDelta(0, "call_1", "read_file", "{\"path\":\"README.md\"}");
        yield return new ModelCompleted();
    }
}

internal sealed class PendingApprovalModelClient : IModelClient
{
    public async IAsyncEnumerable<ModelStreamEvent> StreamChatAsync(
        ChatCompletionRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        yield return new ModelToolCallDelta(0, "call_approval", "write_file", "{\"path\":\"README.md\",\"content\":\"updated\"}");
        yield return new ModelCompleted();
    }
}

internal sealed class FakeToolExecutor : IAgentToolExecutor
{
    public IReadOnlyList<AgentToolDefinition> GetToolDefinitions()
    {
        return new[]
        {
            new AgentToolDefinition(
                "read_file",
                "Read a file.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = new("string", "Path to read.")
                },
                new[] { "path" })
        };
    }

    public Task<AgentToolExecutionResult> ExecuteAsync(
        AgentToolInvocation invocation,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(AgentToolExecutionResult.FromObject(new
        {
            path = "README.md",
            content = "ok"
        }));
    }
}

internal sealed class PendingApprovalToolExecutor : IAgentToolExecutor
{
    public IReadOnlyList<AgentToolDefinition> GetToolDefinitions()
    {
        return new[]
        {
            new AgentToolDefinition(
                "write_file",
                "Write a file.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = new("string", "Path to write."),
                    ["content"] = new("string", "Full file content.")
                },
                new[] { "path", "content" })
        };
    }

    public Task<AgentToolExecutionResult> ExecuteAsync(
        AgentToolInvocation invocation,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(AgentToolExecutionResult.FromObject(new
        {
            status = "pending_approval",
            approvalId = "approval-1"
        }));
    }
}
