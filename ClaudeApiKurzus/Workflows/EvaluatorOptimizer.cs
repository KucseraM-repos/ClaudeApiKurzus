namespace ClaudeApiKurzus.Workflows;

/// <summary>A bíráló döntése egy kimenetről.</summary>
/// <param name="Accepted">Igaz, ha a kimenet minden szempontnak megfelel.</param>
/// <param name="Issues">A talált hibák; ez megy vissza visszajelzésként a producernek.</param>
public sealed record Verdict(bool Accepted, IReadOnlyList<string> Issues);

/// <summary>Egy kör: a producer kimenete és a bíráló döntése róla.</summary>
public sealed record Attempt<T>(int Round, T Output, Verdict Verdict);

/// <summary>A teljes ciklus eredménye.</summary>
/// <param name="Output">Az utolsó kimenet: elfogadott, vagy a körök elfogyásakor az utolsó próbálkozás.</param>
/// <param name="Accepted">Igaz, ha a bíráló elfogadta az utolsó kimenetet.</param>
/// <param name="Attempts">Az összes kör, sorrendben.</param>
public sealed record OptimizationResult<T>(T Output, bool Accepted, IReadOnlyList<Attempt<T>> Attempts);

/// <summary>
/// Evaluator-optimizer workflow (61. lecke): a producer elkészíti a kimenetet, a bíráló értékeli, és ha nem fogadja el,
/// a hibák visszakerülnek a producerhez. A ciklus addig fut, amíg a bíráló el nem fogadja a kimenetet, vagy el nem fogynak a körök.
/// A minta nem tud semmit a Claude-ról: a producer és a bíráló bármi lehet (modellhívás, kódos ellenőrzés vagy a kettő együtt).
/// </summary>
public static class EvaluatorOptimizer
{
    /// <param name="produce">
    /// A producer. Az első körben <c>null</c>-t kap, utána az előző kört (kimenet + a bíráló hibalistája), ebből javít.
    /// </param>
    /// <param name="evaluate">A bíráló: a kimenetből döntést készít.</param>
    /// <param name="maxRounds">Legfeljebb ennyi kör; ez a ciklus költségének felső korlátja.</param>
    /// <param name="onAttempt">Opcionális visszahívás minden kör után (naplózáshoz).</param>
    public static async Task<OptimizationResult<T>> RunAsync<T>(
        Func<Attempt<T>?, Task<T>> produce,
        Func<T, Task<Verdict>> evaluate,
        int maxRounds = 4,
        Action<Attempt<T>>? onAttempt = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRounds, 1);

        List<Attempt<T>> attempts = [];
        Attempt<T>? previous = null;
        for (int round = 1; round <= maxRounds; round++)
        {
            T output = await produce(previous);
            Verdict verdict = await evaluate(output);
            previous = new Attempt<T>(round, output, verdict);
            attempts.Add(previous);
            onAttempt?.Invoke(previous);

            if (verdict.Accepted)
                break;
        }

        return new OptimizationResult<T>(previous!.Output, previous.Verdict.Accepted, attempts);
    }
}
