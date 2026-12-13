using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.Sim;

namespace Koto.NetPlay.Sandbox;

/// <summary>
/// The sandbox on the server: one vessel per client, optional gusts (pushes only the server knows about, so
/// clients must correct), hitscan shots judged with and without lag compensation, and digging within reach.
/// </summary>
/// <param name="land">The land.</param>
/// <param name="seed">Seed for spawn points and gusts.</param>
public sealed class SandboxServer(SandboxLand land, uint seed = 11) : IServerGame
{
    private readonly SortedDictionary<int, uint> _vesselOf = [];
    private readonly SortedDictionary<uint, EntityState> _vessels = [];
    private readonly Dictionary<int, uint> _lastShot = [];
    private uint _rng = seed;
    private uint _nextId = 1;

    /// <summary>A push on a random vessel every this many ticks (0: never).</summary>
    public int GustEveryTicks { get; set; }

    /// <summary>Where to spawn the next vessel (null: random).</summary>
    public Vec3d? NextSpawn { get; set; }

    /// <summary>Shots fired.</summary>
    public int Shots { get; private set; }

    /// <summary>Shots that hit with lag compensation.</summary>
    public int HitsCompensated { get; private set; }

    /// <summary>The same shots judged with no rewind: how many would have hit.</summary>
    public int HitsUncompensated { get; private set; }

    /// <summary>Called for each shot with the shooter, its own shot id (0: none given) and what it hit after rewinding (null: a miss).</summary>
    public Action<int, uint, uint?>? ShotJudged { get; set; }

    /// <summary>Gusts applied.</summary>
    public int Gusts { get; private set; }

    /// <summary>Extra ids that are not players (scenery that moves), for interest tests.</summary>
    public int Drones { get; set; }

    private readonly List<EntityState> _drones = [];

    /// <inheritdoc/>
    public IChunkWorld? Land => land;

    private int WorldMm => (int)(land.SizeMetres * 1000);

    /// <summary>A vessel's state now.</summary>
    /// <param name="id">Its id.</param>
    public EntityState? VesselState(uint id) => _vessels.TryGetValue(id, out var s) ? s : null;

    /// <inheritdoc/>
    public uint OnJoin(int clientId)
    {
        uint id = _nextId++;
        var p = NextSpawn ?? new Vec3d(Mulberry32.Next(ref _rng) * land.SizeMetres, 0, Mulberry32.Next(ref _rng) * land.SizeMetres);
        NextSpawn = null;
        _vessels[id] = EntityState.From(id, Vessel.Kind, p, Quatd.Identity, Vec3d.Zero);
        _vesselOf[clientId] = id;
        return id;
    }

    /// <inheritdoc/>
    public void OnLeave(int clientId)
    {
        if (_vesselOf.Remove(clientId, out uint id))
        {
            _vessels.Remove(id);
        }
    }

    /// <inheritdoc/>
    public PlayerInput Validate(int clientId, PlayerInput input) => input;

    /// <inheritdoc/>
    public bool AllowEdit(int clientId, in EditCommand edit)
    {
        if (!_vesselOf.TryGetValue(clientId, out uint id) || edit.Radius is <= 0 or > 6000 || edit.Amount is < 0 or > 2000 || edit.Op is not (1 or 2))
        {
            return false;
        }

        var s = _vessels[id];
        long dx = edit.X - s.X, dz = edit.Z - s.Z;
        return (dx * dx) + (dz * dz) <= 20_000L * 20_000L;
    }

    /// <inheritdoc/>
    public void Step(ServerTick tick)
    {
        // Shots first, from where each shooter was before this tick's move (where its client aimed from).
        foreach (var (client, id) in _vesselOf)
        {
            var input = tick.InputOf(client);
            if ((input.Buttons & Vessel.Fire) == 0 || (_lastShot.TryGetValue(client, out uint last) && tick.Tick - last < 30))
            {
                continue;
            }

            _lastShot[client] = tick.Tick;
            Shots++;
            var origin = _vessels[id].Position + new Vec3d(0, 1, 0);
            var dir = input.AimDirection;
            uint? hit = tick.Shoot(client, origin, dir, 200);
            if (tick.ShootUncompensated(client, origin, dir, 200) is not null)
            {
                HitsUncompensated++;
            }

            ShotJudged?.Invoke(client, input.Shot, hit);
            if (hit is uint target && _vessels.TryGetValue(target, out var ts))
            {
                HitsCompensated++;
                _vessels[target] = ts with { B = ts.B + 1 };
            }
        }

        foreach (var (client, id) in _vesselOf)
        {
            _vessels[id] = Vessel.Step(_vessels[id], tick.InputOf(client), WorldMm);
        }

        if (GustEveryTicks > 0 && tick.Tick % (uint)GustEveryTicks == 0 && _vessels.Count > 0)
        {
            var ids = _vessels.Keys.ToList();
            uint victim = ids[(int)(Mulberry32.Next(ref _rng) * ids.Count)];
            _vessels[victim] = _vessels[victim] with { Vx = _vessels[victim].Vx + 6000 };
            Gusts++;
        }

        if (_drones.Count < Drones)
        {
            for (int i = _drones.Count; i < Drones; i++)
            {
                var p = new Vec3d(Mulberry32.Next(ref _rng) * land.SizeMetres, 5, Mulberry32.Next(ref _rng) * land.SizeMetres);
                _drones.Add(EntityState.From(100_000u + (uint)i, 2, p, Quatd.Identity, Vec3d.Zero));
            }
        }

        for (int i = 0; i < _drones.Count; i++)
        {
            // Drones drift in slow circles: moving scenery that costs bandwidth but matters little.
            var d = _drones[i];
            double a = (tick.Tick + (i * 37)) / 240.0;
            _drones[i] = d with { X = d.X + (int)KMath.Round(KMath.Cos(a) * 20), Z = d.Z + (int)KMath.Round(KMath.Sin(a) * 20), Vx = (int)KMath.Round(KMath.Cos(a) * 2400), Vz = (int)KMath.Round(KMath.Sin(a) * 2400) };
        }
    }

    /// <inheritdoc/>
    public void Collect(List<ReplicatedEntity> into)
    {
        foreach (var s in _vessels.Values)
        {
            into.Add(new ReplicatedEntity(s, 4, 1.5));
        }

        foreach (var d in _drones)
        {
            into.Add(new ReplicatedEntity(d, 0.5f, 0));
        }
    }
}
