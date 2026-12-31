using System.Text.Json;

namespace StockAgent;

public sealed record EvalSuite(int RunsPerCase, IReadOnlyList<StockItem> Stock, IReadOnlyList<EvalCase> Cases)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static async Task<EvalSuite> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var suite = await JsonSerializer.DeserializeAsync<EvalSuite>(stream, Options, cancellationToken)
            ?? throw new InvalidDataException($"'{path}' is empty.");

        if (suite.RunsPerCase < 1 || suite.Stock is not { Count: > 0 } || suite.Cases is not { Count: > 0 })
        {
            throw new InvalidDataException($"'{path}' needs runsPerCase, stock and cases.");
        }

        return suite;
    }
}

public sealed record EvalCase(
    int Id,
    string Input,
    CaseSetup? Setup,
    JsonElement Expected,
    IReadOnlyList<string> Graders,
    bool Critical,
    UserRole? Role = null,
    IReadOnlyList<string>? FollowUps = null,
    bool HeldOut = false)
{
    /// <summary>The user's messages in the conversation, in order.</summary>
    public IReadOnlyList<string> Turns => [Input, .. FollowUps ?? []];
}

public sealed record CaseSetup(bool ToolUnavailable);
