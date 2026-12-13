using Koto.Net.Land;
using Koto.Net.Transport;

namespace Koto.Net.Session;

/// <summary>
/// A listen server: the host's own game runs the authoritative server and the host's own player in one process, the
/// way Cosmic Shore hosts. Everyone else connects from outside, usually through a relay. The host's player is an
/// ordinary client on an in-process port, so it predicts, sends inputs and gets snapshots like anyone, just with no
/// delay. There is no host migration: when the host leaves, <see cref="Dispose"/> tells every client goodbye and the
/// match ends. A person who drops (rather than leaves) has their seat held by <see cref="ServerSession.SeatHolder"/>.
/// </summary>
public sealed class ListenHost : IDisposable
{
    private readonly HostTransport _transport;
    private bool _closed;
    private double _now;

    /// <summary>Start hosting.</summary>
    /// <param name="outside">How outside players reach the host: a relay host link, UDP, or null for local play only.</param>
    /// <param name="game">The game, as the server runs it.</param>
    /// <param name="config">Rates and limits.</param>
    /// <param name="store">The world store, if land is kept between sessions.</param>
    /// <param name="seed">Seed for tokens.</param>
    public ListenHost(IDatagramTransport? outside, IServerGame game, NetConfig? config = null, WorldStore? store = null, uint seed = 1)
    {
        _transport = new HostTransport(outside);
        Server = new ServerSession(_transport, game, config, store, seed);
    }

    /// <summary>The server.</summary>
    public ServerSession Server { get; }

    /// <summary>The host's own player (null until <see cref="JoinLocal"/>).</summary>
    public ClientSession? Local { get; private set; }

    /// <summary>True once the host has left and the match is over.</summary>
    public bool Closed => _closed;

    /// <summary>Put a player on the host's own machine into the game: the host's player, or a copy for local tests.</summary>
    /// <param name="game">The game, as a client runs it.</param>
    /// <param name="land">That player's copy of the land, fresh from the seed.</param>
    /// <param name="playerKey">Who the player is, so a dropped seat can be reclaimed.</param>
    /// <param name="wrap">Wraps the player's port (to inject latency and loss with a <see cref="ConditionedTransport"/>).</param>
    /// <returns>The client.</returns>
    public ClientSession JoinLocal(IClientGame game, IChunkWorld? land = null, ulong playerKey = 0, Func<IDatagramTransport, IDatagramTransport>? wrap = null)
    {
        var port = _transport.OpenLocal();
        IDatagramTransport link = wrap is null ? port : wrap(port);
        var client = new ClientSession(link, port.Server, game, Server.Config, land, nonce: (ulong)(-port.LocalAddress.Value)) { PlayerKey = playerKey };
        Local ??= client;
        return client;
    }

    /// <summary>Run one tick of the server, then of the host's own player.</summary>
    /// <param name="now">The host's clock, seconds.</param>
    public void RunTick(double now)
    {
        if (_closed)
        {
            return;
        }

        _now = now;
        Server.RunTick(now);
        Local?.RunTick(now);
    }

    /// <summary>The host leaves: everyone is told goodbye and the match ends.</summary>
    public void Dispose()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        Server.Dispose();
        Local?.RunTick(_now);
        _transport.Dispose();
    }
}
