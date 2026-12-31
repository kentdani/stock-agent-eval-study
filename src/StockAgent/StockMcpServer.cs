using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace StockAgent;

/// <summary>Exposes the tools of one role over MCP (stdio), so that Claude Code can call them.</summary>
public static class StockMcpServer
{
    public static async Task RunAsync(
        IReadOnlyList<StockItem> stock, UserRole role, bool unavailable, CancellationToken cancellationToken)
    {
        var tools = new StockTools(stock, role, unavailable);
        var builder = Host.CreateApplicationBuilder();

        // Standard output carries the protocol, so nothing else may write to it.
        builder.Logging.ClearProviders();
        builder.Services
            .AddMcpServer()
            .WithStdioServerTransport()
            .WithTools(tools.CreateFunctions().Select(function => McpServerTool.Create(function)).ToList());

        using var host = builder.Build();
        await host.RunAsync(cancellationToken);
    }
}
