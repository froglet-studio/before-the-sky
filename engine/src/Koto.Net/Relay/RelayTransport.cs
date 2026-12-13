using Koto.Net.Transport;
using Koto.Net.Wire;

namespace Koto.Net.Relay;

/// <summary>Where a relay link stands.</summary>
public enum RelayState
{
    /// <summary>Asking the relay for a room, or to join one.</summary>
    Opening,

    /// <summary>In the room: datagrams pass.</summary>
    Open,

    /// <summary>The relay has no room with that code.</summary>
    NoRoom,

    /// <summary>The relay or the room is full.</summary>
    Full,

    /// <summary>The room closed (its host went away).</summary>
    Closed,
}

/// <summary>
/// A transport that goes through a <see cref="RelayServer"/>. As a host, each player in the room shows up as a peer
/// address (their relay peer number); as a player, the host is <see cref="HostAddress"/>. Sessions run on it
/// unchanged. Call <see cref="Update"/> every frame: it asks for the room until the relay answers and keeps the link
/// alive.
/// </summary>
public sealed class RelayTransport : IDatagramTransport
{
    /// <summary>The host's address, as a player in the room sees it.</summary>
    public static readonly NetAddress HostAddress = new(0);

    private readonly IDatagramTransport _inner;
    private readonly NetAddress _relay;
    private readonly bool _hosting;
    private readonly ulong _nonce;
    private readonly ByteWriter _w = new(NetLayer.MaxDatagram + 16);
    private uint _room;
    private double _lastAsk = double.NegativeInfinity;
    private double _lastSent = double.NegativeInfinity;
    private double _now;

    private RelayTransport(IDatagramTransport inner, NetAddress relay, bool hosting, uint room, ulong nonce)
    {
        _inner = inner;
        _relay = relay;
        _hosting = hosting;
        _room = room;
        _nonce = nonce;
    }

    /// <summary>Open a room on a relay. <see cref="Code"/> is set once the relay answers.</summary>
    /// <param name="inner">The socket that reaches the relay.</param>
    /// <param name="relay">The relay's address on it.</param>
    /// <param name="nonce">A number unique to this attempt.</param>
    public static RelayTransport Host(IDatagramTransport inner, NetAddress relay, ulong nonce = 1) => new(inner, relay, true, 0, nonce);

    /// <summary>Join a room on a relay by its code.</summary>
    /// <param name="inner">The socket that reaches the relay.</param>
    /// <param name="relay">The relay's address on it.</param>
    /// <param name="code">The room code the host shared.</param>
    /// <param name="nonce">A number unique to this attempt.</param>
    public static RelayTransport Join(IDatagramTransport inner, NetAddress relay, string code, ulong nonce = 1) =>
        RoomCode.TryParse(code, out uint room) ? new(inner, relay, false, room, nonce) : throw new ArgumentException($"'{code}' is not a room code", nameof(code));

    /// <summary>Where the link stands.</summary>
    public RelayState State { get; private set; } = RelayState.Opening;

    /// <summary>The room's code (empty until a host's room is open).</summary>
    public string Code => State == RelayState.Open || !_hosting ? RoomCode.Format(_room) : "";

    /// <summary>True for the host's end.</summary>
    public bool Hosting => _hosting;

    /// <inheritdoc/>
    public NetAddress LocalAddress => _hosting ? HostAddress : new NetAddress(-1);

    /// <summary>Ask for the room until the relay answers, and keep the link alive. Call every frame.</summary>
    /// <param name="now">The clock, seconds.</param>
    public void Update(double now)
    {
        if (State == RelayState.Opening && now - _lastAsk >= 0.25)
        {
            _lastAsk = now;
            _w.Clear();
            RelayWire.Header(_w, _hosting ? RelayKind.Host : RelayKind.Join);
            _w.U64(_nonce);
            if (!_hosting)
            {
                _w.U32(_room);
            }

            SendRaw(now);
        }
        else if (State == RelayState.Open && now - _lastSent >= 1)
        {
            _w.Clear();
            RelayWire.Header(_w, RelayKind.KeepAlive);
            SendRaw(now);
        }

        _now = now;
    }

    /// <inheritdoc/>
    public void Send(NetAddress to, ReadOnlySpan<byte> data)
    {
        if (State != RelayState.Open)
        {
            return;
        }

        _w.Clear();
        if (_hosting)
        {
            RelayWire.Header(_w, RelayKind.ToPeer);
            _w.U32((uint)to.Value);
        }
        else
        {
            RelayWire.Header(_w, RelayKind.ToHost);
        }

        _w.Bytes(data);
        SendRaw(_now);
    }

    /// <inheritdoc/>
    public bool TryReceive(out NetAddress from, out byte[] data)
    {
        while (_inner.TryReceive(out var src, out var raw))
        {
            if (src != _relay)
            {
                continue;
            }

            var r = new ByteReader(raw);
            try
            {
                if (!RelayWire.TryHeader(ref r, out var kind))
                {
                    continue;
                }

                switch (kind)
                {
                    case RelayKind.Hosted when _hosting && State == RelayState.Opening && r.U64() == _nonce:
                        _room = r.U32();
                        State = RelayState.Open;
                        break;
                    case RelayKind.Joined when !_hosting && State == RelayState.Opening && r.U64() == _nonce:
                        State = RelayState.Open;
                        break;
                    case RelayKind.NoRoom when State == RelayState.Opening && r.U64() == _nonce:
                        State = RelayState.NoRoom;
                        break;
                    case RelayKind.Full when State == RelayState.Opening && r.U64() == _nonce:
                        State = RelayState.Full;
                        break;
                    case RelayKind.Closed when !_hosting:
                        State = RelayState.Closed;
                        break;
                    case RelayKind.FromPeer when _hosting && State == RelayState.Open:
                        from = new NetAddress(r.U32());
                        data = r.Rest().ToArray();
                        return true;
                    case RelayKind.FromHost when !_hosting && State == RelayState.Open:
                        from = HostAddress;
                        data = r.Rest().ToArray();
                        return true;
                }
            }
            catch (WireException)
            {
                // A short relay packet: drop it.
            }
        }

        from = default;
        data = [];
        return false;
    }

    /// <inheritdoc/>
    public void Dispose() => _inner.Dispose();

    private void SendRaw(double now)
    {
        _lastSent = now;
        _inner.Send(_relay, _w.Span);
    }
}
