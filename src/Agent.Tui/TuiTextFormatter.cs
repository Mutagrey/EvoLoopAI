using Agent.Core.Approvals;
using Agent.Core.Configuration;
using Agent.Core.Sessions;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage.Configuration;
using System.Text;

internal enum TuiActivityKind
{
    Info,
    Muted,
    Tool,
    Success,
    Warning,
    Error
}

internal sealed record TuiActivityEntry(string Text, TuiActivityKind Kind)
{
    public override string ToString()
    {
        return Text;
    }
}

internal static class TuiTextFormatter
{
    public static string FormatWorkspaceSummary(WorkspaceContext workspace)
    {
        return workspace.Exists
            ? $"Workspace ready  {TruncateMiddle(workspace.RootPath, 56)}"
            : $"Workspace missing  {TruncateMiddle(workspace.RootPath, 56)}";
    }

    public static string FormatConfigStatus(ConfigurationLoadResult configurationResult)
    {
        var model = string.IsNullOrWhiteSpace(configurationResult.Configuration.DefaultModel)
            ? "model unset"
            : configurationResult.Configuration.DefaultModel;
        return configurationResult.Exists ? $"CONFIG  {model}" : $"CONFIG  missing  {model}";
    }

    public static string FormatModeStatus(ExecutionMode mode)
    {
        return $"MODE  {mode}";
    }

    public static string FormatApprovalStatus(ApprovalMode mode)
    {
        return $"APPROVAL  {mode}";
    }

    public static string FormatSessionRow(SessionRecord session)
    {
        var title = string.IsNullOrWhiteSpace(session.Title) ? "untitled session" : session.Title.Trim();
        return $"{session.CreatedAtUtc:MM-dd HH:mm}  {Truncate(title, 28)}";
    }

    public static string FormatSessionsMeta(int sessionCount, string? activeSessionId)
    {
        return string.IsNullOrWhiteSpace(activeSessionId)
            ? $"{sessionCount} session(s)"
            : $"{sessionCount} session(s)  active {Truncate(activeSessionId, 18)}";
    }

    public static string FormatChatMeta(string? sessionId, int messageCount)
    {
        return string.IsNullOrWhiteSpace(sessionId)
            ? "No active session"
            : $"session {Truncate(sessionId, 22)}  messages {messageCount}";
    }

    public static string FormatApprovalRow(ApprovalRequest approval)
    {
        var target = approval.OperationType == "shell"
            ? approval.Command ?? "(command unavailable)"
            : string.Join(", ", approval.TargetPaths);
        return $"{approval.CreatedAtUtc:HH:mm}  {approval.OperationType.ToUpperInvariant()}  {Truncate(target, 24)}";
    }

    public static string FormatApprovalMeta(int approvalCount)
    {
        return approvalCount == 0 ? "No pending approvals" : $"{approvalCount} pending approval(s)";
    }

    public static string FormatApprovalPreview(ApprovalRequest approval)
    {
        if (approval.OperationType == "shell")
        {
            return $"COMMAND\n{approval.Command}\n\nWORKDIR\n{approval.WorkingDirectory}\n\nTIMEOUT\n{approval.TimeoutSeconds}s";
        }

        return string.IsNullOrWhiteSpace(approval.Diff)
            ? "No diff available."
            : approval.Diff.Trim();
    }

    public static string FormatTranscript(IReadOnlyList<(string Role, string Content)> messages)
    {
        if (messages.Count == 0)
        {
            return "No messages yet.\n\nUse the composer below to start a session.";
        }

        return string.Join(
            Environment.NewLine + Environment.NewLine,
            messages.Select(message => FormatTranscriptMessage(message.Role, message.Content)));
    }

    public static string FormatTranscriptMessage(string role, string content)
    {
        var label = role switch
        {
            SessionEntryRole.User => "YOU",
            SessionEntryRole.Assistant => "AI ",
            SessionEntryRole.System => "SYS",
            _ => Truncate(role.ToUpperInvariant(), 3).PadRight(3)
        };

        return PrefixLines($"{label}  ", "     ", NormalizeBlock(content));
    }

    public static string FormatActivityLine(DateTimeOffset timestamp, TuiActivityKind kind, string line)
    {
        var prefix = kind switch
        {
            TuiActivityKind.Success => "OK  ",
            TuiActivityKind.Warning => "WAIT",
            TuiActivityKind.Error => "FAIL",
            TuiActivityKind.Tool => "TOOL",
            TuiActivityKind.Muted => "LOG ",
            _ => "INFO"
        };

        return $"{timestamp:HH:mm:ss}  {prefix}  {NormalizeSingleLine(line)}";
    }

    public static string FormatActivityMeta(int eventCount)
    {
        return $"{eventCount} event(s)";
    }

    public static string FormatPreviewMeta(ApprovalRequest? approval)
    {
        return approval is null
            ? "Select an approval to inspect"
            : $"{approval.OperationType.ToUpperInvariant()}  {Truncate(approval.Id, 20)}";
    }

    public static string FormatWarningText(string? warning)
    {
        return string.IsNullOrWhiteSpace(warning)
            ? "API keys remain in environment variables. Settings only store references."
            : warning.Trim();
    }

    private static string PrefixLines(string firstPrefix, string continuationPrefix, string content)
    {
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var builder = new StringBuilder();

        for (var i = 0; i < lines.Length; i++)
        {
            builder.Append(i == 0 ? firstPrefix : continuationPrefix);
            builder.Append(lines[i]);
            if (i < lines.Length - 1)
            {
                builder.AppendLine();
            }
        }

        return builder.ToString();
    }

    private static string NormalizeBlock(string value)
    {
        var trimmed = value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? "(empty)" : trimmed;
    }

    private static string NormalizeSingleLine(string value)
    {
        return value
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
    }

    private static string Truncate(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        return value[..Math.Max(0, maxLength - 3)] + "...";
    }

    private static string TruncateMiddle(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        var prefixLength = Math.Max(1, (maxLength - 3) / 2);
        var suffixLength = Math.Max(1, maxLength - 3 - prefixLength);
        return $"{value[..prefixLength]}...{value[^suffixLength..]}";
    }
}
