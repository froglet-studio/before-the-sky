using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;

namespace Koto.Net.Session;

/// <summary>One thing the server replicates this tick, with how much it matters and how big it is to shots.</summary>
/// <param name="State">Its quantized state.</param>
/// <param name="Importance">Priority weight: 1 for most things, more for players, bosses, shots aimed at someone.</param>
/// <param name="HitRadius">Hit sphere radius, metres; 0 means it can't be hit.</param>
public readonly record struct ReplicatedEntity(EntityState State, float Importance = 1, double HitRadius = 0);

/// <summary>The game, as the server runs it. The net layer owns connections; the game owns what happens.</summary>
public interface IServerGame
{
    /// <summary>A player joined (a client, or an AI player the host added, with a negative id): spawn what it controls.</summary>
    /// <param name="clientId">The player.</param>
    /// <returns>The network id of the entity it controls (0 for none).</returns>
    uint OnJoin(int clientId);

    /// <summary>A client left or timed out.</summary>
    /// <param name="clientId">The client.</param>
    void OnLeave(int clientId);

    /// <summary>Run one tick with the inputs in <paramref name="tick"/>.</summary>
    /// <param name="tick">This tick's inputs and lag-compensated queries.</param>
    void Step(ServerTick tick);

    /// <summary>Everything to replicate, after the step.</summary>
    /// <param name="into">Gets the entities.</param>
    void Collect(List<ReplicatedEntity> into);

    /// <summary>The land, if the game has land that edits change.</summary>
    IChunkWorld? Land { get; }

    /// <summary>Whether a client may make this edit now (reach, cost, cooldown).</summary>
    /// <param name="clientId">Who asked.</param>
    /// <param name="edit">The edit.</param>
    bool AllowEdit(int clientId, in EditCommand edit);

    /// <summary>The server's check of one input before it is queued (clamp axes, drop impossible buttons).</summary>
    /// <param name="clientId">Whose input.</param>
    /// <param name="input">The input as received.</param>
    PlayerInput Validate(int clientId, PlayerInput input) => input;
}

/// <summary>What the game sees during one server tick.</summary>
public sealed class ServerTick
{
    private readonly ServerSession _server;

    internal ServerTick(ServerSession server) => _server = server;

    /// <summary>The tick being run.</summary>
    public uint Tick { get; internal set; }

    /// <summary>Every player: the host's AI players (negative ids) and connected clients.</summary>
    public IReadOnlyList<int> Clients => _server.PlayerIds;

    internal Dictionary<int, PlayerInput> Inputs { get; } = [];

    /// <summary>A client's input for this tick (repeated from the last one if it did not arrive in time).</summary>
    /// <param name="clientId">The client.</param>
    public PlayerInput InputOf(int clientId) => Inputs.TryGetValue(clientId, out var i) ? i : default;

    /// <summary>The entity a client controls.</summary>
    /// <param name="clientId">The client.</param>
    public uint EntityOf(int clientId) => _server.EntityOf(clientId);

    /// <summary>
    /// A shot by a client, judged where its targets were when the client saw them (lag compensation): the
    /// server rewinds by its own measure of the client's latency, within <see cref="NetConfig.LagCompTicks"/>.
    /// </summary>
    /// <param name="clientId">The shooter.</param>
    /// <param name="origin">Ray start, metres.</param>
    /// <param name="dir">Ray direction (unit).</param>
    /// <param name="maxDistance">Range, metres.</param>
    /// <returns>The id hit, or null.</returns>
    public uint? Shoot(int clientId, Vec3d origin, Vec3d dir, double maxDistance) =>
        _server.Shoot(clientId, InputOf(clientId), origin, dir, maxDistance, compensate: true);

    /// <summary>The same shot judged against where things are now, with no rewind (for comparison bars).</summary>
    /// <param name="clientId">The shooter.</param>
    /// <param name="origin">Ray start, metres.</param>
    /// <param name="dir">Ray direction (unit).</param>
    /// <param name="maxDistance">Range, metres.</param>
    public uint? ShootUncompensated(int clientId, Vec3d origin, Vec3d dir, double maxDistance) =>
        _server.Shoot(clientId, InputOf(clientId), origin, dir, maxDistance, compensate: false);

    /// <summary>A land edit the server itself makes (a quake, an explosion).</summary>
    /// <param name="edit">The edit.</param>
    public void Edit(in EditCommand edit) => _server.ApplyEdit(edit);
}
