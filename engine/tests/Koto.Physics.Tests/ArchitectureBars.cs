using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>Rule 1 for physics: it references only the base library, Koto.Math and Koto.Sim.</summary>
public class ArchitectureBars
{
    private static readonly string[] Allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Memory", "System.Linq", "Koto.Math", "Koto.Sim"];

    [Fact]
    public void Physics_references_only_the_base_library_Koto_Math_and_Koto_Sim()
    {
        var refs = typeof(PhysicsWorld).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, Allowed));
    }

    [Fact]
    public void Layer_name_matches_its_assembly() => Assert.Equal(PhysicsLayer.Layer, typeof(PhysicsWorld).Assembly.GetName().Name);
}
