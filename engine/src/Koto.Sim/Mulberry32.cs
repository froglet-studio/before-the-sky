namespace Koto.Sim;

/// <summary>
/// The sim's seeded random generator (mulberry32), bit for bit the prototype's <c>TO.rng</c>. Its whole state is
/// one 32-bit number, so a stream saves, copies and replays as plain data. Split streams by purpose (placement,
/// dice, foes...) so a change to how one system draws never moves another.
/// </summary>
public static class Mulberry32
{
    /// <summary>Advance a stream's state and return the next value in [0, 1).</summary>
    /// <param name="state">The stream's state. 0 is read as 1, as the prototype does.</param>
    public static double Next(ref uint state)
    {
        unchecked
        {
            uint s = state == 0 ? 1u : state;
            s += 0x6D2B79F5u;
            state = s;
            uint t = s;
            t = (t ^ (t >> 15)) * (t | 1);
            t ^= t + ((t ^ (t >> 7)) * (t | 61));
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    /// <summary>A stream state from a seed, as JS <c>seed &gt;&gt;&gt; 0</c> reads a number (modulo 2^32).</summary>
    /// <param name="seed">Any integer seed.</param>
    public static uint Seed(long seed) => unchecked((uint)seed);
}
