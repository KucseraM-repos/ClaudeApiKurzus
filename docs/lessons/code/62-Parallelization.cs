using System.Diagnostics;

namespace ClaudeApiKurzus.Workflows;

/// <summary>Egy párhuzamos ág eredménye.</summary>
/// <param name="Branch">Az ág azonosítója (pl. az anyagtípus).</param>
/// <param name="Result">Az ág kimenete.</param>
/// <param name="Elapsed">Az ág saját futási ideje.</param>
public sealed record BranchResult<TBranch, TResult>(TBranch Branch, TResult Result, TimeSpan Elapsed);

/// <summary>A párhuzamos lépés eredménye.</summary>
/// <param name="Branches">Az ágak eredményei, a bemeneti sorrendben (nem a befejezés sorrendjében).</param>
/// <param name="WallClock">A teljes lépés ideje. Az ágak idejének összegével összevetve látszik, mennyit hozott a párhuzamosság.</param>
public sealed record ParallelResult<TBranch, TResult>(IReadOnlyList<BranchResult<TBranch, TResult>> Branches, TimeSpan WallClock)
{
    /// <summary>Ennyi ideig tartott volna, ha az ágak egymás után futnak.</summary>
    public TimeSpan SequentialTime => TimeSpan.FromTicks(Branches.Sum(b => b.Elapsed.Ticks));
}

/// <summary>
/// Parallelization workflow (62. lecke): egy feladatot egymástól független részfeladatokra bont, ezeket egyszerre futtatja,
/// az eredményeket pedig egy összegző lépés kapja meg. Az ágak nem kell, hogy egyformák legyenek: mindegyiknek lehet saját
/// promptja, eszközei vagy szempontjai. Az összegzés a hívó dolga, mert az többnyire egy újabb, feladatspecifikus modellhívás.
/// </summary>
public static class Parallelization
{
    /// <param name="branches">Az ágak azonosítói; ágenként egy hívás indul.</param>
    /// <param name="run">Egy ág futtatása.</param>
    /// <param name="maxConcurrency">Egyszerre legfeljebb ennyi ág fut (a sebességkorlát, rate limit miatt).</param>
    public static async Task<ParallelResult<TBranch, TResult>> RunAsync<TBranch, TResult>(
        IReadOnlyList<TBranch> branches,
        Func<TBranch, Task<TResult>> run,
        int maxConcurrency = 8)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1);

        using SemaphoreSlim throttle = new(maxConcurrency, maxConcurrency);
        Stopwatch wallClock = Stopwatch.StartNew();

        // A Task.WhenAll a bemeneti sorrendben adja vissza az eredményeket; ha egy ág hibát dob, az egész lépés hibát dob.
        BranchResult<TBranch, TResult>[] results = await Task.WhenAll(branches.Select(async branch =>
        {
            await throttle.WaitAsync();
            try
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                TResult result = await run(branch);
                return new BranchResult<TBranch, TResult>(branch, result, stopwatch.Elapsed);
            }
            finally
            {
                throttle.Release();
            }
        }));

        return new ParallelResult<TBranch, TResult>(results, wallClock.Elapsed);
    }
}
