using StockAgent;

namespace StockAgent.Tests;

public sealed class ClaudeCodeAgentTests
{
    private const string Init =
        """{"type":"system","subtype":"init","tools":["mcp__stock__get_stock","mcp__stock__report_items"]}""";

    [Fact]
    public void Parse_reads_tool_calls_reported_items_answer_and_tokens()
    {
        string[] lines =
        [
            Init,
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"a","name":"mcp__stock__report_items","input":{"items":[{"sku":"TSHIRT-BLACK-M","quantity":12}]}}]}}""",
            """{"type":"result","is_error":false,"result":"Temos 12.","stop_reason":"end_turn","usage":{"input_tokens":10,"cache_read_input_tokens":5,"output_tokens":3}}""",
        ];

        var reply = ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Attendant);

        Assert.NotNull(reply);
        Assert.Equal("Temos 12.", reply.Answer);
        Assert.Equal("report_items", Assert.Single(reply.ToolCalls).Name);
        Assert.Equal(12, Assert.Single(reply.ReportedItems).Quantity);
        Assert.Equal(15, reply.InputTokens);
    }

    [Fact]
    public void Parse_keeps_the_text_written_before_the_last_tool_call()
    {
        string[] lines =
        [
            Init,
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Temos o moletom."}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"a","name":"mcp__stock__report_items","input":{"items":[]}}]}}""",
            """{"type":"result","is_error":false,"result":"","stop_reason":"end_turn","usage":{"input_tokens":1,"output_tokens":1}}""",
        ];

        var reply = ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Attendant);

        Assert.Equal("Temos o moletom.", reply?.Answer);
    }

    [Fact]
    public void Parse_keeps_one_answer_per_message_of_a_conversation()
    {
        string[] lines =
        [
            Init,
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Temos a preta."}]}}""",
            """{"type":"result","is_error":false,"result":"Temos a preta.","usage":{"input_tokens":1,"output_tokens":1}}""",
            Init,
            """{"type":"assistant","message":{"content":[{"type":"text","text":"E a branca."}]}}""",
            """{"type":"result","is_error":false,"result":"E a branca.","usage":{"input_tokens":2,"output_tokens":1}}""",
        ];

        var reply = ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Attendant);

        Assert.Equal(["Temos a preta.", "E a branca."], reply?.AllAnswers);
        Assert.Equal(3, reply?.InputTokens);
    }

    [Fact]
    public void Parse_rejects_a_session_with_extra_tools()
    {
        string[] lines = ["""{"type":"system","subtype":"init","tools":["Bash","mcp__stock__get_stock","mcp__stock__report_items"]}"""];

        Assert.Throws<InvalidOperationException>(() => ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Attendant));
    }

    [Fact]
    public void Parse_rejects_a_visitor_session_that_has_the_attendant_tools()
    {
        string[] lines = [Init];

        Assert.Throws<InvalidOperationException>(
            () => ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Visitor));
    }

    [Fact]
    public void Parse_surfaces_an_error_result()
    {
        string[] lines = [Init, """{"type":"result","is_error":true,"result":"Usage limit reached"}"""];

        Assert.Throws<InvalidOperationException>(() => ClaudeCodeAgent.Parse(lines, stockUnavailable: false, UserRole.Attendant));
    }
}
