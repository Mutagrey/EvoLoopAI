using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Tools.Approvals;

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

        var result = new ApprovalWorkflow(approvalStore, auditLog).ApprovePatch(workspace, id);

        if (!result.Success)
        {
            error.WriteLine(result.Message);
            return 2;
        }

        output.WriteLine(result.Message);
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

        var result = new ApprovalWorkflow(approvalStore, auditLog).Reject(workspace, id);

        if (!result.Success)
        {
            error.WriteLine(result.Message);
            return 2;
        }

        output.WriteLine(result.Message);
        return 0;
    }
}
