using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Agent.Tools.Tooling;

public sealed record ProcessExecutionResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut)
{
    public bool Success => ExitCode == 0 && !TimedOut;
}

public static class ProcessRunner
{
    public static async Task<ProcessExecutionResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        int maxOutputBytes,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        ApplyQuietDotnetEnvironment(startInfo);

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return new ProcessExecutionResult(-1, "", $"Failed to start process: {fileName}", TimedOut: false);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            return new ProcessExecutionResult(
                -1,
                Truncate(await stdoutTask, maxOutputBytes),
                Truncate(await stderrTask, maxOutputBytes),
                TimedOut: true);
        }

        return new ProcessExecutionResult(
            process.ExitCode,
            Truncate(await stdoutTask, maxOutputBytes),
            Truncate(await stderrTask, maxOutputBytes),
            TimedOut: false);
    }

    public static Task<ProcessExecutionResult> RunShellAsync(
        string command,
        string workingDirectory,
        TimeSpan timeout,
        int maxOutputBytes,
        CancellationToken cancellationToken)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return RunAsync("cmd.exe", new[] { "/c", command }, workingDirectory, timeout, maxOutputBytes, cancellationToken);
        }

        var shell = Environment.GetEnvironmentVariable("SHELL");
        if (string.IsNullOrWhiteSpace(shell))
        {
            shell = "/bin/sh";
        }

        return RunAsync(shell, new[] { "-lc", command }, workingDirectory, timeout, maxOutputBytes, cancellationToken);
    }

    private static string Truncate(string value, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }

        var current = value;
        while (current.Length > 0 && Encoding.UTF8.GetByteCount(current) > maxBytes)
        {
            current = current[..Math.Max(0, current.Length - 128)];
        }

        return current + "\n[truncated]";
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Best effort cleanup after timeout.
        }
    }

    private static void ApplyQuietDotnetEnvironment(ProcessStartInfo startInfo)
    {
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
    }
}
