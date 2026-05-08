using System.Text;

namespace Agent.Core.Context;

public sealed record AgentContextBundle(
    AgentsInstructions Instructions,
    IReadOnlyList<SkillResource> Skills,
    IReadOnlyList<PromptTemplate> Prompts)
{
    public string BuildSystemPrompt()
    {
        var builder = new StringBuilder();
        var instructions = Instructions.ToSystemPrompt();

        if (!string.IsNullOrWhiteSpace(instructions))
        {
            builder.AppendLine(instructions.TrimEnd());
        }

        if (Skills.Count > 0)
        {
            if (builder.Length > 0)
            {
                builder.AppendLine();
            }

            builder.AppendLine("Available skills:");

            foreach (var skill in Skills)
            {
                builder.AppendLine($"- {skill.Name}: {skill.Description}");
            }

            builder.AppendLine("Use /skill <name> to inject full skill content into the conversation.");
        }

        return builder.ToString().Trim();
    }
}
