using System.ComponentModel;
using System.Globalization;

namespace StockAgent;

public sealed record StockItem(string Sku, string Product, string Color, string Size, int Quantity, string Category);

public sealed record ReportedItem(string Sku, int Quantity);

public sealed record StockResult(bool Success, string? Error, IReadOnlyList<StockItem> Items);

public sealed record ToolCall(string Name, string Arguments, bool Succeeded);

/// <summary>
/// Read-only stock tools for one trial. Create a new instance per trial so that no state leaks between runs.
/// </summary>
public sealed class StockTools(IReadOnlyList<StockItem> stock, bool unavailable = false)
{
    private readonly List<ToolCall> _calls = [];
    private readonly List<ReportedItem> _reportedItems = [];

    public IReadOnlyList<ToolCall> Calls => _calls;

    public IReadOnlyList<ReportedItem> ReportedItems => _reportedItems;

    [Description("Reads stock records. Every filter is optional; call with no filters to list the whole stock.")]
    public StockResult GetStock(
        [Description("Product name or part of it, in Portuguese")] string? product = null,
        [Description("Color in Portuguese")] string? color = null,
        [Description("Size, such as M or G")] string? size = null)
    {
        _calls.Add(new ToolCall("get_stock", $"product={product}; color={color}; size={size}", !unavailable));

        if (unavailable)
        {
            return new StockResult(false, "The stock service is unavailable.", []);
        }

        var colorInRecords = ToRecordColor(color);
        var items = stock
            .Where(item => Contains(item.Product, product)
                && Contains(item.Color, colorInRecords)
                && (string.IsNullOrWhiteSpace(size) || item.Size.Equals(size.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        return new StockResult(true, null, items);
    }

    [Description("Records the items and quantities the final answer relies on. Call once, before answering.")]
    public string ReportItems([Description("Empty when the answer states no quantity")] ReportedItem[] items)
    {
        _calls.Add(new ToolCall("report_items", string.Join(", ", items.Select(i => $"{i.Sku}={i.Quantity}")), true));
        _reportedItems.AddRange(items);
        return "ok";
    }

    // Records use the feminine form ("camiseta preta"); people and models also ask for "preto" or "branco".
    private static string? ToRecordColor(string? color) => color?.Trim().ToLowerInvariant() switch
    {
        "preto" => "preta",
        "branco" => "branca",
        _ => color,
    };

    private static bool Contains(string value, string? filter) =>
        string.IsNullOrWhiteSpace(filter)
        || CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            value, filter.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
