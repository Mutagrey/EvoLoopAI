namespace Agent.Core.Runtime;

public abstract record AgentRuntimeEvent;

public sealed record AgentTurnStarted(int MaxToolTurns) : AgentRuntimeEvent;

public sealed record AgentToolLoopIteration(int TurnIndex, int MaxToolTurns) : AgentRuntimeEvent;

public sealed record AgentAssistantTextDelta(string Text) : AgentRuntimeEvent;

public sealed record AgentToolCallObserved(
    int Index,
    string? Id,
    string? Name,
    string? ArgumentsDelta) : AgentRuntimeEvent;

public sealed record AgentToolCallStarted(
    string Id,
    string Name,
    string ArgumentsJson) : AgentRuntimeEvent;

public sealed record AgentToolCallCompleted(
    string Id,
    string Name,
    bool Success,
    string Content) : AgentRuntimeEvent;

public sealed record AgentApprovalCreated(string ApprovalId, string OperationType) : AgentRuntimeEvent;

public sealed record AgentTurnCompleted(
    string AssistantMessage,
    string StopReason = AgentStopReason.Completed) : AgentRuntimeEvent;

public sealed record AgentRuntimeError(string Message, int? StatusCode = null) : AgentRuntimeEvent;

public static class AgentStopReason
{
    public const string Completed = "completed";
    public const string WaitingApproval = "waiting_approval";
    public const string NeedsUserInput = "needs_user_input";
    public const string ToolLoopLimit = "tool_loop_limit";
    public const string ModelError = "model_error";
    public const string Cancelled = "cancelled";
}
