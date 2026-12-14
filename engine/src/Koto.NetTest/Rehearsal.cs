using System.Globalization;
using Koto.Sim;

namespace Koto.NetTest;

/// <summary>A fault the rehearsal can put into its synthetic run, so the judge's bars see each criterion fail.</summary>
public enum Fault
{
    /// <summary>A clean run that meets the plan.</summary>
    None,

    /// <summary>Only seven players join.</summary>
    MissingPlayer,

    /// <summary>The server never reports the trench filling.</summary>
    NoTrench,

    /// <summary>The server counts only half of one lagged client's looked-like hits.</summary>
    MissedHits,

    /// <summary>One client's land chunk hash drifts from the server's after 15 minutes.</summary>
    Desync,

    /// <summary>One client runs at about 45 fps.</summary>
    SlowFrames,

    /// <summary>The world after the server restart is not the world before it.</summary>
    RestartLosesEdits,

    /// <summary>The dropped client takes 20 s to come back.</summary>
    LateRejoin,

    /// <summary>One load bot goes over the peak bandwidth budget.</summary>
    OverBudget,

    /// <summary>A person started the server by hand, not Claude through MCP.</summary>
    StartedByHand,
}

/// <summary>
/// Writes a synthetic run that follows a plan: the server's and every client's log, as M6's net layer will write
/// them. It is not a simulation of the network; it exercises the log format, the judge and the report end to end
/// before M6 exists, and gives the run sheet a sample report. Deterministic for a seed.
/// </summary>
public static class Rehearsal
{
    /// <summary>The build id every rehearsal log carries, so a report can say it is not a real session.</summary>
    public const string Build = "rehearsal";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed class Log(string participant)
    {
        public string Participant { get; } = participant;

        public List<NetEvent> Lines { get; } = [];

        public void Add(NetEvent e) => Lines.Add(e);
    }

    /// <summary>Write a run: file name to text.</summary>
    /// <param name="plan">The plan to follow.</param>
    /// <param name="fault">A fault to put in, or none.</param>
    /// <param name="seed">The run's seed.</param>
    public static SortedDictionary<string, string> Run(TestPlan plan, Fault fault = Fault.None, uint seed = 7)
    {
        uint rng = Mulberry32.Seed(seed);
        double R() => Mulberry32.Next(ref rng);
        const int Hz = 120;
        double mainEnd = (plan.Soak.Minutes * 60) + 60;
        double loadEnd = mainEnd + plan.Load.Seconds + 10;
        double restartAt = mainEnd * 0.75;
        double upAt = restartAt + 15;
        string[] chunks = ["c0_0", "c1_0", "liquid"];

        var server = new Log("server");
        var server2 = new Log("server");
        server.Add(new NetEvent
        {
            E = "hello",
            Participant = "server",
            Role = "server",
            App = HostApp(plan),
            Machine = HostMachine(plan),
            Os = plan.Server.IsHost ? "windows" : plan.Server.Os,
            Dedicated = !plan.Server.IsHost && plan.Server.Dedicated,
            Build = Build,
            StartedBy = fault == Fault.StartedByHand ? "cli" : plan.Claude.StartedBy,
            Plan = plan.Name,
        });
        server.Add(new NetEvent { E = "phase", Name = "main", T = 0 });
        Log S(double t) => t < upAt && t >= restartAt ? server : t >= upAt ? server2 : server;

        PlannedParticipant[] players = [.. plan.Participants.Take(fault == Fault.MissingPlayer ? plan.Participants.Count - 1 : plan.Participants.Count)];
        var logs = new List<Log>();
        PlannedParticipant[] clients = [.. players.Where(p => p.App != "AI")];
        string dropped = clients.Length > 2 ? clients[2].Id : clients[^1].Id;
        for (int i = 0; i < players.Length; i++)
        {
            PlannedParticipant p = players[i];
            if (p.App != "AI")
            {
                continue;
            }

            server.Add(new NetEvent { E = "join", T = 2 + (i * 0.5), Who = p.Id, Ai = true });
            server.Add(new NetEvent { E = "act", T = 60 + i, Kind = i % 2 == 0 ? "drive" : "walk", Who = p.Id });
            server.Add(new NetEvent { E = "act", T = 120 + i, Kind = "dig", Who = p.Id });
            server.Add(new NetEvent { E = "act", T = 180 + i, Kind = "raise", Who = p.Id });
        }

        double dropAt = mainEnd * 0.55;
        double backAfter = fault == Fault.LateRejoin ? 20 : 6;

        for (int i = 0; i < players.Length; i++)
        {
            PlannedParticipant p = players[i];
            if (p.App == "AI")
            {
                continue;
            }

            var log = new Log(p.Id);
            logs.Add(log);
            double join = 2 + (i * 0.5);
            NetEvent Hello(double t) => new()
            {
                E = "hello",
                T = t,
                Participant = p.Id,
                Role = "client",
                App = p.App,
                Human = p.Human,
                Machine = p.Machine,
                Os = "windows",
                Link = p.Link,
                Gpu = "min-spec GPU",
                MinSpecGpu = true,
                Resolution = [.. plan.Frames.Resolution],
                Build = p.App == "Game" ? Build : "",
                Conditions = p.Conditions,
            };
            log.Add(Hello(join));
            server.Add(new NetEvent { E = "join", T = join, Who = p.Id });
            log.Add(new NetEvent { E = "act", T = 60 + i, Kind = i % 2 == 0 ? "drive" : "walk" });
            log.Add(new NetEvent { E = "act", T = 120 + i, Kind = "dig" });
            log.Add(new NetEvent { E = "act", T = 180 + i, Kind = "raise" });

            double baseRtt = p.Link switch { "local" => 1, "lan" => 3, _ => 45 } + (p.Conditions?.RttMs ?? 0);
            double loss = p.Conditions?.LossPct ?? 0;
            bool lagged = p.Conditions is { } c && c.RttMs >= plan.LagComp.MinRttMs && c.LossPct >= plan.LagComp.MinLossPct;
            bool Away(double t) => (p.Id == dropped && t >= dropAt && t < dropAt + backAfter) || (t >= restartAt && t < upAt + 3);
            for (double t = join + 1; t < mainEnd - 1; t += 1)
            {
                if (Away(t))
                {
                    continue;
                }

                log.Add(new NetEvent
                {
                    E = "net",
                    T = t,
                    RttMs = KR(System.Math.Max(0.2, baseRtt + (R() * 6) - 3)),
                    LossPct = loss <= 0 ? 0 : KR(loss * (0.6 + (R() * 0.8))),
                    DownKbps = KR(140 + (R() * 90)),
                    UpKbps = KR(24 + (R() * 8)),
                    Corrections = R() < 0.04 ? 1 : 0,
                });
                bool slow = fault == Fault.SlowFrames && i == 1;
                var hist = new SortedDictionary<int, int>();
                for (int k = 0; k < (slow ? 45 : 60); k++)
                {
                    double ms = slow ? 19 + (R() * 6) : 11 + (R() * 4.5) + (R() < 0.02 ? 4 : 0);
                    int key = (int)(ms * 10);
                    hist[key] = hist.GetValueOrDefault(key) + 1;
                }

                log.Add(new NetEvent { E = "frames", T = t, Hist = hist.ToDictionary(kv => kv.Key.ToString(Inv), kv => kv.Value) });
            }

            for (double t = 10; t < mainEnd - 1; t += 10)
            {
                if (Away(t))
                {
                    continue;
                }

                foreach (string ch in chunks)
                {
                    string v = Hash((long)(t * Hz), ch, false);
                    if (fault == Fault.Desync && i == 3 && ch == "c1_0" && t > 900)
                    {
                        v = Hash((long)(t * Hz), "drift", false);
                    }

                    log.Add(new NetEvent { E = "hash", T = t, Tick = (long)(t * Hz), Chunk = ch, Value = v });
                }
            }

            if (lagged)
            {
                for (int k = 1; k <= plan.LagComp.MinShotsEach + 5; k++)
                {
                    double t = 600 + (k * 4) + (i * 0.25);
                    log.Add(new NetEvent { E = "shot", T = t, Shot = k, Target = "target-1", LookedHit = true });
                    bool landed = !(fault == Fault.MissedHits && k % 2 == 0 && i == players.ToList().FindIndex(x => x.Conditions is not null));
                    server.Add(new NetEvent { E = "hit", T = t + 0.1, Shot = k, Shooter = p.Id, Target = "target-1", Landed = landed });
                }
            }

            if (p.Id == dropped)
            {
                server.Add(new NetEvent { E = "drop", T = dropAt, Who = p.Id });
                log.Add(Hello(dropAt + backAfter - 0.5));
                server.Add(new NetEvent { E = "join", T = dropAt + backAfter, Who = p.Id, Rejoin = true });
            }

            server2.Add(new NetEvent { E = "join", T = upAt + 3 + (i * 0.2), Who = p.Id, Rejoin = true });
            server2.Add(new NetEvent { E = "leave", T = mainEnd - 0.5, Who = p.Id });
        }

        if (fault != Fault.NoTrench)
        {
            server.Add(new NetEvent { E = "act", T = 300, Kind = "trench_filled" });
        }

        server.Add(new NetEvent { E = "act", T = 420, Kind = "joint_broke" });
        server.Add(new NetEvent { E = "act", T = 420, Kind = "contraption_broke", Joints = plan.Gameplay.ContraptionJoints });
        server.Add(new NetEvent { E = "act", T = 500, Kind = "clock_probe", Rate = plan.Gameplay.SlowClockRate, Distance = 10 * plan.Gameplay.SlowClockRate, RefDistance = 10 });
        for (double t = 10; t < mainEnd - 1; t += 10)
        {
            foreach (string ch in chunks)
            {
                if (t >= restartAt && t < upAt)
                {
                    continue;
                }

                S(t).Add(new NetEvent { E = "hash", T = t, Tick = (long)(t * Hz), Chunk = ch, Value = Hash((long)(t * Hz), ch, false) });
            }
        }

        string world = Hash((long)(restartAt * Hz), "world", false);
        server.Add(new NetEvent { E = "restart", T = restartAt, Stage = "down", Value = world });
        server2.Lines.Insert(0, new NetEvent { E = "hello", T = upAt - 1, Participant = "server", Role = "server", App = HostApp(plan), Machine = HostMachine(plan), Os = plan.Server.IsHost ? "windows" : plan.Server.Os, Dedicated = !plan.Server.IsHost && plan.Server.Dedicated, Build = Build, StartedBy = server.Lines[0].StartedBy, Plan = plan.Name });
        server2.Add(new NetEvent { E = "restart", T = upAt, Stage = "up", Value = fault == Fault.RestartLosesEdits ? Hash(0, "fresh", false) : world });

        // the load test
        server2.Add(new NetEvent { E = "phase", T = mainEnd, Name = "load" });
        int machines = 4;
        for (int b = 0; b < plan.Load.Bots; b++)
        {
            string id = "load" + (b + 1).ToString("D2", Inv);
            var log = new Log(id);
            logs.Add(log);
            double join = mainEnd + 1 + (b * 0.1);
            log.Add(new NetEvent { E = "hello", T = join, Participant = id, Role = "client", App = "Game", Human = false, Machine = "bots-" + ((b % machines) + 1).ToString(Inv), Os = "linux", Link = "lan", Build = Build });
            server2.Add(new NetEvent { E = "join", T = join, Who = id });
            for (double t = join + 1; t < loadEnd - 1; t += 1)
            {
                double down = 120 + (R() * 110);
                if (fault == Fault.OverBudget && b == 17 && t > mainEnd + 100 && t < mainEnd + 103)
                {
                    down = 700;
                }

                log.Add(new NetEvent { E = "net", T = t, RttMs = KR(3 + (R() * 2)), LossPct = 0, DownKbps = KR(down), UpKbps = KR(20 + (R() * 6)), Corrections = 0 });
            }
        }

        var files = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["server-1" + NetLog.Extension] = Text(server),
            ["server-2" + NetLog.Extension] = Text(server2),
        };
        foreach (Log l in logs)
        {
            files[l.Participant + NetLog.Extension] = Text(l);
        }

        return files;
    }

    /// <summary>Write a rehearsal run into a folder.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="folder">The run folder (made if missing).</param>
    /// <param name="fault">A fault, or none.</param>
    /// <param name="seed">The seed.</param>
    public static void WriteTo(TestPlan plan, string folder, Fault fault = Fault.None, uint seed = 7)
    {
        Directory.CreateDirectory(folder);
        foreach ((string name, string text) in Run(plan, fault, seed))
        {
            File.WriteAllText(Path.Combine(folder, name), text);
        }
    }

    private static PlannedParticipant? HostPlayer(TestPlan plan) =>
        plan.Server.IsHost ? plan.Participants.FirstOrDefault(p => p.Id == plan.Server.Host) ?? plan.Participants.FirstOrDefault(p => p.Link == "local") : null;

    private static string HostApp(TestPlan plan) => HostPlayer(plan)?.App ?? "Server";

    private static string HostMachine(TestPlan plan) => HostPlayer(plan)?.Machine ?? "srv";

    private static double KR(double v) => System.Math.Round(v, 2);

    private static string Text(Log l) =>
        string.Concat(l.Lines.Select((e, i) => (e, i)).OrderBy(p => p.e.T).ThenBy(p => p.i).Select(p => NetLog.Line(p.e) + "\n"));

    private static string Hash(long tick, string chunk, bool salt)
    {
        var h = new StateHasher();
        h.Add(tick);
        foreach (char c in chunk)
        {
            h.Add((long)c);
        }

        h.Add(salt);
        return h.Hex;
    }
}
