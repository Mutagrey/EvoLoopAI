using System.Text;
using Agent.Core.Workspaces;

namespace Agent.Tools.Files;

public sealed class ReadFileTool
{
    public FileToolResult<ReadFileOutput> Read(
        WorkspaceContext workspace,
        string path,
        int maxBytes = FileToolDefaults.MaxReadBytes)
    {
        var policy = new WorkspacePathPolicy(workspace);
        var resolution = policy.ResolveExistingPath(path, allowFile: true, allowDirectory: false);

        if (!resolution.IsAllowed)
        {
            return new FileToolResult<ReadFileOutput>(false, null, resolution.DenialReason);
        }

        var fileInfo = new FileInfo(resolution.FullPath);
        var bytesToRead = (int)Math.Min(fileInfo.Length, maxBytes);
        var bytes = new byte[bytesToRead];

        using (var stream = File.OpenRead(resolution.FullPath))
        {
            var offset = 0;

            while (offset < bytes.Length)
            {
                var read = stream.Read(bytes, offset, bytes.Length - offset);

                if (read == 0)
                {
                    break;
                }

                offset += read;
            }
        }

        var content = Encoding.UTF8.GetString(bytes);
        var truncated = fileInfo.Length > maxBytes;

        return new FileToolResult<ReadFileOutput>(
            true,
            new ReadFileOutput(policy.ToWorkspaceRelativePath(resolution.FullPath), content, fileInfo.Length),
            null,
            truncated);
    }
}
