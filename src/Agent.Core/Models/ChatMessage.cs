namespace Agent.Core.Models;

public sealed record ChatMessage(
    string Role,
    string? Content,
    string? ToolCallId = null,
    IReadOnlyList<ChatToolCall>? ToolCalls = null);

public sealed record ChatToolCall(
    string Id,
    string Name,
    string ArgumentsJson);
