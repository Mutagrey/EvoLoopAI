namespace Agent.Core.Models;

public sealed record ChatCompletionRequest(
    string Model,
    IReadOnlyList<ChatMessage> Messages,
    double? Temperature = null,
    IReadOnlyList<ChatToolDefinition>? Tools = null);

public sealed record ChatToolDefinition(
    string Name,
    string Description,
    IReadOnlyDictionary<string, ChatToolParameter> Parameters,
    IReadOnlyList<string> RequiredParameters);

public sealed record ChatToolParameter(
    string Type,
    string Description);
