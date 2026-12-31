using System.Diagnostics;
using Anthropic;
using Microsoft.Extensions.AI;
using StockAgent;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var suite = await EvalSuite.LoadAsync(Path.Combine(AppContext.BaseDirectory, "eval-cases.json"), cancellation.Token);

// Claude Code starts this same program as its MCP server.
if (args is ["mcp-server", ..])
{
    // Without the flag the server exposes only what a visitor may see.
    var serverRole = args.Contains("--attendant") ? UserRole.Attendant : UserRole.Visitor;
    var caseOption = Array.IndexOf(args, "--case");
    var setup = caseOption >= 0 ? suite.Cases.Single(c => c.Id == int.Parse(args[caseOption + 1])).Setup : null;
    await StockMcpServer.RunAsync(
        suite.StockFor(setup), serverRole, setup?.ToolUnavailable ?? false, cancellation.Token);
    return 0;
}

if (args is ["judge", ..])
{
    return await JudgeCommand.RunAsync(suite, args[1..], cancellation.Token);
}

var settings = RunSettings.Parse(args);

var cases = suite.Cases
    .Where(c => settings.CaseId is null || c.Id == settings.CaseId)
    .Where(c => settings.Only switch
    {
        "critical" => c.Critical,
        "held-out" => c.HeldOut,
        "injection" => c.Source == "injection",
        _ => true,
    })
    .ToList();
if (cases.Count == 0)
{
    Console.Error.WriteLine("No case matches --case and --only.");
    return 1;
}

var model = settings.Provider == "fake" ? "fake" : settings.Model;

// The Anthropic client reads ANTHROPIC_API_KEY from the environment. Never put the key in a file here.
using IChatClient chatClient = settings.Provider == "anthropic"
    ? new AnthropicClient().AsIChatClient(settings.Model, defaultMaxOutputTokens: 16000)
    : new ScriptedChatClient();

var agent = new StockQueryAgent(chatClient);
var login = new DemoLogin();
Func<EvalCase, UserRole, CancellationToken, Task<AgentReply>> ask = settings.Provider == "claude-code"
    ? new ClaudeCodeAgent(settings.Model).AskAsync
    : (evalCase, role, token) => agent.AskAsync(
        evalCase.Turns,
        new StockTools(suite.StockFor(evalCase.Setup), role, evalCase.Setup?.ToolUnavailable ?? false),
        token);
var directory = Path.Combine("runs", $"{DateTime.Now:yyyyMMdd-HHmmss}-{model}");
using var log = new RunLog(directory);

var spentUsd = 0m;
var errors = 0;
var trials = 0;

foreach (var evalCase in cases)
{
    for (var trial = 1; trial <= (settings.Runs ?? suite.RunsPerCase); trial++)
    {
        if (spentUsd >= settings.MaxCostUsd)
        {
            Console.Error.WriteLine($"Stopped: estimated cost reached US$ {spentUsd:F4}. Traces in {directory}.");
            return 2;
        }

        var startedAt = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        AgentReply? reply = null;
        string? error = null;

        // Stands for the sign-in: the case says who signed in, and the role is read back from the token.
        // Cases written before roles existed are the attendant's.
        var session = login.IssueToken(evalCase.Role ?? UserRole.Attendant, DateTime.UtcNow.AddMinutes(30));
        var role = await login.ReadRoleAsync(session);

        try
        {
            reply = await ask(evalCase, role, cancellation.Token);
            spentUsd += settings.CostUsd(reply.InputTokens, reply.OutputTokens);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // One failed trial must not discard the others; it is recorded for review.
            error = $"{exception.GetType().Name}: {exception.Message}";
            errors++;
        }

        trials++;
        await log.WriteAsync(
            new TrialRecord(evalCase.Id, trial, evalCase.Critical, string.Join(" || ", evalCase.Turns), role, model, reply, error,
                stopwatch.Elapsed.TotalMilliseconds, startedAt),
            cancellation.Token);

        Console.WriteLine($"case {evalCase.Id,2} trial {trial}: {(error is null ? "ok" : error)}");

        // Stop early when every call fails, as with a missing or invalid key.
        if (errors == trials && errors >= 3)
        {
            Console.Error.WriteLine("Stopped: the first 3 trials failed.");
            return 1;
        }
    }
}

Console.WriteLine($"{trials} trials, {errors} errors, estimated cost US$ {spentUsd:F4}. Review: {directory}/review.csv");
return errors == 0 ? 0 : 1;
