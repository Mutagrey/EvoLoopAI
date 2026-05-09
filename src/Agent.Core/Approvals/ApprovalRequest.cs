namespace Agent.Core.Approvals;

public sealed class ApprovalRequest
{
    public string Id { get; set; } = "";

    public string OperationType { get; set; } = "";

    public string Status { get; set; } = ApprovalStatus.Pending;

    public string WorkspaceRoot { get; set; } = "";

    public List<string> TargetPaths { get; set; } = new();

    public string Diff { get; set; } = "";

    public string? OriginalContentSha256 { get; set; }

    public string? ProposedContent { get; set; }

    public string? Command { get; set; }

    public string? WorkingDirectory { get; set; }

    public int? TimeoutSeconds { get; set; }

    public string RiskLevel { get; set; } = "medium";

    public DateTimeOffset CreatedAtUtc { get; set; }

    public string? SessionId { get; set; }
}

public static class ApprovalStatus
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}
