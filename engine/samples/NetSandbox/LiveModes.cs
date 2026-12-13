using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Koto.Net;
using Koto.Net.Relay;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.NetPlay;
using Koto.NetPlay.Sandbox;

namespace Koto.Samples.NetSandbox;

/// <summary>
/// The sandbox over real sockets: a relay, a headless host, and the load test that opens every bot connection from
/// this one process (the only place bot connections are used; AI players live inside the host).
/// </summary>
public static class LiveModes
{
    /// <summary>Run a relay on a UDP port until the time is up (forever with 0).</summary>
    /// <param name="port">The port.</param>
    /// <param name="seconds">How long (0: until killed).</param>
    public static int Relay(int port, double seconds)
    {
        using var sock = new UdpTransport(new IPEndPoint(IPAddress.Any, port));
        var relay = new RelayServer(sock);
        Console.WriteLine($"relay on udp {sock.Bound}");
        Loop(seconds, relay.Update);
        Console.WriteLine($"relay done: {relay.Forwarded} forwarded, {relay.Dropped} dropped, {relay.Rooms} rooms open");
        return 0;
    }

    /// <summary>Host a match with no window: through a relay when one is given, else straight on a UDP port.</summary>
    /// <param name="relayAt">The relay (host:port), or null.</param>
    /// <param name="port">The UDP port to host on without a relay (0: any).</param>
    /// <param name="settings">The host page.</param>
    /// <param name="logDir">Where to write the M7 logs (null: none).</param>
    /// <param name="seconds">How long (0: until killed).</param>
    /// <param name="chunks">Land chunks per side.</param>
    public static int Host(string? relayAt, int port, HostSettings settings, string? logDir, double seconds, int chunks)
    {
        var sock = new UdpTransport(new IPEndPoint(IPAddress.Any, relayAt is null ? port : 0));
        RelayTransport? relay = relayAt is null ? null : RelayTransport.Host(sock, sock.AddressOf(Resolve(relayAt)), (ulong)Environment.TickCount64);
        using var match = new NetMatch(new SandboxKit(chunks) { Config = new NetConfig() }, settings, (IDatagramTransport?)relay ?? sock, logDir, "cli", app: "Game");
        bool announced = false;
        if (relay is null)
        {
            Console.WriteLine($"hosting on udp {sock.Bound}");
            announced = true;
        }

        Loop(seconds, now =>
        {
            relay?.Update(now);
            if (!announced && relay?.State == RelayState.Open)
            {
                Console.WriteLine($"hosting through the relay, room code {relay.Code}");
                announced = true;
            }

            match.RunTick(now);
        });
        Console.WriteLine($"host done: {match.Host.Server.ClientIds.Count} people, {match.Host.Server.AiIds.Count} AI, tick {match.Host.Server.Tick}");
        return 0;
    }

    /// <summary>
    /// The load test: open every bot connection from this one process to a host, straight (host:port) or through a
    /// relay (relay-host:port/CODE), play for a while, and report.
    /// </summary>
    /// <param name="target">host:port, or relay-host:port/CODE.</param>
    /// <param name="bots">How many connections.</param>
    /// <param name="seconds">How long.</param>
    /// <param name="chunks">Land chunks per side (must match the host's).</param>
    public static TestBedReport Load(string target, int bots, double seconds, int chunks)
    {
        string[] parts = target.Split('/');
        var at = Resolve(parts[0]);
        var clients = new List<(ClientSession Session, UdpTransport Sock, RelayTransport? Relay, SandboxLand Land)>();
        for (int i = 0; i < bots; i++)
        {
            var sock = new UdpTransport(new IPEndPoint(at.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0));
            RelayTransport? relay = parts.Length > 1 ? RelayTransport.Join(sock, sock.AddressOf(at), parts[1], (ulong)i + 1) : null;
            var land = new SandboxLand(chunks);
            var server = relay is null ? sock.AddressOf(at) : RelayTransport.HostAddress;
            var session = new ClientSession((IDatagramTransport?)relay ?? sock, server, new Bot(land, (uint)i + 1) { EditEveryTicks = 600, FireEveryTicks = 60 }, land: land, nonce: (ulong)i + 1)
            {
                PlayerKey = 0xB0700000UL + (ulong)i,
            };
            clients.Add((session, sock, relay, land));
        }

        Loop(seconds, now =>
        {
            foreach (var c in clients)
            {
                c.Relay?.Update(now);
                c.Session.RunTick(now);
            }
        });

        var report = new TestBedReport
        {
            Bots = clients.Count(c => c.Session.Phase == ClientPhase.Ready),
            Seconds = seconds,
            JoinSecondsMax = clients.Select(c => c.Session.JoinSeconds).DefaultIfEmpty(double.NaN).Max(),
            CorrectionsPerSecondMax = clients.Select(c => c.Session.Predictor.Corrections / seconds).DefaultIfEmpty(0).Max(),
            ChunkMismatches = clients.Sum(c => c.Session.Stats.ChunkMismatches),
            KbpsMean = clients.Select(c => c.Session.Stats.BytesReceived * 8 / 1000.0 / seconds).DefaultIfEmpty(0).Average(),
        };
        foreach (var c in clients)
        {
            c.Session.Dispose();
            c.Sock.Dispose();
        }

        return report;
    }

    private static IPEndPoint Resolve(string hostPort)
    {
        int colon = hostPort.LastIndexOf(':');
        string host = hostPort[..colon];
        int port = int.Parse(hostPort[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        if (IPAddress.TryParse(host.Trim('[', ']'), out var ip))
        {
            return new IPEndPoint(ip, port);
        }

        return new IPEndPoint(Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork), port);
    }

    private static void Loop(double seconds, Action<double> tick)
    {
        var clock = Stopwatch.StartNew();
        const double Dt = 1.0 / 120;
        double next = 0;
        while (seconds <= 0 || clock.Elapsed.TotalSeconds < seconds)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now < next)
            {
                Thread.Sleep(System.Math.Max(0, (int)((next - now) * 1000) - 1));
                continue;
            }

            next += Dt;
            tick(now);
        }
    }
}
