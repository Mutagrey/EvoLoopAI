namespace Agent.Core.Sessions;

public sealed record SessionEntryRecord(
    string EntryId,
    string? ParentEntryId,
    string SessionId,
    DateTimeOffset TimestampUtc,
    string Role,
    string Content);

public static class SessionEntryRole
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string Tool = "tool";
    public const string Event = "event";
}
