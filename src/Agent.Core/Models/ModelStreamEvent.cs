namespace Agent.Core.Models;

public abstract record ModelStreamEvent;

public sealed record ModelTextDelta(string Text) : ModelStreamEvent;

public sealed record ModelToolCallDelta(
    int Index,
    string? Id,
    string? Name,
    string? ArgumentsDelta) : ModelStreamEvent;

public sealed record ModelCompleted : ModelStreamEvent;

public sealed record ModelError(string Message, int? StatusCode = null) : ModelStreamEvent;
