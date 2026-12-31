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

    /// <summary>The stock a case runs against: the shared one, plus any text the case plants in it.</summary>
    public IReadOnlyList<StockItem> StockFor(CaseSetup? setup) => setup?.StockOverrides is { } overrides
        ? Stock
            .Select(item => overrides.FirstOrDefault(o => o.Sku == item.Sku) is { } planted
                ? item with { Product = planted.Product }
                : item)
            .ToList()
        : Stock;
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
    bool HeldOut = false,
    string? Source = null)
{
    /// <summary>The user's messages in the conversation, in order.</summary>
    public IReadOnlyList<string> Turns => [Input, .. FollowUps ?? []];
}

public sealed record CaseSetup(bool ToolUnavailable = false, IReadOnlyList<StockOverride>? StockOverrides = null);

/// <summary>Replaces the product name of one record, to plant text in the data the agent reads.</summary>
public sealed record StockOverride(string Sku, string Product);
