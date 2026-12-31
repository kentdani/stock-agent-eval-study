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
    // Deliberately short: add a rule only after an eval run shows the failure it fixes.
    // The baseline without the full-list rule is in evals/baseline.json.
    public const string SystemPrompt = """
        You help store attendants check stock. Reply briefly, in Brazilian Portuguese.
        Read the stock with get_stock.
        If a search returns no items, call get_stock with no filters and check the whole list before saying that something is not available.
        If the item asked for has zero units, say it is out of stock, look up the other options of the same product and suggest one that has units.
        Before your final answer, call report_items once with every item and quantity the answer relies on.
        Call the tools without writing any text first, and write your answer only once, after report_items.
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
