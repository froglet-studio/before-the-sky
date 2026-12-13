using System.Diagnostics;
using System.Net;
using Koto.Net;
using Koto.Net.Land;
using Koto.Net.Session;
using Koto.Net.Transport;

using Koto.NetPlay.Sandbox;

namespace Koto.Samples.NetSandbox;

/// <summary>What a load test sets up.</summary>
public sealed record TestBedOptions
{
    /// <summary>Bot clients.</summary>
    public int Bots { get; init; } = 8;

    /// <summary>Seconds of play (virtual time).</summary>
    public double Seconds { get; init; } = 30;

    /// <summary>Every client's link.</summary>
    public LinkConditions Link { get; init; } = new(120, 10, 2);

    /// <summary>Land chunks per side (32 m each).</summary>
    public int Chunks { get; init; } = 16;

    /// <summary>Each bot digs or raises every this many ticks (0: never).</summary>
    public int EditEveryTicks { get; init; } = 600;

    /// <summary>Each bot tries to fire every this many ticks (0: never).</summary>
    public int FireEveryTicks { get; init; }

    /// <summary>The server pushes a random vessel every this many ticks (0: never).</summary>
    public int GustEveryTicks { get; init; }

    /// <summary>Moving scenery entities besides the players.</summary>
    public int Drones { get; init; }

    /// <summary>Seed for everything.</summary>
    public uint Seed { get; init; } = 1;

    /// <summary>The world store's folder (null: land is not kept).</summary>
    public string? StoreDirectory { get; init; }

    /// <summary>Net rates and limits.</summary>
    public NetConfig Config { get; init; } = new();
}

/// <summary>What a load test measured.</summary>
public sealed record TestBedReport
{
    /// <summary>Bots that ran.</summary>
    public int Bots { get; init; }

    /// <summary>Seconds of play.</summary>
    public double Seconds { get; init; }

    /// <summary>Injected round trip, ms.</summary>
    public double RoundTripMs { get; init; }

    /// <summary>Injected loss, percent of packets each way.</summary>
    public double LossPercent { get; init; }

    /// <summary>Received bandwidth per client per second, 95th percentile over every client-second, kbit/s.</summary>
    public double KbpsP95 { get; init; }

    /// <summary>The most any client received in a second, kbit/s.</summary>
    public double KbpsMax { get; init; }

    /// <summary>Mean received bandwidth per client, kbit/s.</summary>
    public double KbpsMean { get; init; }

    /// <summary>The longest any relevant, changed entity waited for an update, snapshots.</summary>
    public int MaxStarvation { get; init; }

    /// <summary>Prediction corrections a second, worst client.</summary>
    public double CorrectionsPerSecondMax { get; init; }

    /// <summary>Prediction corrections a second, mean over clients.</summary>
    public double CorrectionsPerSecondMean { get; init; }

    /// <summary>Server ticks a client's input missed, all clients.</summary>
    public long InputsMissed { get; init; }

    /// <summary>Land edits applied.</summary>
    public long Edits { get; init; }

    /// <summary>Chunk hash mismatches clients found.</summary>
    public long ChunkMismatches { get; init; }

    /// <summary>Chunks the server sent as fixes.</summary>
    public long ChunkFixes { get; init; }

    /// <summary>Bytes of edit commands sent.</summary>
    public long EditBytes { get; init; }

    /// <summary>Bytes of chunk fixes sent.</summary>
    public long ChunkFixBytes { get; init; }

    /// <summary>Chunks that differ from the server's on any client at the end (should be 0).</summary>
    public int DesyncedChunks { get; init; }

    /// <summary>Slowest join, seconds.</summary>
    public double JoinSecondsMax { get; init; }

    /// <summary>Shots fired.</summary>
    public int Shots { get; init; }

    /// <summary>Shots that hit with lag compensation.</summary>
    public int HitsCompensated { get; init; }

    /// <summary>The same shots with no rewind.</summary>
    public int HitsUncompensated { get; init; }

    /// <summary>Server tick time, 95th percentile, ms (real time on this machine).</summary>
    public double ServerTickMsP95 { get; init; }
}

/// <summary>
/// A whole multiplayer session in one process on the in-memory network: a server, its bots, injected latency,
/// jitter and loss, and every number the M6 bars and load tests read.
/// </summary>
public sealed class TestBed : IDisposable
{
    private readonly TestBedOptions _o;
    private readonly List<double> _kbps = [];
    private readonly List<double> _tickMs = [];
    private readonly List<long> _lastRecv = [];
    private WorldStore? _store;
    private double _t;
    private int _tickCount;

    /// <summary>Set up a session (not started).</summary>
    /// <param name="options">What to set up.</param>
    public TestBed(TestBedOptions options)
    {
        _o = options;
        Net = new SimNetwork(options.Seed);
        ServerSocket = Net.Open();
        StartServer();
        for (int i = 0; i < options.Bots; i++)
        {
            AddBot();
        }
    }

    /// <summary>The in-memory network.</summary>
    public SimNetwork Net { get; }

    /// <summary>The server's socket.</summary>
    public SimSocket ServerSocket { get; private set; }

    /// <summary>The server.</summary>
    public ServerSession Server { get; private set; } = null!;

    /// <summary>The server's game.</summary>
    public SandboxServer Game { get; private set; } = null!;

    /// <summary>The server's land.</summary>
    public SandboxLand ServerLand { get; private set; } = null!;

    /// <summary>The bots, in join order.</summary>
    public List<BotClient> Clients { get; } = [];

    /// <summary>Clients the server dropped reconnect with a fresh session, as a game would.</summary>
    public bool AutoRejoin { get; set; } = true;

    /// <summary>Virtual seconds run.</summary>
    public double Time => _t;

    /// <summary>Add a bot client.</summary>
    /// <param name="link">Its link (default: the options').</param>
    public BotClient AddBot(LinkConditions? link = null)
    {
        int n = Clients.Count;
        var land = new SandboxLand(_o.Chunks);
        var bot = new Bot(land, _o.Seed * 7919u + (uint)n + 1) { EditEveryTicks = _o.EditEveryTicks, FireEveryTicks = _o.FireEveryTicks };
        var socket = Net.Open(link ?? _o.Link);
        var session = new ClientSession(socket, ServerSocket.LocalAddress, bot, _o.Config, land, nonce: (ulong)(n + 1) * 0x9E3779B97F4A7C15UL);
        var c = new BotClient(bot, land, socket, session);
        Clients.Add(c);
        _lastRecv.Add(0);
        return c;
    }

    /// <summary>Replace a client with a fresh one on the same land seed (a dropped player coming back).</summary>
    /// <param name="index">Which.</param>
    public BotClient Rejoin(int index)
    {
        var old = Clients[index];
        old.Socket.Dispose();
        var land = new SandboxLand(_o.Chunks);
        var socket = Net.Open(old.Socket.Link);
        var session = new ClientSession(socket, ServerSocket.LocalAddress, old.Bot, _o.Config, land, nonce: 0xABCDEF0000UL + (ulong)index + (ulong)(_t * 1000));
        var c = new BotClient(old.Bot, land, socket, session);
        Clients[index] = c;
        _lastRecv[index] = 0;
        return c;
    }

    /// <summary>Kill the server process and start a new one from the world store (clients keep running).</summary>
    public void RestartServer()
    {
        // A crash: no goodbye packets. The new process binds the same address.
        var address = ServerSocket.LocalAddress;
        ServerSocket.Dispose();
        _store?.Dispose();
        ServerSocket = Net.Open(default, address);
        StartServer();
    }

    /// <summary>Run for a number of virtual seconds, one 120 Hz tick at a time.</summary>
    /// <param name="seconds">How long.</param>
    public void Run(double seconds)
    {
        int ticks = (int)System.Math.Round(seconds * _o.Config.TickHz);
        double dt = 1.0 / _o.Config.TickHz;
        var sw = new Stopwatch();
        for (int i = 0; i < ticks; i++)
        {
            _t += dt;
            Net.Advance(dt);
            sw.Restart();
            Server.RunTick(_t);
            _tickMs.Add(sw.Elapsed.TotalMilliseconds);
            for (int k = 0; k < Clients.Count; k++)
            {
                if (AutoRejoin && Clients[k].Session.Phase == ClientPhase.Disconnected)
                {
                    Rejoin(k);
                }

                Clients[k].Session.RunTick(_t);
            }

            if (++_tickCount % _o.Config.TickHz == 0)
            {
                for (int k = 0; k < Clients.Count; k++)
                {
                    long recv = Clients[k].Socket.BytesReceived;
                    if (Clients[k].Session.Phase == ClientPhase.Ready && _lastRecv[k] > 0)
                    {
                        _kbps.Add((recv - _lastRecv[k]) * 8 / 1000.0);
                    }

                    _lastRecv[k] = recv;
                }
            }
        }
    }

    /// <summary>Chunks that differ between the server's land and any ready client's.</summary>
    public int DesyncedChunks()
    {
        int bad = 0;
        foreach (var k in ServerLand.Chunks)
        {
            ulong h = ServerLand.Hash(k);
            if (Clients.Any(c => c.Session.Phase == ClientPhase.Ready && c.Land.Hash(k) != h))
            {
                bad++;
            }
        }

        return bad;
    }

    /// <summary>Everything measured so far.</summary>
    public TestBedReport Report()
    {
        var ready = Clients.Where(c => c.Session.Predictor.Started).ToList();
        double seconds = System.Math.Max(1e-9, _t);
        var corr = ready.Select(c => c.Session.Predictor.Corrections / seconds).DefaultIfEmpty(0).ToList();
        return new TestBedReport
        {
            Bots = Clients.Count,
            Seconds = System.Math.Round(_t, 3),
            RoundTripMs = _o.Link.RoundTripMs,
            LossPercent = _o.Link.LossPercent,
            KbpsP95 = Percentile(_kbps, 0.95),
            KbpsMax = _kbps.DefaultIfEmpty(0).Max(),
            KbpsMean = _kbps.DefaultIfEmpty(0).Average(),
            MaxStarvation = Server.Stats.MaxStarvation,
            CorrectionsPerSecondMax = corr.Max(),
            CorrectionsPerSecondMean = corr.Average(),
            InputsMissed = Server.ClientIds.Sum(id => (long)(Server.Link(id)?.InputsMissed ?? 0)),
            Edits = Server.Stats.Edits,
            ChunkMismatches = Clients.Sum(c => c.Session.Stats.ChunkMismatches),
            ChunkFixes = Server.Stats.ChunkFixes,
            EditBytes = Server.Stats.EditBytes,
            ChunkFixBytes = Server.Stats.ChunkFixBytes,
            DesyncedChunks = DesyncedChunks(),
            JoinSecondsMax = Clients.Select(c => c.Session.JoinSeconds).Where(s => !double.IsNaN(s)).DefaultIfEmpty(double.NaN).Max(),
            Shots = Game.Shots,
            HitsCompensated = Game.HitsCompensated,
            HitsUncompensated = Game.HitsUncompensated,
            ServerTickMsP95 = Percentile(_tickMs, 0.95),
        };
    }

    /// <summary>Run a whole load test and report.</summary>
    /// <param name="options">What to run.</param>
    public static TestBedReport RunLoadTest(TestBedOptions options)
    {
        using var bed = new TestBed(options);
        bed.Run(options.Seconds);

        // Let in-flight edits land before comparing land.
        foreach (var c in bed.Clients)
        {
            c.Bot.EditEveryTicks = 0;
        }

        bed.Run(3);
        return bed.Report();
    }

    /// <summary>
    /// The same session over real UDP on loopback, in real time: a server socket and one socket per bot.
    /// </summary>
    /// <param name="options">What to run (the link conditions are not injected: loopback is what it is).</param>
    public static TestBedReport RunUdp(TestBedOptions options)
    {
        var land = new SandboxLand(options.Chunks);
        var game = new SandboxServer(land, options.Seed);
        using var serverSock = new UdpTransport(new IPEndPoint(IPAddress.Loopback, 0));
        var server = new ServerSession(serverSock, game, options.Config, null, options.Seed);
        var bots = new List<(ClientSession Session, UdpTransport Sock, SandboxLand Land)>();
        for (int i = 0; i < options.Bots; i++)
        {
            var bl = new SandboxLand(options.Chunks);
            var sock = new UdpTransport(new IPEndPoint(IPAddress.Loopback, 0));
            var bot = new Bot(bl, (uint)i + 1) { EditEveryTicks = options.EditEveryTicks, FireEveryTicks = options.FireEveryTicks };
            bots.Add((new ClientSession(sock, sock.AddressOf(serverSock.Bound), bot, options.Config, bl, (ulong)i + 1), sock, bl));
        }

        var clock = Stopwatch.StartNew();
        double dt = 1.0 / options.Config.TickHz;
        double next = 0;
        while (clock.Elapsed.TotalSeconds < options.Seconds)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now < next)
            {
                Thread.Sleep(0);
                continue;
            }

            next += dt;
            server.RunTick(now);
            foreach (var b in bots)
            {
                b.Session.RunTick(now);
            }
        }

        int desync = land.Chunks.Count(k => bots.Any(b => b.Session.Phase == ClientPhase.Ready && b.Land.Hash(k) != land.Hash(k)));
        var report = new TestBedReport
        {
            Bots = bots.Count(b => b.Session.Phase == ClientPhase.Ready),
            Seconds = options.Seconds,
            Edits = server.Stats.Edits,
            DesyncedChunks = desync,
            JoinSecondsMax = bots.Select(b => b.Session.JoinSeconds).DefaultIfEmpty(double.NaN).Max(),
            CorrectionsPerSecondMax = bots.Select(b => b.Session.Predictor.Corrections / options.Seconds).DefaultIfEmpty(0).Max(),
        };
        foreach (var b in bots)
        {
            b.Session.Dispose();
            b.Sock.Dispose();
        }

        server.Dispose();
        return report;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Server.Dispose();
        _store?.Dispose();
    }

    private void StartServer()
    {
        ServerLand = new SandboxLand(_o.Chunks);
        Game = new SandboxServer(ServerLand, _o.Seed) { GustEveryTicks = _o.GustEveryTicks, Drones = _o.Drones };
        _store = _o.StoreDirectory is null ? null : new WorldStore(_o.StoreDirectory);
        Server = new ServerSession(ServerSocket, Game, _o.Config, _store, _o.Seed + (uint)(_t * 1000));
    }

    private static double Percentile(List<double> xs, double p)
    {
        if (xs.Count == 0)
        {
            return 0;
        }

        var s = xs.OrderBy(x => x).ToList();
        return s[System.Math.Min(s.Count - 1, (int)System.Math.Floor(p * s.Count))];
    }
}

/// <summary>One bot client: its autopilot, land, socket and session.</summary>
/// <param name="Bot">The autopilot.</param>
/// <param name="Land">Its land.</param>
/// <param name="Socket">Its socket.</param>
/// <param name="Session">Its session.</param>
public sealed record BotClient(Bot Bot, SandboxLand Land, SimSocket Socket, ClientSession Session);
