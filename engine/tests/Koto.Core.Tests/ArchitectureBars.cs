using System.Reflection;
using Koto.Core.Ecs;

namespace Koto.Core.Tests;

/// <summary>Layering: Core sits on the sim and physics and nothing above them (no window, GPU, editor or network).</summary>
public class ArchitectureBars
{
    [Fact]
    public void CoreReferencesOnlyTheSimAndTheBaseLibrary()
    {
        string[] allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Linq", "System.Text.Json", "System.Memory", "Koto.Sim", "Koto.Math", "Koto.Physics"];
        AssemblyName[] refs = typeof(World).Assembly.GetReferencedAssemblies();
        string[] bad = [.. refs.Select(static r => r.Name!).Where(n => !allowed.Contains(n))];
        Assert.True(bad.Length == 0, "Koto.Core references " + string.Join(", ", bad));
    }
}
