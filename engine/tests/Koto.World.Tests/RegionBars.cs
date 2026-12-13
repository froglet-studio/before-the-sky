using Koto.Math;
using Koto.World.Regions;

namespace Koto.World.Tests;

/// <summary>M9 spike bars for server regions: ghosts near borders, seamless ownership handoff, one referee per interaction.</summary>
public class RegionBars
{
    private static readonly RegionGrid Grid = new(Size: 1000, GhostMargin: 100, Hysteresis: 10);

    // A deterministic body step: integrate at 120 Hz with a slow turn, so the path curves and wanders across borders.
    private static BodyState Step(BodyState b, long tick)
    {
        const double dt = 1.0 / 120;
        var turn = 0.25 * KMath.Sin(tick * 0.002) * dt;
        var v = new Vec3d((b.Velocity.X * KMath.Cos(turn)) - (b.Velocity.Z * KMath.Sin(turn)), b.Velocity.Y, (b.Velocity.X * KMath.Sin(turn)) + (b.Velocity.Z * KMath.Cos(turn)));
        return b with { Position = b.Position.AddScaled(v, dt), Velocity = v };
    }

    private static readonly BodyState[] Bodies =
    [
        new(1, new Vec3d(900, 0, 500), new Vec3d(80, 0, 0)), // east across one border
        new(2, new Vec3d(950, 0, 960), new Vec3d(60, 0, 60)), // diagonally through a four-region corner
        new(3, new Vec3d(1500, 0, 1005), new Vec3d(0, 0, -1)), // creeping along a border: hysteresis keeps it put
    ];

    private static Dictionary<(long, int), BodyState> Reference(int ticks)
    {
        var refs = new Dictionary<(long, int), BodyState>();
        foreach (var b0 in Bodies)
        {
            var b = b0;
            for (var t = 1L; t <= ticks; t++)
            {
                b = Step(b, t);
                refs[(t, b.Id)] = b;
            }
        }

        return refs;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(30)]
    public void Bodies_cross_borders_with_one_owner_every_tick_and_the_same_path_as_one_server(int latencyTicks)
    {
        const int ticks = 120 * 30;
        var reference = Reference(ticks);
        var cluster = new RegionCluster(Grid, latencyTicks, Step);
        foreach (var b in Bodies)
        {
            cluster.Spawn(b);
        }

        var seen = 0;
        cluster.Ticked = (t, state, owners) =>
        {
            Assert.Single(owners);
            Assert.Equal(reference[(t, state.Id)], state); // bit for bit
            seen++;
        };
        for (var t = 0; t < ticks; t++)
        {
            cluster.Step();
        }

        Assert.Equal(ticks * Bodies.Length, seen);
        Assert.True(cluster.Handoffs >= 3, $"only {cluster.Handoffs} handoffs");
        Assert.Equal(0, cluster.Corrections);
        Assert.Equal(new RegionId(1, 1), cluster.OwnerOf(3)); // started 5 m past the border, never 10 m past it
    }

    [Fact]
    public void A_new_owner_that_drifted_is_corrected_to_the_old_owners_word()
    {
        var cluster = new RegionCluster(Grid, 5, Step)
        {
            WarmFault = (_, _, b) => b with { Position = b.Position + new Vec3d(1e-9, 0, 0) },
        };
        cluster.Spawn(Bodies[0]);
        for (var t = 0; t < 120 * 5; t++)
        {
            cluster.Step();
        }

        Assert.Equal(1, cluster.Handoffs);
        Assert.Equal(1, cluster.Corrections);
    }

    [Fact]
    public void Neighbours_hold_ghosts_only_near_the_border()
    {
        Assert.Equal([new RegionId(0, 0)], Grid.Interested(new Vec3d(500, 0, 500)));
        Assert.Equal([new RegionId(0, 0), new RegionId(1, 0)], Grid.Interested(new Vec3d(950, 0, 500)));
        Assert.Equal(4, Grid.Interested(new Vec3d(990, 0, 990)).Count);

        var cluster = new RegionCluster(Grid, 2, (b, _) => b);
        cluster.Spawn(new BodyState(7, new Vec3d(950, 0, 500), Vec3d.Zero));
        for (var t = 0; t < 5; t++)
        {
            cluster.Step();
        }

        Assert.Equal(new RegionId(0, 0), cluster.OwnerOf(7));
        Assert.Equal([new RegionId(1, 0)], cluster.GhostsOf(7));
    }

    [Fact]
    public void A_fight_on_the_border_has_one_referee_whoever_asks()
    {
        var a = Grid.At(new Vec3d(995, 0, 500));
        var b = Grid.At(new Vec3d(1005, 0, 500));
        Assert.NotEqual(a, b);
        Assert.Equal(RegionGrid.Referee(a, b), RegionGrid.Referee(b, a));
        Assert.Equal(a, RegionGrid.Referee(b, a));
    }
}
