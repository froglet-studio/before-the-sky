using System.Collections.Concurrent;
using System.Text.Json;
using BeforeTheSky.Sim;

namespace BeforeTheSky.Tests;

/// <summary>One mission played by the autopilot: what the bars read, and its trace hash.</summary>
public sealed record Played(MissionOptions Options, string Hash, int Ticks, bool Won, int Beat, int Wave);

/// <summary>One expedition played as the bars play it.</summary>
public sealed record Expedition(Pilot Pilot, int Seed, double Heat, bool Hard, bool Won, string[] Legs, double[] HavenShards);

/// <summary>
/// Every run the prototype's bars play (checks/game.check.js), played once in C# and shared by the bars and the
/// parity checks. Runs are independent and deterministic, so they are played in parallel.
/// </summary>
public static class Plays
{
    public const double Dt = 1.0 / 120;
    public const int Seeds = 20;
    public const int L400 = 120 * 400;
    public const int L240 = 120 * 60 * 4;

    private static readonly ConcurrentDictionary<string, Lazy<Played[]>> Suites = new();
    private static readonly ConcurrentDictionary<string, Lazy<Expedition[]>> Runs = new();
    private static readonly Lazy<JsonDocument> GoldenDoc = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "traces", "golden.json"))));

    /// <summary>The JS sim's record (tools/koto-trace.js).</summary>
    public static JsonElement Golden => GoldenDoc.Value.RootElement;

    public static int N => System.Math.Max(2, (int)System.Math.Round(Seeds / 2.0));

    public static int Exp => System.Math.Max(4, (int)System.Math.Round(Seeds * 0.8));

    public static int H => System.Math.Max(2, (int)System.Math.Round(Exp / 2.0));

    public static Played Play(MissionOptions o, int limit)
    {
        Mission m = Mission.Make(o);
        var bot = new Bot();
        uint h = TraceHash.Start;
        int n = 0;
        while (!m.Over && n < limit)
        {
            m.Step(bot.Input(m, Dt), Dt);
            n++;
            h = TraceHash.Mission(h, m);
        }

        return new Played(o, TraceHash.Hex(h), n, m.Won, m.Beat.N, m.Over ? m.Wave : 99);
    }

    /// <summary>A suite of missions, by the name tools/koto-trace.js gives it.</summary>
    public static Played[] Suite(string name) => Suites.GetOrAdd(name, static k => new Lazy<Played[]>(() =>
    {
        (List<MissionOptions> list, int limit) = Plan(k);
        var res = new Played[list.Count];
        Parallel.For(0, list.Count, i => res[i] = Play(list[i], limit));
        return res;
    })).Value;

    private static (List<MissionOptions>, int) Plan(string name)
    {
        var list = new List<MissionOptions>();
        switch (name)
        {
            case "tier1" or "tier3":
                foreach (Pilot p in Defs.Pilots)
                {
                    for (int s = 1; s <= Seeds; s++)
                    {
                        list.Add(new MissionOptions { Seed = s, Tier = name[4] - '0', Pilot = p });
                    }
                }

                return (list, L400);
            case "convoy":
                foreach (Pilot p in Defs.Pilots)
                {
                    for (int s = 1; s <= N; s++)
                    {
                        list.Add(new MissionOptions { Seed = (s * 7) + 1, Tier = 2, Pilot = p, Kind = "convoy" });
                    }
                }

                return (list, L240);
            case "rally1" or "rally3":
                foreach (Pilot p in Defs.Pilots)
                {
                    for (int s = 1; s <= N; s++)
                    {
                        list.Add(new MissionOptions { Seed = (s * 5) + 2, Tier = name[5] - '0', Pilot = p, Kind = "rally" });
                    }
                }

                return (list, L400);
            case "vehicles":
                foreach (string v in CraftSpec.Keys)
                {
                    for (int s = 1; s <= 16; s++)
                    {
                        list.Add(new MissionOptions { Seed = s, Tier = 3, Pilot = Pilot.Charge, Vehicle = v });
                    }
                }

                return (list, L400);
            case "survive":
                foreach (Pilot p in Defs.Pilots)
                {
                    for (int s = 1; s <= 5; s++)
                    {
                        list.Add(new MissionOptions { Seed = s, Tier = 2, Pilot = p, Kind = "survive" });
                    }
                }

                return (list, 120 * 900);
            default:
                throw new ArgumentException(name);
        }
    }

    /// <summary>Expeditions: base (heat 0), hard (the hard road at every fork) or hot (heat 3).</summary>
    public static Expedition[] Expeditions(string name) => Runs.GetOrAdd(name, static k => new Lazy<Expedition[]>(() =>
    {
        int n = k == "base" ? Exp : H;
        var list = new List<(Pilot, int)>();
        foreach (Pilot p in Defs.Pilots)
        {
            for (int s = 1; s <= n; s++)
            {
                list.Add((p, s));
            }
        }

        var res = new Expedition[list.Count];
        Parallel.For(0, list.Count, i => res[i] = PlayRun(list[i].Item1, list[i].Item2, k == "hot" ? 3 : 0, k == "hard"));
        return res;
    })).Value;

    /// <summary>An expedition as checks/game.check.js plays it.</summary>
    public static Expedition PlayRun(Pilot pilot, int seed, double heat, bool hard, Action<Run>? atHaven = null)
    {
        Run r = Run.Make(pilot, seed, heat);
        var legs = new List<string>();
        var shards = new List<double>();
        while (!r.Over)
        {
            Mission m = Mission.Make(r.MissionOpts());
            var bot = new Bot();
            uint h = TraceHash.Start;
            int n = 0;
            while (!m.Over && n++ < L240)
            {
                m.Step(bot.Input(m, Dt), Dt);
                h = TraceHash.Mission(h, m);
            }

            legs.Add(TraceHash.Hex(h));
            r.Finish(m);
            if (!r.Over)
            {
                shards.Add(r.Shards);
                atHaven?.Invoke(r);
                Haven(r, hard);
            }
        }

        return new Expedition(pilot, seed, heat, hard, r.Won, [.. legs], [.. shards]);
    }

    /// <summary>At each haven: take the event's first side if it can, mend under 60% hull, buy a second card, take the first.</summary>
    public static void Haven(Run r, bool hard)
    {
        if (hard)
        {
            r.TakeRoad(1);
        }

        if (!r.Resolve(0))
        {
            r.Resolve(1);
        }

        while (r.Hull < 0.6 * r.MaxHull() && r.Buy("mend"))
        {
        }

        r.Buy("second");
        while (r.Offer is not null)
        {
            r.Choose(0);
        }
    }

    public static double Rate(IEnumerable<Played> runs) => runs.Average(static p => p.Won ? 1.0 : 0.0);

    public static int Pct(double w) => (int)KotoRound(w * 100);

    private static double KotoRound(double x) => Koto.Math.KMath.Round(x);
}
