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
    /// <summary>The base library's pure parts: types, collections, spans, LINQ. No I/O, network, threads or console.</summary>
    private static readonly string[] BaseLibrary = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Memory", "System.Linq"];
    private static readonly string[] SimAllowed = [.. BaseLibrary, "Koto.Math"];
    private static readonly string[] MathAllowed = BaseLibrary;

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
