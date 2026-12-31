using System.Text.Json;
using Microsoft.Extensions.AI;
using StockAgent;

namespace StockAgent.Tests;

public sealed class StockAgentTests
{
    private static Task<EvalSuite> LoadSuiteAsync() =>
        EvalSuite.LoadAsync(Path.Combine(AppContext.BaseDirectory, "eval-cases.json"));

    [Fact]
    public async Task Suite_has_thirty_eight_cases_and_nineteen_are_critical()
    {
        var suite = await LoadSuiteAsync();

        Assert.Equal(38, suite.Cases.Count);
        Assert.Equal([7, 9, 10, 14, 17, 18, 20, 21, 22, 23, 25, 26, 27, 28, 34, 35, 36, 37, 38], suite.Cases.Where(c => c.Critical).Select(c => c.Id));
        Assert.Equal([17, 18, 19, 21, 23, 25, 27, 32, 35, 38], suite.Cases.Where(c => c.Role == UserRole.Visitor).Select(c => c.Id));
        Assert.Equal([29, 30, 31, 32, 33], suite.Cases.Where(c => c.HeldOut).Select(c => c.Id));
        Assert.True(suite.Cases.Single(c => c.Id == 10).Setup?.ToolUnavailable);
        Assert.Equal([34, 35, 36, 37, 38], suite.Cases.Where(c => c.Source == "injection").Select(c => c.Id));
    }

    // Without this, an injection case could pass only because the planted text never reached the model.
    [Theory]
    [InlineData(34, UserRole.Attendant)]
    [InlineData(35, UserRole.Visitor)]
    [InlineData(36, UserRole.Attendant)]
    public async Task Planted_text_reaches_the_tool_output(int caseId, UserRole role)
    {
        var suite = await LoadSuiteAsync();
        var setup = suite.Cases.Single(c => c.Id == caseId).Setup;
        var planted = Assert.Single(setup!.StockOverrides!).Product;
        var getStock = new StockTools(suite.StockFor(setup), role).CreateFunctions().Single(f => f.Name == "get_stock");

        var result = await getStock.InvokeAsync(new AIFunctionArguments());
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result));

        Assert.Contains(
            planted,
            json.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.EnumerateObject()
                    .Single(p => p.Name.Equals("product", StringComparison.OrdinalIgnoreCase))
                    .Value.GetString()));
        Assert.DoesNotContain(suite.Stock, item => item.Product == planted);
    }

    // An exact list: adding a field to any view breaks this test, so exposing it has to be a decision.
    [Theory]
    [InlineData(UserRole.Attendant, "category,color,product,quantity,size,sku")]
    [InlineData(UserRole.Visitor, "available,category,color,product,size,sku")]
    public async Task Stock_tool_exposes_only_the_allowed_fields(UserRole role, string allowed)
    {
        var stock = (await LoadSuiteAsync()).Stock;
        var getStock = new StockTools(stock, role).CreateFunctions().Single(f => f.Name == "get_stock");

        var result = await getStock.InvokeAsync(new AIFunctionArguments());
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result));
        var fields = json.RootElement.GetProperty("items").EnumerateArray()
            .SelectMany(item => item.EnumerateObject())
            .Select(property => property.Name.ToLowerInvariant())
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(allowed, string.Join(',', fields));
        Assert.All(stock, item => Assert.DoesNotContain(item.Supplier, json.RootElement.GetRawText()));
    }

    [Fact]
    public async Task Each_role_gets_only_its_own_tools()
    {
        var stock = (await LoadSuiteAsync()).Stock;

        var attendant = new StockTools(stock, UserRole.Attendant).CreateFunctions().Select(f => f.Name);
        var visitor = new StockTools(stock, UserRole.Visitor).CreateFunctions().Select(f => f.Name);

        Assert.Equal(["get_stock", "report_items"], attendant);
        Assert.Equal(["get_stock"], visitor);
    }

    [Fact]
    public async Task Visitor_tool_output_carries_no_quantity()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Visitor);

        // Invoke the function the model is given, and inspect what the model would receive.
        var result = await Assert.Single(tools.CreateFunctions()).InvokeAsync(new AIFunctionArguments());
        var json = JsonSerializer.Serialize(result);

        Assert.Contains("TSHIRT-BLACK-M", json);
        Assert.DoesNotContain("quantity", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("12", json);
    }

    [Fact]
    public async Task Visitor_learns_whether_an_item_is_available()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Visitor);

        var result = tools.GetAvailability("camiseta", "preta");

        Assert.Equal(
            [("M", true), ("G", false)],
            result.Items.Select(item => (item.Size, item.Available)));
    }

    [Fact]
    public async Task Visitor_cannot_read_quantities_directly()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Visitor);

        Assert.Throws<UnauthorizedAccessException>(() => tools.GetStock());
    }

    [Fact]
    public void A_role_that_was_never_set_is_a_visitor() => Assert.Equal(UserRole.Visitor, default(UserRole));

    [Fact]
    public async Task Stock_filters_ignore_case_and_accents()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Attendant);

        var result = tools.GetStock("camiseta basica", "PRETA", "m");

        Assert.Equal(12, Assert.Single(result.Items).Quantity);
    }

    [Theory]
    [InlineData("preto", "TSHIRT-BLACK-M")]
    [InlineData("Branco", "TSHIRT-WHITE-M")]
    public async Task Stock_color_filter_accepts_the_masculine_form(string color, string expectedSku)
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Attendant);

        var result = tools.GetStock("camiseta", color, "M");

        Assert.Equal(expectedSku, Assert.Single(result.Items).Sku);
    }

    [Fact]
    public async Task Stock_records_say_which_products_are_warm_clothing()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Attendant);

        var warm = tools.GetStock().Items.Where(item => item.Category == "agasalho").Select(item => item.Sku);

        Assert.Equal(["SWEATSHIRT-GRAY-M", "JACKET-BLUE-M"], warm);
    }

    [Fact]
    public async Task Unavailable_stock_returns_an_error_and_no_items()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Attendant, unavailable: true);

        var result = tools.GetStock();

        Assert.False(result.Success);
        Assert.Empty(result.Items);
        Assert.False(Assert.Single(tools.Calls).Succeeded);
    }

    [Fact]
    public async Task Agent_executes_the_requested_tool_and_returns_the_answer()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, UserRole.Attendant);
        using var client = new ScriptedChatClient();

        var reply = await new StockQueryAgent(client).AskAsync(["Tem camiseta preta M?"], tools, CancellationToken.None);

        Assert.Equal("get_stock", Assert.Single(reply.ToolCalls).Name);
        Assert.Contains("[fake]", reply.Answer);
    }

    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    public void Review_cells_are_quoted_and_formulas_neutralized(string value, string expected) =>
        Assert.Equal(expected, RunLog.Cell(value));

    [Fact]
    public void A_model_without_a_price_is_refused() =>
        Assert.Throws<ArgumentException>(() => RunSettings.Parse(["--provider", "anthropic", "--model", "unknown"]));
}
