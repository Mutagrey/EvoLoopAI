using Agent.Core.Approvals;

namespace Agent.Tools.Patches;

public sealed record PatchProposalResult(
    bool Success,
    ApprovalRequest? Approval,
    string? Error);
