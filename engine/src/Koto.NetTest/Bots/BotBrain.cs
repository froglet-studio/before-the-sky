using Koto.Math;
using Koto.Sim;

namespace Koto.NetTest.Bots;

/// <summary>A target the bot can see: an id, where it is and how it moves.</summary>
/// <param name="Id">The target's id (a scene entity name or net id).</param>
/// <param name="Position">Where it is now, as the bot's client shows it.</param>
/// <param name="Velocity">How it moves, in m/s.</param>
public readonly record struct BotTarget(string Id, Vec3d Position, Vec3d Velocity);

/// <summary>What a bot sees each tick: its own position and the targets in view. The host fills it from its world.</summary>
/// <param name="Tick">The client's sim tick.</param>
/// <param name="Position">The bot's body (or vessel) position.</param>
/// <param name="Targets">Visible targets.</param>
public sealed record BotView(long Tick, Vec3d Position, IReadOnlyList<BotTarget> Targets);

/// <summary>Buttons a bot holds this tick.</summary>
[Flags]
public enum BotButtons
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Dig at the bot's feet.</summary>
    Dig = 1,

    /// <summary>Raise land at the bot's feet.</summary>
    Raise = 2,

    /// <summary>Fire at <see cref="BotInput.Aim"/>.</summary>
    Fire = 4,

    /// <summary>Move in a vessel rather than on foot.</summary>
    Drive = 8,
}

/// <summary>
/// A bot's input for one tick, in world terms: the host turns it into the same controls a person's pad gives, so a
/// bot exercises the same net path as a player.
/// </summary>
/// <param name="Tick">The tick it is for.</param>
/// <param name="Move">Where to move: a horizontal direction whose length (0 to 1) is the throttle.</param>
/// <param name="Aim">The world point to aim at.</param>
/// <param name="Buttons">Buttons held.</param>
/// <param name="Target">With Fire: the target aimed at.</param>
/// <param name="Shot">With Fire: the shot's id, counting from 1 for this bot.</param>
/// <param name="Act">The test action this tick starts (drive, walk, dig, raise), for the host's log; else null.</param>
public readonly record struct BotInput(long Tick, Vec3d Move, Vec3d Aim, BotButtons Buttons, string? Target, long Shot, string? Act)
{
    /// <summary>Mix this input into a hash (bars compare input streams).</summary>
    /// <param name="h">The hasher.</param>
    public void HashInto(ref StateHasher h)
    {
        h.Add(Tick);
        h.Add(Move.X);
        h.Add(Move.Z);
        h.Add(Aim.X);
        h.Add(Aim.Y);
        h.Add(Aim.Z);
        h.Add((long)Buttons);
        h.Add(Shot);
    }
}

/// <summary>Where a bot gets its view and sends its input: M6's client implements it over the real connection.</summary>
public interface IBotHost
{
    /// <summary>The bot's view this tick.</summary>
    BotView Observe();

    /// <summary>Send this tick's input, and log its act and shot lines.</summary>
    /// <param name="input">The input.</param>
    void Apply(in BotInput input);
}

/// <summary>
/// Plays a bot script, one tick at a time. Deterministic: the same script, seed and views give the same inputs bit
/// for bit, on any machine (Koto.Math for every function, one seeded stream for every random choice).
/// </summary>
public sealed class BotBrain
{
    private readonly BotScript _script;
    private readonly double _dt;
    private uint _rng;
    private int _step;
    private long _stepStart = -1;
    private long _next;
    private int _count;
    private long _shot;
    private bool _arrived;
    private Vec3d _wanderTo;
    private Vec3d _origin;

    /// <summary>A brain for a script.</summary>
    /// <param name="script">The script.</param>
    /// <param name="seed">The bot's seed; give each bot its own.</param>
    /// <param name="tickHz">The sim's tick rate.</param>
    public BotBrain(BotScript script, uint seed, int tickHz = 120)
    {
        if (script.Steps.Count == 0)
        {
            throw new ArgumentException("a bot script needs at least one step", nameof(script));
        }

        _script = script;
        _rng = Mulberry32.Seed(seed);
        _dt = 1.0 / tickHz;
    }

    /// <summary>The step being played (its index).</summary>
    public int StepIndex => _step;

    /// <summary>The script ran out (never, for a looping script).</summary>
    public bool Done { get; private set; }

    /// <summary>Shots fired so far.</summary>
    public long ShotsFired => _shot;

    /// <summary>Run one tick: read the view, return the input.</summary>
    /// <param name="view">The bot's view.</param>
    public BotInput Think(BotView view)
    {
        if (Done)
        {
            return Idle(view);
        }

        BotStep s = _script.Steps[_step];
        bool first = _stepStart < 0;
        if (first)
        {
            _stepStart = view.Tick;
            _next = view.Tick;
            _count = 0;
            _arrived = false;
            _wanderTo = view.Position;
            _origin = view.Position;
        }

        double elapsed = (view.Tick - _stepStart) * _dt;
        BotButtons drive = s.Mode == "drive" ? BotButtons.Drive : BotButtons.None;
        string? startAct = first && s.Do is "goto" or "wander" ? s.Mode : null;
        switch (s.Do)
        {
            case "goto":
                {
                    Vec3d to = V(s.To!);
                    if (Flat(to - view.Position).Length <= s.Within || (s.Seconds > 0 && elapsed >= s.Seconds))
                    {
                        return Advance(view);
                    }

                    return new BotInput(view.Tick, Steer(view.Position, to), to, drive, null, 0, startAct);
                }

            case "dig":
            case "raise":
                {
                    Vec3d at = V(s.To!);
                    if (!_arrived)
                    {
                        if (Flat(at - view.Position).Length > 1.0)
                        {
                            return new BotInput(view.Tick, Steer(view.Position, at), at, BotButtons.None, null, 0, null);
                        }

                        _arrived = true;
                        _next = view.Tick;
                    }

                    if (_count >= s.Strokes)
                    {
                        return Advance(view);
                    }

                    Vec3d move = s.Do == "dig" ? Flat(V(s.Toward!) - view.Position).Normalized * 0.3 : Vec3d.Zero;
                    if (view.Tick >= _next)
                    {
                        _count++;
                        _next = view.Tick + Ticks(s.Interval);
                        BotButtons b = s.Do == "dig" ? BotButtons.Dig : BotButtons.Raise;
                        return new BotInput(view.Tick, move, view.Position, b, null, 0, s.Do);
                    }

                    return new BotInput(view.Tick, move, view.Position, BotButtons.None, null, 0, null);
                }

            case "shoot":
                {
                    if (_count >= s.Shots)
                    {
                        return Advance(view);
                    }

                    BotTarget? t = Nearest(view, s.Targets);
                    if (t is null || view.Tick < _next)
                    {
                        return new BotInput(view.Tick, Vec3d.Zero, t?.Position ?? view.Position, BotButtons.None, null, 0, null);
                    }

                    _count++;
                    _shot++;
                    _next = view.Tick + Ticks(s.Interval);
                    Vec3d aim = Lead(view.Position, t.Value, s.ProjectileSpeed);
                    aim = Scatter(view.Position, aim, s.AimError);
                    return new BotInput(view.Tick, Vec3d.Zero, aim, BotButtons.Fire, t.Value.Id, _shot, null);
                }

            case "wander":
                {
                    if (elapsed >= s.Seconds)
                    {
                        return Advance(view);
                    }

                    if (first || Flat(_wanderTo - view.Position).Length <= 1.5)
                    {
                        _wanderTo = Pick(_origin, s.Radius);
                    }

                    return new BotInput(view.Tick, Steer(view.Position, _wanderTo), _wanderTo, drive, null, 0, startAct);
                }

            default: // wait
                return elapsed >= s.Seconds ? Advance(view) : Idle(view);
        }
    }

    private BotInput Advance(BotView view)
    {
        _step++;
        _stepStart = -1;
        if (_step >= _script.Steps.Count)
        {
            if (!_script.Loop)
            {
                Done = true;
                return Idle(view);
            }

            _step = 0;
        }

        return Idle(view);
    }

    private static BotInput Idle(BotView view) => new(view.Tick, Vec3d.Zero, view.Position, BotButtons.None, null, 0, null);

    private long Ticks(double seconds) => System.Math.Max(1, (long)KMath.Round(seconds / _dt));

    private static Vec3d V(double[] a) => new(a[0], a[1], a[2]);

    private static Vec3d Flat(Vec3d v) => new(v.X, 0, v.Z);

    /// <summary>Head for a point, easing off in the last three metres.</summary>
    private static Vec3d Steer(Vec3d from, Vec3d to)
    {
        Vec3d d = Flat(to - from);
        double len = d.Length;
        return len < 1e-9 ? Vec3d.Zero : d * (KMath.Min(1, len / 3) / len);
    }

    private static BotTarget? Nearest(BotView view, string prefix)
    {
        BotTarget? best = null;
        double bestD = double.MaxValue;
        foreach (BotTarget t in view.Targets.OrderBy(t => t.Id, StringComparer.Ordinal))
        {
            if (!t.Id.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            double d = (t.Position - view.Position).Length;
            if (d < bestD)
            {
                best = t;
                bestD = d;
            }
        }

        return best;
    }

    /// <summary>Where to aim so a projectile at this speed meets the target (two refinements); hitscan aims at it.</summary>
    private static Vec3d Lead(Vec3d from, BotTarget t, double speed)
    {
        if (speed <= 0)
        {
            return t.Position;
        }

        Vec3d aim = t.Position;
        for (int i = 0; i < 2; i++)
        {
            double time = (aim - from).Length / speed;
            aim = t.Position.AddScaled(t.Velocity, time);
        }

        return aim;
    }

    /// <summary>Roughly normal noise, mean 0 and deviation 1 (Irwin-Hall with four draws).</summary>
    private double Gauss()
    {
        double sum = 0;
        for (int i = 0; i < 4; i++)
        {
            sum += Mulberry32.Next(ref _rng);
        }

        return (sum - 2) * KMath.Sqrt(3);
    }

    /// <summary>Turn the aim by a random angle with the given deviation, sideways and up.</summary>
    private Vec3d Scatter(Vec3d from, Vec3d aim, double sigma)
    {
        if (sigma <= 0)
        {
            return aim;
        }

        Vec3d d = aim - from;
        double dist = d.Length;
        if (dist < 1e-9)
        {
            return aim;
        }

        Vec3d side = Vec3d.Cross(d, Vec3d.Up);
        side = side.Length < 1e-9 ? Vec3d.Right : side.Normalized;
        Vec3d up = Vec3d.Cross(side, d).Normalized;
        double a = Gauss() * sigma * dist;
        double b = Gauss() * sigma * dist;
        return aim + (side * a) + (up * b);
    }

    private Vec3d Pick(Vec3d around, double radius)
    {
        double angle = Mulberry32.Next(ref _rng) * 2 * System.Math.PI;
        double r = radius * KMath.Sqrt(Mulberry32.Next(ref _rng));
        return new Vec3d(around.X + (r * KMath.Cos(angle)), around.Y, around.Z + (r * KMath.Sin(angle)));
    }
}

/// <summary>Drives a brain against a host, one tick per call.</summary>
public static class BotRunner
{
    /// <summary>Observe, think, apply.</summary>
    /// <param name="brain">The bot.</param>
    /// <param name="host">Its client.</param>
    public static BotInput Tick(BotBrain brain, IBotHost host)
    {
        BotInput input = brain.Think(host.Observe());
        host.Apply(input);
        return input;
    }
}
