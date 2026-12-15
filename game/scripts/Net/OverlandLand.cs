using System.Buffers.Binary;
using BeforeTheSky.Sim;
using Koto.Net.Land;

namespace BeforeTheSky.Net;

/// <summary>
/// The mission's land as the net layer keeps it alike on every copy: 8 × 8 chunks of 32 cells (64 m), each saved as
/// its 33 × 33 heights. The host's mission reshapes its own land and sends each cast as an edit; a client lays the same
/// cast in over the same ticks. A chunk with a cast still laying in is busy, so hash checks wait for it to settle, and
/// hashes compare heights to the centimetre: a hair's difference in the last bit of a float is not a fault.
/// </summary>
public sealed class OverlandLand : IChunkWorld
{
    /// <summary>Cells along a chunk's edge.</summary>
    public const int Cells = 32;

    /// <summary>Chunks along the land's edge.</summary>
    public const int Side = (Land.N - 1) / Cells;

    private const int Verts = Cells + 1;
    private readonly List<ChunkKey> keys = [];
    private readonly bool host;

    /// <summary>The land of a copy's mission.</summary>
    /// <param name="world">The mission's land.</param>
    /// <param name="host">True on the host: its mission made every change already, so edits only tell the others.</param>
    public OverlandLand(Land world, bool host)
    {
        World = world;
        this.host = host;
        for (int z = 0; z < Side; z++)
        {
            for (int x = 0; x < Side; x++)
            {
                keys.Add(new ChunkKey(x, z));
            }
        }
    }

    /// <summary>The land now (a new mission brings a new one).</summary>
    public Land World { get; set; }

    /// <summary>Told when the host starts the next mission: its seed.</summary>
    public Action<int>? OnReset { get; set; }

    /// <inheritdoc/>
    public IReadOnlyList<ChunkKey> Chunks => keys;

    /// <inheritdoc/>
    public void Apply(in EditCommand edit)
    {
        if (host)
        {
            return;
        }

        if (edit.Op == NetCast.ResetOp)
        {
            OnReset?.Invoke(edit.X);
            return;
        }

        if (edit.Op is >= NetCast.CastOp and <= NetCast.CastOp + (int)ShapeKind.Trench)
        {
            World.Cast(NetCast.Decode(edit));
        }
    }

    /// <inheritdoc/>
    public void Affected(in EditCommand edit, List<ChunkKey> into)
    {
        if (edit.Op is >= NetCast.CastOp and <= NetCast.CastOp + (int)ShapeKind.Trench)
        {
            (int x0, int z0, int x1, int z1) = ChunksOf(NetCast.Decode(edit));
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    into.Add(new ChunkKey(x, z));
                }
            }

            return;
        }

        into.AddRange(keys);
    }

    /// <inheritdoc/>
    public bool Busy(ChunkKey key)
    {
        foreach (LandCast c in World.Casts)
        {
            (int x0, int z0, int x1, int z1) = ChunksOf(c);
            if (c.T < c.Dur && key.X >= x0 && key.X <= x1 && key.Z >= z0 && key.Z <= z1)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public ulong Hash(ChunkKey key)
    {
        ulong h = 14695981039346656037UL;
        float[] hts = World.Hts;
        for (int j = 0; j < Verts; j++)
        {
            int row = ((key.Z * Cells) + j) * Land.N;
            for (int i = 0; i < Verts; i++)
            {
                int cm = (int)System.Math.Round(hts[row + (key.X * Cells) + i] * 100.0);
                h = (h ^ (uint)cm) * 1099511628211UL;
            }
        }

        return h;
    }

    /// <inheritdoc/>
    public byte[] Save(ChunkKey key)
    {
        byte[] data = new byte[Verts * Verts * 4];
        float[] hts = World.Hts;
        for (int j = 0; j < Verts; j++)
        {
            int row = ((key.Z * Cells) + j) * Land.N;
            for (int i = 0; i < Verts; i++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(((j * Verts) + i) * 4), hts[row + (key.X * Cells) + i]);
            }
        }

        return data;
    }

    /// <inheritdoc/>
    public void Load(ChunkKey key, ReadOnlySpan<byte> data)
    {
        if (data.Length != Verts * Verts * 4)
        {
            return;
        }

        float[] hts = World.Hts;
        for (int j = 0; j < Verts; j++)
        {
            int row = ((key.Z * Cells) + j) * Land.N;
            for (int i = 0; i < Verts; i++)
            {
                hts[row + (key.X * Cells) + i] = BinaryPrimitives.ReadSingleLittleEndian(data[(((j * Verts) + i) * 4)..]);
            }
        }

        int x0 = key.X * Cells, z0 = key.Z * Cells;
        World.Dirty = World.Dirty is int[] d
            ? [System.Math.Min(d[0], x0), System.Math.Min(d[1], z0), System.Math.Max(d[2], x0 + Cells), System.Math.Max(d[3], z0 + Cells)]
            : [x0, z0, x0 + Cells, z0 + Cells];
    }

    /// <summary>The chunks a cast can change: a vertex on a chunk's edge belongs to both chunks beside it.</summary>
    private static (int X0, int Z0, int X1, int Z1) ChunksOf(LandCast c)
    {
        double reach = Land.Reach(c);
        double cx = c.Kind == ShapeKind.Ramp ? c.X + (System.Math.Sin(c.Yaw) * (c.Len / 2)) : c.X;
        double cz = c.Kind == ShapeKind.Ramp ? c.Z + (System.Math.Cos(c.Yaw) * (c.Len / 2)) : c.Z;
        int i0 = (int)System.Math.Max(1, System.Math.Floor((cx - reach) / Land.Cell));
        int i1 = (int)System.Math.Min(Land.N - 2, System.Math.Ceiling((cx + reach) / Land.Cell));
        int j0 = (int)System.Math.Max(1, System.Math.Floor((cz - reach) / Land.Cell));
        int j1 = (int)System.Math.Min(Land.N - 2, System.Math.Ceiling((cz + reach) / Land.Cell));
        return (Chunk(i0 - 1), Chunk(j0 - 1), Chunk(i1), Chunk(j1));
    }

    private static int Chunk(int vertex) => System.Math.Clamp(vertex / Cells, 0, Side - 1);
}
