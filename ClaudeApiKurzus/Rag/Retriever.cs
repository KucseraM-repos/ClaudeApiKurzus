namespace ClaudeApiKurzus.Rag;

/// <summary>Egy összefésült találat: a dokumentum, az RRF-pontszám és a helyezése indexenként (null = nem volt a találatok közt).</summary>
public sealed record RetrievalResult<TDocument>(TDocument Document, double Score, IReadOnlyList<int?> Ranks);

/// <summary>
/// Több keresőindex koordinátora (38. lecke, a Python <c>Retriever</c> osztálya): a kérdést minden indexnek elküldi,
/// és a találati listákat reciprok rangfúzióval (RRF) fésüli össze.
/// </summary>
public sealed class Retriever<TDocument> where TDocument : notnull
{
    private readonly ISearchIndex<TDocument>[] _indexes;

    /// <exception cref="ArgumentException">Ha nincs egyetlen index sem.</exception>
    public Retriever(params ISearchIndex<TDocument>[] indexes)
    {
        if (indexes.Length == 0)
            throw new ArgumentException("Legalább egy index kell.", nameof(indexes));
        _indexes = indexes;
    }

    /// <summary>Az indexek neve, a <see cref="RetrievalResult{TDocument}.Ranks"/> sorrendjében.</summary>
    public IReadOnlyList<string> IndexNames => _indexes.Select(i => i.Name).ToList();

    /// <summary>Minden dokumentum minden indexbe.</summary>
    public async Task AddDocumentsAsync(IReadOnlyList<TDocument> documents, CancellationToken cancellationToken = default)
    {
        foreach (ISearchIndex<TDocument> index in _indexes)
            await index.AddDocumentsAsync(documents, cancellationToken);
    }

    /// <summary>
    /// Keresés minden indexben (párhuzamosan), majd RRF-összefésülés.
    /// </summary>
    /// <param name="k">Ennyi összefésült találat kell.</param>
    /// <param name="kRrf">Az RRF állandója: nagyobb érték kiegyenlítettebb, kisebb az első helyeket jobban jutalmazza (szokásos: 60).</param>
    /// <param name="candidatesPerIndex">Ennyi találatot kérünk indexenként; alapból <paramref name="k"/>, ahogy a leckében.</param>
    public async Task<List<RetrievalResult<TDocument>>> SearchAsync(
        string query, int k = 1, int kRrf = 60, int? candidatesPerIndex = null, CancellationToken cancellationToken = default)
    {
        int candidates = candidatesPerIndex ?? k;
        List<(TDocument Document, double Score)>[] rankings = await Task.WhenAll(
            _indexes.Select(index => index.SearchAsync(query, candidates, cancellationToken)));

        return ReciprocalRankFusion.Fuse(rankings.Select(r => r.Select(x => x.Document).ToList()).ToList(), kRrf)
            .Take(k)
            .ToList();
    }
}

/// <summary>Reciprok rangfúzió: RRF(d) = Σ 1 / (k + rangᵢ(d)), ahol a rang 1-től számoz.</summary>
public static class ReciprocalRankFusion
{
    /// <summary>
    /// Több rangsor összefésülése. Csak a sorrend számít, a pontszámok nem, ezért eltérő skálájú keresők is
    /// összefésülhetők. Egyenlő pontszámnál az első rangsorban előrébb álló dokumentum nyer.
    /// </summary>
    public static List<RetrievalResult<TDocument>> Fuse<TDocument>(IReadOnlyList<IReadOnlyList<TDocument>> rankings, int k = 60)
        where TDocument : notnull
    {
        Dictionary<TDocument, int?[]> ranks = [];
        List<TDocument> firstSeen = [];

        for (int list = 0; list < rankings.Count; list++)
        {
            for (int position = 0; position < rankings[list].Count; position++)
            {
                TDocument document = rankings[list][position];
                if (!ranks.TryGetValue(document, out int?[]? documentRanks))
                {
                    ranks[document] = documentRanks = new int?[rankings.Count];
                    firstSeen.Add(document);
                }
                documentRanks[list] ??= position + 1;
            }
        }

        return firstSeen
            .Select((document, order) => (Result: new RetrievalResult<TDocument>(
                document,
                ranks[document].Where(rank => rank is not null).Sum(rank => 1.0 / (k + rank!.Value)),
                ranks[document]), Order: order))
            .OrderByDescending(x => x.Result.Score)
            .ThenBy(x => x.Order)
            .Select(x => x.Result)
            .ToList();
    }
}
