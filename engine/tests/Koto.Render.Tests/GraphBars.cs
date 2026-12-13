using Koto.Render.Graph;

namespace Koto.Render.Tests;

/// <summary>The render graph: passes run in order, unused work is culled, transients share memory only when they
/// are never alive at once, and a pass can't touch what it didn't declare.</summary>
public class GraphBars
{
    private static readonly ResourceDesc Img = ResourceDesc.Texture(64, 64, PixelFormat.Rgba16Float);

    private static (RenderGraph G, List<string> Ran) Chain(bool withReflections)
    {
        var g = new RenderGraph();
        var ran = new List<string>();
        ResourceHandle output = g.Import("frame", ResourceDesc.Texture(64, 64, PixelFormat.Rgba8));
        ResourceHandle depth = default, hdr = default, ssr = default, blur = default;
        g.AddPass("depth", b => depth = b.Create("depth", ResourceDesc.Texture(64, 64, PixelFormat.Depth32)), _ => ran.Add("depth"));
        g.AddPass("opaque", b => { b.Read(depth); hdr = b.Create("hdr", Img); }, _ => ran.Add("opaque"));
        g.AddPass("ssr", b => { b.Read(depth); b.Read(hdr); ssr = b.Create("ssr", Img); }, _ => ran.Add("ssr"));
        g.AddPass("ssr-blur", b => { b.Read(ssr); blur = b.Create("ssr-blur", Img); }, _ => ran.Add("ssr-blur"));
        g.AddPass("tonemap", b =>
        {
            b.Read(hdr);
            if (withReflections)
            {
                b.Read(blur);
            }

            b.Write(output);
        }, _ => ran.Add("tonemap"));
        return (g, ran);
    }

    [Fact]
    public void PassesRunInTheOrderTheyWereAdded()
    {
        (RenderGraph g, List<string> ran) = Chain(withReflections: true);
        CompiledGraph c = g.Compile();
        Assert.Equal(["depth", "opaque", "ssr", "ssr-blur", "tonemap"], c.Passes);
        Assert.Empty(c.Culled);
        c.Execute((_, _) => new object());
        Assert.Equal(c.Passes, ran);
    }

    [Fact]
    public void TurningAFeatureOffCullsItsPasses()
    {
        (RenderGraph g, List<string> ran) = Chain(withReflections: false);
        CompiledGraph c = g.Compile();
        Assert.Equal(["depth", "opaque", "tonemap"], c.Passes);
        Assert.Equal(["ssr", "ssr-blur"], c.Culled);
        c.Execute((_, _) => new object());
        Assert.DoesNotContain("ssr", ran);
    }

    [Fact]
    public void ASideEffectKeepsAPass()
    {
        var g = new RenderGraph();
        ResourceHandle output = g.Import("frame", Img);
        ResourceHandle a = default;
        g.AddPass("make", b => a = b.Create("a", Img), _ => { });
        g.AddPass("readback", b => { b.Read(a); b.SideEffect(); }, _ => { });
        g.AddPass("clear", b => b.Write(output), _ => { });
        Assert.Equal(["make", "readback", "clear"], g.Compile().Passes);
    }

    [Fact]
    public void TransientsThatNeverOverlapShareMemory()
    {
        // a → b → c → d in a line: a and c never overlap (a dies when b is made), nor do b and d
        var g = new RenderGraph();
        ResourceHandle output = g.Import("frame", Img);
        ResourceHandle a = default, b = default, c = default, d = default;
        g.AddPass("p0", x => a = x.Create("a", Img), _ => { });
        g.AddPass("p1", x => { x.Read(a); b = x.Create("b", Img); }, _ => { });
        g.AddPass("p2", x => { x.Read(b); c = x.Create("c", Img); }, _ => { });
        g.AddPass("p3", x => { x.Read(c); d = x.Create("d", Img); }, _ => { });
        g.AddPass("p4", x => { x.Read(d); x.Write(output); }, _ => { });
        CompiledGraph cg = g.Compile();
        Assert.Equal(2, cg.Slots.Count);
        Assert.Equal(cg.Resources[a.Index].Slot, cg.Resources[c.Index].Slot);
        Assert.Equal(cg.Resources[b.Index].Slot, cg.Resources[d.Index].Slot);
        Assert.NotEqual(cg.Resources[a.Index].Slot, cg.Resources[b.Index].Slot);
        Assert.Equal(4 * Img.Bytes, cg.TransientBytes);
        Assert.Equal(2 * Img.Bytes, cg.PhysicalBytes);
    }

    [Fact]
    public void OverlappingOrDifferentTransientsNeverShare()
    {
        var g = new RenderGraph();
        ResourceHandle output = g.Import("frame", Img);
        ResourceHandle a = default, b = default, small = default;
        g.AddPass("p0", x => a = x.Create("a", Img), _ => { });
        g.AddPass("p1", x => { x.Read(a); b = x.Create("b", Img); }, _ => { });
        g.AddPass("p2", x => { x.Read(b); small = x.Create("small", ResourceDesc.Texture(32, 32, PixelFormat.Rgba16Float)); }, _ => { });
        g.AddPass("p3", x => { x.Read(a); x.Read(small); x.Write(output); }, _ => { });
        CompiledGraph cg = g.Compile();

        // a lives p0..p3, so nothing shares with it; small has another shape, so it can't take b's slot
        int[] slots = [cg.Resources[a.Index].Slot, cg.Resources[b.Index].Slot, cg.Resources[small.Index].Slot];
        Assert.Equal(3, slots.Distinct().Count());
        foreach (ResourceInfo r in cg.Resources.Where(r => r.Slot >= 0))
        {
            foreach (ResourceInfo o in cg.Resources.Where(o => o != r && o.Slot == r.Slot))
            {
                Assert.True(r.LastPass < o.FirstPass || o.LastPass < r.FirstPass, $"{r.Name} and {o.Name} share a slot while both alive");
            }
        }
    }

    [Fact]
    public void TouchingAnUndeclaredResourceThrows()
    {
        var g = new RenderGraph();
        ResourceHandle output = g.Import("frame", Img);
        ResourceHandle a = default;
        g.AddPass("make", b => a = b.Create("a", Img), _ => { });
        g.AddPass("sneaky", b => { b.Write(output); }, ctx => ctx.Get<object>(a));
        g.AddPass("honest", b => { b.Read(a); b.Read(output); b.Write(output); }, ctx => ctx.Get<object>(a));
        RenderGraphException e = Assert.Throws<RenderGraphException>(() => g.Compile().Execute((_, _) => new object()));
        Assert.Contains("sneaky touched a", e.Message);
    }

    [Fact]
    public void BadDeclarationsAreRefused()
    {
        // reading a transient's contents before anything wrote them
        var g = new RenderGraph();
        g.Import("frame", Img);
        g.AddPass("fresh", b => b.Read(b.Create("fresh", Img)), _ => { });
        Assert.Contains("reads fresh before any pass writes it", Assert.Throws<RenderGraphException>(g.Compile).Message);

        // a handle from another graph, and a pass that declares nothing
        var other = new RenderGraph();
        ResourceHandle foreign = other.Import("a", Img);
        foreign = new ResourceHandle(foreign.Index + 5);
        var g2 = new RenderGraph();
        Assert.Throws<RenderGraphException>(() => g2.AddPass("foreign", b => b.Read(foreign), _ => { }));
        Assert.Throws<RenderGraphException>(() => g2.AddPass("nothing", _ => { }, _ => { }));
    }

    [Fact]
    public void SamePlanEveryTime()
    {
        CompiledGraph a = Chain(true).G.Compile(), b = Chain(true).G.Compile();
        Assert.Equal(a.Passes, b.Passes);
        Assert.Equal(a.Resources.Select(r => r.Slot), b.Resources.Select(r => r.Slot));
    }
}
