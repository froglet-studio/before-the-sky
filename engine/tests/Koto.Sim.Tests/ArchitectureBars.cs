using System.Reflection;
using Koto.Math;
using Koto.Sim;

namespace Koto.Sim.Tests;

/// <summary>
/// Rule 1 of docs/koto/ARCHITECTURE.md, checked on every build: the sim and its maths reference only the base
/// library and each other, never a window, GPU, editor, network or I/O layer.
/// </summary>
public class ArchitectureBars
{
    private static readonly string[] SimAllowed = ["System.Runtime", "System.Private.CoreLib", "Koto.Math"];
    private static readonly string[] MathAllowed = ["System.Runtime", "System.Private.CoreLib"];

    [Fact]
    public void Sim_references_only_the_base_library_and_Koto_Math()
    {
        var refs = typeof(SimLayer).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, SimAllowed));
    }

    [Fact]
    public void Math_references_only_the_base_library()
    {
        var refs = typeof(KotoMath).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, MathAllowed));
    }

    [Fact]
    public void The_sim_runs_at_120_Hz_like_the_prototype()
    {
        Assert.Equal(120, SimLayer.TickHz);
    }

    [Fact]
    public void Layer_names_match_their_assemblies()
    {
        Assert.Equal(SimLayer.Layer, typeof(SimLayer).Assembly.GetName().Name);
        Assert.Equal(KotoMath.Layer, typeof(KotoMath).Assembly.GetName().Name);
    }
}
