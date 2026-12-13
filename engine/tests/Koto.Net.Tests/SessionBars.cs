using Koto.Math;
using Koto.Net.LagComp;
using Koto.Net.Transport;
using Koto.NetPlay.Sandbox;
using Koto.Samples.NetSandbox;

namespace Koto.Net.Tests;

/// <summary>
/// M6's bars on whole sessions: the bandwidth budget under 64 bots, rare corrections, hits that land when they
/// looked like hits, and land that stays hash-equal for 20 minutes under 120 ms and 2% loss.
/// </summary>
public class SessionBars
{
    private static readonly LinkConditions Lossy120 = new(120, 10, 2);

    [Fact]
    public void Sixty_four_bots_stay_within_the_bandwidth_budget_and_nothing_starves()
    {
        var r = TestBed.RunLoadTest(new TestBedOptions { Bots = 64, Drones = 400, Seconds = 20, Link = Lossy120, FireEveryTicks = 60, EditEveryTicks = 600 });
        Assert.True(r.KbpsP95 <= 256, $"p95 {r.KbpsP95} kbit/s");
        Assert.True(r.KbpsMax <= 512, $"peak {r.KbpsMax} kbit/s");
        Assert.True(r.MaxStarvation <= 45, $"starved {r.MaxStarvation} snapshots");
        Assert.Equal(64, r.Bots);
        Assert.Equal(0, r.DesyncedChunks);
        Assert.Equal(0, r.ChunkMismatches);
    }

    [Fact]
    public void A_driving_client_at_80_ms_and_2_percent_loss_is_corrected_less_than_once_a_second()
    {
        var r = TestBed.RunLoadTest(new TestBedOptions { Bots = 4, Seconds = 60, Link = new LinkConditions(80, 10, 2), EditEveryTicks = 0 });
        Assert.True(r.CorrectionsPerSecondMax < 1, $"{r.CorrectionsPerSecondMax}/s");
        Assert.True(r.InputsMissed < 4 * 60, $"{r.InputsMissed} inputs missed");
    }

    [Fact]
    public void Each_correction_traces_to_something_the_client_could_not_predict()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 2, Seconds = 0, Link = Lossy120, EditEveryTicks = 0, GustEveryTicks = 240 });
        bed.Run(2);
        int before = bed.Clients.Sum(c => c.Session.Predictor.Corrections);
        int gustsBefore = bed.Game.Gusts;
        bed.Run(30);
        int corrections = bed.Clients.Sum(c => c.Session.Predictor.Corrections) - before;
        int gusts = bed.Game.Gusts - gustsBefore;
        Assert.True(gusts > 10);
        Assert.InRange(corrections, gusts / 2, gusts + 3);
    }

    [Fact]
    public void Shots_at_moving_targets_land_when_they_looked_like_hits_at_120_ms()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 0, Link = Lossy120, EditEveryTicks = 0 });
        bed.Game.NextSpawn = new Vec3d(200, 0, 200);
        var shooter = bed.AddBot();
        shooter.Bot.Parked = true;
        shooter.Bot.FireEveryTicks = 40;
        bed.Run(1);
        bed.Game.NextSpawn = new Vec3d(200, 0, 230);
        var target = bed.AddBot();
        target.Bot.Circle = true;
        bed.Run(40);
        Assert.True(bed.Game.Shots > 100);
        double compensated = bed.Game.HitsCompensated / (double)bed.Game.Shots;
        double uncompensated = bed.Game.HitsUncompensated / (double)bed.Game.Shots;
        Assert.True(compensated >= 0.95, $"compensated {compensated:P1}");
        Assert.True(uncompensated <= 0.5, $"uncompensated {uncompensated:P1}");
    }

    [Fact]
    public void The_server_never_rewinds_past_its_history_or_far_from_its_own_estimate()
    {
        var h = new HitboxHistory(30);
        // A claim far in the past (a cheat) is pulled to the server's estimate and to the 250 ms of history.
        long t = h.RewindTo(1000, 0.12, 12, 500L << 8, 10, 120);
        Assert.InRange(t / 256.0, 970, 1000);
        Assert.True(t / 256.0 >= 1000 - 7.2 - 12 - 10 - 1e-9);
        // An honest claim near the estimate is used as is.
        long honest = (long)((1000 - 7.2 - 12 + 2) * 256);
        Assert.Equal(honest, h.RewindTo(1000, 0.12, 12, honest, 10, 120));
        // Even a huge measured latency cannot reach past the history.
        Assert.Equal(970L << 8, h.RewindTo(1000, 5.0, 12, 0, 10, 120));
    }

    [Fact]
    public void Two_clients_stay_hash_equal_for_20_minutes_at_120_ms_and_2_percent_loss()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 2, Link = Lossy120, EditEveryTicks = 240, Chunks = 8 });
        for (int minute = 0; minute < 20; minute++)
        {
            bed.Run(60);
        }

        foreach (var c in bed.Clients)
        {
            c.Bot.EditEveryTicks = 0;
        }

        bed.Run(3);
        Assert.True(bed.Server.Stats.Edits > 500, $"{bed.Server.Stats.Edits} edits");
        Assert.Equal(0, bed.DesyncedChunks());
        Assert.Equal(0, bed.Clients.Sum(c => c.Session.Stats.ChunkMismatches));
        Assert.All(bed.Clients, c => Assert.Equal(bed.Server.EditSeq, c.Session.EditSeq));
    }

    [Fact]
    public void A_client_that_rounds_differently_once_is_caught_by_hash_and_fixed_with_one_chunk()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 2, Link = Lossy120, EditEveryTicks = 0 });
        bed.Run(2);
        bed.Clients[1].Land.FaultNextEdit = true;
        bed.Clients[0].Session.RequestEdit(new Land.EditCommand(1, Mm(bed, 0).X, 0, Mm(bed, 0).Z, 4000, 800));
        bed.Run(0.5);
        Assert.NotEqual(0, bed.DesyncedChunks());
        bed.Run(3);
        Assert.Equal(0, bed.DesyncedChunks());
        Assert.True(bed.Clients[1].Session.Stats.ChunkMismatches >= 1);
        Assert.InRange(bed.Server.Stats.ChunkFixes, 1, 4);
        Assert.True(bed.Server.Stats.ChunkFixBytes < 4 * 1100, $"{bed.Server.Stats.ChunkFixBytes} B of fixes");
    }

    [Fact]
    public void Sessions_replay_exactly_from_the_same_seed()
    {
        var o = new TestBedOptions { Bots = 6, Seconds = 10, Link = Lossy120, FireEveryTicks = 90, GustEveryTicks = 300, Seed = 42 };
        var a = TestBed.RunLoadTest(o) with { ServerTickMsP95 = 0 };
        var b = TestBed.RunLoadTest(o) with { ServerTickMsP95 = 0 };
        Assert.Equal(a, b);
    }

    private static (int X, int Z) Mm(TestBed bed, int client)
    {
        var p = bed.Clients[client].Session.Predictor.Current;
        return (p.X, p.Z);
    }
}
