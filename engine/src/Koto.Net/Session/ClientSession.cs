using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Transport;
using Koto.Net.Wire;
using Koto.Sim;

namespace Koto.Net.Session;

/// <summary>The game, as a client runs it.</summary>
public interface IClientGame
{
    /// <summary>The player's input for a tick (a pad, a keyboard, or a bot's autopilot).</summary>
    /// <param name="tick">The tick.</param>
    /// <param name="client">The session, for what the player can see.</param>
    PlayerInput Sample(uint tick, ClientSession client);

    /// <summary>One tick of the controlled entity: the same code the server runs for it.</summary>
    /// <param name="state">State before.</param>
    /// <param name="input">The input.</param>
    EntityState Predict(EntityState state, PlayerInput input);

    /// <summary>
    /// Whether the client's prediction for a tick agrees with the server's state for it. Exactly equal by default, for
    /// games whose whole state fits the replicated one; a game with more state than that (a vehicle's wheels and spin)
    /// compares within a tolerance, and a correction then carries its own state over to the server's.
    /// </summary>
    /// <param name="predicted">What the client predicted.</param>
    /// <param name="server">What the server had.</param>
    bool Same(EntityState predicted, EntityState server) => predicted == server;

    /// <summary>
    /// Once per client tick, before the input is sampled: whatever the client's copy of the world does by itself (land
    /// laying in a change, effects). Not called again when a correction replays ticks.
    /// </summary>
    /// <param name="tick">The tick about to run.</param>
    /// <param name="client">The session.</param>
    void Tick(uint tick, ClientSession client)
    {
    }
}

/// <summary>Where a client is in joining.</summary>
public enum ClientPhase
{
    /// <summary>Asking the server to connect.</summary>
    Connecting,

    /// <summary>Accepted; waiting for the world.</summary>
    Joining,

    /// <summary>Has the land and its own entity; playing.</summary>
    Ready,

    /// <summary>The server refused.</summary>
    Denied,

    /// <summary>The server went away or said goodbye.</summary>
    Disconnected,
}

/// <summary>
/// A client: connects with a challenge, receives the land and snapshots, predicts what it controls with the game's
/// own step and reconciles against the server, draws everything else a little in the past, sends inputs (each
/// packet repeating the newest dozen) and land edit requests, and checks chunk hashes the server sends.
/// It keeps its tick just ahead of the server's, nudging by one tick when the server reports inputs arriving
/// too late or too early.
/// </summary>
public sealed class ClientSession : IDisposable
{
    internal const int NoSlack = 1 << 20;

    private readonly IDatagramTransport _transport;
    private readonly NetAddress _server;
    private readonly IClientGame _game;
    private readonly NetConfig _cfg;
    private readonly IChunkWorld? _land;
    private readonly Connection _conn = new();
    private readonly ByteWriter _w = new(2048);
    private readonly ByteWriter _payload = new(1024);
    private readonly Dictionary<uint, Dictionary<uint, EntityState>> _history = [];
    private readonly Dictionary<uint, Interpolator> _remote = [];
    private readonly ulong _nonce;
    private ulong _token;
    private uint _salt;
    private double _lastConnectSend = double.NegativeInfinity;
    private double _connectStarted = double.NaN;
    private uint _newestSnapId;
    private uint _newestSnapTick;
    private double _newestSnapAt;
    private bool _haveSnap;
    private uint _adjustHoldUntil;
    private uint _tick;
    private bool _ticking;
    private bool _synced;
    private int _skipTicks;
    private uint _idle;
    private double _now;

    /// <summary>Make a client. Call <see cref="RunTick"/> 120 times a second.</summary>
    /// <param name="transport">Its socket.</param>
    /// <param name="server">The server's address on that transport.</param>
    /// <param name="game">The game.</param>
    /// <param name="config">Rates and limits (must match the server's).</param>
    /// <param name="land">This client's copy of the land, fresh from the seed (null: none).</param>
    /// <param name="nonce">A number unique to this attempt.</param>
    public ClientSession(IDatagramTransport transport, NetAddress server, IClientGame game, NetConfig? config = null, IChunkWorld? land = null, ulong nonce = 1)
    {
        _transport = transport;
        _server = server;
        _game = game;
        _cfg = config ?? new NetConfig();
        _land = land;
        _nonce = nonce;
        Predictor = new Predictor(game.Predict, same: game.Same);
    }

    /// <summary>Where joining stands.</summary>
    public ClientPhase Phase { get; private set; } = ClientPhase.Connecting;

    /// <summary>
    /// Who this player is, across reconnects (0: anonymous). A player who drops and connects again with the same key
    /// takes back their seat and character from the AI that held it.
    /// </summary>
    public ulong PlayerKey { get; init; }

    /// <summary>True when the host said goodbye (it closed the game), not just went silent.</summary>
    public bool HostClosed { get; private set; }

    /// <summary>Why the server refused, if it did.</summary>
    public DenyReason? Denied { get; private set; }

    /// <summary>The id the server gave this client.</summary>
    public int ClientId { get; private set; }

    /// <summary>The entity this client controls.</summary>
    public uint Entity { get; private set; }

    /// <summary>Prediction for the controlled entity.</summary>
    public Predictor Predictor { get; }

    /// <summary>The newest state the server sent for the controlled entity (what prediction is checked against).</summary>
    public EntityState? Own { get; private set; }

    /// <summary>Everything else the client knows about, by id.</summary>
    public IReadOnlyDictionary<uint, Interpolator> Remote => _remote;

    /// <summary>The newest land edit applied.</summary>
    public long EditSeq { get; private set; }

    /// <summary>Seconds from the first connect request to <see cref="ClientPhase.Ready"/>.</summary>
    public double JoinSeconds { get; private set; } = double.NaN;

    /// <summary>The counters.</summary>
    public ClientStats Stats { get; } = new();

    /// <summary>Round trip to the server, seconds.</summary>
    public double RoundTrip => _conn.RoundTrip;

    /// <summary>Data packets sent, and how many of them the server has acknowledged (their ratio is the loss).</summary>
    public (long Sent, long Acked) Packets => (_conn.PacketsSent, _conn.PacketsAcked);

    /// <summary>The client's own tick (ahead of the server's).</summary>
    public uint Tick => _tick;

    /// <summary>The server tick the client draws other things at, fractional: just behind the newest snapshot.</summary>
    public double ViewTick => !_haveSnap ? 0 : _newestSnapTick + ((_now - _newestSnapAt) * _cfg.TickHz) - _cfg.InterpolationTicks;

    /// <summary>Where another entity is drawn now (interpolated at <see cref="ViewTick"/>).</summary>
    /// <param name="id">Its id.</param>
    public Vec3d? DrawPosition(uint id) =>
        id == Entity && Predictor.Started ? Predictor.DrawPosition : _remote.TryGetValue(id, out var ip) ? ip.PositionAt(ViewTick) : null;

    /// <summary>Ask the server for a land edit. It applies it (if allowed) and sends it back with everyone else's.</summary>
    /// <param name="edit">The edit.</param>
    public void RequestEdit(in EditCommand edit)
    {
        var w = new ByteWriter(32);
        w.U8((byte)ReliableKind.EditRequest);
        edit.Write(w);
        _conn.QueueReliable(w.Span);
    }

    /// <summary>Run one client tick: receive, predict, send.</summary>
    /// <param name="now">The client's clock, seconds.</param>
    public void RunTick(double now)
    {
        _now = now;
        Receive(now);
        if (Phase == ClientPhase.Connecting)
        {
            if (double.IsNaN(_connectStarted))
            {
                _connectStarted = now;
            }

            if (now - _lastConnectSend >= 0.1)
            {
                _lastConnectSend = now;
                _w.Clear();
                ServerSession.Header(_w, _token == 0 ? PacketType.ConnectRequest : PacketType.ChallengeResponse);
                _w.U64(_nonce);
                if (_token != 0)
                {
                    _w.U64(_token);
                    _w.U64(PlayerKey);
                }

                SendRaw();
            }

            return;
        }

        if (Phase is ClientPhase.Denied or ClientPhase.Disconnected)
        {
            return;
        }

        if (now - _conn.LastHeard > _cfg.TimeoutSeconds)
        {
            Phase = ClientPhase.Disconnected;
            return;
        }

        if (_ticking)
        {
            if (_skipTicks > 0)
            {
                _skipTicks--;
            }
            else
            {
                StepOnce();
            }
        }
        else
        {
            _idle++;
        }

        _payload.Clear();
        bool inputTick = _ticking && _tick % (uint)_cfg.InputEveryTicks == 0;
        if (inputTick)
        {
            _payload.U8((byte)UnreliableKind.Inputs);
            _payload.VarU(_tick);
            int n = 0;
            while (n < _cfg.InputRedundancy && Predictor.TryInput(_tick - (uint)n, out _))
            {
                n++;
            }

            _payload.VarU((ulong)n);
            for (int i = 0; i < n; i++)
            {
                Predictor.TryInput(_tick - (uint)i, out var input);
                input.Write(_payload);
            }
        }
        else if (_conn.ReliableBacklog == 0 && (_tick + _idle) % 12 != 0)
        {
            return;
        }

        _w.Clear();
        ServerSession.Header(_w, PacketType.Data);
        _w.U32(_salt);
        _conn.WritePacket(_w, _payload.Span, now, NetLayer.MaxDatagram - 64 - _payload.Length);
        SendRaw();
    }

    /// <summary>Say goodbye to the server.</summary>
    public void Dispose()
    {
        if (Phase is ClientPhase.Joining or ClientPhase.Ready)
        {
            _w.Clear();
            ServerSession.Header(_w, PacketType.Disconnect);
            _w.U32(_salt);
            SendRaw();
        }

        Phase = ClientPhase.Disconnected;
    }

    private void SendRaw()
    {
        Stats.BytesSent += _w.Length;
        _transport.Send(_server, _w.Span);
    }

    private void StepOnce()
    {
        _tick++;
        _game.Tick(_tick, this);
        var input = _game.Sample(_tick, this) with { Tick = _tick };
        Predictor.Advance(input);
    }

    private void Receive(double now)
    {
        while (_transport.TryReceive(out var from, out var data))
        {
            if (from != _server)
            {
                continue;
            }

            Stats.BytesReceived += data.Length;

            try
            {
                Handle(data, now);
            }
            catch (WireException)
            {
                Stats.BadPackets++;
            }
        }
    }

    private void Handle(byte[] data, double now)
    {
        var rd = new ByteReader(data);
        if (rd.U16() != ServerSession.Magic || rd.U8() != NetLayer.ProtocolVersion)
        {
            throw new WireException("not a Koto packet");
        }

        switch ((PacketType)rd.U8())
        {
            case PacketType.Challenge:
                if (rd.U64() == _nonce && Phase == ClientPhase.Connecting)
                {
                    _token = rd.U64();
                    _lastConnectSend = double.NegativeInfinity;
                }

                return;
            case PacketType.Accept:
                if (rd.U64() == _nonce && Phase == ClientPhase.Connecting)
                {
                    _salt = rd.U32();
                    ClientId = (int)rd.VarU();
                    Phase = ClientPhase.Joining;
                    _conn.Touch(now);
                    _synced = _land is null;
                }

                return;
            case PacketType.Deny:
                if (Phase == ClientPhase.Connecting)
                {
                    Denied = (DenyReason)rd.U8();
                    Phase = ClientPhase.Denied;
                }

                return;
            case PacketType.Disconnect:
                if (rd.U32() == _salt)
                {
                    Phase = ClientPhase.Disconnected;
                    HostClosed = true;
                }

                return;
            case PacketType.Data:
                if (Phase is not (ClientPhase.Joining or ClientPhase.Ready) || rd.U32() != _salt)
                {
                    return;
                }

                if (!_conn.ReadPacket(ref rd, now, out var payload, out _))
                {
                    return;
                }

                // Reliable first: the world sync and edits come before the snapshots that assume them.
                while (_conn.TryTakeReliable(out var msg))
                {
                    ReadReliable(msg);
                }

                if (payload.Length > 0)
                {
                    var pr = new ByteReader(payload);
                    if ((UnreliableKind)pr.U8() == UnreliableKind.Snapshot)
                    {
                        ReadSnapshot(ref pr, now);
                    }
                }

                return;
            default:
                throw new WireException("unexpected packet type");
        }
    }

    private void ReadReliable(byte[] msg)
    {
        var rd = new ByteReader(msg);
        switch ((ReliableKind)rd.U8())
        {
            case ReliableKind.Welcome:
                ClientId = (int)rd.VarU();
                Entity = (uint)rd.VarU();
                return;
            case ReliableKind.ChunkData:
                {
                    long seq = (long)rd.VarU();
                    var k = new ChunkKey(rd.VarS32(), rd.VarS32());
                    var bytes = ChunkCodec.Unpack(rd.Blob(ChunkCodec.MaxChunkBytes));
                    _land?.Load(k, bytes);
                    if (_synced)
                    {
                        Stats.ChunkFixes++;
                    }

                    EditSeq = System.Math.Max(EditSeq, seq);
                    return;
                }

            case ReliableKind.SyncDone:
                EditSeq = (long)rd.VarU();
                _synced = true;
                return;
            case ReliableKind.Edit:
                {
                    long seq = (long)rd.VarU();
                    var e = EditCommand.Read(ref rd);
                    if (seq > EditSeq)
                    {
                        _land?.Apply(e);
                        EditSeq = seq;
                    }

                    return;
                }

            case ReliableKind.HashCheck:
                {
                    rd.VarU();
                    int n = rd.VarCount(4096);
                    for (int i = 0; i < n; i++)
                    {
                        var k = new ChunkKey(rd.VarS32(), rd.VarS32());
                        ulong h = rd.U64();
                        if (_land is null)
                        {
                            continue;
                        }

                        if (_land.Busy(k))
                        {
                            continue;
                        }

                        Stats.HashChecks++;
                        if (_land.Hash(k) != h)
                        {
                            Stats.ChunkMismatches++;
                            var w = new ByteWriter(16);
                            w.U8((byte)ReliableKind.ChunkMismatch);
                            w.VarS(k.X);
                            w.VarS(k.Z);
                            _conn.QueueReliable(w.Span);
                        }
                    }

                    return;
                }

            default:
                throw new WireException("unexpected reliable message");
        }
    }

    private void ReadSnapshot(ref ByteReader rd, double now)
    {
        uint tick = (uint)rd.VarU();
        uint snapId = (uint)rd.VarU();
        uint own = (uint)rd.VarU();
        int slack = rd.VarS32();
        bool fresh = !_haveSnap || (snapId - _newestSnapId is > 0 and < 0x80000000u);

        int nRemove = rd.VarCount(64);
        Span<uint> removed = stackalloc uint[nRemove];
        for (int i = 0; i < nRemove; i++)
        {
            removed[i] = (uint)rd.VarU();
        }

        var states = new List<EntityState>();
        while (true)
        {
            uint idPlus = (uint)rd.VarU();
            if (idPlus == 0)
            {
                break;
            }

            uint id = idPlus - 1;
            byte age = rd.U8();
            EntityState? baseline = null;
            if (age != 0)
            {
                if (!_history.TryGetValue(id, out var h) || !h.TryGetValue(snapId - age, out var b))
                {
                    // A baseline we never had: the server's ack bookkeeping and ours disagree. Drop the snapshot.
                    Stats.MissingBaselines++;
                    return;
                }

                baseline = b;
            }

            var s = DeltaCodec.Read(ref rd, id, baseline);
            states.Add(s);
        }

        // Every decoded state is kept by snapshot id, as a baseline the server may refer to once it sees the ack.
        foreach (var s in states)
        {
            if (!_history.TryGetValue(s.Id, out var h))
            {
                h = [];
                _history[s.Id] = h;
            }

            h[snapId] = s;
            if (h.Count > 64)
            {
                uint oldest = snapId - 300;
                foreach (uint k in h.Keys.Where(k => snapId - k > 256 && k != oldest).ToList())
                {
                    h.Remove(k);
                }
            }
        }

        if (!fresh)
        {
            Stats.StaleSnapshots++;
            return;
        }

        Stats.Snapshots++;
        _haveSnap = true;
        _newestSnapId = snapId;
        _newestSnapTick = tick;
        _newestSnapAt = now;
        Entity = own;

        foreach (uint id in removed)
        {
            _remote.Remove(id);
            _history.Remove(id);
        }

        foreach (var s in states)
        {
            if (s.Id == Entity)
            {
                Own = s;
                if (!_ticking)
                {
                    // Start predicting: this snapshot is half a round trip old, and an input sent now takes another
                    // half to arrive, so run a whole round trip ahead of its tick, plus a small margin.
                    double rtt = _conn.RoundTrip > 0 ? _conn.RoundTrip : 0.1;
                    Predictor.Start(s, tick);
                    uint lead = (uint)System.Math.Ceiling(rtt * _cfg.TickHz) + (uint)_cfg.InputEveryTicks + 4;
                    _tick = tick;
                    _ticking = true;
                    for (uint i = 0; i < lead; i++)
                    {
                        StepOnce();
                    }

                    _adjustHoldUntil = _tick + (uint)(rtt * _cfg.TickHz) + 8;
                }
                else
                {
                    Predictor.Reconcile(s, tick);
                }

                continue;
            }

            if (!_remote.TryGetValue(s.Id, out var ip))
            {
                ip = new Interpolator();
                _remote[s.Id] = ip;
            }

            ip.Push(tick, s);
        }

        if (Phase == ClientPhase.Joining && _synced && _ticking)
        {
            Phase = ClientPhase.Ready;
            JoinSeconds = now - _connectStarted;
        }

        // Keep inputs arriving a few ticks early: at least one input packet's spacing plus one, so a single lost
        // packet is covered by the next (which repeats it) before its tick runs. Run an extra tick when closer than
        // that; hold one when far ahead (which only adds latency).
        if (_ticking && _tick >= _adjustHoldUntil && slack != NoSlack)
        {
            int holdFor = (int)(_conn.RoundTrip * _cfg.TickHz) + 8;
            if (slack < _cfg.InputEveryTicks + 2)
            {
                StepOnce();
                if (slack < 0)
                {
                    StepOnce();
                }

                Stats.ClockAdjusts++;
                _adjustHoldUntil = _tick + (uint)holdFor;
            }
            else if (slack > 10)
            {
                _skipTicks = 1;
                Stats.ClockAdjusts++;
                _adjustHoldUntil = _tick + (uint)holdFor;
            }
        }
    }
}
