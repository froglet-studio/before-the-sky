using System.IO.Compression;

namespace Koto.Net.Land;

/// <summary>Compresses chunk bytes for the wire and the world store (DEFLATE, fastest level).</summary>
public static class ChunkCodec
{
    /// <summary>The largest chunk a peer will inflate: 1 MB, so a hostile packet can't balloon.</summary>
    public const int MaxChunkBytes = 1 << 20;

    /// <summary>Compress.</summary>
    /// <param name="data">Raw chunk bytes.</param>
    public static byte[] Pack(ReadOnlySpan<byte> data)
    {
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }

    /// <summary>Decompress, refusing anything over <see cref="MaxChunkBytes"/>.</summary>
    /// <param name="packed">Compressed bytes.</param>
    public static byte[] Unpack(ReadOnlySpan<byte> packed)
    {
        using var input = new MemoryStream(packed.ToArray());
        using var z = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buf = new byte[16384];
        int n;
        while ((n = z.Read(buf)) > 0)
        {
            if (output.Length + n > MaxChunkBytes)
            {
                throw new Wire.WireException("chunk too large");
            }

            output.Write(buf, 0, n);
        }

        return output.ToArray();
    }
}
