using Agent.Core.Configuration;

namespace Agent.Storage;

public static class AppStorageInitializer
{
    public static void EnsureCreated(AppDataPaths paths)
    {
        Directory.CreateDirectory(paths.RootDirectory);
        Directory.CreateDirectory(paths.SessionsDirectory);
        Directory.CreateDirectory(paths.ApprovalsDirectory);
        Directory.CreateDirectory(paths.AuditLogDirectory);
    }
}
