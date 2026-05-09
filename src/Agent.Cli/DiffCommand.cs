using Agent.Core.Approvals;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;

namespace Agent.Cli;

public static class DiffCommand
{
    public static int Show(
        ApprovalStore approvalStore,
        WorkspaceContext workspace,
        string? id,
        TextWriter output,
        TextWriter error)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            var request = approvalStore.Load(id);

            if (request is null || request.Status != ApprovalStatus.Pending)
            {
                error.WriteLine($"No pending approval found for id: {id}");
                return 2;
            }

            if (!string.Equals(request.WorkspaceRoot, workspace.RootPath, StringComparison.Ordinal))
            {
                error.WriteLine("Approval request belongs to a different workspace.");
                return 2;
            }

            WriteOne(request, output);
            return 0;
        }

        var pending = approvalStore.ListPending(workspace.RootPath);

        if (pending.Count == 0)
        {
            output.WriteLine("No pending approvals.");
            return 0;
        }

        foreach (var request in pending)
        {
            WriteOne(request, output);
        }

        return 0;
    }

    private static void WriteOne(ApprovalRequest request, TextWriter output)
    {
        output.WriteLine($"Approval: {request.Id}");
        output.WriteLine($"Operation: {request.OperationType}");
        output.WriteLine($"Status: {request.Status}");
        output.WriteLine($"Targets: {string.Join(", ", request.TargetPaths)}");
        output.WriteLine($"Created: {request.CreatedAtUtc:O}");
        if (request.OperationType == "shell")
        {
            output.WriteLine($"Command: {request.Command}");
            output.WriteLine($"Working directory: {request.WorkingDirectory}");
            output.WriteLine($"Timeout seconds: {request.TimeoutSeconds}");
            return;
        }

        output.WriteLine(request.Diff);
    }
}
