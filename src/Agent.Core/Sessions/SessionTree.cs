using Agent.Core.Models;

namespace Agent.Core.Sessions;

public sealed class SessionTree
{
    private readonly IReadOnlyDictionary<string, SessionEntryRecord> _entriesById;

    public SessionTree(IEnumerable<SessionEntryRecord> entries)
    {
        _entriesById = entries.ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
    }

    public IReadOnlyList<SessionEntryRecord> BuildBranch(string? leafEntryId)
    {
        if (string.IsNullOrWhiteSpace(leafEntryId))
        {
            return Array.Empty<SessionEntryRecord>();
        }

        var branch = new List<SessionEntryRecord>();
        var current = leafEntryId;

        while (!string.IsNullOrWhiteSpace(current) && _entriesById.TryGetValue(current, out var entry))
        {
            branch.Add(entry);
            current = entry.ParentEntryId;
        }

        branch.Reverse();
        return branch;
    }

    public string? FindLatestLeaf()
    {
        return _entriesById.Values
            .OrderBy(entry => entry.TimestampUtc)
            .LastOrDefault()
            ?.EntryId;
    }

    public IReadOnlyList<ChatMessage> ToMessages(string? leafEntryId)
    {
        return BuildBranch(leafEntryId)
            .Where(entry => entry.Role
                is SessionEntryRole.User
                or SessionEntryRole.Assistant
                or SessionEntryRole.Tool
                or SessionEntryRole.System)
            .Select(entry => new ChatMessage(entry.Role, entry.Content))
            .ToArray();
    }
}
