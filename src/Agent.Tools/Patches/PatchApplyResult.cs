using Agent.Core.Approvals;

namespace Agent.Tools.Patches;

public sealed record PatchApplyResult(
    bool Success,
    ApprovalRequest? Approval,
    string? Error);
