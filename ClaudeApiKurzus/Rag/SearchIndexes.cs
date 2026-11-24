namespace ClaudeApiKurzus.Rag;

/// <summary>
/// Közös keresőindex-felület (38. lecke, a Python <c>SearchIndex</c> protokollja). A <see cref="Retriever{TDocument}"/>
/// ezen keresztül kezeli a szemantikus és a lexikális indexet, és bármilyen újat (pl. gráf alapú keresést).
/// Aszinkron, mert a szemantikus index hozzáadáskor és kereséskor is külső embedding-szolgáltatást hív.
/// </summary>
public interface ISearchIndex<TDocument>
{
    /// <summary>Rövid név a kiíráshoz (pl. „Szemantikus”, „BM25”).</summary>
    string Name { get; }

    /// <summary>Dokumentumok hozzáadása; kötegben, hogy a külső szolgáltatás kevesebb kérést kapjon.</summary>
    Task AddDocumentsAsync(IReadOnlyList<TDocument> documents, CancellationToken cancellationToken = default);

    /// <summary>
    /// A legjobb <paramref name="k"/> találat, a legjobb elöl. A pontszám indexenként más skálán van (koszinusz-hasonlóság,
    /// BM25-pontszám), egymással nem összemérhető; az összefésülés ezért csak a sorrendet használja.
    /// </summary>
    Task<List<(TDocument Document, double Score)>> SearchAsync(string query, int k, CancellationToken cancellationToken = default);
}

/// <summary>Szemantikus index: VoyageAI-embedding + <see cref="VectorIndex{TDocument}"/>; a pontszám a koszinusz-hasonlóság.</summary>
public sealed class SemanticSearchIndex<TDocument>(VoyageEmbeddingClient voyage, Func<TDocument, string> getText) : ISearchIndex<TDocument>
{
    private readonly VectorIndex<TDocument> _vectors = new();

    public string Name => "Szemantikus";

    public async Task AddDocumentsAsync(IReadOnlyList<TDocument> documents, CancellationToken cancellationToken = default)
    {
        float[][] embeddings = await voyage.EmbedAsync(documents.Select(getText).ToList(), inputType: "document", cancellationToken: cancellationToken);
        for (int i = 0; i < documents.Count; i++)
            _vectors.AddVector(embeddings[i], documents[i]);
    }

    public async Task<List<(TDocument Document, double Score)>> SearchAsync(string query, int k, CancellationToken cancellationToken = default)
    {
        float[] queryEmbedding = (await voyage.EmbedAsync([query], inputType: "query", cancellationToken: cancellationToken))[0];
        // A VectorIndex távolságot ad (kisebb a jobb); a közös felületen a nagyobb a jobb, ezért hasonlóság lesz belőle.
        return _vectors.Search(queryEmbedding, k).Select(r => (r.Document, 1 - r.Distance)).ToList();
    }
}

/// <summary>Lexikális index: <see cref="Bm25Index{TDocument}"/>; a pontszám a BM25-pontszám.</summary>
public sealed class LexicalSearchIndex<TDocument>(Func<TDocument, string> getText, Func<string, IEnumerable<string>>? tokenizer = null)
    : ISearchIndex<TDocument>
{
    private readonly Bm25Index<TDocument> _bm25 = new(getText, tokenizer);

    public string Name => "BM25";

    public Task AddDocumentsAsync(IReadOnlyList<TDocument> documents, CancellationToken cancellationToken = default)
    {
        foreach (TDocument document in documents)
            _bm25.AddDocument(document);
        return Task.CompletedTask;
    }

    public Task<List<(TDocument Document, double Score)>> SearchAsync(string query, int k, CancellationToken cancellationToken = default) =>
        Task.FromResult(_bm25.Search(query, k));
}
