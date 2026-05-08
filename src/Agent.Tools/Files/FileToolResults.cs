namespace Agent.Tools.Files;

public sealed record FileToolResult<T>(
    bool Success,
    T? Value,
    string? Error,
    bool Truncated = false);

public sealed record FileEntry(
    string RelativePath,
    string Kind,
    long? SizeBytes);

public sealed record ReadFileOutput(
    string RelativePath,
    string Content,
    long SizeBytes);

public sealed record SearchMatch(
    string RelativePath,
    int LineNumber,
    string LineText);
