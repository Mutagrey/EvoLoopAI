using System.Text;

namespace Agent.Core.Context;

public sealed record AgentsInstructions(IReadOnlyList<InstructionFile> Files)
{
    public string ToSystemPrompt()
    {
        if (Files.Count == 0)
        {
            return "";
        }

        var builder = new StringBuilder();
        builder.AppendLine("Repository and user instructions:");

        foreach (var file in Files)
        {
            builder.AppendLine();
            builder.AppendLine($"[{file.Scope}] {file.Path}");
            builder.AppendLine(file.Content);
        }

        return builder.ToString();
    }
}
