using System.Runtime.CompilerServices;
using System.Text;
using Agent.Core.Models;
using Agent.Core.Tools;

namespace Agent.Core.Runtime;

public sealed class AgentRuntime
{
    private readonly IModelClient _modelClient;
    private readonly string _model;
    private readonly IAgentToolExecutor? _toolExecutor;
    private readonly IReadOnlyList<ChatToolDefinition> _toolDefinitions;
    private const int MaxToolTurns = 8;

    public AgentRuntime(IModelClient modelClient, string model, IAgentToolExecutor? toolExecutor = null)
    {
        _modelClient = modelClient;
        _model = model;
        _toolExecutor = toolExecutor;
        _toolDefinitions = toolExecutor?.GetToolDefinitions()
            .Select(tool => new ChatToolDefinition(
                tool.Name,
                tool.Description,
                tool.Parameters.ToDictionary(
                    pair => pair.Key,
                    pair => new ChatToolParameter(pair.Value.Type, pair.Value.Description),
                    StringComparer.Ordinal),
                tool.RequiredParameters))
            .ToArray()
            ?? Array.Empty<ChatToolDefinition>();
    }

    public async IAsyncEnumerable<AgentRuntimeEvent> RunTurnAsync(
        IReadOnlyList<ChatMessage> priorMessages,
        string userInput,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var messages = priorMessages.Concat(new[] { new ChatMessage("user", userInput) }).ToList();

        for (var turn = 0; turn < MaxToolTurns; turn++)
        {
            var request = new ChatCompletionRequest(
                _model,
                messages,
                Tools: _toolDefinitions.Count > 0 ? _toolDefinitions : null);
            var assistant = new StringBuilder();
            var toolCalls = new SortedDictionary<int, PendingToolCall>();

            await foreach (var streamEvent in _modelClient.StreamChatAsync(request, cancellationToken))
            {
                switch (streamEvent)
                {
                    case ModelTextDelta textDelta:
                        assistant.Append(textDelta.Text);
                        yield return new AgentAssistantTextDelta(textDelta.Text);
                        break;

                    case ModelToolCallDelta toolCallDelta:
                        MergeToolCallDelta(toolCalls, toolCallDelta);
                        yield return new AgentToolCallObserved(
                            toolCallDelta.Index,
                            toolCallDelta.Id,
                            toolCallDelta.Name,
                            toolCallDelta.ArgumentsDelta);
                        break;

                    case ModelCompleted:
                        if (_toolExecutor is null || toolCalls.Count == 0)
                        {
                            yield return new AgentTurnCompleted(assistant.ToString());
                            yield break;
                        }

                        var completedToolCalls = BuildToolCalls(toolCalls);
                        messages.Add(new ChatMessage(
                            "assistant",
                            string.IsNullOrEmpty(assistant.ToString()) ? null : assistant.ToString(),
                            ToolCalls: completedToolCalls));

                        foreach (var toolCall in completedToolCalls)
                        {
                            yield return new AgentToolCallStarted(toolCall.Id, toolCall.Name, toolCall.ArgumentsJson);
                            var result = await _toolExecutor.ExecuteAsync(
                                new AgentToolInvocation(toolCall.Id, toolCall.Name, toolCall.ArgumentsJson),
                                cancellationToken);

                            yield return new AgentToolCallCompleted(
                                toolCall.Id,
                                toolCall.Name,
                                result.Success,
                                result.Content);

                            messages.Add(new ChatMessage("tool", result.Content, ToolCallId: toolCall.Id));
                        }

                        goto ContinueToolLoop;

                    case ModelError error:
                        yield return new AgentRuntimeError(error.Message, error.StatusCode);
                        yield break;
                }
            }

            yield return new AgentRuntimeError("Model stream ended before completion.");
            yield break;

        ContinueToolLoop:
            continue;
        }

        yield return new AgentRuntimeError("Tool loop exceeded the maximum continuation limit.");
    }

    private static void MergeToolCallDelta(
        SortedDictionary<int, PendingToolCall> toolCalls,
        ModelToolCallDelta delta)
    {
        if (!toolCalls.TryGetValue(delta.Index, out var pending))
        {
            pending = new PendingToolCall();
            toolCalls[delta.Index] = pending;
        }

        pending.Id ??= delta.Id;
        pending.Name ??= delta.Name;

        if (!string.IsNullOrEmpty(delta.ArgumentsDelta))
        {
            pending.Arguments.Append(delta.ArgumentsDelta);
        }
    }

    private static IReadOnlyList<ChatToolCall> BuildToolCalls(SortedDictionary<int, PendingToolCall> pendingToolCalls)
    {
        return pendingToolCalls
            .Select(pair => new ChatToolCall(
                pair.Value.Id ?? $"call_{pair.Key}",
                pair.Value.Name ?? "",
                pair.Value.Arguments.ToString()))
            .Where(call => !string.IsNullOrWhiteSpace(call.Name))
            .ToArray();
    }

    private sealed class PendingToolCall
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public StringBuilder Arguments { get; } = new();
    }
}
