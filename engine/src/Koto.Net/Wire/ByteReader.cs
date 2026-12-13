using System.Buffers.Binary;

namespace Koto.Net.Wire;

/// <summary>Thrown when a packet is short or malformed. The receiver drops the packet and counts it.</summary>
/// <param name="message">What was wrong.</param>
public sealed class WireException(string message) : Exception(message);

/// <summary>
/// Reads what <see cref="ByteWriter"/> wrote. Every read is bounds-checked and throws <see cref="WireException"/>
/// on bad input, never anything else, so a hostile packet can only be dropped.
/// </summary>
/// <param name="data">The packet.</param>
public ref struct ByteReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _pos;

    /// <summary>Bytes not read yet.</summary>
    public readonly int Remaining => _data.Length - _pos;

    /// <summary>Where the next read starts.</summary>
    public readonly int Position => _pos;

    private ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || _pos + n > _data.Length)
        {
            throw new WireException("packet too short");
        }

        var s = _data.Slice(_pos, n);
        _pos += n;
        return s;
    }

    /// <summary>One byte.</summary>
    public byte U8() => Take(1)[0];

    /// <summary>A 16-bit number.</summary>
    public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    /// <summary>A 32-bit number.</summary>
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

    /// <summary>A 64-bit number.</summary>
    public ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));

    /// <summary>An unsigned varint (at most 10 bytes).</summary>
    public ulong VarU()
    {
        ulong v = 0;
        for (int shift = 0; shift < 70; shift += 7)
        {
            byte b = U8();
            v |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80)
            {
                return v;
            }
        }

        throw new WireException("varint too long");
    }

    /// <summary>An unsigned varint that must fit in an int and be at most <paramref name="max"/>.</summary>
    /// <param name="max">The largest value accepted.</param>
    public int VarCount(int max)
    {
        ulong v = VarU();
        if (v > (ulong)max)
        {
            throw new WireException("count out of range");
        }

        return (int)v;
    }

    /// <summary>A zigzag signed varint.</summary>
    public long VarS()
    {
        ulong u = VarU();
        return unchecked((long)(u >> 1) ^ -(long)(u & 1));
    }

    /// <summary>A zigzag signed varint that must fit in an int.</summary>
    public int VarS32()
    {
        long v = VarS();
        if (v is < int.MinValue or > int.MaxValue)
        {
            throw new WireException("value out of range");
        }

        return (int)v;
    }

    /// <summary>Raw bytes.</summary>
    /// <param name="n">How many.</param>
    public ReadOnlySpan<byte> Bytes(int n) => Take(n);

    /// <summary>A length-prefixed blob of at most <paramref name="max"/> bytes.</summary>
    /// <param name="max">The largest length accepted.</param>
    public ReadOnlySpan<byte> Blob(int max) => Take(VarCount(max));

    /// <summary>Everything left.</summary>
    public ReadOnlySpan<byte> Rest() => Take(Remaining);
}
