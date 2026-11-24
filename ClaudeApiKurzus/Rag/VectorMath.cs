namespace ClaudeApiKurzus.Rag;

/// <summary>Vektorműveletek az embeddingekhez (34. leckétől).</summary>
public static class VectorMath
{
    /// <summary>A vektor hossza (L2-norma). Ha 1, a skaláris szorzat egyenlő a koszinusz-hasonlósággal.</summary>
    public static double Norm(ReadOnlySpan<float> vector) => Math.Sqrt(Dot(vector, vector));

    /// <summary>Skaláris szorzat.</summary>
    /// <exception cref="ArgumentException">Ha a két vektor hossza eltér (pl. más output_dimension).</exception>
    public static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException($"A vektorok hossza eltér: {a.Length} és {b.Length}.");

        double sum = 0;
        for (int i = 0; i < a.Length; i++)
            sum += (double)a[i] * b[i];
        return sum;
    }

    /// <summary>Koszinusz-hasonlóság: 1 = azonos irány (azonos jelentés), 0 = független, −1 = ellentétes.</summary>
    public static double CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b) =>
        Dot(a, b) / (Norm(a) * Norm(b));
}
