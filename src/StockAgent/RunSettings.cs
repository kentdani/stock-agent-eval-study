using System.Globalization;

namespace StockAgent;

public sealed record RunSettings(
    string Provider, string Model, int? Runs, int? CaseId, decimal MaxCostUsd, string? Only = null)
{
    // USD per million tokens (input, output), read from the Anthropic pricing page on 2026-12-31.
    private static readonly Dictionary<string, (decimal Input, decimal Output)> Prices = new()
    {
        ["claude-haiku-5-5"] = (0.10m, 0.50m),
        ["claude-sonnet-5-6"] = (2m, 10m),
        ["claude-opus-5-6"] = (4m, 20m),
    };

    public static RunSettings Parse(string[] args)
    {
        var settings = new RunSettings("fake", "claude-opus-5-6", null, null, 1.00m);

        for (var i = 0; i < args.Length; i += 2)
        {
            var value = i + 1 < args.Length
                ? args[i + 1]
                : throw new ArgumentException($"Missing value for '{args[i]}'.");

            settings = args[i] switch
            {
                "--provider" => settings with { Provider = value },
                "--model" => settings with { Model = value },
                "--runs" => settings with { Runs = Positive(args[i], value) },
                "--case" => settings with { CaseId = Positive(args[i], value) },
                "--only" => settings with
                {
                    Only = value is "critical" or "held-out" or "injection"
                        ? value
                        : throw new ArgumentException("--only must be 'critical', 'held-out' or 'injection'."),
                },
                "--max-cost-usd" => settings with { MaxCostUsd = decimal.Parse(value, CultureInfo.InvariantCulture) },
                _ => throw new ArgumentException($"Unknown option '{args[i]}'."),
            };
        }

        if (settings.Provider is not ("fake" or "anthropic" or "claude-code"))
        {
            throw new ArgumentException("--provider must be 'fake', 'claude-code' or 'anthropic'.");
        }

        // Without a price there is no way to enforce the spending ceiling, so refuse to run.
        if (settings.Provider == "anthropic" && !Prices.ContainsKey(settings.Model))
        {
            throw new ArgumentException($"No price for '{settings.Model}'. Known: {string.Join(", ", Prices.Keys)}.");
        }

        return settings;
    }

    public decimal CostUsd(long inputTokens, long outputTokens)
    {
        if (Provider != "anthropic")
        {
            return 0m;
        }

        var (input, output) = Prices[Model];
        return (inputTokens * input + outputTokens * output) / 1_000_000m;
    }

    private static int Positive(string option, string value) =>
        int.TryParse(value, out var number) && number > 0
            ? number
            : throw new ArgumentException($"'{option}' needs a positive number.");
}
