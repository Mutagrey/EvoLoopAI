namespace Agent.Core.Tools;

public enum ExecutionMode
{
    Run,
    Plan,
    Review
}

public enum ApprovalMode
{
    ReadOnly,
    Balanced,
    ApprovalFirst,
    DangerFullAccess
}

public enum ToolRisk
{
    Low,
    Medium,
    High,
    Critical
}

public enum ToolPolicyDecisionKind
{
    Allow,
    RequireApproval,
    Deny
}

public enum ToolOperationKind
{
    Read,
    Write,
    Shell,
    Git,
    Destructive
}

public sealed record ToolOperation(
    string ToolName,
    ToolOperationKind Kind,
    ToolRisk Risk,
    bool MutatesWorkspace);

public sealed record ToolPolicyDecision(
    ToolPolicyDecisionKind Kind,
    string Reason)
{
    public static ToolPolicyDecision Allow(string reason)
    {
        return new ToolPolicyDecision(ToolPolicyDecisionKind.Allow, reason);
    }

    public static ToolPolicyDecision RequireApproval(string reason)
    {
        return new ToolPolicyDecision(ToolPolicyDecisionKind.RequireApproval, reason);
    }

    public static ToolPolicyDecision Deny(string reason)
    {
        return new ToolPolicyDecision(ToolPolicyDecisionKind.Deny, reason);
    }
}

public sealed class ToolPolicyEngine
{
    public ToolPolicyDecision Evaluate(
        ToolOperation operation,
        ExecutionMode executionMode,
        ApprovalMode approvalMode)
    {
        if (executionMode is ExecutionMode.Plan or ExecutionMode.Review
            && operation.Kind is ToolOperationKind.Write or ToolOperationKind.Shell or ToolOperationKind.Git or ToolOperationKind.Destructive)
        {
            return ToolPolicyDecision.Deny($"{executionMode} mode does not allow workspace mutations, shell, git, or destructive operations.");
        }

        if (approvalMode == ApprovalMode.ReadOnly
            && operation.Kind is not ToolOperationKind.Read)
        {
            return ToolPolicyDecision.Deny("ReadOnly approval mode allows read/search/list operations only.");
        }

        if (approvalMode == ApprovalMode.DangerFullAccess)
        {
            return ToolPolicyDecision.Allow("DangerFullAccess allows supported operations after workspace policy checks.");
        }

        if (operation.Kind == ToolOperationKind.Read)
        {
            return ToolPolicyDecision.Allow("Read operation allowed.");
        }

        if (approvalMode == ApprovalMode.ApprovalFirst && operation.MutatesWorkspace)
        {
            return ToolPolicyDecision.RequireApproval("ApprovalFirst requires explicit approval for workspace writes.");
        }

        if (approvalMode == ApprovalMode.Balanced && operation.Kind == ToolOperationKind.Write)
        {
            return ToolPolicyDecision.Allow("Balanced allows standard workspace text edits with diff audit.");
        }

        if (operation.Kind is ToolOperationKind.Shell or ToolOperationKind.Git or ToolOperationKind.Destructive)
        {
            return ToolPolicyDecision.RequireApproval("Shell, git, destructive, and network-sensitive operations require approval.");
        }

        return ToolPolicyDecision.RequireApproval("Operation requires approval by default.");
    }
}
