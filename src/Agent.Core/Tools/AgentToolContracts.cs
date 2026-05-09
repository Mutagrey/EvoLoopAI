using System.Text.Json;

namespace Agent.Core.Tools;

public interface IAgentToolExecutor
{
    IReadOnlyList<AgentToolDefinition> GetToolDefinitions();

    Task<AgentToolExecutionResult> ExecuteAsync(AgentToolInvocation invocation, CancellationToken cancellationToken);
}

public sealed record AgentToolDefinition(
    string Name,
    string Description,
    IReadOnlyDictionary<string, AgentToolParameter> Parameters,
    IReadOnlyList<string> RequiredParameters);

public sealed record AgentToolParameter(
    string Type,
    string Description);

public sealed record AgentToolInvocation(
    string Id,
    string Name,
    string ArgumentsJson);

public sealed record AgentToolExecutionResult(
    bool Success,
    string Content,
    bool IsError = false)
{
    public static AgentToolExecutionResult FromObject(object value)
    {
        return new AgentToolExecutionResult(
            true,
            JsonSerializer.Serialize(value, ToolJson.Options));
    }

    public static AgentToolExecutionResult Error(string message)
    {
        return new AgentToolExecutionResult(false, message, true);
    }
}

public static class ToolJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };
}
