using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Workspaces;

namespace Agent.Storage.Resources;

public sealed class ResourceLoader
{
    private const long MaxResourceBytes = 64 * 1024;

    public AgentContextBundle Load(AppDataPaths paths, WorkspaceContext workspace)
    {
        return new AgentContextBundle(
            LoadAgentsInstructions(paths, workspace),
            LoadSkills(paths, workspace),
            LoadPrompts(paths, workspace),
            LoadSystemPromptOverride(workspace),
            LoadAppendedSystemPrompts(workspace));
    }

    public AgentsInstructions LoadAgentsInstructions(AppDataPaths paths, WorkspaceContext workspace)
    {
        var files = new List<InstructionFile>();
        AddInstruction(files, "global", Path.Combine(paths.RootDirectory, "AGENTS.md"));
        AddInstruction(files, "workspace", Path.Combine(workspace.RootPath, "AGENTS.md"));

        return new AgentsInstructions(files);
    }

    public IReadOnlyList<SkillResource> LoadSkills(AppDataPaths paths, WorkspaceContext workspace)
    {
        return LoadResourceFiles(
                Path.Combine(paths.RootDirectory, "skills"),
                Path.Combine(workspace.RootPath, ".agent", "skills"),
                Path.Combine(workspace.RootPath, ".pi", "skills"))
            .Select(file => new SkillResource(
                NameFromPath(file),
                ExtractDescription(file.Content),
                file.Path,
                file.Content))
            .GroupBy(skill => skill.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Last())
            .OrderBy(skill => skill.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<PromptTemplate> LoadPrompts(AppDataPaths paths, WorkspaceContext workspace)
    {
        return LoadResourceFiles(
                Path.Combine(paths.RootDirectory, "prompts"),
                Path.Combine(workspace.RootPath, ".agent", "prompts"),
                Path.Combine(workspace.RootPath, ".pi", "prompts"))
            .Select(file => new PromptTemplate(NameFromPath(file), file.Path, file.Content))
            .GroupBy(prompt => prompt.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Last())
            .OrderBy(prompt => prompt.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static InstructionFile? LoadSystemPromptOverride(WorkspaceContext workspace)
    {
        var path = Path.Combine(workspace.RootPath, ".pi", "SYSTEM.md");
        var content = ReadTextIfSafe(path);
        return content is null ? null : new InstructionFile("pi-system", path, content);
    }

    private static IReadOnlyList<InstructionFile> LoadAppendedSystemPrompts(WorkspaceContext workspace)
    {
        var path = Path.Combine(workspace.RootPath, ".pi", "APPEND_SYSTEM.md");
        var content = ReadTextIfSafe(path);
        return content is null
            ? Array.Empty<InstructionFile>()
            : new[] { new InstructionFile("pi-append-system", path, content) };
    }

    private static void AddInstruction(List<InstructionFile> files, string scope, string path)
    {
        var content = ReadTextIfSafe(path);

        if (content is null)
        {
            return;
        }

        files.Add(new InstructionFile(scope, path, content));
    }

    private static IEnumerable<ResourceFile> LoadResourceFiles(params string[] roots)
    {
        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var file in EnumerateResourceFiles(root))
            {
                var content = ReadTextIfSafe(file);

                if (content is not null)
                {
                    yield return new ResourceFile(file, content);
                }
            }
        }
    }

    private static IEnumerable<string> EnumerateResourceFiles(string root)
    {
        var rootFullPath = Path.GetFullPath(root);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(rootFullPath));

        while (pending.Count > 0)
        {
            var directory = pending.Pop();

            if (HasReparsePoint(directory.FullName))
            {
                continue;
            }

            foreach (var childDirectory in directory.EnumerateDirectories()
                         .OrderBy(path => path.FullName, StringComparer.Ordinal))
            {
                if (!HasReparsePoint(childDirectory.FullName))
                {
                    pending.Push(childDirectory);
                }
            }

            foreach (var file in directory.EnumerateFiles("*.md")
                         .OrderBy(path => path.FullName, StringComparer.Ordinal))
            {
                var fullPath = Path.GetFullPath(file.FullName);

                if (!fullPath.StartsWith(rootFullPath, OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal))
                {
                    continue;
                }

                if (HasReparsePoint(file.FullName))
                {
                    continue;
                }

                yield return fullPath;
            }
        }
    }

    private static string? ReadTextIfSafe(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var info = new FileInfo(path);

        if (info.Length > MaxResourceBytes || HasReparsePoint(info.FullName))
        {
            return null;
        }

        return File.ReadAllText(info.FullName);
    }

    private static bool HasReparsePoint(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;
    }

    private static string NameFromPath(ResourceFile file)
    {
        var name = Path.GetFileNameWithoutExtension(file.Path);

        if (string.Equals(name, "SKILL", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Directory.GetParent(file.Path);
            name = parent?.Name ?? name;
        }

        return name;
    }

    private static string ExtractDescription(string content)
    {
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith("description:", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed["description:".Length..].Trim();
            }
        }

        return "No description provided.";
    }

    private sealed record ResourceFile(string Path, string Content);
}
