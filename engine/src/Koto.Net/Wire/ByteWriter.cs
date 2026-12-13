using System.Buffers.Binary;

namespace Koto.Net.Wire;

/// <summary>
/// Writes a packet: little-endian fixed-size numbers, and varints (LEB128) with zigzag for signed values, so small
/// deltas take one byte. It grows as needed; callers check <see cref="Length"/> against their budget.
/// </summary>
public sealed class ByteWriter
{
    private byte[] _buf;

    /// <summary>A writer with room for <paramref name="capacity"/> bytes before it grows.</summary>
    /// <param name="capacity">Starting size.</param>
    public ByteWriter(int capacity = NetLayer.MaxDatagram) => _buf = new byte[System.Math.Max(16, capacity)];

    /// <summary>Bytes written so far.</summary>
    public int Length { get; private set; }

    /// <summary>The bytes written so far.</summary>
    public ReadOnlySpan<byte> Span => _buf.AsSpan(0, Length);

    /// <summary>A copy of the bytes written so far.</summary>
    public byte[] ToArray() => Span.ToArray();

    /// <summary>Forget everything written.</summary>
    public void Clear() => Length = 0;

    /// <summary>Cut back to an earlier length (to undo a record that did not fit).</summary>
    /// <param name="length">The length to go back to.</param>
    public void Truncate(int length) => Length = System.Math.Clamp(length, 0, Length);

    private Span<byte> Take(int n)
    {
        if (Length + n > _buf.Length)
        {
            Array.Resize(ref _buf, System.Math.Max(_buf.Length * 2, Length + n));
        }

        var s = _buf.AsSpan(Length, n);
        Length += n;
        return s;
    }

    /// <summary>One byte.</summary>
    /// <param name="v">The value.</param>
    public void U8(byte v) => Take(1)[0] = v;

    /// <summary>A 16-bit number.</summary>
    /// <param name="v">The value.</param>
    public void U16(ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(Take(2), v);

    /// <summary>A 32-bit number.</summary>
    /// <param name="v">The value.</param>
    public void U32(uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Take(4), v);

    /// <summary>A 64-bit number.</summary>
    /// <param name="v">The value.</param>
    public void U64(ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(Take(8), v);

    /// <summary>An unsigned varint: 7 bits a byte, high bit set while more follow.</summary>
    /// <param name="v">The value.</param>
    public void VarU(ulong v)
    {
        while (v >= 0x80)
        {
            U8((byte)(v | 0x80));
            v >>= 7;
        }

        U8((byte)v);
    }

    /// <summary>A signed varint, zigzag coded so -1 is one byte.</summary>
    /// <param name="v">The value.</param>
    public void VarS(long v) => VarU(unchecked((ulong)((v << 1) ^ (v >> 63))));

    /// <summary>Raw bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    public void Bytes(ReadOnlySpan<byte> bytes) => bytes.CopyTo(Take(bytes.Length));

    /// <summary>A length (varint) then the bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    public void Blob(ReadOnlySpan<byte> bytes)
    {
        VarU((ulong)bytes.Length);
        Bytes(bytes);
    }
}
