using Koto.Ultra.Bvh;

namespace Koto.Ultra.Tests;

/// <summary>The Ultra twins stand alone: no GPU, window, editor, network or files, so they run anywhere and never drift into them.</summary>
public class LayerBars
{
    /// <summary>The base library's pure parts, plus System.Numerics' vectors.</summary>
    private static readonly string[] Allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Memory", "System.Linq", "System.Numerics.Vectors"];

    [Fact]
    public void UltraReferencesOnlyTheBaseLibrary()
    {
        string[] refs = typeof(Blas).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, Allowed));
    }
}
