namespace Agent.Core.Context;

public sealed record PromptTemplate(
    string Name,
    string Path,
    string Content)
{
    public string Expand(IReadOnlyDictionary<string, string> values)
    {
        var result = Content;

        foreach (var value in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            result = result.Replace("{{" + value.Key + "}}", value.Value, StringComparison.Ordinal);
        }

        return result;
    }
}
