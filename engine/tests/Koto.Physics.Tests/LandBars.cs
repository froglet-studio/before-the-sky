using System.Diagnostics;
using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P6: land you add to and take from, in chunks, that the physics reads as the renderer would draw it.</summary>
public class LandBars
{
    [Fact]
    public void Digging_a_trench_lowers_the_ground_and_a_crate_falls_in()
    {
        var w = Worlds.WithFlatLand();
        var crate = w.AddBody(Shape.Box(new Vec3d(0.4, 0.4, 0.4)), new Vec3d(0, 0.4, 0), Worlds.Wood);
        Worlds.Run(w, 1);
        w.Edit(new LandEdit(LandOp.Dig, LandForm.Box, Vec3d.Zero, new Vec3d(2, 1.5, 5)));
        Worlds.Run(w, 2);
        Assert.Equal(-1.5, w.Land!.Surface(0, 0), 9);
        Assert.InRange(crate.Position.Y, -1.5 + 0.39, -1.5 + 0.41);
    }

    [Fact]
    public void Raising_makes_a_ramp_and_filling_closes_a_trench()
    {
        var land = Worlds.FlatLand();
        land.Apply(new LandEdit(LandOp.Raise, LandForm.Ellipsoid, new Vec3d(10, 0, 0), new Vec3d(4, 1, 4), 3));
        Assert.Equal(2, land.Surface(10.5, 0.5), 1);
        Assert.Equal(3, land.TopMaterial(42, 32));
        land.Apply(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(-10, 0, 0), new Vec3d(2, 2, 2)));
        Assert.Equal(-2, land.Surface(-10, 0), 9);
        land.Apply(new LandEdit(LandOp.Fill, LandForm.Box, new Vec3d(-10, -1, 0), new Vec3d(2, 1, 2), 1));
        Assert.Equal(0, land.Surface(-10, 0), 9);
    }

    [Fact]
    public void Column_edits_cut_and_lay_exact_volumes_and_leave_a_void_a_game_shape_can_make()
    {
        // a game's own shapes (a ramp along a heading, a tunnel's arch) edit one column at a time
        var land = Worlds.FlatLand();
        (int ix, int iz) = land.ColumnAt(0.5, 0.5);
        double area = land.Cell * land.Cell, top = land.ColumnTop(ix, iz), v0 = land.ColumnVolume(ix, iz);
        land.ClearDirty();

        // a tunnel under the surface: what it took, a void, a chunk to redraw, a new hash
        ulong h0 = land.Hash();
        double cut = land.CutColumn(ix, iz, top - 3, top - 1);
        Assert.Equal(2 * area, cut, 9);
        Assert.Equal(1, land.VoidCount(ix, iz));
        Assert.Equal(top, land.ColumnTop(ix, iz), 9);
        Assert.Equal(1, land.DirtyCount);
        Assert.NotEqual(h0, land.Hash());

        // laying over it fills the void and adds on top; the volumes balance to the last bit of rounding
        double laid = land.LayColumn(ix, iz, top - 3, top + 1, 2);
        Assert.Equal(3 * area, laid, 9);
        Assert.Equal(0, land.VoidCount(ix, iz));
        Assert.Equal(top + 1, land.ColumnTop(ix, iz), 9);
        Assert.Equal(v0 - cut + laid, land.ColumnVolume(ix, iz), 9);

        // nothing below the bedrock, and nothing cut from empty air
        Assert.Equal(0, land.CutColumn(ix, iz, top + 5, top + 9), 12);
        land.CutColumn(ix, iz, land.Bedrock - 50, top + 9);
        Assert.Equal(land.Bedrock, land.ColumnTop(ix, iz), 9);
    }

    [Fact]
    public void Digging_under_the_surface_makes_a_tunnel_a_ball_can_roll_through()
    {
        var w = Worlds.WithFlatLand();
        w.Edit(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(0, -4, 0), new Vec3d(20, 1, 1)));
        w.Step();
        var land = w.Land!;
        var (cx, cz) = land.ColumnAt(0, 0);
        Assert.Equal(1, land.VoidCount(cx, cz));
        Assert.Equal(0, land.Surface(0, 0), 9);

        // a ball put in the tunnel rests on its floor, under the roof
        var ball = w.AddBody(Shape.Sphere(0.4), new Vec3d(0, -4.4, 0), Worlds.Rock);
        ball.Velocity = new Vec3d(3, 0, 0);
        Worlds.Run(w, 2);
        Assert.InRange(ball.Position.Y, -5 + 0.39, -5 + 0.41);
        Assert.True(ball.Position.X > 2, "it should roll along the tunnel");
    }

    [Fact]
    public void A_column_keeps_at_most_four_voids()
    {
        var land = Worlds.FlatLand();
        for (int i = 0; i < 8; i++)
        {
            land.Apply(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(0.5, -1 - (2 * i), 0.5), new Vec3d(0.4, 0.5, 0.4)));
        }

        var (cx, cz) = land.ColumnAt(0.5, 0.5);
        Assert.Equal(Land.MaxVoids, land.VoidCount(cx, cz));
        Assert.True(land.SpanCount(cx, cz) <= Land.MaxSpans);
    }

    [Fact]
    public void An_edit_dirties_only_the_chunks_it_touches_and_changes_only_their_hashes()
    {
        var land = new Land(128, 128, 1, 0, 0, -20, (20, 1));
        var before = new ulong[4, 4];
        for (int z = 0; z < 4; z++)
        {
            for (int x = 0; x < 4; x++)
            {
                before[x, z] = land.ChunkHash(x, z);
            }
        }

        land.ClearDirty();
        land.Apply(new LandEdit(LandOp.Dig, LandForm.Ellipsoid, new Vec3d(40, 0, 40), new Vec3d(3, 1, 3)));
        Assert.Equal(1, land.DirtyCount);
        Assert.True(land.IsDirty(1, 1));
        for (int z = 0; z < 4; z++)
        {
            for (int x = 0; x < 4; x++)
            {
                Assert.Equal(x == 1 && z == 1, land.ChunkHash(x, z) != before[x, z]);
            }
        }
    }

    [Fact]
    public void Replaying_the_edit_log_on_fresh_land_gives_the_same_land()
    {
        var a = Worlds.FlatLand();
        uint s = 9;
        for (int i = 0; i < 50; i++)
        {
            var op = (LandOp)(int)(Koto.Sim.Mulberry32.Next(ref s) * 3);
            var form = (LandForm)(int)(Koto.Sim.Mulberry32.Next(ref s) * 2);
            var c = new Vec3d((Koto.Sim.Mulberry32.Next(ref s) * 50) - 25, (Koto.Sim.Mulberry32.Next(ref s) * 6) - 4, (Koto.Sim.Mulberry32.Next(ref s) * 50) - 25);
            a.Apply(new LandEdit(op, form, c, new Vec3d(1 + (3 * Koto.Sim.Mulberry32.Next(ref s)), 0.5 + Koto.Sim.Mulberry32.Next(ref s), 1 + (3 * Koto.Sim.Mulberry32.Next(ref s))), (byte)(1 + (i % 4))));
        }

        var b = Worlds.FlatLand();
        foreach (var e in a.Log)
        {
            b.Apply(e);
        }

        Assert.Equal(a.Hash(), b.Hash());
    }

}
