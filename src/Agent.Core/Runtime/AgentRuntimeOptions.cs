using Agent.Core.Tools;

namespace Agent.Core.Runtime;

public sealed record AgentRuntimeOptions(int MaxToolTurns)
{
    public static AgentRuntimeOptions ForMode(ExecutionMode mode)
    {
        return mode switch
        {
            ExecutionMode.Plan => new AgentRuntimeOptions(16),
            ExecutionMode.Review => new AgentRuntimeOptions(24),
            _ => new AgentRuntimeOptions(32)
        };
    }
}
