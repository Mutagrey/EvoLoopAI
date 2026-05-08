namespace Agent.Core.Configuration;

public sealed record AppDataPaths(
    string RootDirectory,
    string ConfigFilePath,
    string SessionsDirectory,
    string ApprovalsDirectory,
    string AuditLogDirectory);

public static class AppDataDirectory
{
    public const string ApplicationDirectoryName = "LocalCodingAgent";

    public static AppDataPaths Resolve()
    {
        var overrideRoot = Environment.GetEnvironmentVariable("LOCAL_CODING_AGENT_HOME");

        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            return FromRoot(Path.GetFullPath(overrideRoot));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        }

        if (string.IsNullOrWhiteSpace(localAppData))
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            localAppData = string.IsNullOrWhiteSpace(userProfile)
                ? Environment.CurrentDirectory
                : Path.Combine(userProfile, ".local", "share");
        }

        return FromRoot(Path.Combine(localAppData, ApplicationDirectoryName));
    }

    private static AppDataPaths FromRoot(string root)
    {
        return new AppDataPaths(
            RootDirectory: root,
            ConfigFilePath: Path.Combine(root, "config.json"),
            SessionsDirectory: Path.Combine(root, "sessions"),
            ApprovalsDirectory: Path.Combine(root, "approvals"),
            AuditLogDirectory: Path.Combine(root, "audit"));
    }
}
