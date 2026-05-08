using Agent.Core.Approvals;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;

namespace Agent.Tools.Patches;

public sealed class ApprovedPatchApplier
{
    private readonly ApprovalStore _approvalStore;

    public ApprovedPatchApplier(ApprovalStore approvalStore)
    {
        _approvalStore = approvalStore;
    }

    public PatchApplyResult Apply(WorkspaceContext workspace, string id)
    {
        var approval = _approvalStore.Load(id);

        if (approval is null)
        {
            return new PatchApplyResult(false, null, "Approval request was not found.");
        }

        if (approval.Status != ApprovalStatus.Pending)
        {
            return new PatchApplyResult(false, approval, $"Approval request is not pending: {approval.Status}.");
        }

        if (approval.OperationType != "patch")
        {
            return new PatchApplyResult(false, approval, $"Unsupported approval operation: {approval.OperationType}.");
        }

        if (!string.Equals(approval.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
        {
            return new PatchApplyResult(false, approval, "Approval request belongs to a different workspace.");
        }

        if (approval.TargetPaths.Count != 1)
        {
            return new PatchApplyResult(false, approval, "Only single-file patch approvals are supported.");
        }

        if (approval.ProposedContent is null || approval.OriginalContentSha256 is null)
        {
            return new PatchApplyResult(false, approval, "Approval request is missing patch content metadata.");
        }

        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveWritableFileTarget(approval.TargetPaths[0]);

        if (!resolution.IsAllowed)
        {
            return new PatchApplyResult(false, approval, resolution.DenialReason);
        }

        var currentContent = File.Exists(resolution.FullPath)
            ? File.ReadAllText(resolution.FullPath)
            : "";

        if (!string.Equals(PatchProposalService.Sha256(currentContent), approval.OriginalContentSha256, StringComparison.Ordinal))
        {
            return new PatchApplyResult(false, approval, "Target file changed after proposal was created.");
        }

        File.WriteAllText(resolution.FullPath, approval.ProposedContent);
        approval.Status = ApprovalStatus.Approved;
        _approvalStore.Save(approval);

        return new PatchApplyResult(true, approval, null);
    }
}
