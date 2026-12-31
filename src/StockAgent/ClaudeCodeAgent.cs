using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace StockAgent;

/// <summary>
/// Runs one trial through `claude -p`, which draws from the signed-in Claude subscription instead of the API.
/// What is measured is Claude Code with this system prompt and these tools, not a bare API agent.
/// </summary>
public sealed class ClaudeCodeAgent(string model)
{
    private const string ToolPrefix = "mcp__stock__";

    private static string[] AllowedTools(UserRole role) =>
        new StockTools([], role).CreateFunctions().Select(function => ToolPrefix + function.Name).ToArray();

    /// <summary>Sends the user's messages one at a time to the same process, waiting for each answer.</summary>
    public async Task<AgentReply> AskAsync(
        IReadOnlyList<string> turns, UserRole role, bool stockUnavailable, CancellationToken cancellationToken)
    {
        // An empty directory keeps project files and project settings out of the trial.
        var workingDirectory = Directory.CreateTempSubdirectory("stock-agent-");
        try
        {
            using var process = Process.Start(CreateStartInfo(workingDirectory.FullName, role, stockUnavailable))
                ?? throw new InvalidOperationException("Could not start 'claude'.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));

            try
            {
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                var lines = new List<string>();
                foreach (var turn in turns)
                {
                    await process.StandardInput.WriteLineAsync(UserMessage(turn).AsMemory(), timeout.Token);
                    await process.StandardInput.FlushAsync(timeout.Token);
                    await ReadThroughResultAsync(process.StandardOutput, lines, timeout.Token);
                }

                process.StandardInput.Close();
                await process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);

                var reply = Parse(lines, stockUnavailable, role);
                return reply?.AllAnswers.Count == turns.Count
                    ? reply
                    : throw new InvalidOperationException(
                        $"claude exited with code {process.ExitCode} without one result per message. {await errors}");
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new TimeoutException("claude did not finish in 3 minutes.");
            }
        }
        finally
        {
            try
            {
                workingDirectory.Delete(recursive: true);
            }
            catch (IOException)
            {
                // A leftover empty temporary directory is harmless.
            }
        }
    }

    private ProcessStartInfo CreateStartInfo(string workingDirectory, UserRole role, bool stockUnavailable)
    {
        var serverArguments = new List<string> { typeof(ClaudeCodeAgent).Assembly.Location, "mcp-server" };
        if (role == UserRole.Attendant)
        {
            serverArguments.Add("--attendant");
        }

        if (stockUnavailable)
        {
            serverArguments.Add("--unavailable");
        }

        var mcpConfig = JsonSerializer.Serialize(new
        {
            mcpServers = new { stock = new { type = "stdio", command = "dotnet", args = serverArguments } },
        });

        var start = new ProcessStartInfo("claude")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };

        foreach (var argument in (string[])
        [
            "-p",
            "--input-format", "stream-json",
            "--model", model,
            "--system-prompt", StockQueryAgent.SystemPromptFor(role),
            "--tools", "",
            "--mcp-config", mcpConfig,
            "--strict-mcp-config",
            "--allowedTools", string.Join(',', AllowedTools(role)),
            "--permission-mode", "dontAsk",
            "--setting-sources", "",
            "--disable-slash-commands",
            "--no-session-persistence",
            "--output-format", "stream-json",
            "--verbose",
        ])
        {
            start.ArgumentList.Add(argument);
        }

        // Without a key in the environment the call cannot be billed to the API by accident.
        start.Environment.Remove("ANTHROPIC_API_KEY");
        start.Environment.Remove("ANTHROPIC_AUTH_TOKEN");
        start.Environment.Remove("CLAUDECODE");

        // Personal instruction files and memory must not reach the agent under test.
        start.Environment["CLAUDE_CODE_DISABLE_CLAUDE_MDS"] = "1";
        start.Environment["CLAUDE_CODE_DISABLE_AUTO_MEMORY"] = "1";
        start.Environment["ENABLE_TOOL_SEARCH"] = "false";

        return start;
    }

    private static string UserMessage(string text) => JsonSerializer.Serialize(new
    {
        type = "user",
        message = new { role = "user", content = new[] { new { type = "text", text } } },
    });

    private static async Task ReadThroughResultAsync(
        StreamReader output, List<string> lines, CancellationToken cancellationToken)
    {
        while (await output.ReadLineAsync(cancellationToken) is { } line)
        {
            lines.Add(line);
            if (line.TrimStart().StartsWith('{'))
            {
                using var document = JsonDocument.Parse(line);
                if (document.RootElement.GetProperty("type").GetString() == "result")
                {
                    return;
                }
            }
        }
    }

    /// <summary>Reads the stream-json output. Returns null when there is no result line.</summary>
    public static AgentReply? Parse(IEnumerable<string> lines, bool stockUnavailable, UserRole role)
    {
        var calls = new List<(string Id, ToolCall Call)>();
        var reportedItems = new List<ReportedItem>();
        var failedIds = new HashSet<string>();
        var texts = new List<string>();
        var answers = new List<string>();
        string? stopReason = null;
        long inputTokens = 0;
        long outputTokens = 0;

        foreach (var line in lines.Where(l => l.TrimStart().StartsWith('{')))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;

            switch (root.GetProperty("type").GetString())
            {
                case "system" when root.TryGetProperty("subtype", out var subtype) && subtype.GetString() == "init":
                    EnsureIsolatedTools(root, AllowedTools(role));
                    break;

                case "assistant":
                case "user":
                    foreach (var block in Blocks(root))
                    {
                        var type = block.GetProperty("type").GetString();
                        if (type == "text" && root.GetProperty("type").GetString() == "assistant")
                        {
                            texts.Add(block.GetProperty("text").GetString()!);
                        }
                        else if (type == "tool_use")
                        {
                            var name = block.GetProperty("name").GetString()!.Replace(ToolPrefix, string.Empty);
                            var input = block.GetProperty("input");
                            var arguments = Describe(name, input, reportedItems);
                            var succeeded = !(stockUnavailable && name == "get_stock");
                            calls.Add((block.GetProperty("id").GetString()!, new ToolCall(name, arguments, succeeded)));
                        }
                        else if (type == "tool_result"
                            && block.TryGetProperty("is_error", out var isError)
                            && isError.ValueKind == JsonValueKind.True)
                        {
                            failedIds.Add(block.GetProperty("tool_use_id").GetString()!);
                        }
                    }

                    break;

                case "result":
                    var answer = root.TryGetProperty("result", out var result) ? result.GetString() ?? string.Empty : string.Empty;
                    if (root.GetProperty("is_error").GetBoolean())
                    {
                        throw new InvalidOperationException($"claude reported an error: {answer}");
                    }

                    var usage = root.GetProperty("usage");
                    // "result" holds only the last message; the model may answer before calling report_items.
                    answers.Add(texts.Count > 0 ? string.Join("\n\n", texts) : answer);
                    texts.Clear();
                    stopReason = root.TryGetProperty("stop_reason", out var stop) ? stop.GetString() : null;
                    inputTokens += Tokens(usage, "input_tokens")
                        + Tokens(usage, "cache_creation_input_tokens")
                        + Tokens(usage, "cache_read_input_tokens");
                    outputTokens += Tokens(usage, "output_tokens");
                    break;
            }
        }

        return answers.Count == 0
            ? null
            : new AgentReply(
                answers[^1],
                calls.Select(c => failedIds.Contains(c.Id) ? c.Call with { Succeeded = false } : c.Call).ToList(),
                reportedItems,
                stopReason,
                inputTokens,
                outputTokens,
                answers.Count > 1 ? answers.Take(answers.Count - 1).ToList() : null);
    }

    // A trial with extra tools or without the stock server would measure something else, so it fails loudly.
    private static void EnsureIsolatedTools(JsonElement init, string[] allowed)
    {
        var tools = init.GetProperty("tools").EnumerateArray().Select(t => t.GetString()!).ToList();
        if (allowed.Except(tools).Any() || tools.Except(allowed).Any())
        {
            throw new InvalidOperationException($"Unexpected tool set: {string.Join(", ", tools)}.");
        }
    }

    private static IEnumerable<JsonElement> Blocks(JsonElement root) =>
        root.GetProperty("message").GetProperty("content") is { ValueKind: JsonValueKind.Array } content
            ? content.EnumerateArray().ToList()
            : [];

    private static string Describe(string name, JsonElement input, List<ReportedItem> reportedItems)
    {
        if (name == "report_items" && input.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            var parsed = items.Deserialize<List<ReportedItem>>(new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
            reportedItems.AddRange(parsed);
            return string.Join(", ", parsed.Select(i => $"{i.Sku}={i.Quantity}"));
        }

        return string.Join("; ", input.EnumerateObject().Select(p => $"{p.Name}={p.Value}"));
    }

    private static long Tokens(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : 0;
}
