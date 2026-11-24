using System.Text.RegularExpressions;

namespace ClaudeApiKurzus.Rag;

/// <summary>
/// BM25 (Okapi Best Match 25) lexikális keresés (37. lecke, a Python-lecke <c>BM25Index</c> osztálya).
/// Nem jelentést, hanem kifejezéseket keres: a ritka kifejezés (pl. egy incidensazonosító) nagy súlyt kap,
/// a gyakori („a”, „the”) keveset. Embedding és külső szolgáltatás nem kell hozzá.
/// </summary>
/// <remarks>
/// A pontszám dokumentumonként: Σ IDF(q) · f·(k1+1) / (f + k1·(1 − b + b·|D|/átlag|D|)), ahol f a kifejezés
/// előfordulása a dokumentumban. IDF(q) = ln(1 + (N − n + 0.5) / (n + 0.5)), ahol N a dokumentumok, n a kifejezést
/// tartalmazó dokumentumok száma (a Lucene-féle, mindig pozitív változat).
/// </remarks>
/// <typeparam name="TDocument">A dokumentum; a szövegét a <paramref name="getText"/> adja.</typeparam>
/// <param name="getText">A dokumentum kereshető szövege.</param>
/// <param name="tokenizer">Szövegből kifejezések; alapból <see cref="Bm25Tokenizer.Tokenize"/>.</param>
/// <param name="k1">A kifejezés-gyakoriság telítődése (1,2–2,0 szokásos): ennyinél többször előforduló szó alig ér többet.</param>
/// <param name="b">A dokumentumhossz-normalizálás erőssége (0 = nincs, 1 = teljes).</param>
public sealed class Bm25Index<TDocument>(
    Func<TDocument, string> getText,
    Func<string, IEnumerable<string>>? tokenizer = null,
    double k1 = 1.5,
    double b = 0.75)
{
    private readonly Func<string, IEnumerable<string>> _tokenizer = tokenizer ?? Bm25Tokenizer.Tokenize;
    private readonly List<(TDocument Document, Dictionary<string, int> TermCounts, int Length)> _documents = [];
    private readonly Dictionary<string, int> _documentFrequency = [];

    /// <summary>A tárolt dokumentumok száma.</summary>
    public int Count => _documents.Count;

    /// <summary>Egy dokumentum hozzáadása: tokenizálás, kifejezésszámlálás.</summary>
    public void AddDocument(TDocument document)
    {
        Dictionary<string, int> counts = [];
        int length = 0;
        foreach (string term in _tokenizer(getText(document)))
        {
            counts[term] = counts.GetValueOrDefault(term) + 1;
            length++;
        }

        foreach (string term in counts.Keys)
            _documentFrequency[term] = _documentFrequency.GetValueOrDefault(term) + 1;

        _documents.Add((document, counts, length));
    }

    /// <summary>
    /// A kérdéshez legjobban illő <paramref name="k"/> dokumentum, BM25-pontszám szerint csökkenő sorrendben
    /// (nagyobb = jobb; a 0 pontos, egyetlen kifejezést sem tartalmazó dokumentumok kimaradnak).
    /// </summary>
    public List<(TDocument Document, double Score)> Search(string query, int k = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        if (_documents.Count == 0)
            return [];

        string[] queryTerms = _tokenizer(query).Distinct().ToArray();
        double averageLength = _documents.Average(d => d.Length);

        return _documents
            .Select(d => (d.Document, Score: queryTerms.Sum(term => TermScore(term, d.TermCounts, d.Length, averageLength))))
            .Where(result => result.Score > 0)
            .OrderByDescending(result => result.Score)
            .Take(k)
            .ToList();
    }

    /// <summary>Egy kifejezés súlya (IDF) a teljes gyűjteményben; a ritka kifejezés nagyobb.</summary>
    public double InverseDocumentFrequency(string term)
    {
        int n = _documentFrequency.GetValueOrDefault(term);
        return Math.Log(1 + (_documents.Count - n + 0.5) / (n + 0.5));
    }

    private double TermScore(string term, Dictionary<string, int> termCounts, int length, double averageLength)
    {
        int f = termCounts.GetValueOrDefault(term);
        if (f == 0)
            return 0;
        double lengthNorm = 1 - b + b * length / averageLength;
        return InverseDocumentFrequency(term) * f * (k1 + 1) / (f + k1 * lengthNorm);
    }
}

/// <summary>A BM25 tokenizálói (külön, nem generikus osztályban a GeneratedRegex miatt).</summary>
public static partial class Bm25Tokenizer
{
    /// <summary>
    /// Alapértelmezett tokenizálás: kisbetűsítés, majd betű/szám sorozatok, a belső kötőjellel és aláhúzással
    /// összekötött részekkel együtt. Így az „INC-2023-Q4-011” egyetlen kifejezés marad, ahogy a leckében is.
    /// </summary>
    public static IEnumerable<string> Tokenize(string text) =>
        Token().Matches(text.ToLowerInvariant()).Select(m => m.Value);

    /// <summary>Egyszerű tokenizálás összehasonlításnak: minden nem betű/szám karakternél vág („inc”, „2023”, „q4”, „011”).</summary>
    public static IEnumerable<string> TokenizeSimple(string text) =>
        SimpleToken().Matches(text.ToLowerInvariant()).Select(m => m.Value);

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:[-_][\p{L}\p{N}]+)*")]
    private static partial Regex Token();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex SimpleToken();
}
