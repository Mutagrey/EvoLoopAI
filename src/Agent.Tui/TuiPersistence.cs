using Agent.Core.Sessions;
using Agent.Storage.Sessions;
using System.Text.Json;

internal sealed partial class TuiProgram
{
    private void RememberWorkspace(string workspaceRoot)
    {
        var config = _configurationResult.Configuration;
        config.RecentWorkspaces.RemoveAll(path => string.Equals(path, workspaceRoot, StringComparison.Ordinal));
        config.RecentWorkspaces.Insert(0, workspaceRoot);
        while (config.RecentWorkspaces.Count > 10)
        {
            config.RecentWorkspaces.RemoveAt(config.RecentWorkspaces.Count - 1);
        }

        _configurationStore.Save(_paths, config);
        _configurationResult = _configurationStore.Load(_paths);
    }

    private void AppendMessageEvent(string sessionId, string role, string content)
    {
        SessionEventWriter.AppendMessage(_sessionStore, sessionId, role, content);
    }

    private string AppendEntry(string sessionId, string? parentEntryId, string role, string content)
    {
        return SessionEventWriter.AppendEntry(_sessionStore, sessionId, parentEntryId, role, content);
    }

    private void AppendRuntimeEvent(string sessionId, string kind, object payload)
    {
        SessionEventWriter.AppendRuntimeEvent(_sessionStore, sessionId, kind, payload);
    }

    private static (string Role, string Content)? TryReadMessage(SessionEventRecord sessionEvent)
    {
        try
        {
            using var document = JsonDocument.Parse(sessionEvent.PayloadJson);
            var root = document.RootElement;
            return (
                root.GetProperty("role").GetString() ?? "",
                root.GetProperty("content").GetString() ?? "");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ShortId(string value)
    {
        return value.Length <= 18 ? value : value[..18];
    }

    private static string NewSessionId()
    {
        return $"session-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
    }

    private static string? EmptyToNull(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
