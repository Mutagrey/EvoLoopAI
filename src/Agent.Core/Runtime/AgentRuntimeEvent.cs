namespace Agent.Core.Runtime;

public abstract record AgentRuntimeEvent;

public sealed record AgentAssistantTextDelta(string Text) : AgentRuntimeEvent;

public sealed record AgentToolCallObserved(
    int Index,
    string? Id,
    string? Name,
    string? ArgumentsDelta) : AgentRuntimeEvent;

public sealed record AgentTurnCompleted(string AssistantMessage) : AgentRuntimeEvent;

public sealed record AgentRuntimeError(string Message, int? StatusCode = null) : AgentRuntimeEvent;
