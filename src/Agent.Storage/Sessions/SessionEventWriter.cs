using System.Text.Json;
using Agent.Core.Sessions;

namespace Agent.Storage.Sessions;

public static class SessionEventWriter
{
    public static void AppendMessage(
        JsonlSessionStore sessionStore,
        string sessionId,
        string role,
        string content)
    {
        AppendRuntimeEvent(sessionStore, sessionId, "message", new
        {
            role,
            content
        });
    }

    public static string AppendEntry(
        JsonlSessionStore sessionStore,
        string sessionId,
        string? parentEntryId,
        string role,
        string content)
    {
        var entryId = $"entry-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        sessionStore.AppendEntry(new SessionEntryRecord(
            entryId,
            parentEntryId,
            sessionId,
            DateTimeOffset.UtcNow,
            role,
            content));
        return entryId;
    }

    public static string AppendTurnStopEntry(
        JsonlSessionStore sessionStore,
        string sessionId,
        string? parentEntryId,
        string stopReason)
    {
        return AppendEntry(
            sessionStore,
            sessionId,
            parentEntryId,
            SessionEntryRole.Event,
            $"turn stopped: {stopReason}");
    }

    public static void AppendRuntimeEvent(
        JsonlSessionStore sessionStore,
        string sessionId,
        string kind,
        object payload)
    {
        sessionStore.AppendEvent(new SessionEventRecord(
            Guid.NewGuid().ToString("N"),
            sessionId,
            DateTimeOffset.UtcNow,
            kind,
            JsonSerializer.Serialize(payload)));
    }
}
