using Koto.Sim;

namespace Koto.Net.Transport;

/// <summary>
/// An in-memory network on a virtual clock, for bars and load tests: every socket's packets are delayed, jittered
/// and dropped by its <see cref="LinkConditions"/>, from one seeded random stream, so a whole multiplayer session
/// replays the same way every run. It also counts every byte each socket sends and receives.
/// </summary>
/// <param name="seed">Seed for loss and jitter.</param>
public sealed class SimNetwork(uint seed = 1)
{
    private readonly Dictionary<long, SimSocket> _sockets = [];
    private readonly PriorityQueue<Flight, (double, long)> _inFlight = new();
    private uint _rng = seed;
    private long _nextAddress = 1;
    private long _order;

    /// <summary>Virtual time, seconds.</summary>
    public double Time { get; private set; }

    /// <summary>Packets dropped by injected loss so far.</summary>
    public long Dropped { get; private set; }

    /// <summary>Open a socket with the given link to the rest of the network.</summary>
    /// <param name="link">What its packets go through (both directions).</param>
    /// <param name="address">Reuse a closed socket's address (a server restarting on the same port).</param>
    public SimSocket Open(LinkConditions link = default, NetAddress? address = null)
    {
        var s = new SimSocket(this, address ?? new NetAddress(_nextAddress++), link);
        _sockets[s.LocalAddress.Value] = s;
        return s;
    }

    /// <summary>Move the clock forward and deliver every packet due by then.</summary>
    /// <param name="seconds">How far.</param>
    public void Advance(double seconds)
    {
        Time += seconds;
        while (_inFlight.TryPeek(out var f, out var due) && due.Item1 <= Time)
        {
            _inFlight.Dequeue();
            if (_sockets.TryGetValue(f.To, out var dst) && !dst.Closed)
            {
                dst.Inbox.Enqueue((new NetAddress(f.From), f.Data));
                dst.BytesReceived += f.Data.Length + SimSocket.HeaderBytes;
            }
        }
    }

    internal void Send(SimSocket from, NetAddress to, ReadOnlySpan<byte> data)
    {
        if (!_sockets.TryGetValue(to.Value, out var dst))
        {
            return;
        }

        // A packet crosses the sender's link and then the receiver's: each adds its half round trip, jitter and loss.
        double delay = 0;
        foreach (var link in (ReadOnlySpan<LinkConditions>)[from.Link, dst.Link])
        {
            if (link.LossPercent > 0 && Mulberry32.Next(ref _rng) * 100 < link.LossPercent)
            {
                Dropped++;
                return;
            }

            delay += (link.RoundTripMs / 2000.0) + (link.JitterMs > 0 ? Mulberry32.Next(ref _rng) * link.JitterMs / 1000.0 : 0);
        }

        _inFlight.Enqueue(new Flight(from.LocalAddress.Value, to.Value, data.ToArray()), (Time + delay, _order++));
    }

    internal void Close(SimSocket s)
    {
        if (_sockets.TryGetValue(s.LocalAddress.Value, out var open) && open == s)
        {
            _sockets.Remove(s.LocalAddress.Value);
        }
    }

    private readonly record struct Flight(long From, long To, byte[] Data);
}

/// <summary>One end on a <see cref="SimNetwork"/>.</summary>
public sealed class SimSocket : IDatagramTransport
{
    /// <summary>Bytes a real IPv4 UDP packet adds (IP 20 + UDP 8), counted so bandwidth numbers are honest.</summary>
    public const int HeaderBytes = 28;

    private readonly SimNetwork _net;

    internal SimSocket(SimNetwork net, NetAddress address, LinkConditions link)
    {
        _net = net;
        LocalAddress = address;
        Link = link;
    }

    internal Queue<(NetAddress From, byte[] Data)> Inbox { get; } = new();

    internal bool Closed { get; private set; }

    /// <inheritdoc/>
    public NetAddress LocalAddress { get; }

    /// <summary>The link this socket's packets go through. Can change mid-session.</summary>
    public LinkConditions Link { get; set; }

    /// <summary>Bytes sent, with IP and UDP headers.</summary>
    public long BytesSent { get; private set; }

    /// <summary>Bytes received, with IP and UDP headers.</summary>
    public long BytesReceived { get; internal set; }

    /// <inheritdoc/>
    public void Send(NetAddress to, ReadOnlySpan<byte> data)
    {
        if (Closed)
        {
            return;
        }

        BytesSent += data.Length + HeaderBytes;
        _net.Send(this, to, data);
    }

    /// <inheritdoc/>
    public bool TryReceive(out NetAddress from, out byte[] data)
    {
        if (!Closed && Inbox.TryDequeue(out var p))
        {
            (from, data) = p;
            return true;
        }

        from = default;
        data = [];
        return false;
    }

    /// <summary>Close the socket: it stops sending and receiving (a crash or a pulled cable).</summary>
    public void Dispose()
    {
        Closed = true;
        Inbox.Clear();
        _net.Close(this);
    }
}
