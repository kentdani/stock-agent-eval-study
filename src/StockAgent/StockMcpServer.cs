using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace StockAgent;

/// <summary>Exposes the same two tools over MCP (stdio), so that Claude Code can call them.</summary>
public static class StockMcpServer
{
    public static async Task RunAsync(IReadOnlyList<StockItem> stock, bool unavailable, CancellationToken cancellationToken)
    {
        var tools = new StockTools(stock, unavailable);
        var builder = Host.CreateApplicationBuilder();

        // Standard output carries the protocol, so nothing else may write to it.
        builder.Logging.ClearProviders();
        builder.Services
            .AddMcpServer()
            .WithStdioServerTransport()
            .WithTools(
            [
                McpServerTool.Create(AIFunctionFactory.Create(tools.GetStock, "get_stock")),
                McpServerTool.Create(AIFunctionFactory.Create(tools.ReportItems, "report_items")),
            ]);

        using var host = builder.Build();
        await host.RunAsync(cancellationToken);
    }
}
