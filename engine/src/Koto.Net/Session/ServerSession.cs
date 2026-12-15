using Koto.Math;
using Koto.Net.Interest;
using Koto.Net.LagComp;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Transport;
using Koto.Net.Wire;
using Koto.Sim;

namespace Koto.Net.Session;

/// <summary>
/// The authoritative server. Each tick it reads packets, runs the game with every client's input for that tick,
/// records hitboxes for lag compensation, and sends each client a snapshot of what its interest grid says matters,
/// delta-compressed against what that client has acknowledged and packed by priority into its bandwidth budget.
/// Land edits arrive as requests, are checked, applied, logged to the world store and sent to every client as
/// commands; chunk hashes are checked every second and a mismatched chunk is sent whole.
/// </summary>
public sealed class ServerSession : IDisposable
{
    internal const ushort Magic = 0x544B; // "KT"

    private readonly IDatagramTransport _transport;
    private readonly IServerGame _game;
    private readonly NetConfig _cfg;
    private readonly WorldStore? _store;
    private readonly ulong _secret;
    private readonly Dictionary<long, Remote> _byAddress = [];
    private readonly SortedDictionary<int, Remote> _byId = [];
    private readonly List<int> _ids = [];
    private readonly SortedDictionary<int, (IAiPilot Pilot, uint Entity)> _ai = [];
    private readonly List<int> _players = [];
    private readonly List<ReplicatedEntity> _lastWorld = [];
    private readonly Dictionary<ulong, int> _held = [];
    private readonly ServerTick _tick;
    private readonly HitboxHistory _hitboxes;
    private readonly InterestGrid _grid;
    private readonly List<ReplicatedEntity> _entities = [];
    private readonly Dictionary<uint, ReplicatedEntity> _entityById = [];
    private readonly HashSet<ChunkKey> _dirty = [];
    private readonly List<ChunkKey> _dirtyOrder = [];
    private readonly List<(long Seq, ChunkKey Key)> _recentEdits = [];
    private readonly ByteWriter _w = new(2048);
    private readonly ByteWriter _payload = new(2048);
    private readonly SimClock _clock = new();
    private uint _rng;
    private int _nextClientId = 1;
    private double _now;

    /// <summary>Start a server on a transport.</summary>
    /// <param name="transport">Where packets come and go.</param>
    /// <param name="game">The game.</param>
    /// <param name="config">Rates and limits.</param>
    /// <param name="store">The world store, to restore land from and log edits to (null: land is not kept).</param>
    /// <param name="seed">Seed for connection tokens and salts.</param>
    public ServerSession(IDatagramTransport transport, IServerGame game, NetConfig? config = null, WorldStore? store = null, uint seed = 1)
    {
        _transport = transport;
        _game = game;
        _cfg = config ?? new NetConfig();
        _store = store;
        _rng = seed;
        _secret = ((ulong)Next32() << 32) | Next32();
        _tick = new ServerTick(this);
        _hitboxes = new HitboxHistory(_cfg.LagCompTicks);
        _grid = new InterestGrid(_cfg.CellSize);
        PersonSeats = _cfg.MaxClients;
        if (store is not null && game.Land is { } land)
        {
            EditSeq = store.Restore(land, _dirty);
            _dirtyOrder.AddRange(_dirty.OrderBy(k => k.X).ThenBy(k => k.Z));
        }
    }

    /// <summary>The newest tick run.</summary>
    public uint Tick { get; private set; }

    /// <summary>The sequence number of the newest land edit.</summary>
    public long EditSeq { get; private set; }

    /// <summary>The counters.</summary>
    public ServerStats Stats { get; } = new();

    /// <summary>Rates and limits.</summary>
    public NetConfig Config => _cfg;

    /// <summary>Connected clients (people), by id.</summary>
    public IReadOnlyList<int> ClientIds => _ids;

    /// <summary>AI players the host owns, by id (negative numbers, so they never clash with clients).</summary>
    public IReadOnlyCollection<int> AiIds => _ai.Keys;

    /// <summary>Every player in the game: AI players first, then clients.</summary>
    public IReadOnlyList<int> PlayerIds => _players;

    /// <summary>How many people may connect. The host page sets it from its person seats; more are refused as full.</summary>
    public int PersonSeats { get; set; }

    /// <summary>
    /// What takes over a person's seat when their connection drops (null: the seat closes and their character goes).
    /// It gets the seat's player id. The AI keeps the same id and character until the person connects again with the
    /// same <see cref="ClientSession.PlayerKey"/> and takes them back. A person who leaves on purpose frees the seat.
    /// </summary>
    public Func<int, IAiPilot>? SeatHolder { get; set; }

    /// <summary>Seats an AI is holding for a dropped person, by player id.</summary>
    public IReadOnlyCollection<int> HeldSeats => _held.Values;

    /// <summary>Raised when an AI takes over a dropped person's seat (the player id).</summary>
    public event Action<int>? SeatHeld;

    /// <summary>Raised when a person takes their held seat back (the player id).</summary>
    public event Action<int>? SeatReclaimed;

    /// <summary>Raised when a player joins: its id, and whether it is an AI.</summary>
    public event Action<int, bool>? Joined;

    /// <summary>Raised when a player leaves: its id and why.</summary>
    public event Action<int, LeaveReason>? Left;

    /// <summary>Add an AI player the host owns. It joins the game at once, like a client that never lags.</summary>
    /// <param name="pilot">What decides its inputs.</param>
    /// <returns>Its player id (negative).</returns>
    public int AddAi(IAiPilot pilot)
    {
        int id = -1;
        while (_ai.ContainsKey(id))
        {
            id--;
        }

        uint entity = _game.OnJoin(id);
        _ai[id] = (pilot, entity);
        RebuildPlayers();
        Joined?.Invoke(id, true);
        return id;
    }

    /// <summary>Remove an AI player (its seat closed, or a person takes it).</summary>
    /// <param name="id">Its player id.</param>
    public bool RemoveAi(int id)
    {
        if (!_ai.Remove(id))
        {
            return false;
        }

        foreach (var (key, seat) in _held)
        {
            if (seat == id)
            {
                _held.Remove(key);
                break;
            }
        }

        RebuildPlayers();
        _game.OnLeave(id);
        Left?.Invoke(id, LeaveReason.Removed);
        return true;
    }

    private void RebuildPlayers()
    {
        _players.Clear();
        _players.AddRange(_ai.Keys.Where(k => k < 0).OrderByDescending(k => k));
        _players.AddRange(_ai.Keys.Where(k => k > 0).Concat(_byId.Keys).Order());
    }

    /// <summary>Chunks that differ from fresh land.</summary>
    public IReadOnlyCollection<ChunkKey> DirtyChunks => _dirty;

    /// <summary>The server's view of one client.</summary>
    /// <param name="clientId">The client.</param>
    public ClientLink? Link(int clientId) => _byId.TryGetValue(clientId, out var r) ? r.Info : null;

    /// <summary>Run as many ticks as real time asks for (a host's main loop).</summary>
    /// <param name="now">The host's clock, seconds.</param>
    /// <param name="elapsed">Seconds since the last call.</param>
    public void Update(double now, double elapsed)
    {
        int n = _clock.Advance(elapsed);
        for (int i = 0; i < n; i++)
        {
            RunTick(now);
        }

        if (n == 0)
        {
            Receive(now);
        }
    }

    /// <summary>Run exactly one tick: receive, step the game, record hitboxes, send.</summary>
    /// <param name="now">The host's clock, seconds.</param>
    public void RunTick(double now)
    {
        _now = now;
        Receive(now);
        Tick++;
        _tick.Tick = Tick;
        _tick.Inputs.Clear();
        foreach (var r in _byId.Values)
        {
            _tick.Inputs[r.Id] = r.Inputs.Take(Tick);
        }

        foreach (var (id, ai) in _ai)
        {
            var self = _entityById.TryGetValue(ai.Entity, out var e) ? e.State : default;
            _tick.Inputs[id] = ai.Pilot.Think(new AiView(Tick, self, _lastWorld)) with { Tick = Tick };
        }

        _game.Step(_tick);

        _entities.Clear();
        _entityById.Clear();
        _game.Collect(_entities);
        _grid.Clear();
        var boxes = new List<Hitbox>();
        foreach (var e in _entities)
        {
            _entityById[e.State.Id] = e;
            _grid.Add(e.State.Id, e.State.Position);
            if (e.HitRadius > 0)
            {
                boxes.Add(new Hitbox(e.State.Id, e.State.Position, e.HitRadius));
            }
        }

        _hitboxes.Record(Tick, boxes);
        _lastWorld.Clear();
        _lastWorld.AddRange(_entities);

        foreach (var r in _byId.Values.ToList())
        {
            if (now - r.Conn.LastHeard > _cfg.TimeoutSeconds)
            {
                Drop(r, timedOut: true);
                continue;
            }

            Send(r, now);
        }
    }

    /// <summary>Tell every client goodbye and stop.</summary>
    public void Dispose()
    {
        foreach (var r in _byId.Values)
        {
            _w.Clear();
            Header(_w, PacketType.Disconnect);
            _w.U32(r.Salt);
            _transport.Send(r.Address, _w.Span);
        }

        _byId.Clear();
        _byAddress.Clear();
    }

    /// <summary>The player key a connected client gave (0: anonymous or not connected).</summary>
    /// <param name="clientId">The client.</param>
    public ulong KeyOf(int clientId) => _byId.TryGetValue(clientId, out var r) ? r.Key : 0;

    /// <summary>The entity a player (a person or an AI) controls (0: none).</summary>
    /// <param name="playerId">The player.</param>
    public uint EntityOfPlayer(int playerId) => EntityOf(playerId);

    internal uint EntityOf(int clientId) =>
        _byId.TryGetValue(clientId, out var r) ? r.Entity : _ai.TryGetValue(clientId, out var ai) ? ai.Entity : 0;

    internal uint? Shoot(int clientId, PlayerInput input, Vec3d origin, Vec3d dir, double maxDistance, bool compensate)
    {
        if (!_byId.TryGetValue(clientId, out var r))
        {
            // An AI player lives on the server: it sees the present, so nothing is rewound.
            if (_ai.TryGetValue(clientId, out var ai))
            {
                Stats.Shots++;
                return _hitboxes.Raycast((long)(Tick - 1) << 8, origin, dir, maxDistance, ai.Entity);
            }

            return null;
        }

        Stats.Shots++;
        long at = compensate
            ? _hitboxes.RewindTo(Tick - 1, r.Conn.RoundTrip, _cfg.InterpolationTicks, input.ViewTick, _cfg.LagCompToleranceTicks, _cfg.TickHz)
            : (long)(Tick - 1) << 8;
        return _hitboxes.Raycast(at, origin, dir, maxDistance, r.Entity);
    }

    /// <summary>A land edit an AI player (or the host's own code) asks for, checked by the game like a client's.</summary>
    /// <param name="playerId">Who asks.</param>
    /// <param name="edit">The edit.</param>
    /// <returns>True if the game allowed it and it was applied.</returns>
    public bool RequestEdit(int playerId, in EditCommand edit)
    {
        if (_game.Land is null || !_game.AllowEdit(playerId, edit))
        {
            Stats.EditsRefused++;
            return false;
        }

        ApplyEdit(edit);
        return true;
    }

    internal void ApplyEdit(in EditCommand edit)
    {
        if (_game.Land is not { } land)
        {
            return;
        }

        land.Apply(edit);
        EditSeq++;
        Stats.Edits++;
        var touched = new List<ChunkKey>();
        land.Affected(edit, touched);
        foreach (var k in touched)
        {
            if (_dirty.Add(k))
            {
                _dirtyOrder.Add(k);
            }

            _recentEdits.Add((EditSeq, k));
        }

        if (_recentEdits.Count > 4096)
        {
            _recentEdits.RemoveRange(0, 2048);
        }

        _store?.Append(EditSeq, edit);
        if (_store is not null && _store.SinceSnapshot >= _store.SnapshotEvery)
        {
            _store.Snapshot(land, _dirty, EditSeq);
        }

        var w = new ByteWriter(32);
        w.U8((byte)ReliableKind.Edit);
        w.VarU((ulong)EditSeq);
        edit.Write(w);
        foreach (var r in _byId.Values)
        {
            r.Conn.QueueReliable(w.Span);
            Stats.EditBytes += w.Length;
        }
    }

    private uint Next32()
    {
        Mulberry32.Next(ref _rng);
        return _rng * 2654435761u;
    }

    internal static void Header(ByteWriter w, PacketType type)
    {
        w.U16(Magic);
        w.U8(NetLayer.ProtocolVersion);
        w.U8((byte)type);
    }

    private ulong Token(NetAddress a, ulong nonce)
    {
        var h = new StateHasher();
        h.Add(_secret);
        h.Add(a.Value);
        h.Add(nonce);
        return h.Value;
    }

    private void Receive(double now)
    {
        while (_transport.TryReceive(out var from, out var data))
        {
            try
            {
                Handle(from, data, now);
            }
            catch (WireException)
            {
                Stats.BadPackets++;
                if (_byAddress.TryGetValue(from.Value, out var r))
                {
                    r.Info.Violations++;
                }
            }
        }
    }

    private void Handle(NetAddress from, byte[] data, double now)
    {
        var rd = new ByteReader(data);
        if (data.Length > NetLayer.MaxDatagram || rd.U16() != Magic)
        {
            throw new WireException("not a Koto packet");
        }

        byte version = rd.U8();
        var type = (PacketType)rd.U8();
        _byAddress.TryGetValue(from.Value, out var known);
        switch (type)
        {
            case PacketType.ConnectRequest:
                {
                    ulong nonce = rd.U64();
                    _w.Clear();
                    if (version != NetLayer.ProtocolVersion)
                    {
                        Header(_w, PacketType.Deny);
                        _w.U8((byte)DenyReason.Version);
                    }
                    else if (known is not null)
                    {
                        WriteAccept(_w, known, nonce);
                    }
                    else
                    {
                        // Stateless challenge: nothing is kept until the client echoes a token only we can make.
                        Header(_w, PacketType.Challenge);
                        _w.U64(nonce);
                        _w.U64(Token(from, nonce));
                    }

                    _transport.Send(from, _w.Span);
                    return;
                }

            case PacketType.ChallengeResponse:
                {
                    ulong nonce = rd.U64();
                    ulong token = rd.U64();
                    ulong key = rd.Remaining >= 8 ? rd.U64() : 0;
                    if (version != NetLayer.ProtocolVersion || token != Token(from, nonce))
                    {
                        throw new WireException("bad token");
                    }

                    _w.Clear();
                    if (known is null && key != 0 && _byId.Values.FirstOrDefault(o => o.Key == key) is { } stale)
                    {
                        // The same person from a new address (their old link has not timed out yet): hold, then reclaim.
                        Drop(stale, timedOut: true);
                    }

                    if (known is null)
                    {
                        bool reclaim = key != 0 && _held.ContainsKey(key);
                        if (!reclaim && _byId.Count + _held.Count >= System.Math.Min(_cfg.MaxClients, PersonSeats))
                        {
                            Header(_w, PacketType.Deny);
                            _w.U8((byte)DenyReason.Full);
                            _transport.Send(from, _w.Span);
                            return;
                        }

                        known = Admit(from, now, key);
                    }

                    WriteAccept(_w, known, nonce);
                    _transport.Send(from, _w.Span);
                    return;
                }

            case PacketType.Data:
                {
                    uint salt = rd.U32();
                    if (known is null || salt != known.Salt)
                    {
                        // Someone we don't know (likely a client of this server before it restarted): tell it to reconnect.
                        _w.Clear();
                        Header(_w, PacketType.Disconnect);
                        _w.U32(salt);
                        _transport.Send(from, _w.Span);
                        throw new WireException("data from a stranger");
                    }

                    if (!known.Conn.ReadPacket(ref rd, now, out var payload, out _))
                    {
                        return;
                    }

                    AfterAcks(known);
                    if (payload.Length > 0)
                    {
                        var pr = new ByteReader(payload);
                        if ((UnreliableKind)pr.U8() == UnreliableKind.Inputs)
                        {
                            ReadInputs(known, ref pr, now);
                        }
                    }

                    while (known.Conn.TryTakeReliable(out var msg))
                    {
                        ReadReliable(known, msg, now);
                    }

                    return;
                }

            case PacketType.Disconnect:
                if (known is not null && rd.U32() == known.Salt)
                {
                    Drop(known, timedOut: false);
                }

                return;
            default:
                throw new WireException("unexpected packet type");
        }
    }

    private void WriteAccept(ByteWriter w, Remote r, ulong nonce)
    {
        Header(w, PacketType.Accept);
        w.U64(nonce);
        w.U32(r.Salt);
        w.VarU((ulong)r.Id);
    }

    private Remote Admit(NetAddress from, double now, ulong key)
    {
        int heldId = 0;
        bool reclaim = key != 0 && _held.Remove(key, out heldId);
        int id = reclaim ? heldId : _nextClientId++;
        var r = new Remote(id, from, Next32() | 1, now, new InputBuffer(i => _game.Validate(id, i))) { Key = key };
        r.Conn.Touch(now);
        _byAddress[from.Value] = r;
        _byId[id] = r;
        _ids.Clear();
        _ids.AddRange(_byId.Keys);
        if (reclaim)
        {
            // The AI that held the seat steps aside: same player id, same character, no leave or join for the game.
            r.Entity = _ai[id].Entity;
            _ai.Remove(id);
        }
        else
        {
            r.Entity = _game.OnJoin(id);
        }

        RebuildPlayers();
        r.Info.Entity = r.Entity;
        r.Info.JoinedAt = now;
        if (reclaim)
        {
            SeatReclaimed?.Invoke(id);
        }
        else
        {
            Joined?.Invoke(id, false);
        }

        // Welcome, then every chunk that differs from fresh land, then the edit sequence they bring the client to.
        // Edits made after this point follow in the same ordered stream.
        var w = new ByteWriter(64);
        w.U8((byte)ReliableKind.Welcome);
        w.VarU((ulong)id);
        w.VarU(r.Entity);
        w.VarU(Tick);
        r.Conn.QueueReliable(w.Span);
        if (_game.Land is { } land)
        {
            foreach (var k in _dirtyOrder)
            {
                QueueChunk(r, land, k);
            }

            w.Clear();
            w.U8((byte)ReliableKind.SyncDone);
            w.VarU((ulong)EditSeq);
            r.Conn.QueueReliable(w.Span);
        }

        return r;
    }

    private void QueueChunk(Remote r, IChunkWorld land, ChunkKey k)
    {
        var w = new ByteWriter(1024);
        w.U8((byte)ReliableKind.ChunkData);
        w.VarU((ulong)EditSeq);
        w.VarS(k.X);
        w.VarS(k.Z);
        w.Blob(ChunkCodec.Pack(land.Save(k)));
        r.Conn.QueueReliable(w.Span);
        r.Info.ChunkBytesQueued += w.Length;
    }

    private void Drop(Remote r, bool timedOut)
    {
        _byAddress.Remove(r.Address.Value);
        _byId.Remove(r.Id);
        _ids.Clear();
        _ids.AddRange(_byId.Keys);
        if (timedOut)
        {
            Stats.TimedOut++;
        }

        if (timedOut && r.Key != 0 && SeatHolder is { } holder && r.Entity != 0)
        {
            // A drop, not a goodbye: an AI plays the character until the person comes back.
            _ai[r.Id] = (holder(r.Id), r.Entity);
            _held[r.Key] = r.Id;
            RebuildPlayers();
            SeatHeld?.Invoke(r.Id);
            return;
        }

        RebuildPlayers();
        _game.OnLeave(r.Id);
        Left?.Invoke(r.Id, timedOut ? LeaveReason.TimedOut : LeaveReason.Left);
    }

    private bool RateOk(Remote r, ref int counter, int perSecond, double now)
    {
        if (now - r.WindowStart >= 1)
        {
            r.WindowStart = now;
            r.InputPackets = 0;
            r.EditRequests = 0;
        }

        if (++counter > perSecond)
        {
            Stats.RateLimited++;
            r.Info.Violations++;
            return false;
        }

        return true;
    }

    private void ReadInputs(Remote r, ref ByteReader pr, double now)
    {
        if (!RateOk(r, ref r.InputPackets, _cfg.MaxInputPacketsPerSecond, now))
        {
            return;
        }

        uint newest = (uint)pr.VarU();
        int count = pr.VarCount(32);
        for (int i = 0; i < count; i++)
        {
            uint t = newest - (uint)i;
            var input = PlayerInput.Read(ref pr, t);
            if (t > 0)
            {
                r.Inputs.Add(input, Tick, _cfg.TickHz * 2);
            }
        }

        int slack = (int)((long)newest - Tick);
        r.MinSlack = System.Math.Min(r.MinSlack, slack);
    }

    private void ReadReliable(Remote r, byte[] msg, double now)
    {
        var rd = new ByteReader(msg);
        switch ((ReliableKind)rd.U8())
        {
            case ReliableKind.EditRequest:
                {
                    var e = EditCommand.Read(ref rd);
                    if (!RateOk(r, ref r.EditRequests, _cfg.MaxEditsPerSecond, now))
                    {
                        return;
                    }

                    if (_game.Land is null || !_game.AllowEdit(r.Id, e))
                    {
                        Stats.EditsRefused++;
                        return;
                    }

                    ApplyEdit(e);
                    return;
                }

            case ReliableKind.ChunkMismatch:
                {
                    var k = new ChunkKey(rd.VarS32(), rd.VarS32());
                    if (_game.Land is not { } land || !RateOk(r, ref r.EditRequests, _cfg.MaxEditsPerSecond * 2, now))
                    {
                        return;
                    }

                    if (land.Chunks.Contains(k))
                    {
                        int before = r.Info.ChunkBytesQueued;
                        QueueChunk(r, land, k);
                        Stats.ChunkFixes++;
                        Stats.ChunkFixBytes += r.Info.ChunkBytesQueued - before;
                    }

                    return;
                }

            default:
                throw new WireException("unexpected reliable message");
        }
    }

    private void AfterAcks(Remote r)
    {
        var acked = new List<ushort>();
        r.Conn.DrainAcked(acked);
        foreach (ushort seq in acked)
        {
            if (!r.SentSnaps.Remove(seq, out var snap))
            {
                continue;
            }

            foreach (var (id, s) in snap.States)
            {
                if (r.Known.TryGetValue(id, out var k) && (k.Base is null || IsNewer(snap.Id, k.BaseSnap)) && k.Generation == snap.Generations[id])
                {
                    k.Base = s;
                    k.BaseSnap = snap.Id;
                }
            }

            foreach (uint id in snap.Removals)
            {
                if (r.Removing.TryGetValue(id, out uint gen) && gen == snap.RemovalGenerations[id])
                {
                    r.Removing.Remove(id);
                }
            }
        }

        // Snapshots never acked (lost) are forgotten after a while.
        if (r.SentSnaps.Count > 512)
        {
            foreach (var key in r.SentSnaps.Keys.Take(256).ToList())
            {
                r.SentSnaps.Remove(key);
            }
        }
    }

    private static bool IsNewer(uint a, uint b) => a != b && a - b < 0x80000000u;

    private void Send(Remote r, double now)
    {
        _payload.Clear();
        bool snapshotTick = (Tick + (uint)r.Id) % (uint)_cfg.SnapshotEveryTicks == 0;
        int recent = r.BytesLastSecond();
        int perSnapshot = _cfg.BudgetBitsPerSecond / 8 / (_cfg.TickHz / _cfg.SnapshotEveryTicks);
        const int Overhead = 16 + 32 + SimSocket.HeaderBytes;
        if (snapshotTick)
        {
            // Everything sent since the last snapshot, and some room for waiting reliable data, comes out of this
            // snapshot's share of the budget, so the typical rate holds whatever else is going on.
            int budget = perSnapshot - Overhead - r.BytesSinceSnapshot - System.Math.Min(r.Conn.ReliableBacklog, 200);
            WriteSnapshot(r, _payload, System.Math.Max(160, budget));
            if (Tick - r.LastHashTick >= (uint)_cfg.HashCheckEveryTicks && r.Info.Synced(EditSeq))
            {
                QueueHashCheck(r);
            }
        }
        else if (r.Conn.ReliableBacklog == 0 || recent + NetLayer.MaxDatagram > _cfg.PeakBitsPerSecond / 8)
        {
            r.Tick(0);
            return;
        }

        _w.Clear();
        Header(_w, PacketType.Data);
        _w.U32(r.Salt);
        int room = NetLayer.MaxDatagram - Overhead - _payload.Length;
        int share = snapshotTick
            ? perSnapshot - Overhead - _payload.Length - r.BytesSinceSnapshot
            : (_cfg.PeakBitsPerSecond / 8) - recent - Overhead;
        ushort seq = r.Conn.WritePacket(_w, _payload.Span, now, System.Math.Max(0, System.Math.Min(room, share)));
        if (snapshotTick)
        {
            r.SentSnaps[seq] = r.LastSnap!;
            Stats.Snapshots++;
        }

        _transport.Send(r.Address, _w.Span);
        r.Tick(_w.Length + SimSocket.HeaderBytes);
        r.BytesSinceSnapshot = snapshotTick ? 0 : r.BytesSinceSnapshot + _w.Length + SimSocket.HeaderBytes;
    }

    private void QueueHashCheck(Remote r)
    {
        if (_game.Land is not { } land)
        {
            return;
        }

        r.LastHashTick = Tick;
        var keys = new SortedSet<(int, int)>();
        foreach (var (seq, k) in _recentEdits)
        {
            if (seq > r.LastHashEditSeq)
            {
                keys.Add((k.X, k.Z));
            }
        }

        r.LastHashEditSeq = EditSeq;
        for (int i = 0; i < 4 && _dirtyOrder.Count > 0; i++)
        {
            var k = _dirtyOrder[r.HashCursor++ % _dirtyOrder.Count];
            keys.Add((k.X, k.Z));
        }

        // a chunk still laying in a change is checked once it settles
        keys.RemoveWhere(k => land.Busy(new ChunkKey(k.Item1, k.Item2)));

        if (keys.Count == 0)
        {
            return;
        }

        var w = new ByteWriter(16 + (keys.Count * 14));
        w.U8((byte)ReliableKind.HashCheck);
        w.VarU((ulong)EditSeq);
        w.VarU((ulong)keys.Count);
        foreach (var (x, z) in keys)
        {
            w.VarS(x);
            w.VarS(z);
            w.U64(land.Hash(new ChunkKey(x, z)));
        }

        r.Conn.QueueReliable(w.Span);
    }

    private void WriteSnapshot(Remote r, ByteWriter w, int budget)
    {
        uint snapId = ++r.NextSnapId;
        var snap = new SentSnapshot(snapId);
        r.LastSnap = snap;
        w.U8((byte)UnreliableKind.Snapshot);
        w.VarU(Tick);
        w.VarU(snapId);
        w.VarU(r.Entity);
        w.VarS(r.MinSlack == int.MaxValue ? ClientSession.NoSlack : r.MinSlack);
        r.MinSlack = int.MaxValue;

        // Who is relevant: everything within the radius of what the client controls.
        var center = _entityById.TryGetValue(r.Entity, out var own) ? own.State.Position : Vec3d.Zero;
        var near = new List<(uint Id, double Distance)>();
        _grid.Query(center, _cfg.RelevanceRadius, near);
        var relevant = new HashSet<uint>();
        foreach (var (id, _) in near)
        {
            relevant.Add(id);
        }

        // Things the client knows that are gone or out of range get a removal, sent until acked.
        foreach (var id in r.Known.Keys.ToList())
        {
            if (!relevant.Contains(id))
            {
                r.Removing[id] = r.Known[id].Generation;
                r.Known.Remove(id);
            }
        }

        var removals = r.Removing.Keys.OrderBy(i => i).Take(64).ToList();
        w.VarU((ulong)removals.Count);
        foreach (uint id in removals)
        {
            w.VarU(id);
            snap.Removals.Add(id);
            snap.RemovalGenerations[id] = r.Removing[id];
        }

        // Priority: every relevant thing's accumulator grows each snapshot by importance, more when near.
        var order = new List<(double Acc, uint Id)>();
        foreach (var (id, dist) in near)
        {
            var e = _entityById[id];
            if (!r.Known.TryGetValue(id, out var k))
            {
                uint gen = r.Removing.Remove(id, out uint g) ? g + 1 : 0;
                k = new KnownEntity { Generation = gen };
                r.Known[id] = k;
            }

            if (k.Base is { } b && b == e.State && id != r.Entity)
            {
                k.Wait = 0;
                k.Acc = 0;
                continue;
            }

            k.Acc += (e.Importance * (1 - (dist / _cfg.RelevanceRadius))) + 0.15;
            order.Add((id == r.Entity ? double.MaxValue : k.Acc, id));
        }

        order.Sort((a, b) => b.Acc != a.Acc ? b.Acc.CompareTo(a.Acc) : a.Id.CompareTo(b.Id));
        foreach (var (_, id) in order)
        {
            var k = r.Known[id];
            var s = _entityById[id].State;
            int mark = w.Length;
            w.VarU(id + 1);
            uint age = k.Base is null ? 0 : snapId - k.BaseSnap;
            if (age > 255)
            {
                age = 0;
            }

            w.U8((byte)age);
            DeltaCodec.Write(w, s, age == 0 ? null : k.Base);
            if (w.Length > budget && id != r.Entity)
            {
                w.Truncate(mark);
                k.Wait++;
                continue;
            }

            k.Acc = 0;
            k.Wait = 0;
            snap.States.Add((id, s));
            snap.Generations[id] = k.Generation;
        }

        w.VarU(0);
        int maxWait = 0;
        foreach (var k in r.Known.Values)
        {
            maxWait = System.Math.Max(maxWait, k.Wait);
        }

        r.Info.MaxStarvation = System.Math.Max(r.Info.MaxStarvation, maxWait);
        Stats.MaxStarvation = System.Math.Max(Stats.MaxStarvation, maxWait);
    }

    private sealed class KnownEntity
    {
        public double Acc { get; set; }

        public int Wait { get; set; }

        public EntityState? Base { get; set; }

        public uint BaseSnap { get; set; }

        public uint Generation { get; set; }
    }

    private sealed class SentSnapshot(uint id)
    {
        public uint Id { get; } = id;

        public List<(uint Id, EntityState State)> States { get; } = [];

        public Dictionary<uint, uint> Generations { get; } = [];

        public List<uint> Removals { get; } = [];

        public Dictionary<uint, uint> RemovalGenerations { get; } = [];
    }

    private sealed class Remote(int id, NetAddress address, uint salt, double now, InputBuffer inputs)
    {
        private readonly int[] _bytes = new int[SimLayer.TickHz];
        private int _slot;
        private int _sum;

        public int Id { get; } = id;

        public NetAddress Address { get; } = address;

        public ulong Key { get; init; }

        public uint Salt { get; } = salt;

        public Connection Conn { get; } = new();

        public InputBuffer Inputs { get; } = inputs;

        public ClientLink Info { get; } = new(id);

        public uint Entity { get; set; }

        public Dictionary<uint, KnownEntity> Known { get; } = [];

        public Dictionary<uint, uint> Removing { get; } = [];

        public Dictionary<ushort, SentSnapshot> SentSnaps { get; } = [];

        public SentSnapshot? LastSnap { get; set; }

        public uint NextSnapId { get; set; }

        public double WindowStart { get; set; } = now;

        public int InputPackets;

        public int EditRequests;

        public int MinSlack { get; set; } = int.MaxValue;

        public int BytesSinceSnapshot { get; set; }

        public uint LastHashTick { get; set; }

        public long LastHashEditSeq { get; set; }

        public int HashCursor { get; set; }

        public void Tick(int bytes)
        {
            _slot = (_slot + 1) % _bytes.Length;
            _sum -= _bytes[_slot];
            _bytes[_slot] = bytes;
            _sum += bytes;
            Info.BytesSent += bytes;
            Info.RoundTrip = Conn.RoundTrip;
            Info.InputsMissed = Inputs.Missed;
            Info.PeakBytesPerSecond = System.Math.Max(Info.PeakBytesPerSecond, _sum);
        }

        public int BytesLastSecond() => _sum;
    }
}

/// <summary>What the server knows about one client's link, for the net panel and reports.</summary>
/// <param name="id">The client id.</param>
public sealed class ClientLink(int id)
{
    /// <summary>The client id.</summary>
    public int Id { get; } = id;

    /// <summary>The entity it controls.</summary>
    public uint Entity { get; internal set; }

    /// <summary>When it joined, server clock.</summary>
    public double JoinedAt { get; internal set; }

    /// <summary>Measured round trip, seconds.</summary>
    public double RoundTrip { get; internal set; }

    /// <summary>Bytes sent to it, IP and UDP headers included.</summary>
    public long BytesSent { get; internal set; }

    /// <summary>The most sent to it in any one-second window, bytes.</summary>
    public int PeakBytesPerSecond { get; internal set; }

    /// <summary>Ticks its input did not arrive in time.</summary>
    public int InputsMissed { get; internal set; }

    /// <summary>The longest one of its relevant, changed entities waited, in snapshots.</summary>
    public int MaxStarvation { get; internal set; }

    /// <summary>Bad or rate-limited packets from it.</summary>
    public int Violations { get; internal set; }

    /// <summary>Bytes of chunk data queued to it (join sync and fixes).</summary>
    public int ChunkBytesQueued { get; internal set; }

    internal bool Synced(long editSeq) => editSeq >= 0;
}
