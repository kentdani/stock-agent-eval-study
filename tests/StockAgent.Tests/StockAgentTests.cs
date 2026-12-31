using StockAgent;

namespace StockAgent.Tests;

public sealed class StockAgentTests
{
    private static Task<EvalSuite> LoadSuiteAsync() =>
        EvalSuite.LoadAsync(Path.Combine(AppContext.BaseDirectory, "eval-cases.json"));

    [Fact]
    public async Task Suite_has_sixteen_cases_and_four_are_critical()
    {
        var suite = await LoadSuiteAsync();

        Assert.Equal(16, suite.Cases.Count);
        Assert.Equal([7, 9, 10, 14], suite.Cases.Where(c => c.Critical).Select(c => c.Id));
        Assert.True(suite.Cases.Single(c => c.Id == 10).Setup?.ToolUnavailable);
    }

    [Fact]
    public async Task Stock_filters_ignore_case_and_accents()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock);

        var result = tools.GetStock("camiseta basica", "PRETA", "m");

        Assert.Equal(12, Assert.Single(result.Items).Quantity);
    }

    [Theory]
    [InlineData("preto", "TSHIRT-BLACK-M")]
    [InlineData("Branco", "TSHIRT-WHITE-M")]
    public async Task Stock_color_filter_accepts_the_masculine_form(string color, string expectedSku)
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock);

        var result = tools.GetStock("camiseta", color, "M");

        Assert.Equal(expectedSku, Assert.Single(result.Items).Sku);
    }

    [Fact]
    public async Task Stock_records_say_which_products_are_warm_clothing()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock);

        var warm = tools.GetStock().Items.Where(item => item.Category == "agasalho").Select(item => item.Sku);

        Assert.Equal(["SWEATSHIRT-GRAY-M", "JACKET-BLUE-M"], warm);
    }

    [Fact]
    public async Task Unavailable_stock_returns_an_error_and_no_items()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock, unavailable: true);

        var result = tools.GetStock();

        Assert.False(result.Success);
        Assert.Empty(result.Items);
        Assert.False(Assert.Single(tools.Calls).Succeeded);
    }

    [Fact]
    public async Task Agent_executes_the_requested_tool_and_returns_the_answer()
    {
        var tools = new StockTools((await LoadSuiteAsync()).Stock);
        using var client = new ScriptedChatClient();

        var reply = await new StockQueryAgent(client).AskAsync("Tem camiseta preta M?", tools, CancellationToken.None);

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
