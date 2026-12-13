using Koto.Service;

namespace Koto.Service.Tests;

/// <summary>
/// The service layer is pure policy: it decides, the hosts act. It may use the base library and hashing for tokens,
/// never the network, files, threads or the console, so every plan can be replayed in a bar.
/// </summary>
public class ArchitectureBars
{
    private static readonly string[] Allowed =
        ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Memory", "System.Linq", "System.Security.Cryptography"];

    [Fact]
    public void Service_references_only_the_base_library_and_hashing()
    {
        var refs = typeof(ServiceLayer).Assembly.GetReferencedAssemblies().Select(r => r.Name!).ToArray();
        Assert.All(refs, r => Assert.Contains(r, Allowed));
    }

    [Fact]
    public void Layer_name_matches_its_assembly() =>
        Assert.Equal(ServiceLayer.Layer, typeof(ServiceLayer).Assembly.GetName().Name);
}
