namespace Agent.Core.Audit;

public sealed record AuditEventRecord(
    string Id,
    DateTimeOffset TimestampUtc,
    string Category,
    string Action,
    string Outcome,
    string? Details);
