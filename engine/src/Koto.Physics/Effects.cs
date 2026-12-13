using Koto.Math;

namespace Koto.Physics;

/// <summary>The effects that break physics on purpose.</summary>
public enum EffectKind
{
    /// <summary>Move a body somewhere else, keeping its velocity.</summary>
    Teleport,

    /// <summary>Hold a body still and immovable for some ticks.</summary>
    Hold,

    /// <summary>Set a body's velocity.</summary>
    SetVelocity,

    /// <summary>Push a body with an impulse from nowhere.</summary>
    Impulse,

    /// <summary>Put a body back where and how it was some ticks ago.</summary>
    Rewind,
}

/// <summary>One logged effect.</summary>
/// <param name="Tick">The tick it happened on.</param>
/// <param name="Kind">What it did.</param>
/// <param name="Body">The body's id.</param>
/// <param name="Cost">What it cost (in the game's crystal units).</param>
/// <param name="EnergyDelta">The mechanical energy it added to the body (kinetic plus potential), J; negative when it took energy away.</param>
public readonly record struct EffectRecord(long Tick, EffectKind Kind, int Body, double Cost, double EnergyDelta);

/// <summary>
/// The narrow door: every aphysical thing (a gadget teleporting, holding, rewinding a body) goes through here. The
/// effect writes the sim state directly, is paid for from <see cref="Balance"/>, and is logged with the energy it
/// added, so the no-free-energy bar can leave out exactly these and still catch real bugs. Nothing else in the game
/// should write a body's state outside the solver.
/// </summary>
public sealed class Effects
{
    /// <summary>How many ticks of history a tracked body keeps for rewinding (two seconds).</summary>
    public const int HistoryTicks = 240;

    private readonly PhysicsWorld _world;
    private readonly List<EffectRecord> _log = [];
    private readonly SortedDictionary<int, (Vec3d P, Quatd Q, Vec3d V, Vec3d W)[]> _history = [];
    private long _recorded;

    internal Effects(PhysicsWorld world) => _world = world;

    /// <summary>What there is to spend; an effect that costs more is refused. Unlimited by default.</summary>
    public double Balance { get; set; } = double.PositiveInfinity;

    /// <summary>Everything spent so far.</summary>
    public double Spent { get; private set; }

    /// <summary>Every effect, in order.</summary>
    public IReadOnlyList<EffectRecord> Log => _log;

    /// <summary>The energy all effects added, J.</summary>
    public double EnergyAdded { get; private set; }

    private double Energy(Body b)
    {
        if (b.InvMass == 0)
        {
            return 0;
        }

        return b.KineticEnergy - (Vec3d.Dot(_world.Field.Gravity(b.Position), b.Position) / b.InvMass);
    }

    private bool Pay(double cost)
    {
        if (cost < 0 || cost > Balance)
        {
            return false;
        }

        Balance -= cost;
        Spent += cost;
        return true;
    }

    private bool Do(Body b, EffectKind kind, double cost, Action apply)
    {
        if (!b.Alive || !Pay(cost))
        {
            return false;
        }

        double before = Energy(b);
        b.Wake();
        apply();
        double delta = Energy(b) - before;
        EnergyAdded += delta;
        _log.Add(new EffectRecord(_world.Tick, kind, b.Id, cost, delta));
        return true;
    }

    /// <summary>Move a body to a new place (and turn), keeping its velocity.</summary>
    /// <param name="b">The body.</param>
    /// <param name="to">Where.</param>
    /// <param name="cost">What it costs.</param>
    /// <param name="rotation">A new orientation, or null to keep it.</param>
    /// <returns>False when refused (not enough to pay, or the body is gone).</returns>
    public bool Teleport(Body b, Vec3d to, double cost, Quatd? rotation = null) => Do(b, EffectKind.Teleport, cost, () =>
    {
        b.Position = to;
        b.PrevPosition = to;
        if (rotation is { } q)
        {
            b.Rotation = q;
            b.PrevRotation = q;
        }
    });

    /// <summary>Hold a body still and immovable for some ticks (others push against it as against a wall).</summary>
    /// <param name="b">The body.</param>
    /// <param name="ticks">How long.</param>
    /// <param name="cost">What it costs.</param>
    public bool Hold(Body b, int ticks, double cost) => Do(b, EffectKind.Hold, cost, () =>
    {
        b.HoldTicks = ticks;
        b.Velocity = Vec3d.Zero;
        b.AngularVelocity = Vec3d.Zero;
    });

    /// <summary>Set a body's velocity.</summary>
    /// <param name="b">The body.</param>
    /// <param name="v">The new velocity.</param>
    /// <param name="cost">What it costs.</param>
    public bool SetVelocity(Body b, Vec3d v, double cost) => Do(b, EffectKind.SetVelocity, cost, () => b.Velocity = v);

    /// <summary>Push a body with an impulse from nowhere.</summary>
    /// <param name="b">The body.</param>
    /// <param name="j">The impulse, N·s.</param>
    /// <param name="cost">What it costs.</param>
    public bool Impulse(Body b, Vec3d j, double cost) => Do(b, EffectKind.Impulse, cost, () => b.Velocity = b.Velocity.AddScaled(j, b.InvMass));

    /// <summary>Keep a body's history so it can be rewound.</summary>
    /// <param name="b">The body.</param>
    public void Track(Body b) => _history.TryAdd(b.Id, new (Vec3d, Quatd, Vec3d, Vec3d)[HistoryTicks]);

    /// <summary>Put a tracked body back to its state some ticks ago.</summary>
    /// <param name="b">The body (tracked with <see cref="Track"/>).</param>
    /// <param name="ticks">How far back, 1 to <see cref="HistoryTicks"/> − 1.</param>
    /// <param name="cost">What it costs.</param>
    public bool Rewind(Body b, int ticks, double cost)
    {
        if (!_history.TryGetValue(b.Id, out var ring) || ticks < 1 || ticks >= HistoryTicks || ticks > _recorded)
        {
            return false;
        }

        var s = ring[(int)((_world.Tick - ticks) % HistoryTicks)];
        return Do(b, EffectKind.Rewind, cost, () =>
        {
            b.Position = s.P;
            b.PrevPosition = s.P;
            b.Rotation = s.Q;
            b.PrevRotation = s.Q;
            b.Velocity = s.V;
            b.AngularVelocity = s.W;
        });
    }

    /// <summary>Called by the world at the end of each tick: write tracked bodies' states into their rings.</summary>
    internal void Record()
    {
        foreach (var (id, ring) in _history)
        {
            var b = _world.Bodies[id];
            ring[(int)((_world.Tick + 1) % HistoryTicks)] = (b.Position, b.Rotation, b.Velocity, b.AngularVelocity);
        }

        _recorded++;
    }
}
