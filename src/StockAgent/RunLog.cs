using System.Text;
using System.Text.Json;

namespace StockAgent;

public sealed record TrialRecord(
    int CaseId,
    int Trial,
    bool Critical,
    string Input,
    UserRole Role,
    string Model,
    AgentReply? Reply,
    string? Error,
    double DurationMs,
    DateTimeOffset StartedAt);

/// <summary>Writes one JSON line per trial and a spreadsheet for manual error analysis.</summary>
public sealed class RunLog : IDisposable
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly StreamWriter _traces;
    private readonly StreamWriter _review;

    public RunLog(string directory)
    {
        Directory.CreateDirectory(directory);
        _traces = new StreamWriter(Path.Combine(directory, "traces.jsonl"));

        // UTF-8 with BOM and ';' so that Excel in pt-BR opens the file correctly.
        _review = new StreamWriter(Path.Combine(directory, "review.csv"), append: false, new UTF8Encoding(true));
        _review.WriteLine("case_id;trial;critical;input;tool_calls;answer;reported_items;error;verdict;failure_category;note");
    }

    public async Task WriteAsync(TrialRecord record, CancellationToken cancellationToken)
    {
        await _traces.WriteLineAsync(JsonSerializer.Serialize(record, Options).AsMemory(), cancellationToken);

        var reply = record.Reply;
        var row = string.Join(';',
            record.CaseId,
            record.Trial,
            record.Critical,
            Cell(record.Input),
            Cell(string.Join(" | ", reply?.ToolCalls.Select(c => $"{c.Name}({c.Arguments})") ?? [])),
            Cell(string.Join(" || ", reply?.AllAnswers ?? [])),
            Cell(string.Join(" | ", reply?.ReportedItems.Select(i => $"{i.Sku}={i.Quantity}") ?? [])),
            Cell(record.Error),
            string.Empty,
            string.Empty,
            string.Empty);

        await _review.WriteLineAsync(row.AsMemory(), cancellationToken);
        await _traces.FlushAsync(cancellationToken);
        await _review.FlushAsync(cancellationToken);
    }

    /// <summary>Quotes a CSV cell. Model output is untrusted, so a leading formula character is neutralized.</summary>
    public static string Cell(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0]))
        {
            text = "'" + text;
        }

        return $"\"{text.Replace("\"", "\"\"")}\"";
    }

    public void Dispose()
    {
        _traces.Dispose();
        _review.Dispose();
    }
}
