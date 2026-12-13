using Koto.World;

namespace Koto.World.Tests;

/// <summary>Koto.World is pure logic like the sim: base library and Koto.Math only, so servers and bars run it headless.</summary>
public class ArchitectureBars
{
    private static readonly string[] Allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Memory", "System.Linq", "Koto.Math"];

    [Fact]
    public void World_references_only_the_base_library_and_Koto_Math()
    {
        var refs = typeof(WorldLayer).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, Allowed));
        Assert.Equal(WorldLayer.Layer, typeof(WorldLayer).Assembly.GetName().Name);
    }
}
