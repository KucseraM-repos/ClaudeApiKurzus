namespace DocumentMcpServer;

/// <summary>
/// A szerver dokumentumai a memóriában (a kurzus <c>docs</c> szótára). Adatbázis nincs: a szerver újraindításakor
/// minden módosítás elvész. Singletonként él, így a kliens kérései ugyanazt a példányt látják.
/// </summary>
public sealed class DocumentStore
{
    private readonly Dictionary<string, string> _documents = new(StringComparer.Ordinal)
    {
        ["deposition.md"] = "This deposition covers the testimony of Angela Smith, P.E.",
        ["report.pdf"] = "The report details the state of a 20m condenser tower.",
        ["financials.docx"] = "These financials outline the project's budget and expenditures.",
        ["outlook.pdf"] = "This document presents the projected future performance of the system.",
        ["plan.md"] = "The plan outlines the steps for the project's implementation.",
        ["spec.txt"] = "These specifications define the technical requirements for the equipment.",
    };

    // TODO (50. lecke): eszköz egy dokumentum olvasására
    // TODO (50. lecke): eszköz egy dokumentum szerkesztésére
    // TODO (53. lecke): erőforrás az összes dokumentumazonosítóval
    // TODO (53. lecke): erőforrás egy dokumentum tartalmával
    // TODO (55. lecke): prompt egy dokumentum Markdown-formára írásához
    // TODO (55. lecke): prompt egy dokumentum összefoglalásához

    /// <summary>A dokumentumok azonosítói (fájlnevek), ábécérendben.</summary>
    public IReadOnlyList<string> Ids => _documents.Keys.Order(StringComparer.Ordinal).ToList();
}
