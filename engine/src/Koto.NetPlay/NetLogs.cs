using System.Globalization;
using Koto.Net.Land;
using Koto.Net.Session;
using Koto.NetTest;

namespace Koto.NetPlay;

/// <summary>Who a log's process is, for its hello line.</summary>
public sealed record LogIdentity
{
    /// <summary>The participant's id in the test plan (server, or a roster id).</summary>
    public string Participant { get; init; } = "server";

    /// <summary>Server, KotoEditor or Game.</summary>
    public string App { get; init; } = "KotoEditor";

    /// <summary>A person plays it (false: a bot).</summary>
    public bool Human { get; init; }

    /// <summary>The machine's name in the plan.</summary>
    public string Machine { get; init; } = Environment.MachineName;

    /// <summary>local (the host's own player or a copy on the host's PC), lan, internet or relay.</summary>
    public string Link { get; init; } = "local";

    /// <summary>The build id (empty for the editor).</summary>
    public string Build { get; init; } = "";

    /// <summary>The injected link conditions, if any.</summary>
    public LinkConditions? Conditions { get; init; }

    internal static string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
}

/// <summary>
/// The host's net test log (FORMATS.md, <c>.knetlog</c>): role server, not dedicated (the host is a player's game).
/// It writes join, drop and leave as the session raises them (AI players with ai true), each AI player's act lines,
/// hit verdicts, phases, and every land chunk's hash every 10 s. Call <see cref="AfterTick"/> after each server tick.
/// </summary>
public sealed class ServerLog : IBotLog, IDisposable
{
    private const double HashEverySeconds = 10;
    private readonly NetLogWriter _w;
    private readonly ServerSession _server;
    private readonly IChunkWorld? _land;
    private readonly Func<int, string> _nameOf;
    private readonly HashSet<int> _seen = [];
    private double _nextHash = HashEverySeconds;

    /// <summary>Open the log and write its hello.</summary>
    /// <param name="writer">Where lines go.</param>
    /// <param name="server">The host's server.</param>
    /// <param name="land">The land whose chunks are hashed (null: none).</param>
    /// <param name="nameOf">A player id's name in the plan.</param>
    /// <param name="me">The host process.</param>
    /// <param name="startedBy">mcp, editor or cli.</param>
    /// <param name="plan">The test plan's name, if one is running.</param>
    public ServerLog(NetLogWriter writer, ServerSession server, IChunkWorld? land, Func<int, string> nameOf, LogIdentity me, string startedBy = "editor", string? plan = null)
    {
        _w = writer;
        _server = server;
        _land = land;
        _nameOf = nameOf;
        _w.Write(new NetEvent
        {
            E = "hello",
            T = Now,
            Participant = "server",
            Role = "server",
            App = me.App,
            Human = me.Human,
            Machine = me.Machine,
            Os = LogIdentity.Os,
            Dedicated = false,
            Build = me.Build,
            StartedBy = startedBy,
            Plan = plan,
        });
        server.Joined += OnJoined;
        server.Left += OnLeft;
        server.SeatHeld += id => Line("drop", _nameOf(id));
        server.SeatReclaimed += id => _w.Write(new NetEvent { E = "join", T = Now, Who = _nameOf(id), Rejoin = true });
    }

    private double Now => _server.Tick / (double)_server.Config.TickHz;

    /// <summary>The match's phase changed (main or load).</summary>
    /// <param name="name">The phase.</param>
    public void Phase(string name) => _w.Write(new NetEvent { E = "phase", T = Now, Name = name });

    /// <summary>The server's verdict on a shot.</summary>
    /// <param name="shot">The shot's id for its shooter.</param>
    /// <param name="shooter">Who fired.</param>
    /// <param name="target">What it was aimed at.</param>
    /// <param name="landed">Whether it hit after rewinding.</param>
    public void Hit(long shot, string shooter, string? target, bool landed) =>
        _w.Write(new NetEvent { E = "hit", T = Now, Shot = shot, Shooter = shooter, Target = target, Landed = landed });

    /// <summary>A server-side event the M7 plan watches: trench_filled, joint_broke, contraption_broke or clock_probe.</summary>
    /// <param name="e">The line (its t is filled in).</param>
    public void Event(NetEvent e)
    {
        e.T = Now;
        _w.Write(e);
    }

    /// <summary>The host is quitting to reopen from its save (stage down) or has reopened (up), with the world's hash.</summary>
    /// <param name="stage">down or up.</param>
    /// <param name="worldHash">The world hash, hex.</param>
    public void Restart(string stage, string worldHash) => _w.Write(new NetEvent { E = "restart", T = Now, Stage = stage, Value = worldHash });

    /// <inheritdoc/>
    public void Act(string who, string kind) => _w.Write(new NetEvent { E = "act", T = Now, Kind = kind, Who = who });

    /// <inheritdoc/>
    public void Shot(string who, long shot, string? target, bool lookedHit)
    {
        // Only clients write shot lines; the server writes the hit verdict.
    }

    /// <summary>Write what is due after a server tick (chunk hashes every 10 s).</summary>
    public void AfterTick()
    {
        if (_land is null || Now < _nextHash)
        {
            return;
        }

        _nextHash += HashEverySeconds;
        WriteHashes(_w, _land, Now, _server.Tick);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _server.Joined -= OnJoined;
        _server.Left -= OnLeft;
        _w.Dispose();
    }

    internal static void WriteHashes(NetLogWriter w, IChunkWorld land, double t, long tick)
    {
        foreach (var k in land.Chunks)
        {
            w.Write(new NetEvent
            {
                E = "hash",
                T = t,
                Tick = tick,
                Chunk = string.Create(CultureInfo.InvariantCulture, $"c{k.X}_{k.Z}"),
                Value = land.Hash(k).ToString("x16", CultureInfo.InvariantCulture),
            });
        }
    }

    private void OnJoined(int id, bool ai)
    {
        bool rejoin = !_seen.Add(id);
        _w.Write(new NetEvent { E = "join", T = Now, Who = _nameOf(id), Ai = ai ? true : null, Rejoin = rejoin ? true : null });
    }

    private void OnLeft(int id, LeaveReason why) => Line(why == LeaveReason.TimedOut ? "drop" : "leave", _nameOf(id));

    private void Line(string e, string who) => _w.Write(new NetEvent { E = e, T = Now, Who = who });
}

/// <summary>
/// A client's net test log: hello, then net and frames each second, chunk hashes every 10 s, and its act and shot
/// lines. Frame times come from <see cref="Frame"/>; call <see cref="AfterTick"/> after each client tick.
/// </summary>
public sealed class ClientLog : IBotLog, IDisposable
{
    private readonly NetLogWriter _w;
    private readonly ClientSession _client;
    private readonly IChunkWorld? _land;
    private readonly int _tickHz;
    private readonly SortedDictionary<int, int> _hist = [];
    private double _nextSecond = double.NaN;
    private double _nextHash = double.NaN;
    private long _lastDown, _lastUp, _lastSent, _lastAcked;
    private int _lastCorrections;

    /// <summary>Open the log and write its hello.</summary>
    /// <param name="writer">Where lines go.</param>
    /// <param name="client">The client.</param>
    /// <param name="land">The client's land (null: none).</param>
    /// <param name="me">Who this client is.</param>
    /// <param name="tickHz">The sim rate.</param>
    /// <param name="hello">Write the hello line (false when the log goes on after the host restarted).</param>
    public ClientLog(NetLogWriter writer, ClientSession client, IChunkWorld? land, LogIdentity me, int tickHz = 120, bool hello = true)
    {
        _w = writer;
        _client = client;
        _land = land;
        _tickHz = tickHz;
        if (!hello)
        {
            return;
        }

        _w.Write(new NetEvent
        {
            E = "hello",
            T = Now,
            Participant = me.Participant,
            Role = "client",
            App = me.App,
            Human = me.Human,
            Machine = me.Machine,
            Os = LogIdentity.Os,
            Link = me.Link,
            Build = me.Build,
            Conditions = me.Conditions,
        });
    }

    private double Now => System.Math.Max(0, _client.ViewTick) / _tickHz;

    /// <summary>A frame was drawn (or skipped, for a background copy that draws nothing).</summary>
    /// <param name="milliseconds">How long it took.</param>
    public void Frame(double milliseconds)
    {
        int key = (int)System.Math.Round(milliseconds * 10);
        _hist[key] = _hist.GetValueOrDefault(key) + 1;
    }

    /// <inheritdoc/>
    public void Act(string who, string kind) => _w.Write(new NetEvent { E = "act", T = Now, Kind = kind });

    /// <inheritdoc/>
    public void Shot(string who, long shot, string? target, bool lookedHit) =>
        _w.Write(new NetEvent { E = "shot", T = Now, Shot = shot, Target = target, LookedHit = lookedHit });

    /// <summary>Write what is due after a client tick (net and frames each second, hashes every 10 s).</summary>
    public void AfterTick()
    {
        if (_client.Phase != ClientPhase.Ready)
        {
            return;
        }

        double now = Now;
        if (double.IsNaN(_nextSecond))
        {
            _nextSecond = System.Math.Floor(now) + 1;
            _nextHash = (System.Math.Floor(now / 10) + 1) * 10;
            Mark();
            return;
        }

        if (now >= _nextSecond)
        {
            _nextSecond = System.Math.Floor(now) + 1;
            var (sent, acked) = _client.Packets;
            long dSent = sent - _lastSent, dAcked = acked - _lastAcked;
            _w.Write(new NetEvent
            {
                E = "net",
                T = now,
                RttMs = System.Math.Round(_client.RoundTrip * 1000, 1),
                LossPct = dSent <= 0 ? 0 : System.Math.Round(System.Math.Max(0, 100.0 * (dSent - dAcked) / dSent), 2),
                DownKbps = System.Math.Round((_client.Stats.BytesReceived - _lastDown) * 8 / 1000.0, 1),
                UpKbps = System.Math.Round((_client.Stats.BytesSent - _lastUp) * 8 / 1000.0, 1),
                Corrections = _client.Predictor.Corrections - _lastCorrections,
            });
            if (_hist.Count > 0)
            {
                _w.Write(new NetEvent { E = "frames", T = now, Hist = _hist.ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value) });
                _hist.Clear();
            }

            Mark();
        }

        if (_land is not null && now >= _nextHash)
        {
            _nextHash += 10;
            ServerLog.WriteHashes(_w, _land, now, (long)System.Math.Round(now * _tickHz));
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _w.Dispose();

    private void Mark()
    {
        (_lastSent, _lastAcked) = _client.Packets;
        _lastDown = _client.Stats.BytesReceived;
        _lastUp = _client.Stats.BytesSent;
        _lastCorrections = _client.Predictor.Corrections;
    }
}
