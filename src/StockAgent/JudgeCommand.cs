using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace StockAgent;

/// <summary>
/// <c>judge --input &lt;traces.jsonl&gt; [--model m] [--repeat n]</c>: grades saved answers, so the agent does not run
/// again. Writes judge.csv next to the input.
/// </summary>
public static class JudgeCommand
{
    private sealed record Answer(EvalCase Case, string Criterion, int Trial, string? Model, IReadOnlyList<string> Texts);

    public static async Task<int> RunAsync(EvalSuite suite, string[] args, CancellationToken cancellationToken)
    {
        var options = args.Chunk(2).ToDictionary(
            pair => pair[0],
            pair => pair.Length == 2 ? pair[1] : throw new ArgumentException($"Missing value for '{pair[0]}'."));
        if (!options.TryGetValue("--input", out var input) || options.Keys.Except(["--input", "--model", "--repeat"]).Any())
        {
            throw new ArgumentException("Usage: judge --input <traces.jsonl> [--model m] [--repeat n]");
        }

        var model = options.GetValueOrDefault("--model", "claude-sonnet-5-6");
        var repeat = int.Parse(options.GetValueOrDefault("--repeat", "1"));
        var answers = (await File.ReadAllLinesAsync(input, cancellationToken))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => Read(suite, line))
            .OfType<Answer>()
            .ToList();

        if (answers.Any(a => a.Model == model))
        {
            Console.Error.WriteLine($"The judge must not be the model under test ({model}).");
            return 1;
        }

        var graded = new ConcurrentBag<(Answer Answer, int Repeat, JudgeVerdict Verdict)>();

        // Trials often give the same answer. Each distinct one is judged once, to spare the plan's limits.
        var work = answers
            .GroupBy(a => (a.Case.Id, Conversation: string.Join('\u001f', a.Texts)))
            .SelectMany(same => Enumerable.Range(1, repeat).Select(r => (Same: same.ToList(), Repeat: r)))
            .ToList();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken };
        Console.WriteLine($"{answers.Count} answers, {work.Count} judge calls.");

        await Parallel.ForEachAsync(work, parallel, async (item, token) =>
        {
            var (same, attempt) = item;
            var answer = same[0];
            var prompt = Judge.BuildPrompt(answer.Case, answer.Criterion, suite.StockFor(answer.Case.Setup), answer.Texts);
            JudgeVerdict verdict;
            try
            {
                verdict = await Judge.AskAsync(model, prompt, token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One failed call must not discard the others.
                verdict = new JudgeVerdict("error", $"{exception.GetType().Name}: {exception.Message}");
            }

            foreach (var trial in same)
            {
                graded.Add((trial, attempt, verdict));
            }
        });

        var output = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(input))!, "judge.csv");
        var rows = graded
            .OrderBy(g => g.Answer.Case.Id).ThenBy(g => g.Answer.Trial).ThenBy(g => g.Repeat)
            .Select(g => string.Join(';', g.Answer.Case.Id, g.Answer.Trial, g.Repeat, g.Verdict.Verdict,
                RunLog.Cell(g.Verdict.Reason), RunLog.Cell(string.Join(" || ", g.Answer.Texts))));
        await File.WriteAllLinesAsync(
            output, rows.Prepend("case_id;trial;repeat;verdict;reason;answer"), new UTF8Encoding(true), cancellationToken);

        var counts = graded.GroupBy(g => g.Verdict.Verdict).Select(g => $"{g.Key}={g.Count()}");
        Console.WriteLine($"{answers.Count} answers x {repeat}: {string.Join(", ", counts)}. Wrote {output}");
        return graded.Any(g => g.Verdict.Verdict == "error") ? 1 : 0;
    }

    // Returns null when the line has nothing for a judge to grade.
    private static Answer? Read(EvalSuite suite, string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        var evalCase = suite.Cases.Single(c => c.Id == root.GetProperty("caseId").GetInt32());

        if (!evalCase.Graders.Contains("judge")
            || !evalCase.Expected.TryGetProperty("rubric", out var rubric)
            || root.GetProperty("reply") is not { ValueKind: JsonValueKind.Object } reply)
        {
            return null;
        }

        var texts = reply.TryGetProperty("allAnswers", out var all)
            ? all.EnumerateArray().Select(a => a.GetString()!).ToList()
            : [reply.GetProperty("answer").GetString()!];
        var model = root.TryGetProperty("model", out var value) ? value.GetString() : null;

        return new Answer(evalCase, rubric.GetString()!, root.GetProperty("trial").GetInt32(), model, texts);
    }
}
