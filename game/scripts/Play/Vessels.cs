using System.Text.Json.Nodes;
using BeforeTheSky.Labs;
using Koto.Core.Ecs;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Play;

/// <summary>The vessel kits lab being played: the lab, the steering ramp on keys, and the events the view has not seen.</summary>
public sealed class VesselsSession
{
    /// <summary>The lab.</summary>
    public required KitLab Lab { get; set; }

    /// <summary>Labs started in this session (the first is 1).</summary>
    public int Runs { get; set; } = 1;

    /// <summary>The keys' steering, easing toward what is held.</summary>
    public double SteerKeys { get; set; }

    /// <summary>Events since the view last looked, newest last (at most 256 are kept).</summary>
    public List<KitEvent> Feed { get; } = [];

    /// <summary>A count the view uses to tell new events from ones it has seen.</summary>
    public long FeedCount { get; set; }

    /// <summary>Each reaction found so far, by key, for the HUD's list.</summary>
    public SortedSet<string> Found { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The vessel kits lab (Lab 3) on an entity: which country and vessel to start with, and once play starts the
/// running session. In a scene: <c>"Vessels": { "seed": 3, "vessel": "hauler", "free": false }</c>.
/// </summary>
/// <param name="Seed">The country's seed; Start makes the next.</param>
/// <param name="Vessel">hauler, racer, strider or runner.</param>
/// <param name="Free">Free crystals from the start.</param>
/// <param name="Live">The running session, made on the first tick.</param>
public readonly record struct Vessels(int Seed, string Vessel, bool Free, VesselsSession? Live)
{
    /// <summary>From a scene's JSON.</summary>
    /// <param name="o">The JSON.</param>
    public static Vessels Read(JsonObject o) => new(
        (int)Json.Num(o["seed"], 3),
        (string?)o["vessel"] ?? "hauler",
        o["free"] is JsonValue v && v.TryGetValue(out bool b) && b,
        null);

    /// <summary>To JSON: the settings, and while playing a summary (so the state hash follows it).</summary>
    /// <param name="g">The component.</param>
    public static JsonObject Write(Vessels g)
    {
        var o = new JsonObject { ["seed"] = g.Seed, ["vessel"] = g.Vessel };
        if (g.Free)
        {
            o["free"] = true;
        }

        if (g.Live is VesselsSession s)
        {
            KitLab L = s.Lab;
            o["run"] = new JsonObject
            {
                ["lab"] = s.Runs,
                ["vessel"] = L.Vessel.Id,
                ["t"] = System.Math.Round(L.Time, 4),
                ["tanks"] = string.Join(',', L.Tanks),
                ["casts"] = string.Join(',', L.Ledger.Casts),
                ["dmg"] = L.Ledger.Dmg,
                ["reactions"] = string.Join(',', L.Ledger.Reactions.Keys),
                ["craft"] = new JsonArray(System.Math.Round(L.Craft.P.X, 4), System.Math.Round(L.Craft.P.Y, 4), System.Math.Round(L.Craft.P.Z, 4)),
            };
        }

        return o;
    }
}

/// <summary>
/// Plays every <see cref="Vessels"/>: the lab's pad (Y Mass, X Charge, B Space, LB Time, A next vessel, RB handbrake,
/// View right yourself, d-pad down free crystals, Start a new country), driving as the overland game does.
/// </summary>
public sealed class VesselsSystem : ISystem
{
    private static readonly (string Action, string Act)[] Acts =
    [
        ("upheaval", "M"), ("arc", "C"), ("fold", "S"), ("still", "T"), ("hop", "swap"), ("right", "right"), ("mass", "free"),
    ];

    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        InputState input = tick.Input;
        double dt = tick.Dt;
        world.Query((Entity _, ref Vessels g) =>
        {
            VesselsSession s = g.Live ?? Start(g, g.Seed, 1);
            if (input.Pressed("restart"))
            {
                s = Start(g, g.Seed + s.Runs, s.Runs + 1);
            }

            g = g with { Live = s };
            string? act = null;
            foreach ((string action, string a) in Acts)
            {
                if (input.Pressed(action))
                {
                    act = a;
                    break;
                }
            }

            double throttle = System.Math.Clamp(input.Axis("drive") - input.Axis("brake"), -1, 1);
            double pitch = Dead(input.Axis("pitch"), 0.2);
            KitLab L = s.Lab;
            L.Step(new KitInput
            {
                Throttle = throttle,
                Steer = Steer(s, input, dt),
                Pitch = pitch != 0 ? pitch : throttle,
                Handbrake = input.Down("boost") || input.Down("drift"),
                Act = act,
            }, dt);
            foreach (KitEvent e in L.Events)
            {
                s.Feed.Add(e);
                s.FeedCount++;
            }

            L.Events.Clear();
            foreach (string k in L.Ledger.Reactions.Keys)
            {
                s.Found.Add(k);
            }

            if (s.Feed.Count > 256)
            {
                s.Feed.RemoveRange(0, s.Feed.Count - 256);
            }
        });
    }

    private static VesselsSession Start(Vessels g, int seed, int runs)
    {
        KitLab L = KitLab.Make(seed, g.Vessel);
        L.Free = g.Free;
        return new VesselsSession { Lab = L, Runs = runs };
    }

    private static double Steer(VesselsSession s, InputState input, double dt)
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
