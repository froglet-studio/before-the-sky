using BeforeTheSky.Sim;

namespace BeforeTheSky.Tests;

/// <summary>
/// The trace hash of tools/koto-trace.js: FNV-1a 32 over the IEEE-754 bytes of a fixed list of numbers,
/// chained over every tick. Keep the two in step.
/// </summary>
public static class TraceHash
{
    public const uint Start = 2166136261;

    public static uint Add(uint h, double x)
    {
        ulong bits = (ulong)BitConverter.DoubleToInt64Bits(x);
        unchecked
        {
            for (int i = 0; i < 8; i++)
            {
                h ^= (byte)(bits >> (8 * i));
                h *= 16777619;
            }
        }

        return h;
    }

    public static uint Craft(uint h, Craft c)
    {
        h = Add(h, c.P.X);
        h = Add(h, c.P.Y);
        h = Add(h, c.P.Z);
        h = Add(h, c.V.X);
        h = Add(h, c.V.Y);
        h = Add(h, c.V.Z);
        h = Add(h, c.Q.X);
        h = Add(h, c.Q.Y);
        h = Add(h, c.Q.Z);
        h = Add(h, c.Q.W);
        h = Add(h, c.W.X);
        h = Add(h, c.W.Y);
        h = Add(h, c.W.Z);
        h = Add(h, c.Boost);
        h = Add(h, c.Air);
        return h;
    }

    public static uint Mission(uint h, Mission m)
    {
        h = Craft(h, m.Craft);
        h = Add(h, m.T);
        h = Add(h, m.Hull);
        h = Add(h, m.Score);
        h = Add(h, m.Shards);
        h = Add(h, m.Od);
        h = Add(h, m.Beat.T);
        h = Add(h, m.Beat.N);
        h = Add(h, m.Clock);
        h = Add(h, m.Hops);
        h = Add(h, m.Held.Count);
        h = Add(h, m.Zones.Count);
        h = Add(h, m.Uid);
        foreach (uint r in m.Rngs)
        {
            h = Add(h, r);
        }

        foreach (Foe f in m.Foes)
        {
            h = Add(h, f.Id);
            h = Add(h, f.X);
            h = Add(h, f.Z);
            h = Add(h, f.Hp);
            h = Add(h, f.Alive ? 1 : 0);
        }

        return h;
    }

    public static string Hex(uint h) => h.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
}
