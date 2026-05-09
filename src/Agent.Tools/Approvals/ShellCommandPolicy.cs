using System.Text.RegularExpressions;

namespace Agent.Tools.Approvals;

public sealed class ShellCommandPolicy
{
    private static readonly Regex SegmentSplitRegex = new(@"(\|\||&&|;|\|)", RegexOptions.Compiled);

    private static readonly string[] InteractiveCommands =
    {
        "bash",
        "sh",
        "zsh",
        "pwsh",
        "powershell",
        "cmd",
        "python -i",
        "dotnet script"
    };

    private static readonly string[] BlockedFragments =
    {
        "rm -rf",
        "del /f",
        "rmdir /s",
        "mkfs",
        "dd if=",
        "shutdown",
        "reboot",
        "git reset --hard",
        "git clean -fd",
        "credential",
        "keychain",
        "secret"
    };

    public ShellCommandPolicyDecision Evaluate(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return ShellCommandPolicyDecision.Deny("Shell command is empty.");
        }

        var segments = SegmentSplitRegex
            .Split(command)
            .Select(part => part.Trim())
            .Where(part => !string.IsNullOrWhiteSpace(part)
                           && part is not "&&" and not "||" and not ";" and not "|")
            .ToArray();

        if (segments.Length == 0)
        {
            return ShellCommandPolicyDecision.Deny("Shell command has no executable segments.");
        }

        if (segments.Any(IsInteractive))
        {
            return ShellCommandPolicyDecision.Deny("Interactive shell commands are not allowed.");
        }

        if (BlockedFragments.Any(fragment => command.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
        {
            return ShellCommandPolicyDecision.Deny("Shell command matches the blocked command policy.");
        }

        return ShellCommandPolicyDecision.Allow();
    }

    private static bool IsInteractive(string segment)
    {
        var normalized = segment.Trim().ToLowerInvariant();
        if (normalized.StartsWith("cmd.exe", StringComparison.Ordinal) && !normalized.Contains("/c", StringComparison.Ordinal))
        {
            return true;
        }

        return InteractiveCommands.Any(command =>
            normalized.Equals(command, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith(command + " ", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record ShellCommandPolicyDecision(bool IsAllowed, string? DenialReason)
{
    public static ShellCommandPolicyDecision Allow()
    {
        return new ShellCommandPolicyDecision(true, null);
    }

    public static ShellCommandPolicyDecision Deny(string reason)
    {
        return new ShellCommandPolicyDecision(false, reason);
    }
}
