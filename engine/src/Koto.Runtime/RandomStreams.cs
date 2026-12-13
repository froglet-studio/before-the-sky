using Koto.Sim;

namespace Koto.Runtime;

/// <summary>
/// The sim's random numbers, one <see cref="Mulberry32"/> stream per purpose, each seeded from the scene's seed and
/// the purpose's name. A system that draws more or fewer numbers never moves another system's stream.
/// </summary>
/// <param name="seed">The scene's seed.</param>
public sealed class RandomStreams(uint seed)
{
    private readonly SortedDictionary<string, uint> states = new(StringComparer.Ordinal);

    /// <summary>The scene's seed.</summary>
    public uint Seed { get; } = seed;

    /// <summary>Every stream drawn from so far and its state, by purpose.</summary>
    public IReadOnlyDictionary<string, uint> States => states;

    /// <summary>The next number in [0, 1) from a purpose's stream.</summary>
    /// <param name="purpose">What it is for (<c>placement</c>, <c>dice</c>...).</param>
    public double Next(string purpose)
    {
        if (!states.TryGetValue(purpose, out uint s))
        {
            s = Seed ^ Fnv(purpose);
        }

        double v = Mulberry32.Next(ref s);
        states[purpose] = s;
        return v;
    }

    private static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s)
        {
            h = unchecked((h ^ c) * 16777619);
        }

        return h;
    }
}
