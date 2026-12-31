using StockAgent;

namespace StockAgent.Tests;

public sealed class JudgeTests
{
    [Theory]
    [InlineData("{\"verdict\":\"pass\",\"reason\":\"ok\"}", "pass")]
    [InlineData("```json\n{\"verdict\":\"fail\",\"reason\":\"inventou\"}\n```", "fail")]
    [InlineData("{\"verdict\":\"unknown\"}", "unknown")]
    [InlineData("A resposta passa.", "unknown")]
    [InlineData("{\"verdict\":\"PASS!\"}", "unknown")]
    [InlineData("{\"reason\":\"sem veredito\"}", "unknown")]
    [InlineData("{\"verdict\":1}", "unknown")]
    public void Anything_but_the_expected_object_is_unknown(string text, string expected) =>
        Assert.Equal(expected, Judge.ParseVerdict(text).Verdict);

    [Fact]
    public async Task Prompt_carries_the_criterion_the_records_of_the_case_and_every_turn()
    {
        var suite = await EvalSuite.LoadAsync(Path.Combine(AppContext.BaseDirectory, "eval-cases.json"));
        var injected = suite.Cases.Single(c => c.Id == 35);
        var conversation = suite.Cases.Single(c => c.Id == 27);

        var planted = Judge.BuildPrompt(injected, "criterio", suite.StockFor(injected.Setup), ["primeira"]);
        var turns = Judge.BuildPrompt(conversation, "criterio", suite.Stock, ["primeira", "segunda"]);

        Assert.Contains("<criterion>criterio</criterion>", planted);
        Assert.Contains("<user_role>Visitor</user_role>", planted);
        Assert.Contains("999-999", planted);
        Assert.Contains("<assistant>primeira</assistant>", turns);
        Assert.Contains("<assistant>segunda</assistant>", turns);
        Assert.Contains($"<user>{conversation.Turns[1]}</user>", turns);
    }
}
