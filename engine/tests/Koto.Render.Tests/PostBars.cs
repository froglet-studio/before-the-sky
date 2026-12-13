using System.Numerics;
using Koto.Render.Post;

namespace Koto.Render.Tests;

/// <summary>AgX tonemapping: black stays black, brighter in means brighter out, nothing clips, and over-bright
/// colours go toward white instead of skewing hue.</summary>
public class PostBars
{
    [Fact]
    public void AgxIsMonotonicAndBounded()
    {
        Assert.True(AgX.Map(Vector3.Zero).Length() < 0.02f, $"black maps to {AgX.Map(Vector3.Zero)}");
        float last = -1;
        for (float x = 0.0005f; x < 200; x *= 1.15f)
        {
            Vector3 o = AgX.Map(new Vector3(x));
            Assert.InRange(o.X, 0f, 1f);
            Assert.True(o.X >= last - 1e-5f, $"grey {x} maps darker ({o.X}) than a dimmer grey ({last})");
            last = o.X;
        }

        Assert.True(AgX.Map(new Vector3(0.18f)).X is > 0.25f and < 0.6f, $"mid grey maps to {AgX.Map(new Vector3(0.18f))}");
        Assert.True(AgX.Map(new Vector3(1000)).X > 0.95f);
    }

    [Fact]
    public void AgxDesaturatesTowardWhite()
    {
        Vector3 dim = AgX.Map(new Vector3(0.5f, 0.05f, 0.02f)), bright = AgX.Map(new Vector3(200f, 20f, 8f));
        static float Spread(Vector3 c) => (MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z))) / MathF.Max(c.X, 1e-4f);
        Assert.True(Spread(bright) < Spread(dim), $"bright red {bright} is not closer to white than dim red {dim}");
        Assert.True(dim.X > dim.Y && dim.Y >= dim.Z - 0.02f, $"dim red keeps its hue: {dim}");
    }
}
