using Agent.Core.Approvals;
using Agent.Core.Audit;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Tools.Patches;

namespace Agent.Tools.Approvals;

public sealed class ApprovalWorkflow
{
    private readonly ApprovalStore _approvalStore;
    private readonly AuditLog _auditLog;

    public ApprovalWorkflow(ApprovalStore approvalStore, AuditLog auditLog)
    {
        _approvalStore = approvalStore;
        _auditLog = auditLog;
    }

    public ApprovalWorkflowResult ApprovePatch(WorkspaceContext workspace, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return new ApprovalWorkflowResult(false, null, "Missing approval id.");
        }

        var result = new ApprovedPatchApplier(_approvalStore).Apply(workspace, id);

        if (!result.Success)
        {
            Audit("approve", "failed", id, result.Error);
            return new ApprovalWorkflowResult(false, result.Approval, result.Error ?? "Approval failed.");
        }

        Audit("approve", "applied", id, null);
        return new ApprovalWorkflowResult(true, result.Approval, $"Approved and applied: {id}");
    }

    public ApprovalWorkflowResult Reject(WorkspaceContext workspace, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return new ApprovalWorkflowResult(false, null, "Missing approval id.");
        }

        var approval = _approvalStore.Load(id);

        if (approval is null)
        {
            Audit("reject", "failed", id, "Approval request was not found.");
            return new ApprovalWorkflowResult(false, null, "Approval request was not found.");
        }

        if (!string.Equals(approval.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
        {
            Audit("reject", "failed", id, "Approval request belongs to a different workspace.");
            return new ApprovalWorkflowResult(false, approval, "Approval request belongs to a different workspace.");
        }

        if (approval.Status != ApprovalStatus.Pending)
        {
            var message = $"Approval request is not pending: {approval.Status}.";
            Audit("reject", "failed", id, message);
            return new ApprovalWorkflowResult(false, approval, message);
        }

        approval.Status = ApprovalStatus.Rejected;
        _approvalStore.Save(approval);

        Audit("reject", "rejected", id, null);
        return new ApprovalWorkflowResult(true, approval, $"Rejected: {id}");
    }

    private void Audit(string action, string outcome, string approvalId, string? details)
    {
        _auditLog.Append(new AuditEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            TimestampUtc: DateTimeOffset.UtcNow,
            Category: "approval",
            Action: action,
            Outcome: outcome,
            Details: details is null ? $"approvalId={approvalId}" : $"approvalId={approvalId}; {details}"));
    }
}

public sealed record ApprovalWorkflowResult(
    bool Success,
    ApprovalRequest? Approval,
    string Message);
