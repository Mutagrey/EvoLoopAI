namespace Agent.Core.Sessions;

public sealed record SessionRecord(
    string Id,
    string? ParentSessionId,
    DateTimeOffset CreatedAtUtc,
    string WorkspaceRoot,
    string? Title);

public sealed record SessionEventRecord(
    string Id,
    string SessionId,
    DateTimeOffset TimestampUtc,
    string Kind,
    string PayloadJson);
