namespace Koto.Net.Transport;

/// <summary>
/// The host's side of a listen server: everyone who connects from outside (through the relay or straight over UDP)
/// comes in on the inner transport, and the host's own player comes in on a local port in the same process, with no
/// socket and no delay. The server sees both as ordinary peers. Local ports have negative addresses, so they never
/// clash with the inner transport's.
/// </summary>
/// <param name="inner">Outside players' transport (null: local players only, as in a solo or single-PC session).</param>
public sealed class HostTransport(IDatagramTransport? inner) : IDatagramTransport
{
    private readonly Queue<(NetAddress From, byte[] Data)> _inbox = new();
    private readonly Dictionary<long, LocalPort> _locals = [];

    /// <summary>The outside players' transport, if any.</summary>
    public IDatagramTransport? Inner => inner;

    /// <inheritdoc/>
    public NetAddress LocalAddress => inner?.LocalAddress ?? new NetAddress(0);

    /// <summary>Open a port for a player in this process (the host's own player).</summary>
    public LocalPort OpenLocal()
    {
        var port = new LocalPort(this, new NetAddress(-1 - _locals.Count));
        _locals[port.LocalAddress.Value] = port;
        return port;
    }

    /// <inheritdoc/>
    public void Send(NetAddress to, ReadOnlySpan<byte> data)
    {
        if (_locals.TryGetValue(to.Value, out var port))
        {
            if (!port.Closed)
            {
                port.Inbox.Enqueue((LocalAddress, data.ToArray()));
            }

            return;
        }

        inner?.Send(to, data);
    }

    /// <inheritdoc/>
    public bool TryReceive(out NetAddress from, out byte[] data)
    {
        if (_inbox.TryDequeue(out var p))
        {
            (from, data) = p;
            return true;
        }

        if (inner is not null)
        {
            return inner.TryReceive(out from, out data);
        }

        from = default;
        data = [];
        return false;
    }

    /// <inheritdoc/>
    public void Dispose() => inner?.Dispose();

    /// <summary>A player's end of an in-process link to the host. The server's address on it is the host's.</summary>
    public sealed class LocalPort : IDatagramTransport
    {
        private readonly HostTransport _host;

        internal LocalPort(HostTransport host, NetAddress address)
        {
            _host = host;
            LocalAddress = address;
        }

        /// <summary>Where to send to reach the host's server.</summary>
        public NetAddress Server => _host.LocalAddress;

        /// <inheritdoc/>
        public NetAddress LocalAddress { get; }

        internal Queue<(NetAddress From, byte[] Data)> Inbox { get; } = new();

        internal bool Closed { get; private set; }

        /// <inheritdoc/>
        public void Send(NetAddress to, ReadOnlySpan<byte> data)
        {
            if (!Closed)
            {
                _host._inbox.Enqueue((LocalAddress, data.ToArray()));
            }
        }

        /// <inheritdoc/>
        public bool TryReceive(out NetAddress from, out byte[] data)
        {
            if (Inbox.TryDequeue(out var p))
            {
                (from, data) = p;
                return true;
            }

            from = default;
            data = [];
            return false;
        }

        /// <inheritdoc/>
        public void Dispose() => Closed = true;
    }
}
