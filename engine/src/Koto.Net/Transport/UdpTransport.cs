using System.Net;
using System.Net.Sockets;

namespace Koto.Net.Transport;

/// <summary>
/// Plain UDP, for LAN and loopback sessions. Non-blocking: <see cref="TryReceive"/> returns at once.
/// GameNetworkingSockets (encryption, congestion control, Steam relay) replaces it behind the same interface.
/// </summary>
public sealed class UdpTransport : IDatagramTransport
{
    private readonly Socket _socket;
    private readonly Dictionary<EndPoint, long> _ids = [];
    private readonly Dictionary<long, EndPoint> _endpoints = [];
    private readonly byte[] _recv = new byte[65536];
    private long _next = 1;

    /// <summary>Bind a UDP socket.</summary>
    /// <param name="bind">Address and port to bind; port 0 picks a free one.</param>
    public UdpTransport(IPEndPoint bind)
    {
        _socket = new Socket(bind.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
        if (OperatingSystem.IsWindows())
        {
            // Without this, an ICMP "port unreachable" from a closed peer makes the next ReceiveFrom throw on Windows.
            const int SioUdpConnreset = -1744830452;
            _socket.IOControl(SioUdpConnreset, [0, 0, 0, 0], null);
        }

        _socket.Bind(bind);
        Bound = (IPEndPoint)_socket.LocalEndPoint!;
    }

    /// <summary>The address and port actually bound.</summary>
    public IPEndPoint Bound { get; }

    /// <summary>This socket as seen from itself; peers learn their own ids for it from <see cref="AddressOf"/>.</summary>
    public NetAddress LocalAddress => new(0);

    /// <summary>The address to send to for an IP endpoint (assigned on first use).</summary>
    /// <param name="ep">The peer's endpoint.</param>
    public NetAddress AddressOf(EndPoint ep)
    {
        if (!_ids.TryGetValue(ep, out long id))
        {
            id = _next++;
            _ids[ep] = id;
            _endpoints[id] = ep;
        }

        return new NetAddress(id);
    }

    /// <inheritdoc/>
    public void Send(NetAddress to, ReadOnlySpan<byte> data)
    {
        if (_endpoints.TryGetValue(to.Value, out var ep))
        {
            try
            {
                _socket.SendTo(data, SocketFlags.None, ep);
            }
            catch (SocketException)
            {
                // Full buffer or unreachable: UDP is allowed to lose it.
            }
        }
    }

    /// <inheritdoc/>
    public bool TryReceive(out NetAddress from, out byte[] data)
    {
        while (_socket.Available > 0)
        {
            EndPoint ep = new IPEndPoint(Bound.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
            try
            {
                int n = _socket.ReceiveFrom(_recv, ref ep);
                from = AddressOf(ep);
                data = _recv.AsSpan(0, n).ToArray();
                return true;
            }
            catch (SocketException)
            {
                // A reset from a closed peer: skip it.
            }
        }

        from = default;
        data = [];
        return false;
    }

    /// <inheritdoc/>
    public void Dispose() => _socket.Dispose();
}
