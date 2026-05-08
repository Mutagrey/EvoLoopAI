using System.Net;
using Agent.Core.Audit;
using Agent.Core.Configuration;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Sessions;
using Agent.Core.Workspaces;
using Agent.Storage.Audit;
using Agent.Storage.Configuration;
using Agent.Storage.Sessions;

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

if (failures.Count == 0)
{
    Console.WriteLine("Storage, model, and runtime smoke checks passed.");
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
    var completed = events.OfType<AgentTurnCompleted>().SingleOrDefault();

    if (text != "Hello")
    {
        failures.Add("Agent runtime should stream assistant text deltas.");
    }

    if (completed?.AssistantMessage != "Hello")
    {
        failures.Add("Agent runtime should emit final assistant message.");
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
