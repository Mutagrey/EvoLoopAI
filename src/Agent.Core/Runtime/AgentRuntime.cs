using System.Runtime.CompilerServices;
using System.Text;
using Agent.Core.Models;

namespace Agent.Core.Runtime;

public sealed class AgentRuntime
{
    private readonly IModelClient _modelClient;
    private readonly string _model;

    public AgentRuntime(IModelClient modelClient, string model)
    {
        _modelClient = modelClient;
        _model = model;
    }

    public async IAsyncEnumerable<AgentRuntimeEvent> RunTurnAsync(
        IReadOnlyList<ChatMessage> priorMessages,
        string userInput,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var messages = priorMessages
            .Concat(new[] { new ChatMessage("user", userInput) })
            .ToArray();

        var request = new ChatCompletionRequest(_model, messages);
        var assistant = new StringBuilder();

        await foreach (var streamEvent in _modelClient.StreamChatAsync(request, cancellationToken))
        {
            switch (streamEvent)
            {
                case ModelTextDelta textDelta:
                    assistant.Append(textDelta.Text);
                    yield return new AgentAssistantTextDelta(textDelta.Text);
                    break;

                case ModelToolCallDelta toolCallDelta:
                    yield return new AgentToolCallObserved(
                        toolCallDelta.Index,
                        toolCallDelta.Id,
                        toolCallDelta.Name,
                        toolCallDelta.ArgumentsDelta);
                    break;

                case ModelCompleted:
                    yield return new AgentTurnCompleted(assistant.ToString());
                    yield break;

                case ModelError error:
                    yield return new AgentRuntimeError(error.Message, error.StatusCode);
                    yield break;
            }
        }
    }
}
