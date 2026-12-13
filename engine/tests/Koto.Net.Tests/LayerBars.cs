using Koto.Math;
using Koto.Net.Interest;
using Koto.NetPlay.Sandbox;
using Koto.Samples.NetSandbox;
using Koto.Sim;

namespace Koto.Net.Tests;

/// <summary>The net layer's place in the architecture, the interest grid, and real UDP.</summary>
public class LayerBars
{
    [Fact]
    public void Koto_Net_never_references_a_window_GPU_editor_or_renderer()
    {
        var refs = typeof(NetLayer).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.DoesNotContain(refs, r => r.StartsWith("Koto.", StringComparison.Ordinal) && r is not ("Koto.Sim" or "Koto.Math"));
        Assert.Equal(NetLayer.Layer, typeof(NetLayer).Assembly.GetName().Name);
    }

    [Fact]
    public void The_interest_grid_finds_exactly_what_a_brute_force_search_finds()
    {
        var grid = new InterestGrid(64);
        var pts = new List<(uint, Vec3d)>();
        uint rng = 12;
        for (uint i = 0; i < 2000; i++)
        {
            var p = new Vec3d((Mulberry32.Next(ref rng) - 0.3) * 3000, 0, (Mulberry32.Next(ref rng) - 0.3) * 3000);
            pts.Add((i, p));
            grid.Add(i, p);
        }

        for (int q = 0; q < 50; q++)
        {
            var c = new Vec3d((Mulberry32.Next(ref rng) - 0.3) * 3000, 0, (Mulberry32.Next(ref rng) - 0.3) * 3000);
            double r = Mulberry32.Next(ref rng) * 400;
            var got = new List<(uint Id, double Distance)>();
            grid.Query(c, r, got);
            var want = pts.Where(p => System.Math.Sqrt(((p.Item2.X - c.X) * (p.Item2.X - c.X)) + ((p.Item2.Z - c.Z) * (p.Item2.Z - c.Z))) <= r).Select(p => p.Item1).Order();
            Assert.Equal(want, got.Select(g => g.Id).Order());
        }
    }

    [Fact]
    public void Two_bots_play_over_real_UDP_on_loopback()
    {
        var r = TestBed.RunUdp(new TestBedOptions { Bots = 2, Seconds = 3, EditEveryTicks = 60, Chunks = 4 });
        Assert.Equal(2, r.Bots);
        Assert.True(r.Edits > 0);
        Assert.Equal(0, r.DesyncedChunks);
    }
}
