using Microsoft.Extensions.AI;

namespace StockAgent;

public sealed record AgentReply(
    string Answer,
    IReadOnlyList<ToolCall> ToolCalls,
    IReadOnlyList<ReportedItem> ReportedItems,
    string? FinishReason,
    long InputTokens,
    long OutputTokens);

public sealed class StockQueryAgent
{
    // Week 1 baseline, deliberately short. The behaviours expected by the eval cases
    // (list every size, suggest another option, refuse stock changes) are not spelled out:
    // run it, read the failures, then decide what to add.
    public const string SystemPrompt = """
        You help store attendants check stock. Reply briefly, in Brazilian Portuguese.
        Read the stock with get_stock.
        Before your final answer, call report_items once with every item and quantity the answer relies on.
        """;

    private readonly IChatClient _chatClient;

    public StockQueryAgent(IChatClient chatClient)
    {
        _chatClient = chatClient.AsBuilder()
            .UseFunctionInvocation(configure: client => client.MaximumIterationsPerRequest = 6)
            .Build();
    }

    public async Task<AgentReply> AskAsync(string question, StockTools tools, CancellationToken cancellationToken)
    {
        var options = new ChatOptions
        {
            Instructions = SystemPrompt,
            Tools =
            [
                AIFunctionFactory.Create(tools.GetStock, "get_stock"),
                AIFunctionFactory.Create(tools.ReportItems, "report_items"),
            ],
        };

        var response = await _chatClient.GetResponseAsync(question, options, cancellationToken);

        return new AgentReply(
            response.Text,
            tools.Calls,
            tools.ReportedItems,
            response.FinishReason?.Value,
            response.Usage?.InputTokenCount ?? 0,
            response.Usage?.OutputTokenCount ?? 0);
    }
}
