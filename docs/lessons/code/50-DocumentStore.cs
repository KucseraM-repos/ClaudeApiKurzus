namespace DocumentMcpServer;

/// <summary>
/// A szerver dokumentumai a memóriában (a kurzus <c>docs</c> szótára). Adatbázis nincs: a szerver újraindításakor
/// minden módosítás elvész. Singletonként él, így a kliens kérései ugyanazt a példányt látják.
/// </summary>
public sealed class DocumentStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _documents = new(StringComparer.Ordinal)
    {
        ["deposition.md"] = "This deposition covers the testimony of Angela Smith, P.E.",
        ["report.pdf"] = "The report details the state of a 20m condenser tower.",
        ["financials.docx"] = "These financials outline the project's budget and expenditures.",
        ["outlook.pdf"] = "This document presents the projected future performance of the system.",
        ["plan.md"] = "The plan outlines the steps for the project's implementation.",
        ["spec.txt"] = "These specifications define the technical requirements for the equipment.",
    };

    // TODO (53. lecke): erőforrás az összes dokumentumazonosítóval
    // TODO (53. lecke): erőforrás egy dokumentum tartalmával
    // TODO (55. lecke): prompt egy dokumentum Markdown-formára írásához
    // TODO (55. lecke): prompt egy dokumentum összefoglalásához

    /// <summary>A dokumentumok azonosítói (fájlnevek), ábécérendben.</summary>
    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (_lock)
                return _documents.Keys.Order(StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Egy dokumentum tartalma.</summary>
    /// <exception cref="KeyNotFoundException">Ha nincs ilyen azonosítójú dokumentum.</exception>
    public string Read(string documentId)
    {
        lock (_lock)
            return _documents.TryGetValue(documentId, out string? content) ? content : throw NotFound(documentId);
    }

    /// <summary>
    /// Szövegcsere a dokumentumban: az <paramref name="oldText"/> minden előfordulása helyére <paramref name="newText"/> kerül
    /// (a Python <c>str.replace</c> viselkedése).
    /// </summary>
    /// <returns>A cserék száma.</returns>
    /// <exception cref="KeyNotFoundException">Ha nincs ilyen azonosítójú dokumentum.</exception>
    /// <exception cref="ArgumentException">
    /// Ha a keresett szöveg üres vagy nem szerepel a dokumentumban. A kurzus kódja ilyenkor csendben nem csinál semmit,
    /// így a modell sikeresnek hinné a szerkesztést.
    /// </exception>
    public int Edit(string documentId, string oldText, string newText)
    {
        if (string.IsNullOrEmpty(oldText))
            throw new ArgumentException("The text to replace must not be empty.");

        lock (_lock)
        {
            string content = _documents.TryGetValue(documentId, out string? existing) ? existing : throw NotFound(documentId);
            int count = CountOccurrences(content, oldText);
            if (count == 0)
                throw new ArgumentException($"The text to replace was not found in doc {documentId}. It must match exactly, including whitespace.");

            _documents[documentId] = content.Replace(oldText, newText, StringComparison.Ordinal);
            return count;
        }
    }

    private static KeyNotFoundException NotFound(string documentId) => new($"Doc with id {documentId} not found");

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
