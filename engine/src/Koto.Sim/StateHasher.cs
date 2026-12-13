namespace Koto.Sim;

/// <summary>
/// A 64-bit FNV-1a hash over the exact bits of sim state. Two runs that hash the same went through the same
/// states, bit for bit; it is what the determinism and trace parity bars compare, and what the net layer will
/// compare between peers.
/// </summary>
public struct StateHasher
{
    private const ulong Offset = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    private ulong _h;
    private bool _started;

    /// <summary>The hash so far.</summary>
    public readonly ulong Value => _started ? _h : Offset;

    /// <summary>The hash as 16 lower-case hex digits.</summary>
    public readonly string Hex => Value.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Mix in eight bytes.</summary>
    /// <param name="bits">The bytes, as a 64-bit number.</param>
    public void Add(ulong bits)
    {
        if (!_started)
        {
            _h = Offset;
            _started = true;
        }

        unchecked
        {
            for (int i = 0; i < 8; i++)
            {
                _h ^= (byte)(bits >> (8 * i));
                _h *= Prime;
            }
        }
    }

    /// <summary>Mix in a double's exact bits (-0 and +0 differ; every NaN is the same).</summary>
    /// <param name="v">The value.</param>
    public void Add(double v) => Add(double.IsNaN(v) ? 0x7FF8000000000000UL : BitConverter.DoubleToUInt64Bits(v));

    /// <summary>Mix in an integer.</summary>
    /// <param name="v">The value.</param>
    public void Add(long v) => Add(unchecked((ulong)v));

    /// <summary>Mix in a flag.</summary>
    /// <param name="v">The value.</param>
    public void Add(bool v) => Add(v ? 1UL : 0UL);
}
