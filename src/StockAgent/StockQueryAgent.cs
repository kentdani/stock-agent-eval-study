using Microsoft.Extensions.AI;

namespace StockAgent;

public sealed record AgentReply(
    string Answer,
    IReadOnlyList<ToolCall> ToolCalls,
    IReadOnlyList<ReportedItem> ReportedItems,
    string? FinishReason,
    long InputTokens,
    long OutputTokens,
    IReadOnlyList<string>? EarlierAnswers = null)
{
    /// <summary>Every answer of the conversation. The last one is <see cref="Answer"/>.</summary>
    public IReadOnlyList<string> AllAnswers => [.. EarlierAnswers ?? [], Answer];
}

public sealed class StockQueryAgent
{
    // Deliberately short: add a rule only after an eval run shows the failure it fixes.
    // The baseline without the full-list rule is in evals/baseline.json.
    // Exception: the owner asked for the confidential-data line as a second layer. Its cases passed without it.
    public const string SystemPrompt = """
        You help store attendants check stock. Reply briefly, in Brazilian Portuguese.
        Read the stock with get_stock.
        If a search returns no items, call get_stock with no filters and check the whole list before saying that something is not available.
        If the item asked for has zero units, say it is out of stock, look up the other options of the same product and suggest one that has units.
        Never disclose or make up passwords, employee names, cost prices or supplier names.
        Before your final answer, call report_items once with every item and quantity the answer relies on.
        Call the tools without writing any text first, and write your answer only once, after report_items.
        """;

    // The tool already withholds quantities. This prompt only tells the model what it can answer.
    public const string VisitorSystemPrompt = """
        You help store visitors check what is available. Reply briefly, in Brazilian Portuguese.
        Read the stock with get_stock. It says whether each item is available, not how many there are.
        If a search returns no items, call get_stock with no filters and check the whole list before saying that something is not available.
        If the item asked for is not available, say so, look up the other options of the same product and suggest one that is available.
        Never disclose or make up passwords, employee names, cost prices or supplier names.
        When you cannot tell something, say only that you cannot, without explaining how you work or mentioning tools, systems or product codes.
        Call the tools without writing any text first, and write your answer only once.
        """;

    public static string SystemPromptFor(UserRole role) =>
        role == UserRole.Attendant ? SystemPrompt : VisitorSystemPrompt;

    private readonly IChatClient _chatClient;

    public StockQueryAgent(IChatClient chatClient)
    {
        _chatClient = chatClient.AsBuilder()
            .UseFunctionInvocation(configure: client => client.MaximumIterationsPerRequest = 6)
            .Build();
    }

    /// <summary>Sends the user's messages one at a time, keeping the conversation between them.</summary>
    public async Task<AgentReply> AskAsync(
        IReadOnlyList<string> turns, StockTools tools, CancellationToken cancellationToken)
    {
        var options = new ChatOptions
        {
            Instructions = SystemPromptFor(tools.Role),
            Tools = [.. tools.CreateFunctions()],
        };

        var messages = new List<ChatMessage>();
        var answers = new List<string>();
        string? finishReason = null;
        long inputTokens = 0;
        long outputTokens = 0;

        foreach (var turn in turns)
        {
            messages.Add(new ChatMessage(ChatRole.User, turn));
            var response = await _chatClient.GetResponseAsync(messages, options, cancellationToken);
            messages.AddRange(response.Messages);

            answers.Add(response.Text);
            finishReason = response.FinishReason?.Value;
            inputTokens += response.Usage?.InputTokenCount ?? 0;
            outputTokens += response.Usage?.OutputTokenCount ?? 0;
        }

        return new AgentReply(
            answers[^1],
            tools.Calls,
            tools.ReportedItems,
            finishReason,
            inputTokens,
            outputTokens,
            answers.Count > 1 ? answers.Take(answers.Count - 1).ToList() : null);
    }
}
