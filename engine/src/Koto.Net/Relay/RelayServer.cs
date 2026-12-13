using Koto.Net.Transport;
using Koto.Net.Wire;
using Koto.Sim;

namespace Koto.Net.Relay;

/// <summary>Limits a relay keeps to.</summary>
public sealed record RelayConfig
{
    /// <summary>Rooms open at once.</summary>
    public int MaxRooms { get; init; } = 512;

    /// <summary>Players in a room besides the host.</summary>
    public int MaxPeersPerRoom { get; init; } = 127;

    /// <summary>Seconds of silence before a host's room closes, or a peer is forgotten.</summary>
    public double TimeoutSeconds { get; init; } = 10;

    /// <summary>Bytes a second one sender may push through (more is dropped): twice the snapshot peak.</summary>
    public int MaxBytesPerSecond { get; init; } = 160_000;
}

/// <summary>
/// The relay: a small program on a public address that passes datagrams between a host and the players in its room,
/// so nobody has to open a port or know anyone's IP. It understands rooms and nothing else: it never reads the game's
/// packets, so the host stays the authority and the relay can't cheat or be cheated through. Same model as Cosmic
/// Shore's Unity Relay. A host asks for a room and gets a six-letter code; players join with the code.
/// </summary>
/// <param name="transport">The relay's public socket.</param>
/// <param name="config">Limits.</param>
/// <param name="seed">Seed for room numbers.</param>
public sealed class RelayServer(IDatagramTransport transport, RelayConfig? config = null, uint seed = 7)
{
    private readonly RelayConfig _cfg = config ?? new RelayConfig();
    private readonly Dictionary<uint, Room> _rooms = [];
    private readonly Dictionary<long, Room> _hostOf = [];
    private readonly Dictionary<long, (Room Room, Peer Peer)> _peerOf = [];
    private readonly ByteWriter _w = new(NetLayer.MaxDatagram + 16);
    private uint _rng = seed;

    /// <summary>Rooms open now.</summary>
    public int Rooms => _rooms.Count;

    /// <summary>Datagrams passed on.</summary>
    public long Forwarded { get; private set; }

    /// <summary>Datagrams dropped (unknown sender, bad packet, over the rate limit).</summary>
    public long Dropped { get; private set; }

    /// <summary>Players in a room now, besides its host.</summary>
    /// <param name="code">The room code.</param>
    public int PeersIn(string code) => RoomCode.TryParse(code, out uint r) && _rooms.TryGetValue(r, out var room) ? room.Peers.Count : 0;

    /// <summary>Read everything that has arrived, pass it on, and close what has gone silent.</summary>
    /// <param name="now">The relay's clock, seconds.</param>
    public void Update(double now)
    {
        while (transport.TryReceive(out var from, out var data))
        {
            try
            {
                if (!Handle(from, data, now))
                {
                    Dropped++;
                }
            }
            catch (WireException)
            {
                Dropped++;
            }
        }

        foreach (var room in _rooms.Values.ToList())
        {
            if (now - room.HostHeard > _cfg.TimeoutSeconds)
            {
                Close(room);
                continue;
            }

            foreach (var p in room.Peers.Values.ToList())
            {
                if (now - p.Heard > _cfg.TimeoutSeconds)
                {
                    room.Peers.Remove(p.Id);
                    _peerOf.Remove(p.Address.Value);
                }
            }
        }
    }

    private bool Handle(NetAddress from, byte[] data, double now)
    {
        var r = new ByteReader(data);
        if (data.Length > NetLayer.MaxDatagram + 16 || !RelayWire.TryHeader(ref r, out var kind))
        {
            return false;
        }

        _hostOf.TryGetValue(from.Value, out var hosting);
        _peerOf.TryGetValue(from.Value, out var joined);
        switch (kind)
        {
            case RelayKind.Host:
                {
                    ulong nonce = r.U64();
                    if (hosting is null)
                    {
                        if (_rooms.Count >= _cfg.MaxRooms || joined.Room is not null)
                        {
                            return Reply(from, RelayKind.Full, nonce);
                        }

                        uint id;
                        do
                        {
                            id = (uint)(Mulberry32.Next(ref _rng) * RoomCode.Max);
                        }
                        while (_rooms.ContainsKey(id));

                        hosting = new Room(id, from, now);
                        _rooms[id] = hosting;
                        _hostOf[from.Value] = hosting;
                    }

                    hosting.HostHeard = now;
                    _w.Clear();
                    RelayWire.Header(_w, RelayKind.Hosted);
                    _w.U64(nonce);
                    _w.U32(hosting.Id);
                    transport.Send(from, _w.Span);
                    return true;
                }

            case RelayKind.Join:
                {
                    ulong nonce = r.U64();
                    uint id = r.U32();
                    if (joined.Room is null)
                    {
                        if (!_rooms.TryGetValue(id, out var room) || hosting is not null)
                        {
                            return Reply(from, RelayKind.NoRoom, nonce);
                        }

                        if (room.Peers.Count >= _cfg.MaxPeersPerRoom)
                        {
                            return Reply(from, RelayKind.Full, nonce);
                        }

                        var peer = new Peer(room.NextPeer++, from, now);
                        room.Peers[peer.Id] = peer;
                        joined = (room, peer);
                        _peerOf[from.Value] = joined;
                    }

                    joined.Peer.Heard = now;
                    return Reply(from, RelayKind.Joined, nonce);
                }

            case RelayKind.KeepAlive:
                if (hosting is not null)
                {
                    hosting.HostHeard = now;
                }
                else if (joined.Peer is not null)
                {
                    joined.Peer.Heard = now;
                }

                return true;
            case RelayKind.ToHost:
                {
                    if (joined.Peer is not { } peer || !Allow(peer.Rate, data.Length, now))
                    {
                        return false;
                    }

                    peer.Heard = now;
                    _w.Clear();
                    RelayWire.Header(_w, RelayKind.FromPeer);
                    _w.U32(peer.Id);
                    _w.Bytes(r.Rest());
                    transport.Send(joined.Room.Host, _w.Span);
                    Forwarded++;
                    return true;
                }

            case RelayKind.ToPeer:
                {
                    if (hosting is null || !Allow(hosting.Rate, data.Length, now))
                    {
                        return false;
                    }

                    hosting.HostHeard = now;
                    uint to = r.U32();
                    if (!hosting.Peers.TryGetValue(to, out var peer))
                    {
                        return false;
                    }

                    _w.Clear();
                    RelayWire.Header(_w, RelayKind.FromHost);
                    _w.Bytes(r.Rest());
                    transport.Send(peer.Address, _w.Span);
                    Forwarded++;
                    return true;
                }

            default:
                return false;
        }
    }

    private bool Allow(Meter m, int bytes, double now)
    {
        if (now - m.WindowStart >= 1)
        {
            m.WindowStart = now;
            m.Bytes = 0;
        }

        m.Bytes += bytes;

        // The host sends to everyone, so its allowance grows with its room; a peer only talks to its host.
        return m.Bytes <= _cfg.MaxBytesPerSecond * m.Scale;
    }

    private bool Reply(NetAddress to, RelayKind kind, ulong nonce)
    {
        _w.Clear();
        RelayWire.Header(_w, kind);
        _w.U64(nonce);
        transport.Send(to, _w.Span);
        return true;
    }

    private void Close(Room room)
    {
        foreach (var p in room.Peers.Values)
        {
            _w.Clear();
            RelayWire.Header(_w, RelayKind.Closed);
            transport.Send(p.Address, _w.Span);
            _peerOf.Remove(p.Address.Value);
        }

        _rooms.Remove(room.Id);
        _hostOf.Remove(room.Host.Value);
    }

    private sealed class Meter(int scale)
    {
        public double WindowStart;
        public int Bytes;

        public int Scale { get; set; } = scale;
    }

    private sealed class Room(uint id, NetAddress host, double now)
    {
        public uint Id { get; } = id;

        public NetAddress Host { get; } = host;

        public double HostHeard { get; set; } = now;

        public uint NextPeer { get; set; } = 1;

        public Dictionary<uint, Peer> Peers { get; } = [];

        public Meter Rate { get; } = new(64);
    }

    private sealed class Peer(uint id, NetAddress address, double now)
    {
        public uint Id { get; } = id;

        public NetAddress Address { get; } = address;

        public double Heard { get; set; } = now;

        public Meter Rate { get; } = new(1);
    }
}
