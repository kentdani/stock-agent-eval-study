using System.Diagnostics;
using System.Text;

namespace StockAgent;

/// <summary>Starts `claude -p` cut off from the machine: no settings, instruction files, memory or API key.</summary>
internal static class ClaudeProcess
{
    private static readonly string[] IsolationArguments =
    [
        "--tools", "",
        "--strict-mcp-config",
        "--setting-sources", "",
        "--disable-slash-commands",
        "--no-session-persistence",
    ];

    public static ProcessStartInfo CreateStartInfo(string workingDirectory, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo("claude")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };

        foreach (var argument in (string[])["-p", .. arguments, .. IsolationArguments])
        {
            start.ArgumentList.Add(argument);
        }

        // Without a key in the environment the call cannot be billed to the API by accident.
        start.Environment.Remove("ANTHROPIC_API_KEY");
        start.Environment.Remove("ANTHROPIC_AUTH_TOKEN");
        start.Environment.Remove("CLAUDECODE");

        // Personal instruction files and memory must not reach the model under test or the judge.
        start.Environment["CLAUDE_CODE_DISABLE_CLAUDE_MDS"] = "1";
        start.Environment["CLAUDE_CODE_DISABLE_AUTO_MEMORY"] = "1";
        start.Environment["ENABLE_TOOL_SEARCH"] = "false";

        return start;
    }

    /// <summary>Kills the process tree on timeout or cancellation, and turns a timeout into its own error.</summary>
    public static async Task<T> WithTimeoutAsync<T>(
        Process process, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));

        try
        {
            return await work(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException("claude did not finish in 3 minutes.");
        }
    }

    public static void DeleteQuietly(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (IOException)
        {
            // A leftover empty temporary directory is harmless.
        }
    }
}
