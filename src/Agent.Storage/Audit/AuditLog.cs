using Agent.Core.Audit;
using Agent.Core.Configuration;
using Agent.Storage.Jsonl;

namespace Agent.Storage.Audit;

public sealed class AuditLog
{
    private readonly AppDataPaths _paths;

    public AuditLog(AppDataPaths paths)
    {
        _paths = paths;
    }

    public void Append(AuditEventRecord auditEvent)
    {
        AppStorageInitializer.EnsureCreated(_paths);
        var path = Path.Combine(_paths.AuditLogDirectory, "audit.jsonl");
        new JsonlAppendStore<AuditEventRecord>(path).Append(auditEvent);
    }

    public IReadOnlyList<AuditEventRecord> ReadAll()
    {
        var path = Path.Combine(_paths.AuditLogDirectory, "audit.jsonl");
        return new JsonlAppendStore<AuditEventRecord>(path).ReadAll();
    }
}
