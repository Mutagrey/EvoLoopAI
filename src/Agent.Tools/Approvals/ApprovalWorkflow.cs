using Agent.Core.Approvals;
using Agent.Core.Audit;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Tools.Patches;
using Agent.Tools.Tooling;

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

        var approval = _approvalStore.Load(id);
        if (approval is null)
        {
            Audit("approve", "failed", id, "Approval request was not found.");
            return new ApprovalWorkflowResult(false, null, "Approval request was not found.");
        }

        if (approval.OperationType == "shell")
        {
            return ApproveShell(workspace, approval);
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

    private ApprovalWorkflowResult ApproveShell(WorkspaceContext workspace, ApprovalRequest approval)
    {
        if (approval.Status != ApprovalStatus.Pending)
        {
            var message = $"Approval request is not pending: {approval.Status}.";
            Audit("approve", "failed", approval.Id, message);
            return new ApprovalWorkflowResult(false, approval, message);
        }

        if (!string.Equals(approval.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
        {
            Audit("approve", "failed", approval.Id, "Approval request belongs to a different workspace.");
            return new ApprovalWorkflowResult(false, approval, "Approval request belongs to a different workspace.");
        }

        var commandDecision = new ShellCommandPolicy().Evaluate(approval.Command);
        if (!commandDecision.IsAllowed)
        {
            Audit("approve", "failed", approval.Id, commandDecision.DenialReason);
            return new ApprovalWorkflowResult(false, approval, commandDecision.DenialReason ?? "Shell command denied.");
        }

        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveExistingPath(
            string.IsNullOrWhiteSpace(approval.WorkingDirectory) ? "." : approval.WorkingDirectory,
            allowFile: false,
            allowDirectory: true);

        if (!resolution.IsAllowed)
        {
            Audit("approve", "failed", approval.Id, resolution.DenialReason);
            return new ApprovalWorkflowResult(false, approval, resolution.DenialReason ?? "Working directory denied.");
        }

        var timeoutSeconds = Math.Clamp(approval.TimeoutSeconds ?? 30, 1, 300);
        var result = ProcessRunner.RunShellAsync(
                approval.Command!,
                resolution.FullPath,
                TimeSpan.FromSeconds(timeoutSeconds),
                64 * 1024,
                CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        approval.Status = ApprovalStatus.Approved;
        _approvalStore.Save(approval);
        Audit("approve", result.Success ? "shell_executed" : "shell_failed", approval.Id, $"exitCode={result.ExitCode}; timedOut={result.TimedOut}");

        if (!result.Success)
        {
            return new ApprovalWorkflowResult(false, approval, $"Shell command failed. Exit={result.ExitCode}. {result.StdErr}".Trim());
        }

        return new ApprovalWorkflowResult(true, approval, $"Approved and executed shell command: {approval.Id}");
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
