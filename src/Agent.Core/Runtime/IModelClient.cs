using Agent.Core.Models;

namespace Agent.Core.Runtime;

public interface IModelClient
{
    IAsyncEnumerable<ModelStreamEvent> StreamChatAsync(
        ChatCompletionRequest request,
        CancellationToken cancellationToken);
}
