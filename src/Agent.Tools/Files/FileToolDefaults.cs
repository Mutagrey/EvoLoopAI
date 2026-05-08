namespace Agent.Tools.Files;

public static class FileToolDefaults
{
    public const int MaxReadBytes = 64 * 1024;
    public const int MaxSearchFileBytes = 256 * 1024;
    public const int MaxListEntries = 500;
    public const int MaxSearchMatches = 100;

    public static readonly HashSet<string> IgnoredDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        ".vscode",
        ".local-agent",
        "bin",
        "obj",
        "node_modules",
        "packages",
        "TestResults"
    };
}
