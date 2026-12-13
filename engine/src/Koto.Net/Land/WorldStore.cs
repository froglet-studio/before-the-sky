using Koto.Net.Wire;

namespace Koto.Net.Land;

/// <summary>
/// Keeps a world's land across server restarts: an append-only log of every edit (flushed as it is written) and,
/// every <see cref="SnapshotEvery"/> edits, a snapshot of every chunk that differs from fresh land, after which the
/// log starts again. Opening replays the snapshot and then the log, so a restarted server has every edit. A torn
/// record at the end of the log (a crash mid-write) is ignored.
/// </summary>
public sealed class WorldStore : IDisposable
{
    private const uint SnapMagic = 0x504E534B; // "KSNP"
    private readonly string _dir;
    private readonly FileStream _log;

    /// <summary>Open (or create) a store in a folder.</summary>
    /// <param name="directory">The folder.</param>
    /// <param name="snapshotEvery">Edits between snapshots.</param>
    public WorldStore(string directory, int snapshotEvery = 256)
    {
        _dir = directory;
        SnapshotEvery = snapshotEvery;
        Directory.CreateDirectory(directory);
        _log = OpenLog();
    }

    /// <summary>Edits between snapshots.</summary>
    public int SnapshotEvery { get; }

    /// <summary>Edits written since the last snapshot.</summary>
    public int SinceSnapshot { get; private set; }

    private string LogPath => Path.Combine(_dir, "edits.log");

    private string SnapPath => Path.Combine(_dir, "world.snap");

    /// <summary>Load the saved land into a fresh world.</summary>
    /// <param name="world">Fresh land (as generated from its seed).</param>
    /// <param name="dirty">Gets every chunk that differs from fresh land.</param>
    /// <returns>The sequence number of the last edit restored (0 if none).</returns>
    public long Restore(IChunkWorld world, HashSet<ChunkKey> dirty)
    {
        long seq = 0;
        if (File.Exists(SnapPath))
        {
            var bytes = File.ReadAllBytes(SnapPath);
            var r = new ByteReader(bytes);
            if (r.U32() != SnapMagic)
            {
                throw new InvalidDataException("not a Koto world snapshot");
            }

            seq = (long)r.VarU();
            int n = r.VarCount(1 << 20);
            for (int i = 0; i < n; i++)
            {
                var key = new ChunkKey(r.VarS32(), r.VarS32());
                world.Load(key, ChunkCodec.Unpack(r.Blob(ChunkCodec.MaxChunkBytes)));
                dirty.Add(key);
            }
        }

        // Read through the log's own handle: Windows refuses a second open of a file this process holds for writing.
        var log = new byte[_log.Length];
        _log.Seek(0, SeekOrigin.Begin);
        _log.ReadExactly(log);
        var lr = new ByteReader(log);
        var touched = new List<ChunkKey>();
        while (lr.Remaining > 0)
        {
            int start = lr.Position;
            try
            {
                long s = (long)lr.VarU();
                var e = EditCommand.Read(ref lr);
                if (s <= seq)
                {
                    continue;
                }

                world.Apply(e);
                touched.Clear();
                world.Affected(e, touched);
                dirty.UnionWith(touched);
                seq = s;
                SinceSnapshot++;
            }
            catch (WireException)
            {
                // A torn last record: drop it so new edits append after the good ones.
                _log.SetLength(start);
                break;
            }
        }

        return seq;
    }

    /// <summary>Append an edit to the log and flush it to disk.</summary>
    /// <param name="seq">Its sequence number.</param>
    /// <param name="edit">The edit.</param>
    public void Append(long seq, in EditCommand edit)
    {
        var w = new ByteWriter(32);
        w.VarU((ulong)seq);
        edit.Write(w);
        _log.Seek(0, SeekOrigin.End);
        _log.Write(w.Span);
        _log.Flush(flushToDisk: true);
        SinceSnapshot++;
    }

    /// <summary>Write a snapshot of every dirty chunk, then start a fresh log.</summary>
    /// <param name="world">The land.</param>
    /// <param name="dirty">Chunks that differ from fresh land.</param>
    /// <param name="seq">The last edit's sequence number.</param>
    public void Snapshot(IChunkWorld world, IReadOnlyCollection<ChunkKey> dirty, long seq)
    {
        var w = new ByteWriter(4096);
        w.U32(SnapMagic);
        w.VarU((ulong)seq);
        w.VarU((ulong)dirty.Count);
        foreach (var k in dirty.OrderBy(k => k.X).ThenBy(k => k.Z))
        {
            w.VarS(k.X);
            w.VarS(k.Z);
            w.Blob(ChunkCodec.Pack(world.Save(k)));
        }

        string tmp = SnapPath + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
        {
            f.Write(w.Span);
            f.Flush(flushToDisk: true);
        }

        File.Move(tmp, SnapPath, overwrite: true);
        _log.SetLength(0);
        _log.Flush(flushToDisk: true);
        SinceSnapshot = 0;
    }

    /// <inheritdoc/>
    public void Dispose() => _log.Dispose();

    private FileStream OpenLog() => new(LogPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
}
