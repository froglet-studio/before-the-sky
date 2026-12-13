using System.Diagnostics;
using Koto.Math;

namespace Koto.Physics.Tests;

/// <summary>Timing bars run alone, after the others, so other bars don't share their cores.</summary>
[CollectionDefinition(nameof(BudgetBars), DisableParallelization = true)]
public class BudgetCollection;

/// <summary>P6 and P8: the step budget with land edits and with the bench world.</summary>
[Collection(nameof(BudgetBars))]
public class BudgetBars
{
    [Fact]
    public void One_step_of_the_bench_world_with_4_players_and_24_foes_is_under_the_budget()
    {
        var w = Worlds.Bench(7);
        for (int i = 0; i < 120; i++)
        {
            w.Step();
        }

        double ms = Budget.BestWindowStepMs(w, 5, 120);
        Assert.True(ms < Budget.StepMs, $"best 1 s window {ms:F2} ms a step, budget {Budget.StepMs} ms");
    }

    [Fact]
    public void Dig_and_fill_twenty_times_a_minute_with_24_foes_stays_under_the_step_budget()
    {
        var w = Worlds.Bench(3);
        for (int i = 0; i < 120; i++)
        {
            w.Step();
        }

        // one minute: a 10 m trench dug, then filled, every 3 s: 20 digs and 20 fills a minute
        var windows = new List<double>();
        var sw = Stopwatch.StartNew();
        for (int t = 0; t < 120 * 60; t++)
        {
            if (t % 360 == 0 && t > 0)
            {
                windows.Add(sw.Elapsed.TotalMilliseconds / 360);
                sw.Restart();
            }

            if (t % 360 == 0)
            {
                w.Edit(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(0, -0.5, -30), new Vec3d(5, 1.5, 1)));
            }
            else if (t % 360 == 180)
            {
                w.Edit(new LandEdit(LandOp.Fill, LandForm.Box, new Vec3d(0, -1, -30), new Vec3d(5, 1, 1), 1));
            }

            w.Step();
        }

        windows.Add(sw.Elapsed.TotalMilliseconds / 360);
        windows.Sort();
        double meanMs = windows[windows.Count / 2];
        Assert.Equal(20, w.Land!.Log.Count(e => e.Center.Z == -30 && e.Op == LandOp.Dig));
        Assert.Equal(20, w.Land.Log.Count(e => e.Center.Z == -30 && e.Op == LandOp.Fill));
        Assert.True(meanMs < Budget.StepMs, $"median 3 s window {meanMs:F2} ms, budget {Budget.StepMs} ms");
    }
}
