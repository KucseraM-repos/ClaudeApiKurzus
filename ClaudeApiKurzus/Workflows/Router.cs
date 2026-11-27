namespace ClaudeApiKurzus.Workflows;

/// <summary>Egy útválasztás eredménye.</summary>
/// <param name="Category">A kategória, amelynek az ága lefutott.</param>
/// <param name="RawCategory">Amit az osztályozó visszaadott; eltér a <paramref name="Category"/>-tól, ha a tartalék ág futott.</param>
/// <param name="UsedFallback">Igaz, ha az osztályozó ismeretlen kategóriát adott, és a tartalék ág futott le.</param>
/// <param name="Output">A kiválasztott ág kimenete.</param>
public sealed record RoutedResult<TOutput>(string Category, string RawCategory, bool UsedFallback, TOutput Output);

/// <summary>
/// Routing workflow (64. lecke): az osztályozó kategóriába sorolja a bemenetet, és a bemenet pontosan egy, arra a
/// kategóriára specializált ágba kerül (nem mindegyikbe, mint a 62. lecke párhuzamosításánál). Az ágak bármik lehetnek:
/// más prompt, más eszközök, más modell, akár egy teljes lánc vagy ciklus.
/// </summary>
/// <param name="classify">Az osztályozó; többnyire egy olcsó modellhívás, de lehet kódos szabály is.</param>
/// <param name="routes">Kategória → ág. A kategórianevek kis- és nagybetűre nem érzékenyek.</param>
/// <param name="fallback">
/// Ha az osztályozó olyan kategóriát ad, amelyhez nincs ág, ez az ág fut. <c>null</c> esetén kivétel keletkezik.
/// </param>
public sealed class Router<TInput, TOutput>(
    Func<TInput, Task<string>> classify,
    IReadOnlyDictionary<string, Func<TInput, Task<TOutput>>> routes,
    string? fallback = null)
{
    private readonly Dictionary<string, Func<TInput, Task<TOutput>>> _routes =
        new(routes, StringComparer.OrdinalIgnoreCase);

    /// <summary>Az ismert kategóriák; ezeket érdemes az osztályozó promptjába (vagy enum-sémájába) tenni.</summary>
    public IReadOnlyCollection<string> Categories => _routes.Keys;

    /// <summary>Osztályoz, majd lefuttatja a kategória ágát.</summary>
    public async Task<RoutedResult<TOutput>> RouteAsync(TInput input)
    {
        string raw = (await classify(input)).Trim();
        if (_routes.TryGetValue(raw, out Func<TInput, Task<TOutput>>? handler))
        {
            // A kategória a szótár saját kulcsa legyen, ne az osztályozó írásmódja.
            string category = _routes.Keys.First(k => _routes.Comparer.Equals(k, raw));
            return new RoutedResult<TOutput>(category, raw, false, await handler(input));
        }

        if (fallback is null || !_routes.TryGetValue(fallback, out handler))
            throw new InvalidOperationException($"Ismeretlen kategória: „{raw}”, és nincs tartalék ág.");

        return new RoutedResult<TOutput>(fallback, raw, true, await handler(input));
    }
}
