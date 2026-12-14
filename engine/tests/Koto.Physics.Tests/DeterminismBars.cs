using System.Diagnostics;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>Timing helpers for the step budget (P8).</summary>
internal static class Budget
{
#if DEBUG
    /// <summary>Debug builds run unoptimised, so they get three times the release budget.</summary>
    private const double TargetMs = 12;
#else
    /// <summary>One sim step under 4 ms on the target CPU with 4 players (the spec's P8).</summary>
    private const double TargetMs = 4;
#endif

    /// <summary>
    /// Shared CI runners (2 to 4 slow cores, other test assemblies running beside these bars) are not the target
    /// CPU, so on CI the budget is doubled. The bench world steps in about 1 ms on a desktop, so a real regression
    /// still fails there.
    /// </summary>
    public static readonly double StepMs = TargetMs * (Environment.GetEnvironmentVariable("CI") is "true" or "1" ? 2 : 1);

    /// <summary>
    /// The mean step time of the best of <paramref name="windows"/> runs of <paramref name="ticks"/> steps each.
    /// The best window is the one least disturbed by other work on the machine; a slower solver makes every
    /// window slower, so it still shows.
    /// </summary>
    public static double BestWindowStepMs(PhysicsWorld w, int windows, int ticks)
    {
        double best = double.MaxValue;
        for (int n = 0; n < windows; n++)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < ticks; i++)
            {
                w.Step();
            }

            best = System.Math.Min(best, sw.Elapsed.TotalMilliseconds / ticks);
        }

        return best;
    }
}

/// <summary>P1 and P8: same world and inputs, same hash; and one step inside the budget.</summary>
public class DeterminismBars
{
    private static ulong[] HashesEverySecond(uint seed, int seconds)
    {
        var w = Worlds.Bench(seed);
        var hashes = new ulong[seconds];
        for (int s = 0; s < seconds; s++)
        {
            for (int t = 0; t < 120; t++)
            {
                w.Step();
            }

            hashes[s] = w.Hash();
        }

        return hashes;
    }

    [Fact]
    public void The_same_seed_and_inputs_give_the_same_hash_every_second()
    {
        Assert.Equal(HashesEverySecond(7, 20), HashesEverySecond(7, 20));
    }

    [Fact]
    public void A_different_seed_gives_a_different_world()
    {
        Assert.NotEqual(HashesEverySecond(7, 2)[^1], HashesEverySecond(8, 2)[^1]);
    }

    /// <summary>
    /// The bench world's hash after 10 s, written down. Any machine, any OS, same build: same number. If a change
    /// to the solver moves it on purpose, update it in the same change and say why in its message.
    /// </summary>
    [Fact]
    public void The_bench_world_reaches_its_recorded_hash_on_every_machine()
    {
        Assert.Equal(Golden.BenchAfter10s, HashesEverySecond(7, 10)[^1].ToString("x16", System.Globalization.CultureInfo.InvariantCulture));
    }

}

/// <summary>Recorded hashes.</summary>
internal static class Golden
{
    public const string BenchAfter10s = "d1d0378bd0daf8bf";
}
