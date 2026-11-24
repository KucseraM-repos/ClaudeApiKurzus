namespace ClaudeApiKurzus.Rag;

/// <summary>
/// Egyszerű, memóriabeli vektortár (36. lecke, a Python-lecke <c>VectorIndex</c> osztálya). Minden vektor mellé
/// eltároljuk a hozzá tartozó dokumentumot is, mert kereséskor a szöveg kell, nem a számok.
/// A keresés teljes összehasonlítás (minden vektorral), ami néhány ezer darabig bőven elég; ennél nagyobb méretnél
/// közelítő indexet használó vektoradatbázis kell (pl. pgvector, Qdrant).
/// </summary>
/// <typeparam name="TDocument">A vektorhoz tartozó adat (pl. a darab szövege és forrása).</typeparam>
public sealed class VectorIndex<TDocument>
{
    private readonly List<(float[] Vector, TDocument Document)> _items = [];

    /// <summary>A tárolt vektorok száma.</summary>
    public int Count => _items.Count;

    /// <summary>Egy vektor és a hozzá tartozó dokumentum hozzáadása.</summary>
    /// <exception cref="ArgumentException">Ha a vektor dimenziója eltér a már tároltakétól.</exception>
    public void AddVector(float[] vector, TDocument document)
    {
        if (_items.Count > 0 && _items[0].Vector.Length != vector.Length)
            throw new ArgumentException($"A vektor {vector.Length} dimenziós, a tárban lévők {_items[0].Vector.Length} dimenziósak.", nameof(vector));
        _items.Add((vector, document));
    }

    /// <summary>
    /// A kérdésvektorhoz legközelebbi <paramref name="k"/> dokumentum, koszinusz-távolság szerint növekvő sorrendben
    /// (0 = azonos irány; a lecke is távolságot ír ki).
    /// </summary>
    public List<(TDocument Document, double Distance)> Search(float[] query, int k = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        return _items
            .Select(item => (item.Document, Distance: VectorMath.CosineDistance(query, item.Vector)))
            .OrderBy(result => result.Distance)
            .Take(k)
            .ToList();
    }
}
