using Agent.Core.Approvals;
using Agent.Core.Audit;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Tools.Patches;

namespace Agent.Cli;

public static class ApprovalCommand
{
    public static int Approve(
        ApprovalStore approvalStore,
        AuditLog auditLog,
        WorkspaceContext workspace,
        string? id,
        TextWriter output,
        TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            error.WriteLine("Missing approval id.");
            return 2;
        }

        var result = new ApprovedPatchApplier(approvalStore).Apply(workspace, id);

        if (!result.Success)
        {
            Audit(auditLog, "approve", "failed", id, result.Error);
            error.WriteLine(result.Error);
            return 2;
        }

        Audit(auditLog, "approve", "applied", id, null);
        output.WriteLine($"Approved and applied: {id}");
        return 0;
    }

    public static int Reject(
        ApprovalStore approvalStore,
        AuditLog auditLog,
        WorkspaceContext workspace,
        string? id,
        TextWriter output,
        TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            error.WriteLine("Missing approval id.");
            return 2;
        }

        var approval = approvalStore.Load(id);

        if (approval is null)
        {
            Audit(auditLog, "reject", "failed", id, "Approval request was not found.");
            error.WriteLine("Approval request was not found.");
            return 2;
        }

        if (!string.Equals(approval.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
        {
            Audit(auditLog, "reject", "failed", id, "Approval request belongs to a different workspace.");
            error.WriteLine("Approval request belongs to a different workspace.");
            return 2;
        }

        if (approval.Status != ApprovalStatus.Pending)
        {
            Audit(auditLog, "reject", "failed", id, $"Approval request is not pending: {approval.Status}.");
            error.WriteLine($"Approval request is not pending: {approval.Status}.");
            return 2;
        }

        approval.Status = ApprovalStatus.Rejected;
        approvalStore.Save(approval);

        Audit(auditLog, "reject", "rejected", id, null);
        output.WriteLine($"Rejected: {id}");
        return 0;
    }

    private static void Audit(
        AuditLog auditLog,
        string action,
        string outcome,
        string approvalId,
        string? details)
    {
        auditLog.Append(new AuditEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            TimestampUtc: DateTimeOffset.UtcNow,
            Category: "approval",
            Action: action,
            Outcome: outcome,
            Details: details is null ? $"approvalId={approvalId}" : $"approvalId={approvalId}; {details}"));
    }
}
