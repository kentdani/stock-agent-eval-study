using Microsoft.Extensions.AI;

namespace StockAgent;

/// <summary>
/// Offline stand-in for a model: lists the whole stock once, then answers with a fixed text.
/// It exercises the pipeline without a key or cost. Its answers say nothing about agent quality.
/// </summary>
public sealed class ScriptedChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var toolAlreadyAnswered = messages.Any(m => m.Contents.OfType<FunctionResultContent>().Any());

        var reply = toolAlreadyAnswered
            ? new ChatMessage(ChatRole.Assistant, "[fake] Consultei o estoque.")
            : new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("call-1", "get_stock", new Dictionary<string, object?>())]);

        return Task.FromResult(new ChatResponse(reply)
        {
            FinishReason = toolAlreadyAnswered ? ChatFinishReason.Stop : ChatFinishReason.ToolCalls,
        });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The eval runner does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
