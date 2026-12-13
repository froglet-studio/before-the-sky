using System.Text.Json.Nodes;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Play;

/// <summary>
/// A mission being played: the prototype's sim (<see cref="Mission"/>), driven by the player's input or the autopilot,
/// and what the view needs that the sim does not keep (the steering ramp, the Focus meter, the latest events).
/// </summary>
public sealed class OverlandSession
{
    /// <summary>The mission.</summary>
    public required Mission M { get; set; }

    /// <summary>The autopilot, when it drives.</summary>
    public Bot? Bot { get; set; }

    /// <summary>The beats to nightfall the mission began with (the day runs from noon to night across them).</summary>
    public double DayLength { get; set; } = 1;

    /// <summary>Missions started in this session (the first is 1).</summary>
    public int Runs { get; set; } = 1;

    /// <summary>The keys' steering, easing toward what is held (a tap is a nudge).</summary>
    public double SteerKeys { get; set; }

    /// <summary>Focus: 0 to 1, drains while held and slows the clock to a third.</summary>
    public double Focus { get; set; } = 1;

    /// <summary>Whether Focus is on now.</summary>
    public bool Focusing { get; set; }

    /// <summary>The clock's pace: 1, or a third under Focus, eased.</summary>
    public double Pace { get; set; } = 1;

    /// <summary>Steps owed at the current pace (a step runs each time this reaches 1).</summary>
    public double Owed { get; set; }

    /// <summary>Seconds since the mission ended.</summary>
    public double EndT { get; set; }

    /// <summary>The shaping powers and the ore on the land.</summary>
    public required ShapePowers Shape { get; set; }

    /// <summary>A power pressed while no step was due, waiting for the next step.</summary>
    public string? PendingPower { get; set; }

    /// <summary>The input the last step ran with.</summary>
    public MissionInput Last { get; set; } = new();

    /// <summary>Events since the view last looked, newest last (the view reads them; at most 512 are kept).</summary>
    public List<SimEvent> Feed { get; } = [];

    /// <summary>A count the view uses to tell new events from ones it has seen.</summary>
    public long FeedCount { get; set; }
}

/// <summary>
/// The playable game on an entity: which mission to start (seed, tier, pilot, vehicle, kind), whether the autopilot
/// drives, and once play starts the running session. In a scene:
/// <c>"Overland": { "seed": 7, "tier": 1, "pilot": "charge", "vehicle": "buggy", "autopilot": false }</c>.
/// </summary>
/// <param name="Seed">The first mission's seed; each restart adds one.</param>
/// <param name="Tier">1 to 5.</param>
/// <param name="Pilot">charge, mass, space or time.</param>
/// <param name="Vehicle">buggy, hauler, skimmer, strider or glider; null for the pilot's own.</param>
/// <param name="Kind">posts, salvage, hunt, boss or survival; null for the tier's usual.</param>
/// <param name="Autopilot">The prototype's bot drives (for demos and bars).</param>
/// <param name="Live">The running session, made on the first tick.</param>
public readonly record struct Overland(int Seed, int Tier, Pilot Pilot, string? Vehicle, string? Kind, bool Autopilot, OverlandSession? Live)
{
    /// <summary>From a scene's JSON.</summary>
    /// <param name="o">The JSON.</param>
    public static Overland Read(JsonObject o) => new(
        (int)Json.Num(o["seed"], 1),
        System.Math.Clamp((int)Json.Num(o["tier"], 1), 1, 5),
        PilotOf((string?)o["pilot"]),
        (string?)o["vehicle"],
        (string?)o["kind"],
        o["autopilot"] is JsonValue v && v.TryGetValue(out bool b) && b,
        null);

    /// <summary>To JSON: the settings, and while playing a summary of the run (so the state hash follows it).</summary>
    /// <param name="g">The component.</param>
    public static JsonObject Write(Overland g)
    {
        var o = new JsonObject { ["seed"] = g.Seed, ["tier"] = g.Tier, ["pilot"] = g.Pilot.ToString().ToLowerInvariant() };
        if (g.Vehicle is not null)
        {
            o["vehicle"] = g.Vehicle;
        }

        if (g.Kind is not null)
        {
            o["kind"] = g.Kind;
        }

        if (g.Autopilot)
        {
            o["autopilot"] = true;
        }

        if (g.Live is OverlandSession s)
        {
            Mission m = s.M;
            o["run"] = new JsonObject
            {
                ["mission"] = s.Runs,
                ["tick"] = m.Tick,
                ["beat"] = m.Beat.N,
                ["hull"] = System.Math.Round(m.Hull, 3),
                ["score"] = m.Score,
                ["lit"] = m.Posts.Count(p => p.Lit),
                ["posts"] = m.Posts.Count,
                ["foes"] = m.Foes.Count(f => f.Alive),
                ["charges"] = s.Shape.Charges,
                ["ore"] = s.Shape.Ore,
                ["craft"] = new JsonArray(System.Math.Round(m.Craft.P.X, 4), System.Math.Round(m.Craft.P.Y, 4), System.Math.Round(m.Craft.P.Z, 4)),
                ["over"] = m.Over,
                ["won"] = m.Won,
            };
        }

        return o;
    }

    /// <summary>A pilot by its mechanical name.</summary>
    /// <param name="name">charge, mass, space or time.</param>
    public static Pilot PilotOf(string? name) => name?.ToLowerInvariant() switch
    {
        "mass" => Pilot.Mass,
        "space" => Pilot.Space,
        "time" => Pilot.Time,
        _ => Pilot.Charge,
    };
}

/// <summary>
/// Plays every <see cref="Overland"/>: starts its mission, turns the tick's input into the sim's (as the prototype's
/// <c>main.js</c> does: drive, brake, steer with a ramp on keys, drift when braking hard in a turn, the casts as
/// presses, Focus to slow the clock), steps the mission, and starts the next one a while after it ends.
/// </summary>
public sealed class OverlandSystem : ISystem
{
    /// <summary>Seconds after a mission ends before the next starts by itself.</summary>
    public const double NextAfter = 8;

    private static readonly (string Action, string Act)[] Acts =
    [
        ("hop", "hop"), ("boost", "boost"), ("upheaval", "M"), ("arc", "C"), ("fold", "S"), ("still", "T"), ("overdrive", "od"), ("right", "right"),
    ];

    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        InputState input = tick.Input;
        double dt = tick.Dt;
        world.Query((Entity _, ref Overland g) =>
        {
            OverlandSession s = g.Live ?? Start(g, g.Seed, 1);
            g = g with { Live = s };
            if (s.M.Over)
            {
                s.EndT += dt;
                if ((s.EndT > 1.5 && (input.Pressed("restart") || input.Pressed("hop"))) || s.EndT > NextAfter)
                {
                    OverlandSession next = Start(g, g.Seed + s.Runs, s.Runs + 1);
                    g = g with { Live = next };
                }

                return;
            }

            // Focus: hold to slow the clock to a third, while the meter lasts
            s.Focusing = !g.Autopilot && input.Down("focus") && s.Focus > 0.02;
            s.Focus = System.Math.Clamp(s.Focus + (s.Focusing ? -dt / 3 : dt / 12), 0, 1);
            s.Pace += ((s.Focusing ? 0.33 : 1) - s.Pace) * System.Math.Min(1, dt * 10);
            s.Owed += s.Pace;
            string? act = g.Autopilot ? null : Pressed(input);
            if (!g.Autopilot)
            {
                foreach (string power in (ReadOnlySpan<string>)["mass", "space", "time"])
                {
                    if (input.Pressed(power))
                    {
                        s.PendingPower = power;
                    }
                }
            }

            if (s.Owed < 1)
            {
                // the clock is slowed and no step is due: a press waits for the next step rather than being lost
                if (act is not null)
                {
                    s.M.Act(act);
                    Take(s);
                }

                SteerRamp(s, input, dt);
                return;
            }

            s.Owed -= 1;
            MissionInput mi = g.Autopilot ? (s.Bot ??= new Bot()).Input(s.M, dt) : Drive(s, input, act, dt);
            s.Last = mi;
            s.M.Step(mi, dt);
            if (!s.M.Over)
            {
                s.Shape.Step(s.M, s.PendingPower, dt);
                s.PendingPower = null;
            }

            Take(s);
        });
    }

    /// <summary>The sim's input for one step from the player's.</summary>
    /// <param name="s">The session.</param>
    /// <param name="input">The tick's input.</param>
    /// <param name="act">The press this step carries, or null.</param>
    /// <param name="dt">Seconds.</param>
    public static MissionInput Drive(OverlandSession s, InputState input, string? act, double dt)
    {
        double throttle = Clamp1(input.Axis("drive") - input.Axis("brake"));
        double steer = SteerRamp(s, input, dt);
        double pitchStick = Dead(input.Axis("pitch"), 0.2);
        bool brake = input.Axis("brake") > 0.3;
        Craft c = s.M.Craft;
        double fwdSpeed = Koto.Math.Vec3d.Dot(c.V, c.Q.Rotate(Koto.Math.Vec3d.Forward));

        // brake while steering at speed: a drift, not a stop
        bool hand = input.Down("drift");
        bool drift = hand || (brake && System.Math.Abs(steer) > 0.35 && fwdSpeed > 12);
        return new MissionInput
        {
            Throttle = drift && !hand ? System.Math.Max(0, throttle) : throttle,
            Steer = steer,
            Pitch = pitchStick != 0 ? pitchStick : throttle,
            Handbrake = drift,
            Act = act,
        };
    }

    private static double SteerRamp(OverlandSession s, InputState input, double dt)
    {
        double stick = Dead(input.Axis("steer"), 0.12);
        if (stick != 0)
        {
            s.SteerKeys = System.Math.Sign(stick) * System.Math.Pow(System.Math.Abs(stick), 1.6);
            return s.SteerKeys;
        }

        // keys steer through a short ramp, so a tap is a nudge
        double want = System.Math.Sign(input.Axis("steer_keys"));
        double rate = want == 0 ? 7 : System.Math.Sign(want) != System.Math.Sign(s.SteerKeys) ? 9 : 4.5;
        s.SteerKeys += System.Math.Clamp(want - s.SteerKeys, -rate * dt, rate * dt);
        return s.SteerKeys;
    }

    private static string? Pressed(InputState input)
    {
        foreach ((string action, string act) in Acts)
        {
            if (input.Pressed(action))
            {
                return act;
            }
        }

        return null;
    }

    private static OverlandSession Start(Overland g, int seed, int runs)
    {
        Mission m = Mission.Make(new MissionOptions { Seed = seed, Tier = g.Tier, Pilot = g.Pilot, Vehicle = g.Vehicle, Kind = g.Kind });
        return new OverlandSession { M = m, Runs = runs, Shape = ShapePowers.For(m), DayLength = System.Math.Max(1, m.Clock) };
    }

    private static void Take(OverlandSession s)
    {
        foreach (SimEvent e in s.M.Events)
        {
            s.Feed.Add(e);
            s.FeedCount++;
        }

        s.M.Events = [];
        if (s.Feed.Count > 512)
        {
            s.Feed.RemoveRange(0, s.Feed.Count - 512);
        }
    }

    private static double Dead(double v, double zone) => System.Math.Abs(v) > zone ? v : 0;

    private static double Clamp1(double v) => System.Math.Clamp(v, -1, 1);
}
