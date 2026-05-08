using System.Text.Json;
using Agent.Core.Approvals;
using Agent.Core.Configuration;

namespace Agent.Storage.Approvals;

public sealed class ApprovalStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly AppDataPaths _paths;

    public ApprovalStore(AppDataPaths paths)
    {
        _paths = paths;
    }

    public void Save(ApprovalRequest request)
    {
        AppStorageInitializer.EnsureCreated(_paths);
        var path = GetPath(request.Id);
        var tempPath = path + $".{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(request, SerializerOptions));

        if (File.Exists(path))
        {
            File.Move(tempPath, path, overwrite: true);
            return;
        }

        File.Move(tempPath, path);
    }

    public ApprovalRequest? Load(string id)
    {
        var path = GetPath(id);

        if (!File.Exists(path))
        {
            return null;
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<ApprovalRequest>(json, SerializerOptions);
    }

    public IReadOnlyList<ApprovalRequest> ListPending(string? workspaceRoot = null)
    {
        if (!Directory.Exists(_paths.ApprovalsDirectory))
        {
            return Array.Empty<ApprovalRequest>();
        }

        var pending = new List<ApprovalRequest>();

        foreach (var file in Directory.EnumerateFiles(_paths.ApprovalsDirectory, "*.json"))
        {
            var json = File.ReadAllText(file);
            var request = JsonSerializer.Deserialize<ApprovalRequest>(json, SerializerOptions);

            if (request is null || request.Status != ApprovalStatus.Pending)
            {
                continue;
            }

            if (workspaceRoot is not null
                && !string.Equals(request.WorkspaceRoot, workspaceRoot, StringComparison.Ordinal))
            {
                continue;
            }

            pending.Add(request);
        }

        return pending
            .OrderBy(request => request.CreatedAtUtc)
            .ToArray();
    }

    private string GetPath(string id)
    {
        return Path.Combine(_paths.ApprovalsDirectory, $"{id}.json");
    }
}
