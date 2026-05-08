namespace Agent.Core.Context;

public sealed record InstructionFile(
    string Scope,
    string Path,
    string Content);
