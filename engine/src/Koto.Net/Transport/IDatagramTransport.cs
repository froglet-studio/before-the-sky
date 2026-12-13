namespace Koto.Net.Transport;

/// <summary>An opaque peer address. Each transport decides what the number means.</summary>
/// <param name="Value">The transport's id for the peer.</param>
public readonly record struct NetAddress(long Value);

/// <summary>
/// Moves datagrams and nothing else: no ordering, no delivery promise. Connections, acks, reliability and
/// fragmentation sit above it in <see cref="Connection"/>, so the in-memory network the bars use
/// (<see cref="SimNetwork"/>), plain UDP (<see cref="UdpTransport"/>) and later GameNetworkingSockets can swap.
/// </summary>
public interface IDatagramTransport : IDisposable
{
    /// <summary>This end's own address, as peers see it.</summary>
    NetAddress LocalAddress { get; }

    /// <summary>Send one datagram. Never blocks; a full queue or a lost packet is silent.</summary>
    /// <param name="to">Where to.</param>
    /// <param name="data">At most <see cref="NetLayer.MaxDatagram"/> bytes.</param>
    void Send(NetAddress to, ReadOnlySpan<byte> data);

    /// <summary>Take the next datagram that has arrived, if any.</summary>
    /// <param name="from">Who sent it.</param>
    /// <param name="data">Its bytes.</param>
    bool TryReceive(out NetAddress from, out byte[] data);
}

/// <summary>What a link does to packets: delay, jitter and loss, as the bars and load tests inject them.</summary>
/// <param name="RoundTripMs">Round trip, split evenly between the two directions.</param>
/// <param name="JitterMs">Extra one-way delay, uniform from 0 to this, per packet (so packets can reorder).</param>
/// <param name="LossPercent">Chance each packet is dropped, 0 to 100.</param>
public readonly record struct LinkConditions(double RoundTripMs = 0, double JitterMs = 0, double LossPercent = 0)
{
    /// <summary>A perfect link.</summary>
    public static readonly LinkConditions Perfect = new();
}
