using Koto.Math;
using Koto.World.Streaming;

namespace Koto.World.Tests;

/// <summary>M9 spike bars for streaming: rings, ahead-first priority and the per-frame upload budget.</summary>
public class StreamingBars
{
    private const double FrameDt = 1.0 / 60;

    // Flies a viewer along a gentle S-curve and returns the scheduler, the frames and the worst count of holes ahead.
    private static (StreamScheduler S, List<StreamFrame> Frames, int WorstHolesAhead) Fly(StreamSettings settings, StreamOrder order, double speed, int frames, int warmup = 240)
    {
        var s = new StreamScheduler(settings, order);
        var log = new List<StreamFrame>();
        var worst = 0;
        var p = new Vec3d(0, 0, 0);
        for (var f = 0; f < warmup + frames; f++)
        {
            var moving = f >= warmup;
            var heading = moving ? 0.6 * KMath.Sin((f - warmup) * 0.004) : 0;
            var v = moving ? new Vec3d(KMath.Cos(heading), 0, KMath.Sin(heading)) * speed : new Vec3d(1, 0, 0) * 1e-9;
            p = p.AddScaled(v, moving ? FrameDt : 0);
            var viewer = new StreamViewer(p, v);
            log.Add(s.Step([viewer]));
            if (moving)
            {
                worst = System.Math.Max(worst, s.HolesAround(viewer, 1, aheadOnly: true));
            }
        }

        return (s, log, worst);
    }

    [Fact]
    public void Uploads_never_go_over_the_frame_budget()
    {
        var settings = new StreamSettings(UploadBudget: 4);
        var (_, frames, _) = Fly(settings, StreamOrder.AheadFirst, speed: 120, frames: 1800);
        Assert.All(frames, f => Assert.InRange(f.UploadSpent, 0, settings.UploadBudget));
        Assert.Contains(frames, f => f.UploadSpent == settings.UploadBudget); // the budget is really used
    }

    [Fact]
    public void At_vessel_speed_no_hole_opens_ahead_of_the_viewer()
    {
        // 120 m/s on 64 m chunks: a new chunk border about every half second.
        var (_, _, worst) = Fly(new StreamSettings(), StreamOrder.AheadFirst, speed: 120, frames: 1800);
        Assert.Equal(0, worst);
    }

    [Fact]
    public void Ahead_first_beats_distance_only_when_the_budget_is_tight()
    {
        var tight = new StreamSettings(UploadBudget: 4, MaxReadsInFlight: 6, ReadFrames: 4);
        var (_, _, ahead) = Fly(tight, StreamOrder.AheadFirst, speed: 220, frames: 1800);
        var (_, _, distance) = Fly(tight, StreamOrder.DistanceOnly, speed: 220, frames: 1800);
        Assert.True(ahead < distance, $"ahead-first worst {ahead} holes, distance-only {distance}");
    }

    [Fact]
    public void Too_fast_for_the_budget_shows_up_as_holes_not_as_a_long_frame()
    {
        var tiny = new StreamSettings(UploadBudget: 1, MaxReadsInFlight: 2);
        var (_, frames, worst) = Fly(tiny, StreamOrder.AheadFirst, speed: 600, frames: 900);
        Assert.True(worst > 0);
        Assert.All(frames, f => Assert.InRange(f.UploadSpent, 0, 1));
    }

    [Fact]
    public void Rings_get_coarser_outward_and_nothing_is_kept_past_the_margin()
    {
        var settings = new StreamSettings(FullRings: 1, LodRings: 2);
        var s = new StreamScheduler(settings);
        var still = new StreamViewer(new Vec3d(32, 0, 32), Vec3d.Zero);
        for (var i = 0; i < 400; i++)
        {
            s.Step([still]);
        }

        Assert.Equal(0, s.ResidentLod(new ChunkKey(1, 0)));
        Assert.Equal(1, s.ResidentLod(new ChunkKey(2, -2)));
        Assert.Equal(2, s.ResidentLod(new ChunkKey(-3, 3)));
        Assert.Equal(-1, s.ResidentLod(new ChunkKey(4, 0)));
        Assert.Equal(49, s.Resident.Count());

        // Move far away: everything old goes once it is past the eviction margin.
        var away = new StreamViewer(new Vec3d(64 * 40, 0, 32), Vec3d.Zero);
        for (var i = 0; i < 400; i++)
        {
            s.Step([away]);
        }

        Assert.All(s.Resident, r => Assert.True(r.Key.X > 30));
    }

    [Fact]
    public void Two_viewers_share_one_scheduler_and_the_finest_LOD_wins()
    {
        var settings = new StreamSettings(FullRings: 1, LodRings: 2);
        var s = new StreamScheduler(settings);
        StreamViewer[] viewers = [new(new Vec3d(32, 0, 32), Vec3d.Zero), new(new Vec3d(32 + (64 * 3), 0, 32), Vec3d.Zero)];
        for (var i = 0; i < 600; i++)
        {
            s.Step(viewers);
        }

        Assert.Equal(0, s.ResidentLod(new ChunkKey(3, 0))); // ring 3 of the first viewer, ring 0 of the second
        Assert.Equal(0, s.ResidentLod(new ChunkKey(0, 0)));
    }

    [Fact]
    public void The_same_flight_gives_the_same_schedule()
    {
        var a = Fly(new StreamSettings(), StreamOrder.AheadFirst, 150, 600).Frames;
        var b = Fly(new StreamSettings(), StreamOrder.AheadFirst, 150, 600).Frames;
        Assert.Equal(a, b);
    }
}
