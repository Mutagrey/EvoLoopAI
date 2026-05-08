namespace Agent.Core.Sessions;

public sealed record SessionEntryRecord(
    string EntryId,
    string? ParentEntryId,
    string SessionId,
    DateTimeOffset TimestampUtc,
    string Role,
    string Content);
