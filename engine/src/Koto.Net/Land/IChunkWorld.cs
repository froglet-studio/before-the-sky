using Koto.Net.Wire;

namespace Koto.Net.Land;

/// <summary>A land chunk's grid coordinates.</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Z">Chunk row.</param>
public readonly record struct ChunkKey(int X, int Z);

/// <summary>
/// One land edit, as it travels: an operation code the land gives meaning to (dig, raise, fill...), a point in
/// millimetres, a radius and an amount. A few bytes, where the chunk it changes is kilobytes.
/// </summary>
/// <param name="Op">The operation.</param>
/// <param name="X">Centre x, mm.</param>
/// <param name="Y">Centre y, mm.</param>
/// <param name="Z">Centre z, mm.</param>
/// <param name="Radius">Radius, mm.</param>
/// <param name="Amount">How much, mm (the land decides what it means).</param>
public readonly record struct EditCommand(byte Op, int X, int Y, int Z, int Radius, int Amount)
{
    internal void Write(ByteWriter w)
    {
        w.U8(Op);
        w.VarS(X);
        w.VarS(Y);
        w.VarS(Z);
        w.VarS(Radius);
        w.VarS(Amount);
    }

    internal static EditCommand Read(ref ByteReader r) => new(r.U8(), r.VarS32(), r.VarS32(), r.VarS32(), r.VarS32(), r.VarS32());
}

/// <summary>
/// Land the net layer can keep in sync: it applies edits deterministically (same edits in the same order give the
/// same bytes on every machine), hashes chunks, and saves and loads them. The game's land (M4) implements it.
/// </summary>
public interface IChunkWorld
{
    /// <summary>Apply an edit. Must be deterministic.</summary>
    /// <param name="edit">The edit.</param>
    void Apply(in EditCommand edit);

    /// <summary>The chunks an edit touches.</summary>
    /// <param name="edit">The edit.</param>
    /// <param name="into">Gets the keys.</param>
    void Affected(in EditCommand edit, List<ChunkKey> into);

    /// <summary>Every chunk the world has.</summary>
    IReadOnlyList<ChunkKey> Chunks { get; }

    /// <summary>A hash of a chunk's exact contents.</summary>
    /// <param name="key">The chunk.</param>
    ulong Hash(ChunkKey key);

    /// <summary>A chunk's contents as bytes.</summary>
    /// <param name="key">The chunk.</param>
    byte[] Save(ChunkKey key);

    /// <summary>Replace a chunk's contents with saved bytes.</summary>
    /// <param name="key">The chunk.</param>
    /// <param name="data">What <see cref="Save"/> gave.</param>
    void Load(ChunkKey key, ReadOnlySpan<byte> data);

    /// <summary>
    /// Whether a chunk is still changing by itself (a reshaping that lays in over a few ticks). Hash checks skip a busy
    /// chunk, on the server and on the client, until it settles: two copies a tick apart would differ for no fault.
    /// </summary>
    /// <param name="key">The chunk.</param>
    bool Busy(ChunkKey key) => false;
}
