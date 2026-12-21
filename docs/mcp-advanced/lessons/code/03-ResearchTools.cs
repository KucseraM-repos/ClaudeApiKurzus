using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// Napló- és haladásértesítések (MCP: Advanced topics, 3. lecke). A kurzus <c>research</c> eszköze: hosszabb művelet,
/// amely közben a szerver naplóüzeneteket (<c>notifications/message</c>) és haladást (<c>notifications/progress</c>)
/// küld a kliensnek, hogy a felhasználó lássa, mi történik.
/// </summary>
/// <remarks>
/// <para>
/// Python → C#: a <c>context.info(...)</c> megfelelője egy <see cref="ILogger"/>, amelyet az
/// <see cref="McpServer.AsClientLoggerProvider"/> ad: minden naplóbejegyzése értesítésként megy a kliensnek, a szintet
/// az SDK alakítja át (<c>Information</c> → <c>info</c>). A <c>context.report_progress(20, 100)</c> megfelelője az
/// <see cref="IProgress{T}"/> paraméter: az SDK tölti ki, és csak akkor küld értesítést, ha a kliens a kérésben
/// haladásjelzőt (<c>progressToken</c>) kért.
/// </para>
/// <para>
/// A „kutatás” itt a memóriában tartott dokumentumok kulcsszavas átnézése. A szándékos késleltetés miatt hosszú
/// műveletnek látszik, így van mit jelezni.
/// </para>
/// </remarks>
[McpServerToolType]
public sealed class ResearchTools(DocumentStore store)
{
    private static readonly TimeSpan StepDelay = TimeSpan.FromMilliseconds(300);

    [McpServerTool(Name = "research", ReadOnly = true)]
    [Description("Research a given topic in the stored documents and write a short report. Long-running: sends log and progress notifications.")]
    public async Task<string> ResearchAsync(
        McpServer server,
        IProgress<ProgressNotificationValue> progress,
        [Description("Topic to research")] string topic,
        CancellationToken cancellationToken)
    {
        ILogger logger = server.AsClientLoggerProvider().CreateLogger("research");

        // A kurzus lépései és üzenetei szó szerint: info → 20% → kutatás → info → 70% → jelentés.
        logger.LogInformation("About to do research...");
        progress.Report(new ProgressNotificationValue { Progress = 20, Total = 100, Message = "Researching" });
        List<(string Id, string Content)> sources = await DoResearchAsync(topic, logger, progress, cancellationToken);

        logger.LogInformation("Writing report...");
        progress.Report(new ProgressNotificationValue { Progress = 70, Total = 100, Message = "Writing report" });
        string report = await GenerateReportAsync(topic, sources, cancellationToken);

        progress.Report(new ProgressNotificationValue { Progress = 100, Total = 100, Message = "Done" });
        return report;
    }

    // A kurzus do_research-e helyett: a dokumentumok átnézése egyenként; a haladás 20 és 60 között lép dokumentumonként.
    private async Task<List<(string Id, string Content)>> DoResearchAsync(
        string topic, ILogger logger, IProgress<ProgressNotificationValue> progress, CancellationToken cancellationToken)
    {
        string[] keywords = topic.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => word.Length >= 3)
            .ToArray();
        IReadOnlyList<string> ids = store.Ids;
        List<(string, string)> sources = [];

        for (int i = 0; i < ids.Count; i++)
        {
            await Task.Delay(StepDelay, cancellationToken);
            string content = store.Read(ids[i]);
            bool match = keywords.Any(keyword => content.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            if (match)
                sources.Add((ids[i], content));

            // Debug szintű bejegyzés: csak akkor jut el a klienshez, ha az a naplószintet debugra állította.
            logger.LogDebug("Checked {DocumentId}: {Result}", ids[i], match ? "match" : "no match");
            progress.Report(new ProgressNotificationValue { Progress = 20 + 40f * (i + 1) / ids.Count, Total = 100, Message = $"Checked {ids[i]}" });
        }

        if (sources.Count == 0)
            logger.LogWarning("No documents matched the topic '{Topic}'.", topic);
        return sources;
    }

    // A kurzus generate_report-ja helyett: egyszerű, kódból összeállított jelentés (LLM nélkül, hogy a lecke a jelzésekről szóljon).
    private static async Task<string> GenerateReportAsync(string topic, List<(string Id, string Content)> sources, CancellationToken cancellationToken)
    {
        await Task.Delay(StepDelay * 2, cancellationToken);
        StringBuilder report = new($"Research report on \"{topic}\": {sources.Count} matching document(s).");
        foreach ((string id, string content) in sources)
            report.Append($"\n- {id}: {content}");
        return report.ToString();
    }
}
