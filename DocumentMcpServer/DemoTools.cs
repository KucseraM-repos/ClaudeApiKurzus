using System.ComponentModel;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// A walkthrough-leckék „Demo Server”-ének eszközei (MCP: Advanced topics, 4. lecke: Notifications walkthrough).
/// </summary>
[McpServerToolType]
public sealed class DemoTools
{
    private static readonly TimeSpan WorkDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A kurzus <c>add</c> eszköze: két szám összege, közben két naplóüzenet és két haladásjelzés (20%, 80%), a kettő
    /// között 2 másodperc „munka”. A kurzus csak <c>info</c> szintet használ; itt a túlcsordulás <c>error</c> szintű
    /// naplóbejegyzést és eszközhibát ad, hogy a lecke 2. lépésének szintjei közül ez is látszódjon.
    /// </summary>
    [McpServerTool(Name = "add", ReadOnly = true, Idempotent = true)]
    [Description("Add two integers. Takes about two seconds and reports log and progress notifications.")]
    public static async Task<int> AddAsync(
        McpServer server,
        IProgress<ProgressNotificationValue> progress,
        [Description("First number")] int a,
        [Description("Second number")] int b,
        CancellationToken cancellationToken)
    {
        ILogger logger = server.AsClientLoggerProvider().CreateLogger("add");

        logger.LogInformation("Preparing to add...");
        progress.Report(new ProgressNotificationValue { Progress = 20, Total = 100 });

        await Task.Delay(WorkDelay, cancellationToken);

        logger.LogInformation("OK, adding...");
        progress.Report(new ProgressNotificationValue { Progress = 80, Total = 100 });

        try
        {
            return checked(a + b);
        }
        catch (OverflowException)
        {
            logger.LogError("Overflow: {A} + {B} does not fit in a 32-bit integer.", a, b);
            throw new McpException($"The sum of {a} and {b} does not fit in a 32-bit integer.");
        }
    }
}
