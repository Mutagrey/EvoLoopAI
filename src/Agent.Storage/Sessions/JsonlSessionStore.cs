using Agent.Core.Configuration;
using Agent.Core.Sessions;
using Agent.Storage.Jsonl;

namespace Agent.Storage.Sessions;

public sealed class JsonlSessionStore
{
    private readonly AppDataPaths _paths;

    public JsonlSessionStore(AppDataPaths paths)
    {
        _paths = paths;
    }

    public void AppendSession(SessionRecord session)
    {
        AppStorageInitializer.EnsureCreated(_paths);
        var indexPath = Path.Combine(_paths.SessionsDirectory, "index.jsonl");
        new JsonlAppendStore<SessionRecord>(indexPath).Append(session);
    }

    public void AppendEvent(SessionEventRecord sessionEvent)
    {
        AppStorageInitializer.EnsureCreated(_paths);
        var eventPath = Path.Combine(_paths.SessionsDirectory, $"{sessionEvent.SessionId}.jsonl");
        new JsonlAppendStore<SessionEventRecord>(eventPath).Append(sessionEvent);
    }

    public IReadOnlyList<SessionRecord> ReadSessions()
    {
        var indexPath = Path.Combine(_paths.SessionsDirectory, "index.jsonl");
        return new JsonlAppendStore<SessionRecord>(indexPath).ReadAll();
    }

    public IReadOnlyList<SessionEventRecord> ReadEvents(string sessionId)
    {
        var eventPath = Path.Combine(_paths.SessionsDirectory, $"{sessionId}.jsonl");
        return new JsonlAppendStore<SessionEventRecord>(eventPath).ReadAll();
    }
}
