using Koto.Math;

namespace Koto.World.Streaming;

/// <summary>
/// Decides, each frame, which chunks to read, which to upload and which to drop, for any number of viewers. It owns
/// no data: it only tracks each chunk's state. The engine does the real reads and uploads (M4 land chunks, M3 meshes)
/// and the scheduler keeps them to a budget, so streaming never takes a whole frame.
/// </summary>
/// <remarks>
/// Each chunk goes Wanted → Reading (background, <see cref="StreamSettings.ReadFrames"/> frames, at most
/// <see cref="StreamSettings.MaxReadsInFlight"/> at once) → Ready → Resident (main thread, paid from
/// <see cref="StreamSettings.UploadBudget"/>). Both queues are ordered by the same priority, and ties break on the
/// chunk key, so the same inputs give the same schedule every run.
/// </remarks>
public sealed class StreamScheduler(StreamSettings settings, StreamOrder order = StreamOrder.AheadFirst)
{
    private readonly Dictionary<ChunkKey, Slot> _slots = [];
    private long _frame;

    /// <summary>The settings in use.</summary>
    public StreamSettings Settings { get; } = settings;

    /// <summary>The ordering in use.</summary>
    public StreamOrder Order { get; } = order;

    /// <summary>Chunks whose data is on the GPU, with the LOD they hold.</summary>
    public IEnumerable<(ChunkKey Key, int Lod)> Resident =>
        _slots.Where(s => s.Value.ResidentLod >= 0).Select(s => (s.Key, s.Value.ResidentLod));

    /// <summary>The LOD resident for a chunk, or -1 if none is.</summary>
    public int ResidentLod(ChunkKey key) => _slots.TryGetValue(key, out var s) ? s.ResidentLod : -1;

    /// <summary>Runs one frame of scheduling for the given viewers and reports what it did.</summary>
    public StreamFrame Step(IReadOnlyList<StreamViewer> viewers)
    {
        _frame++;
        var wanted = Wanted(viewers);

        // Drop what no viewer wants, with a margin so a viewer sitting on a ring edge does not load and drop forever.
        var evicted = 0;
        foreach (var key in _slots.Keys.Order().ToList())
        {
            if (wanted.ContainsKey(key))
            {
                continue;
            }

            var ring = viewers.Min(v => key.Ring(ChunkKey.At(v.Position, Settings.ChunkSize)));
            if (ring > Settings.OuterRing + Settings.EvictMargin)
            {
                _slots.Remove(key);
                evicted++;
            }
        }

        // Finish reads that are done.
        foreach (var slot in _slots.Values)
        {
            if (slot.ReadingLod >= 0 && slot.ReadDoneFrame <= _frame)
            {
                slot.ReadyLod = slot.ReadingLod;
                slot.ReadingLod = -1;
            }
        }

        var queue = wanted
            .Where(w => !_slots.TryGetValue(w.Key, out var s) || s.ResidentLod != w.Value.Lod)
            .OrderBy(w => w.Value.Priority).ThenBy(w => w.Key)
            .ToList();

        // Upload ready chunks in priority order, within the frame's budget.
        var spent = 0;
        var uploads = 0;
        foreach (var (key, want) in queue)
        {
            if (!_slots.TryGetValue(key, out var slot) || slot.ReadyLod != want.Lod)
            {
                continue;
            }

            var cost = StreamSettings.UploadCost(want.Lod);
            if (spent + cost > Settings.UploadBudget)
            {
                // A finer chunk that does not fit waits; a cheaper one further down may still fit this frame.
                continue;
            }

            spent += cost;
            uploads++;
            slot.ResidentLod = want.Lod;
            slot.ReadyLod = -1;
        }

        // Start background reads in priority order, up to the in-flight cap.
        var inFlight = _slots.Values.Count(s => s.ReadingLod >= 0);
        var started = 0;
        foreach (var (key, want) in queue)
        {
            if (inFlight >= Settings.MaxReadsInFlight)
            {
                break;
            }

            if (!_slots.TryGetValue(key, out var slot))
            {
                slot = new Slot();
                _slots[key] = slot;
            }

            if (slot.ResidentLod == want.Lod || slot.ReadyLod == want.Lod || slot.ReadingLod == want.Lod)
            {
                continue;
            }

            slot.ReadingLod = want.Lod;
            slot.ReadyLod = -1;
            slot.ReadDoneFrame = _frame + Settings.ReadFrames;
            inFlight++;
            started++;
        }

        return new StreamFrame(_frame, spent, uploads, started, evicted, wanted.Count);
    }

    /// <summary>Counts chunks a viewer should see at full detail that are not resident at all (holes).</summary>
    public int HolesAround(StreamViewer viewer, int rings, bool aheadOnly)
    {
        var centre = ChunkKey.At(viewer.Position, Settings.ChunkSize);
        var dir = Flat(viewer.Velocity);
        var holes = 0;
        for (var dz = -rings; dz <= rings; dz++)
        {
            for (var dx = -rings; dx <= rings; dx++)
            {
                var key = new ChunkKey(centre.X + dx, centre.Z + dz);
                if (aheadOnly && Vec3d.Dot(Flat(key.Centre(Settings.ChunkSize) - viewer.Position), dir) <= 0)
                {
                    continue;
                }

                if (ResidentLod(key) < 0)
                {
                    holes++;
                }
            }
        }

        return holes;
    }

    private Dictionary<ChunkKey, Want> Wanted(IReadOnlyList<StreamViewer> viewers)
    {
        var wanted = new Dictionary<ChunkKey, Want>();
        var r = Settings.OuterRing;
        foreach (var v in viewers)
        {
            var centre = ChunkKey.At(v.Position, Settings.ChunkSize);
            var dir = Flat(v.Velocity);
            for (var dz = -r; dz <= r; dz++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    var key = new ChunkKey(centre.X + dx, centre.Z + dz);
                    var lod = Settings.LodFor(key.Ring(centre));
                    var to = Flat(key.Centre(Settings.ChunkSize) - v.Position);
                    var priority = to.Length;
                    if (Order == StreamOrder.AheadFirst && priority > 0)
                    {
                        priority -= Settings.AheadMetres * System.Math.Max(0, Vec3d.Dot(to * (1 / priority), dir));
                    }

                    // Several viewers: the finest LOD and the most urgent priority win.
                    if (!wanted.TryGetValue(key, out var w) || lod < w.Lod || (lod == w.Lod && priority < w.Priority))
                    {
                        wanted[key] = new Want(lod, priority);
                    }
                }
            }
        }

        return wanted;
    }

    private static Vec3d Flat(Vec3d v)
    {
        var f = new Vec3d(v.X, 0, v.Z);
        var len = f.Length;
        return len > 0 ? f * (1 / len) : Vec3d.Zero;
    }

    private readonly record struct Want(int Lod, double Priority);

    private sealed class Slot
    {
        public int ResidentLod = -1;
        public int ReadyLod = -1;
        public int ReadingLod = -1;
        public long ReadDoneFrame;
    }
}

/// <summary>What one frame of streaming did.</summary>
/// <param name="Frame">The frame number, from 1.</param>
/// <param name="UploadSpent">Upload cost spent this frame (never over the budget).</param>
/// <param name="Uploads">Chunks made resident this frame.</param>
/// <param name="ReadsStarted">Background reads started this frame.</param>
/// <param name="Evicted">Chunks dropped this frame.</param>
/// <param name="Wanted">Chunks any viewer wants.</param>
public readonly record struct StreamFrame(long Frame, int UploadSpent, int Uploads, int ReadsStarted, int Evicted, int Wanted);
