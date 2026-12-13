using Koto.Net.Land;
using Koto.Sim;

namespace Koto.Samples.NetSandbox;

/// <summary>
/// A square heightfield in 32 m chunks of 16 × 16 cells (2 m each), heights in whole millimetres, so every edit is
/// integer maths and lands the same on every machine. Op 1 digs, op 2 raises, by a cone of the edit's radius.
/// </summary>
public sealed class SandboxLand : IChunkWorld
{
    /// <summary>Chunk edge, metres.</summary>
    public const int ChunkMetres = 32;

    /// <summary>Cells per chunk edge.</summary>
    public const int Cells = 16;

    /// <summary>Cell edge, millimetres.</summary>
    public const int CellMm = ChunkMetres * 1000 / Cells;

    private readonly int[][] _heights;
    private readonly List<ChunkKey> _keys = [];

    /// <summary>Fresh land, <paramref name="chunks"/> × <paramref name="chunks"/> chunks.</summary>
    /// <param name="chunks">Chunks per side.</param>
    /// <param name="seed">Shapes the fresh land.</param>
    public SandboxLand(int chunks, uint seed = 7)
    {
        Side = chunks;
        _heights = new int[chunks * chunks][];
        for (int cz = 0; cz < chunks; cz++)
        {
            for (int cx = 0; cx < chunks; cx++)
            {
                var h = new int[Cells * Cells];
                for (int i = 0; i < h.Length; i++)
                {
                    int gx = (cx * Cells) + (i % Cells), gz = (cz * Cells) + (i / Cells);
                    uint r = seed ^ (uint)((gx * 73856093) ^ (gz * 19349663));
                    h[i] = 2000 + (int)(Mulberry32.Next(ref r) * 600) + ((gx + gz) % 40 * 25);
                }

                _heights[(cz * chunks) + cx] = h;
                _keys.Add(new ChunkKey(cx, cz));
            }
        }
    }

    /// <summary>Chunks per side.</summary>
    public int Side { get; }

    /// <summary>The land's edge, metres.</summary>
    public double SizeMetres => Side * ChunkMetres;

    /// <summary>Make the next edit land one millimetre off on this copy (the "rounds differently once" fault).</summary>
    public bool FaultNextEdit { get; set; }

    /// <inheritdoc/>
    public IReadOnlyList<ChunkKey> Chunks => _keys;

    /// <inheritdoc/>
    public void Apply(in EditCommand e)
    {
        long r2 = (long)e.Radius * e.Radius;
        if (r2 <= 0)
        {
            return;
        }

        int sign = e.Op == 2 ? 1 : -1;
        bool fault = FaultNextEdit;
        FaultNextEdit = false;
        int gx0 = System.Math.Max(0, (e.X - e.Radius) / CellMm), gx1 = System.Math.Min((Side * Cells) - 1, (e.X + e.Radius) / CellMm);
        int gz0 = System.Math.Max(0, (e.Z - e.Radius) / CellMm), gz1 = System.Math.Min((Side * Cells) - 1, (e.Z + e.Radius) / CellMm);
        for (int gz = gz0; gz <= gz1; gz++)
        {
            for (int gx = gx0; gx <= gx1; gx++)
            {
                long dx = ((long)gx * CellMm) - e.X, dz = ((long)gz * CellMm) - e.Z;
                long d2 = (dx * dx) + (dz * dz);
                if (d2 >= r2)
                {
                    continue;
                }

                int delta = (int)(e.Amount * (r2 - d2) / r2);
                ref int h = ref _heights[((gz / Cells) * Side) + (gx / Cells)][((gz % Cells) * Cells) + (gx % Cells)];
                h += (sign * delta) + (fault ? 1 : 0);
                fault = false;
            }
        }
    }

    /// <inheritdoc/>
    public void Affected(in EditCommand e, List<ChunkKey> into)
    {
        int c = ChunkMetres * 1000;
        int x0 = System.Math.Max(0, (e.X - e.Radius) / c), x1 = System.Math.Min(Side - 1, (e.X + e.Radius) / c);
        int z0 = System.Math.Max(0, (e.Z - e.Radius) / c), z1 = System.Math.Min(Side - 1, (e.Z + e.Radius) / c);
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                into.Add(new ChunkKey(x, z));
            }
        }
    }

    /// <inheritdoc/>
    public ulong Hash(ChunkKey key)
    {
        var h = new StateHasher();
        foreach (int v in _heights[(key.Z * Side) + key.X])
        {
            h.Add(v);
        }

        return h.Value;
    }

    /// <inheritdoc/>
    public byte[] Save(ChunkKey key)
    {
        var src = _heights[(key.Z * Side) + key.X];
        var bytes = new byte[src.Length * 4];
        Buffer.BlockCopy(src, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <inheritdoc/>
    public void Load(ChunkKey key, ReadOnlySpan<byte> data)
    {
        if (data.Length != Cells * Cells * 4 || key.X < 0 || key.Z < 0 || key.X >= Side || key.Z >= Side)
        {
            throw new Koto.Net.Wire.WireException("bad chunk");
        }

        var dst = _heights[(key.Z * Side) + key.X];
        for (int i = 0; i < dst.Length; i++)
        {
            dst[i] = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data[(i * 4)..]);
        }
    }

    /// <summary>The height at a point, mm (nearest cell).</summary>
    /// <param name="xMm">x, mm.</param>
    /// <param name="zMm">z, mm.</param>
    public int HeightAt(int xMm, int zMm)
    {
        int gx = System.Math.Clamp(xMm / CellMm, 0, (Side * Cells) - 1), gz = System.Math.Clamp(zMm / CellMm, 0, (Side * Cells) - 1);
        return _heights[((gz / Cells) * Side) + (gx / Cells)][((gz % Cells) * Cells) + (gx % Cells)];
    }
}
