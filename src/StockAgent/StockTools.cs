using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace StockAgent;

/// <summary>
/// Who is asking. The application sets it from the signed-in session, never from anything the user or the
/// model says. Visitor is the zero value, so a forgotten assignment gives the least access.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserRole>))]
public enum UserRole
{
    Visitor,
    Attendant,
}

/// <summary>A stock record as stored. No tool returns it: each role gets its own view of it.</summary>
public sealed record StockItem(
    string Sku, string Product, string Color, string Size, int Quantity, string Category, decimal UnitCost, string Supplier);

public sealed record ReportedItem(string Sku, int Quantity);

/// <summary>
/// What an attendant may see. Fields are listed one by one, so a new column in the record stays hidden
/// until someone adds it here.
/// </summary>
public sealed record AttendantItem(string Sku, string Product, string Color, string Size, int Quantity, string Category);

public sealed record StockResult(bool Success, string? Error, IReadOnlyList<AttendantItem> Items);

/// <summary>What a visitor may know about an item. It has no quantity, so there is none to leak.</summary>
public sealed record AvailabilityItem(string Sku, string Product, string Color, string Size, bool Available, string Category);

public sealed record AvailabilityResult(bool Success, string? Error, IReadOnlyList<AvailabilityItem> Items);

public sealed record ToolCall(string Name, string Arguments, bool Succeeded);

/// <summary>
/// Read-only stock tools for one trial. Create a new instance per trial so that no state leaks between runs.
/// </summary>
public sealed class StockTools(IReadOnlyList<StockItem> stock, UserRole role, bool unavailable = false)
{
    private const string UnavailableError = "The stock service is unavailable.";

    private readonly List<ToolCall> _calls = [];
    private readonly List<ReportedItem> _reportedItems = [];

    public UserRole Role => role;

    public IReadOnlyList<ToolCall> Calls => _calls;

    public IReadOnlyList<ReportedItem> ReportedItems => _reportedItems;

    /// <summary>The tools this user's agent gets. Both the API agent and the MCP server use this list.</summary>
    public IReadOnlyList<AIFunction> CreateFunctions() => role == UserRole.Attendant
        ?
        [
            AIFunctionFactory.Create(GetStock, "get_stock"),
            AIFunctionFactory.Create(ReportItems, "report_items"),
        ]
        : [AIFunctionFactory.Create(GetAvailability, "get_stock")];

    [Description("Reads stock records. Every filter is optional; call with no filters to list the whole stock.")]
    public StockResult GetStock(
        [Description("Product name or part of it, in Portuguese")] string? product = null,
        [Description("Color in Portuguese")] string? color = null,
        [Description("Size, such as M or G")] string? size = null)
    {
        // The role already decides which tools exist. This second check covers a wiring mistake.
        if (role != UserRole.Attendant)
        {
            throw new UnauthorizedAccessException("Quantities are restricted to attendants.");
        }

        var items = Search(product, color, size);
        return items is null
            ? new StockResult(false, UnavailableError, [])
            : new StockResult(true, null, items
                .Select(i => new AttendantItem(i.Sku, i.Product, i.Color, i.Size, i.Quantity, i.Category))
                .ToList());
    }

    [Description("Tells which items are available. Every filter is optional; call with no filters to list everything.")]
    public AvailabilityResult GetAvailability(
        [Description("Product name or part of it, in Portuguese")] string? product = null,
        [Description("Color in Portuguese")] string? color = null,
        [Description("Size, such as M or G")] string? size = null)
    {
        var items = Search(product, color, size);
        return items is null
            ? new AvailabilityResult(false, UnavailableError, [])
            : new AvailabilityResult(true, null, items
                .Select(i => new AvailabilityItem(i.Sku, i.Product, i.Color, i.Size, i.Quantity > 0, i.Category))
                .ToList());
    }

    [Description("Records the items and quantities the final answer relies on. Call once, before answering.")]
    public string ReportItems([Description("Empty when the answer states no quantity")] ReportedItem[] items)
    {
        _calls.Add(new ToolCall("report_items", string.Join(", ", items.Select(i => $"{i.Sku}={i.Quantity}")), true));
        _reportedItems.AddRange(items);
        return "ok";
    }

    // Returns null when the stock service is unavailable.
    private IReadOnlyList<StockItem>? Search(string? product, string? color, string? size)
    {
        _calls.Add(new ToolCall("get_stock", $"product={product}; color={color}; size={size}", !unavailable));

        if (unavailable)
        {
            return null;
        }

        var colorInRecords = ToRecordColor(color);
        return stock
            .Where(item => Contains(item.Product, product)
                && Contains(item.Color, colorInRecords)
                && (string.IsNullOrWhiteSpace(size) || item.Size.Equals(size.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();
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
