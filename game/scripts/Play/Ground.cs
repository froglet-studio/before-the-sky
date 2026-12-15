using System.Text.Json.Nodes;
using BeforeTheSky.Labs;
using Koto.Core.Ecs;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Play;

/// <summary>The living land lab being played: the lab, the steering ramp on keys, and how long the craft has been stuck.</summary>
public sealed class GroundSession
{
    /// <summary>The lab.</summary>
    public required GroundLab Lab { get; set; }

    /// <summary>Labs started in this session (the first is 1).</summary>
    public int Runs { get; set; } = 1;

    /// <summary>The keys' steering, easing toward what is held.</summary>
    public double SteerKeys { get; set; }

    /// <summary>Seconds the craft has been on its roof or all but still with the throttle down.</summary>
    public double Stuck { get; set; }

    /// <summary>The last cast and when, for the HUD.</summary>
    public (string Kind, double At) LastCast { get; set; } = ("", -9);
}

/// <summary>
/// The living land lab (Lab 2) on an entity. In a scene: <c>"Ground": { "seed": 1, "conserve": true }</c>.
/// </summary>
/// <param name="Seed">The country's seed.</param>
/// <param name="Conserve">Mass lays only what Space cut (true) or conjures (false).</param>
/// <param name="Live">The running session, made on the first tick.</param>
public readonly record struct Ground(int Seed, bool Conserve, GroundSession? Live)
{
    /// <summary>From a scene's JSON.</summary>
    /// <param name="o">The JSON.</param>
    public static Ground Read(JsonObject o) => new(
        (int)Json.Num(o["seed"], 1),
        o["conserve"] is not JsonValue v || !v.TryGetValue(out bool b) || b,
        null);

    /// <summary>To JSON: the settings, and while playing a summary (so the state hash follows it).</summary>
    /// <param name="g">The component.</param>
    public static JsonObject Write(Ground g)
    {
        var o = new JsonObject { ["seed"] = g.Seed };
        if (!g.Conserve)
        {
            o["conserve"] = false;
        }

        if (g.Live is GroundSession s)
        {
            GroundLab L = s.Lab;
            o["run"] = new JsonObject
            {
                ["lab"] = s.Runs,
                ["steps"] = L.Steps,
                ["casts"] = L.Log.Count,
                ["hold"] = System.Math.Round(L.Hold, 4),
                ["water"] = System.Math.Round(L.Water.Volume(), 4),
                ["craft"] = new JsonArray(System.Math.Round(L.Craft.P.X, 4), System.Math.Round(L.Craft.P.Y, 4), System.Math.Round(L.Craft.P.Z, 4)),
            };
        }

        return o;
    }
}

/// <summary>
/// Plays every <see cref="Ground"/>, with the lab's pad: Y ramp, LB fill, RB pour (Mass); B trench, X bore (Space);
/// A hop; d-pad left and right move 16 m toward heavier or lighter g; View rights the craft; Start resets.
/// </summary>
public sealed class GroundSystem : ISystem
{
    private static readonly (string Action, string Cast)[] Kit =
    [
        ("upheaval", "ramp"), ("still", "fill"), ("boost", "pour"), ("fold", "trench"), ("arc", "bore"),
    ];

    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        InputState input = tick.Input;
        double dt = tick.Dt;
        world.Query((Entity _, ref Ground g) =>
        {
            GroundSession s = g.Live ?? Start(g, 1);
            if (input.Pressed("restart"))
            {
                s = Start(g, s.Runs + 1);
            }

            g = g with { Live = s };
            GroundLab L = s.Lab;
            foreach ((string action, string cast) in Kit)
            {
                if (input.Pressed(action) && L.Cast(cast))
                {
                    s.LastCast = (cast, L.Steps * GroundLab.Dt);
                }
            }

            if (input.Pressed("space"))
            {
                L.Shift(-16);
            }
            else if (input.Pressed("time"))
            {
                L.Shift(16);
            }

            if (input.Pressed("right"))
            {
                L.Right();
            }

            double throttle = System.Math.Clamp(input.Axis("drive") - input.Axis("brake"), -1, 1);
            double pitch = Dead(input.Axis("pitch"), 0.2);
            L.Step(new GroundInput
            {
                Throttle = throttle,
                Steer = Steer(s, input, dt),
                Pitch = pitch != 0 ? pitch : throttle,
                Handbrake = input.Down("drift"),
                Hop = input.Pressed("hop"),
            }, dt);

            // put the craft back on its wheels after 2 s on its roof, as the game does
            s.Stuck = L.Craft.Flipped && L.Craft.V.Length < 3 ? s.Stuck + dt : 0;
            if (s.Stuck > 2)
            {
                L.Right();
                s.Stuck = 0;
            }
        });
    }

    /// <summary>A fresh lab, the craft facing the open plain and the sand basin, the ridge behind it.</summary>
    private static GroundSession Start(Ground g, int runs)
    {
        GroundLab L = GroundLab.Make(g.Seed, yaw: System.Math.PI);
        L.Conserve = g.Conserve;
        return new GroundSession { Lab = L, Runs = runs };
    }

    private static double Steer(GroundSession s, InputState input, double dt)
    {
        double stick = Dead(input.Axis("steer"), 0.12);
        if (stick != 0)
        {
            s.SteerKeys = System.Math.Sign(stick) * System.Math.Pow(System.Math.Abs(stick), 1.6);
            return s.SteerKeys;
        }

        double want = System.Math.Sign(input.Axis("steer_keys"));
        double rate = want == 0 ? 7 : System.Math.Sign(want) != System.Math.Sign(s.SteerKeys) ? 9 : 4.5;
        s.SteerKeys += System.Math.Clamp(want - s.SteerKeys, -rate * dt, rate * dt);
        return s.SteerKeys;
    }

    private static double Dead(double v, double zone) => System.Math.Abs(v) > zone ? v : 0;
}
