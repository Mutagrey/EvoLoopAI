using System.Text;
using System.Security.Cryptography;
using Agent.Core.Approvals;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;

namespace Agent.Tools.Patches;

public sealed class PatchProposalService
{
    private readonly ApprovalStore _approvalStore;

    public PatchProposalService(ApprovalStore approvalStore)
    {
        _approvalStore = approvalStore;
    }

    public PatchProposalResult ProposeFileReplacement(
        WorkspaceContext workspace,
        string targetPath,
        string proposedContent,
        string? sessionId = null)
    {
        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveWritableFileTarget(targetPath);

        if (!resolution.IsAllowed)
        {
            return new PatchProposalResult(false, null, resolution.DenialReason);
        }

        var existingContent = File.Exists(resolution.FullPath)
            ? File.ReadAllText(resolution.FullPath)
            : "";

        var relativePath = policy.ToWorkspaceRelativePath(resolution.FullPath);
        var diff = UnifiedDiff.Create(relativePath, existingContent, proposedContent);

        if (string.IsNullOrWhiteSpace(diff))
        {
            return new PatchProposalResult(false, null, "Proposed content is identical to existing content.");
        }

        var approval = new ApprovalRequest
        {
            Id = $"patch-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}",
            OperationType = "patch",
            Status = ApprovalStatus.Pending,
            WorkspaceRoot = workspace.RootPath,
            TargetPaths = new List<string> { relativePath },
            Diff = diff,
            OriginalContentSha256 = Sha256(existingContent),
            ProposedContent = proposedContent,
            RiskLevel = "medium",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            SessionId = sessionId
        };

        _approvalStore.Save(approval);
        return new PatchProposalResult(true, approval, null);
    }

    internal static string Sha256(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

internal static class UnifiedDiff
{
    public static string Create(string relativePath, string oldContent, string newContent)
    {
        if (string.Equals(oldContent, newContent, StringComparison.Ordinal))
        {
            return "";
        }

        var oldLines = SplitLines(oldContent);
        var newLines = SplitLines(newContent);
        var builder = new StringBuilder();

        builder.AppendLine($"--- a/{relativePath}");
        builder.AppendLine($"+++ b/{relativePath}");
        builder.AppendLine($"@@ -1,{oldLines.Length} +1,{newLines.Length} @@");

        foreach (var line in oldLines)
        {
            builder.Append('-').AppendLine(line);
        }

        foreach (var line in newLines)
        {
            builder.Append('+').AppendLine(line);
        }

        return builder.ToString();
    }

    private static string[] SplitLines(string content)
    {
        if (content.Length == 0)
        {
            return Array.Empty<string>();
        }

        return content.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');
    }
}
