using System.Runtime.InteropServices;
using Agent.Core.Configuration;

namespace Agent.Tools.Tooling;

public sealed class BundledToolResolver
{
    private readonly AgentConfiguration _configuration;
    private readonly string? _vendorRoot;

    public BundledToolResolver(AgentConfiguration configuration, string? vendorRoot = null)
    {
        _configuration = configuration;
        _vendorRoot = vendorRoot;
    }

    public string? Resolve(string toolName)
    {
        var configuredPath = ResolveConfiguredPath(toolName);
        if (!string.IsNullOrWhiteSpace(configuredPath)
            && File.Exists(configuredPath))
        {
            return configuredPath;
        }

        var bundled = ResolveBundled(toolName);
        if (bundled is not null)
        {
            return bundled;
        }

        return ResolveOnPath(toolName);
    }

    private string? ResolveConfiguredPath(string toolName)
    {
        if (_configuration.ToolPaths.TryGetValue(toolName, out var configuredPath))
        {
            return configuredPath;
        }

        foreach (var pair in _configuration.ToolPaths)
        {
            if (string.Equals(pair.Key, toolName, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }

    private string? ResolveBundled(string toolName)
    {
        var vendorRoot = _vendorRoot ?? FindVendorRoot();
        if (vendorRoot is null)
        {
            return null;
        }

        var fileName = OperatingSystem.IsWindows() ? $"{toolName}.exe" : toolName;
        var candidate = Path.Combine(vendorRoot, "tools", GetRuntimeId(), fileName);
        return File.Exists(candidate) ? candidate : null;
    }

    private static string? ResolveOnPath(string toolName)
    {
        var fileName = OperatingSystem.IsWindows() ? $"{toolName}.exe" : toolName;
        var path = Environment.GetEnvironmentVariable("PATH");

        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (var directory in path.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindVendorRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);

            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "vendor");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static string GetRuntimeId()
    {
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            _ => RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()
        };

        if (OperatingSystem.IsWindows())
        {
            return $"win-{arch}";
        }

        if (OperatingSystem.IsMacOS())
        {
            return $"osx-{arch}";
        }

        if (OperatingSystem.IsLinux())
        {
            return $"linux-{arch}";
        }

        return $"{RuntimeInformation.OSDescription.ToLowerInvariant()}-{arch}";
    }
}
