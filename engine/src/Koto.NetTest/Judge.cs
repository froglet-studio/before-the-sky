using System.Globalization;

namespace Koto.NetTest;

/// <summary>How one criterion came out.</summary>
public enum Status
{
    /// <summary>The logs show it was met.</summary>
    Pass,

    /// <summary>The logs show it was not met.</summary>
    Fail,

    /// <summary>The logs hold nothing to decide it with (a test step was skipped or not logged).</summary>
    NoEvidence,
}

/// <summary>One criterion's result, with the findings that decided it.</summary>
/// <param name="Number">1 to 8, as the spec numbers the prototype's test.</param>
/// <param name="Title">A short title.</param>
/// <param name="Status">The outcome.</param>
/// <param name="Findings">What was measured, one line each; failures first.</param>
public sealed record CriterionResult(int Number, string Title, Status Status, IReadOnlyList<string> Findings);

/// <summary>The judge's answer for a whole run.</summary>
/// <param name="Plan">The plan it was judged against.</param>
/// <param name="Run">The run.</param>
/// <param name="Criteria">One result per criterion, in order.</param>
public sealed record Verdict(TestPlan Plan, NetRun Run, IReadOnlyList<CriterionResult> Criteria)
{
    /// <summary>Every criterion passed.</summary>
    public bool Passed => Criteria.All(c => c.Status == Status.Pass);
}

/// <summary>
/// Reads a run's logs against a plan and decides each of the prototype test's eight criteria. Pure: the same logs
/// and plan always give the same verdict, so the judge has bars of its own (fed by the rehearsal).
/// </summary>
public static class Judge
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Judge a run.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="run">The run.</param>
    public static Verdict Decide(TestPlan plan, NetRun run) => new(plan, run,
    [
        Roster(plan, run),
        Gameplay(plan, run),
        LagComp(plan, run),
        Soak(plan, run),
        Frames(plan, run),
        Recovery(plan, run),
        Load(plan, run),
        Claude(plan, run),
    ]);

    private static string F(double v, int digits = 1) => v.ToString("F" + digits.ToString(Inv), Inv);

    private sealed class Findings
    {
        private readonly List<string> _bad = [];
        private readonly List<string> _good = [];

        public bool Missing { get; set; }

        public void Check(bool ok, string line)
        {
            (ok ? _good : _bad).Add((ok ? "ok: " : "FAIL: ") + line);
        }

        public void Note(string line) => _good.Add(line);

        public void Absent(string line)
        {
            Missing = true;
            _bad.Add("MISSING: " + line);
        }

        public CriterionResult Result(int n, string title) =>
            new(n, title, _bad.Any(b => b.StartsWith("FAIL", StringComparison.Ordinal)) ? Status.Fail : Missing ? Status.NoEvidence : Status.Pass, [.. _bad, .. _good]);
    }

    private static CriterionResult Roster(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        RosterRule r = plan.Roster;
        NetEvent s = run.Server.Hello;
        ParticipantLog[] main = [.. run.MainClients];
        if (plan.Server.IsHost)
        {
            f.Check(s.Dedicated != true && s.App is "KotoEditor" or "Game", $"the session is hosted by a player's {s.App ?? "?"}, not a dedicated server");
            ParticipantLog? own = main.FirstOrDefault(c => c.Hello.Machine == s.Machine && c.Hello.Link == "local");
            f.Check(own is not null && (plan.Server.Host is null || own.Id == plan.Server.Host),
                own is null ? $"no player on the host's PC {s.Machine} joined over loopback" : $"{own.Id} hosts on PC {s.Machine} and plays");
        }
        else
        {
            f.Check(s.Os == plan.Server.Os, $"server runs on {s.Os ?? "?"} (want {plan.Server.Os})");
            if (plan.Server.Dedicated)
            {
                f.Check(s.Dedicated == true, "server is dedicated (headless, no player)");
            }
        }

        string[] ai = [.. run.MainAi];
        f.Check(main.Length + ai.Length == r.Players, $"{main.Length + ai.Length} players in the main session: {main.Length} connected, {ai.Length} AI run by the server (want {r.Players})");
        int editor = main.Count(c => c.Hello.App == "KotoEditor");
        int game = main.Count(c => c.Hello.App == "Game");
        f.Check(editor >= r.EditorClients, $"{editor} in KotoEditor play mode (want {r.EditorClients})");
        f.Check(game >= r.GameClients, $"{game} on a built Game.exe (want {r.GameClients})");
        int unbuilt = main.Count(c => c.Hello.App == "Game" && string.IsNullOrEmpty(c.Hello.Build));
        f.Check(unbuilt == 0, $"{unbuilt} Game.exe clients without a build id");
        int humans = main.Count(c => c.Hello.Human == true);
        f.Check(humans >= r.MinHumans, $"{humans} people, {main.Length - humans + ai.Length} bots or AI (want at least {r.MinHumans} people)");
        int machines = main.Select(c => c.Hello.Machine).Distinct().Count();
        f.Check(machines >= r.MinMachines, $"{machines} client PCs (want at least {r.MinMachines})");
        int internet = main.Where(c => c.Hello.Link is "internet" or "relay").Select(c => c.Hello.Machine).Distinct().Count();
        f.Check(internet >= r.MinInternetMachines, $"{internet} PCs over the internet (want at least {r.MinInternetMachines})");
        foreach (IGrouping<string?, ParticipantLog> pc in main.GroupBy(c => c.Hello.Machine).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int eds = pc.Count(c => c.Hello.App == "KotoEditor");
            f.Check(eds <= r.MaxEditorsPerMachine && pc.Count() <= r.MaxClientsPerMachine,
                $"PC {pc.Key} runs {eds} editor(s) and {pc.Count()} clients (want at most {r.MaxEditorsPerMachine} and {r.MaxClientsPerMachine})");
        }
        return f.Result(1, plan.Server.IsHost ? "Eight players in one player-hosted session" : "Eight players on one dedicated server");
    }

    private static CriterionResult Gameplay(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        GameplayRule g = plan.Gameplay;
        IEnumerable<(string Id, IEnumerable<NetEvent> Acts)> players = run.MainClients.Select(c => (c.Id, c.Of("act")))
            .Concat(run.MainAi.Select(id => (id, run.Server.Of("act").Where(e => e.Who == id))));
        foreach ((string id, IEnumerable<NetEvent> acts) in players)
        {
            HashSet<string> did = [.. acts.Select(e => e.Kind ?? "")];
            string[] missing = [.. g.EveryPlayer.Where(k => !did.Contains(k))];
            bool moved = g.EveryPlayerAnyOf.Count == 0 || g.EveryPlayerAnyOf.Any(did.Contains);
            if (!moved)
            {
                missing = [.. missing, string.Join(" or ", g.EveryPlayerAnyOf)];
            }

            f.Check(missing.Length == 0, missing.Length == 0
                ? $"{id} did {string.Join(", ", did.Order(StringComparer.Ordinal))}"
                : $"{id} never did {string.Join(", ", missing)}");
        }

        NetEvent[] world = [.. run.Server.Of("act").Where(e => e.Who is null)];
        if (g.TrenchFilled)
        {
            NetEvent? fill = world.FirstOrDefault(e => e.Kind == "trench_filled");
            if (fill is null)
            {
                f.Absent("no trench_filled from the server");
            }
            else
            {
                f.Check(true, $"trench filled with liquid at {F(fill.T)} s");
            }
        }

        if (g.ContraptionJoints > 0)
        {
            NetEvent[] broke = [.. world.Where(e => e.Kind == "contraption_broke")];
            if (broke.Length == 0)
            {
                f.Absent("no contraption_broke from the server");
            }
            else
            {
                int most = broke.Max(e => e.Joints ?? 0);
                f.Check(most >= g.ContraptionJoints, $"a {most}-joint contraption broke under load (want {g.ContraptionJoints})");
            }
        }

        NetEvent[] probes = [.. world.Where(e => e.Kind == "clock_probe" && e.Rate is not null && e.Distance is not null && e.RefDistance > 0)];
        NetEvent? slow = probes.FirstOrDefault(e => System.Math.Abs(e.Rate!.Value - g.SlowClockRate) < 1e-9);
        if (slow is null)
        {
            f.Absent($"no clock_probe for a body at {F(g.SlowClockRate, 2)}x");
        }
        else
        {
            double ratio = slow.Distance!.Value / slow.RefDistance!.Value;
            f.Check(System.Math.Abs(ratio - g.SlowClockRate) <= g.ClockTolerance * g.SlowClockRate,
                $"the {F(g.SlowClockRate, 2)}x body moved {F(ratio, 3)} of its twin's distance");
        }

        return f.Result(2, "Drive or walk, dig, raise, fill, break, slow clock");
    }

    private static double Median(IReadOnlyList<double> xs)
    {
        if (xs.Count == 0)
        {
            return 0;
        }

        double[] s = [.. xs.Order()];
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[(s.Length / 2) - 1] + s[s.Length / 2]) / 2;
    }

    private static CriterionResult LagComp(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        LagCompRule r = plan.LagComp;
        ParticipantLog[] lagged = [.. run.MainClients.Where(c => c.Hello.Conditions is { } k && k.RttMs >= r.MinRttMs && k.LossPct >= r.MinLossPct)];
        f.Check(lagged.Length >= r.Clients, $"{lagged.Length} clients with {F(r.MinRttMs, 0)} ms and {F(r.MinLossPct, 0)}% loss injected (want {r.Clients})");
        Dictionary<(string, long), bool> landed = run.Server.Of("hit")
            .Where(h => h.Shooter is not null && h.Shot is not null)
            .GroupBy(h => (h.Shooter!, h.Shot!.Value))
            .ToDictionary(g => g.Key, g => g.Last().Landed == true);
        foreach (ParticipantLog c in lagged)
        {
            double[] rtt = [.. c.Of("net").Where(e => e.RttMs is not null).Select(e => e.RttMs!.Value)];
            double[] loss = [.. c.Of("net").Where(e => e.LossPct is not null).Select(e => e.LossPct!.Value)];
            double medRtt = Median(rtt);
            double meanLoss = loss.Length == 0 ? 0 : loss.Average();
            f.Check(medRtt >= r.MinRttMs * 0.95, $"{c.Id} measured {F(medRtt, 0)} ms round trip (median)");
            f.Check(meanLoss >= r.MinLossPct * 0.75, $"{c.Id} measured {F(meanLoss, 2)}% loss (mean)");
            NetEvent[] looked = [.. c.Of("shot").Where(s => s.LookedHit == true && s.Shot is not null)];
            int hits = looked.Count(s => landed.TryGetValue((c.Id, s.Shot!.Value), out bool l) && l);
            if (looked.Length < r.MinShotsEach)
            {
                f.Check(false, $"{c.Id} fired {looked.Length} shots that looked like hits (want at least {r.MinShotsEach})");
            }
            else
            {
                double share = (double)hits / looked.Length;
                f.Check(share >= r.MinLandedShare, $"{c.Id}: {hits} of {looked.Length} looked-like hits landed ({F(share * 100, 1)}%, want {F(r.MinLandedShare * 100, 0)}%)");
            }
        }

        return f.Result(3, "Hits land at 120 ms and 2% loss");
    }

    private static CriterionResult Soak(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        SoakRule r = plan.Soak;
        double minutes = (run.MainEnd - run.MainStart) / 60;
        f.Check(minutes >= r.Minutes, $"main session ran {F(minutes)} minutes (want {F(r.Minutes, 0)})");

        Dictionary<(long, string), string> truth = run.Server.Of("hash")
            .Where(h => h.Tick is not null && h.Chunk is not null && h.Value is not null)
            .GroupBy(h => (h.Tick!.Value, h.Chunk!))
            .ToDictionary(g => g.Key, g => g.Last().Value!);
        if (truth.Count == 0)
        {
            f.Absent("the server logged no hashes");
        }

        int compared = 0;
        var mismatches = new List<string>();
        foreach (ParticipantLog c in run.MainClients)
        {
            NetEvent[] hashes = [.. c.Of("hash").Where(h => h.Tick is not null && h.Chunk is not null)];
            foreach (NetEvent h in hashes)
            {
                if (truth.TryGetValue((h.Tick!.Value, h.Chunk!), out string? want))
                {
                    compared++;
                    if (want != h.Value)
                    {
                        mismatches.Add($"{c.Id} {h.Chunk} at tick {h.Tick}");
                    }
                }
            }

            double gap = Gaps(c, hashes.Select(h => h.T), run);
            f.Check(gap <= r.MaxHashGapSeconds, $"{c.Id} reported hashes at most {F(gap, 0)} s apart (want {F(r.MaxHashGapSeconds, 0)})");
            int worst = c.Of("net").Where(e => e.T < run.MainEnd).Select(e => e.Corrections ?? 0).DefaultIfEmpty(0).Max();
            f.Check(worst <= r.MaxCorrectionsPerSecond, $"{c.Id} had at most {worst} corrections in one second (want {r.MaxCorrectionsPerSecond})");
        }

        f.Check(mismatches.Count == 0, mismatches.Count == 0
            ? $"{compared} client hashes all matched the server's"
            : $"{mismatches.Count} of {compared} client hashes differ from the server's, first: {string.Join("; ", mismatches.Take(5))}");
        return f.Result(4, "30 minutes with no desync");
    }

    /// <summary>The longest stretch in the main session with no hash from a client, not counting time it was away.</summary>
    private static double Gaps(ParticipantLog c, IEnumerable<double> times, NetRun run)
    {
        double[] away = [.. run.Server.Events.Where(e => (e.E == "drop" && e.Who == c.Id) || e.E == "restart").Select(e => e.T)];
        double last = c.Hello.T;
        double worst = 0;
        foreach (double t in times.Where(t => t < run.MainEnd).Append(run.MainEnd))
        {
            bool excused = away.Any(a => a >= last && a <= t);
            if (!excused)
            {
                worst = System.Math.Max(worst, t - last);
            }

            last = t;
        }

        return worst;
    }

    /// <summary>The 95th percentile frame time from a merged histogram, as its bucket's upper edge, in ms.</summary>
    /// <param name="hist">Counts by tenth of a millisecond.</param>
    public static double P95(IReadOnlyDictionary<int, long> hist)
    {
        long total = hist.Values.Sum();
        if (total == 0)
        {
            return 0;
        }

        long need = (long)System.Math.Ceiling(total * 0.95);
        long seen = 0;
        foreach ((int key, long n) in hist.OrderBy(p => p.Key))
        {
            seen += n;
            if (seen >= need)
            {
                return (key + 1) / 10.0;
            }
        }

        return hist.Keys.Max() / 10.0;
    }

    private static CriterionResult Frames(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        FrameRule r = plan.Frames;
        if (r.PeopleOnly)
        {
            f.Note("only people's clients are checked; bots run without drawing");
        }

        foreach (ParticipantLog c in run.MainClients.Where(c => !r.PeopleOnly || c.Hello.Human == true))
        {
            NetEvent h = c.Hello;
            if (r.Resolution.Length == 2)
            {
                f.Check(h.Resolution is { Length: 2 } res && res[0] >= r.Resolution[0] && res[1] >= r.Resolution[1],
                    $"{c.Id} renders at {(h.Resolution is { Length: 2 } rr ? $"{rr[0]}x{rr[1]}" : "?")}");
            }

            if (r.MinSpecGpu)
            {
                f.Check(h.MinSpecGpu == true, $"{c.Id} GPU {h.Gpu ?? "?"} {(h.MinSpecGpu == true ? "is" : "is not")} the minimum spec");
            }

            var hist = new Dictionary<int, long>();
            foreach (NetEvent e in c.Of("frames").Where(e => e.T < run.MainEnd && e.Hist is not null))
            {
                foreach ((string k, int n) in e.Hist!)
                {
                    int key = int.Parse(k, Inv);
                    hist[key] = hist.GetValueOrDefault(key) + n;
                }
            }

            if (hist.Count == 0)
            {
                f.Absent($"{c.Id} logged no frame times");
                continue;
            }

            double p95 = P95(hist);
            f.Check(p95 <= r.P95Ms + 1e-9, $"{c.Id} p95 frame {F(p95, 1)} ms over {hist.Values.Sum()} frames (want at most {F(r.P95Ms, 1)})");
        }

        return f.Result(5, "60 fps at 1080p on the minimum GPU");
    }

    private static CriterionResult Recovery(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        RecoveryRule r = plan.Recovery;
        NetEvent[] ev = [.. run.Server.Events];
        if (r.ServerRestart)
        {
            NetEvent? down = ev.FirstOrDefault(e => e.E == "restart" && e.Stage == "down" && e.T < run.MainEnd);
            NetEvent? up = down is null ? null : ev.FirstOrDefault(e => e.E == "restart" && e.Stage == "up" && e.T >= down.T);
            if (down is null || up is null)
            {
                f.Absent("no server restart (down and up) in the main session");
            }
            else
            {
                f.Check(down.Value == up.Value && down.Value is not null, $"world hash {down.Value} before the restart, {up.Value} after");
                f.Note($"server was down {F(up.T - down.T)} s");
                foreach (ParticipantLog c in run.MainClients)
                {
                    NetEvent? back = ev.FirstOrDefault(e => e.E == "join" && e.Who == c.Id && e.T >= up.T);
                    f.Check(back is not null && back.T - up.T <= r.RejoinSeconds,
                        back is null ? $"{c.Id} never came back after the restart" : $"{c.Id} back {F(back.T - up.T)} s after the restart");
                }
            }
        }

        NetEvent[] drops = [.. ev.Where(e => e.E == "drop" && e.T < run.MainEnd && !ev.Any(x => x.E == "restart" && System.Math.Abs(x.T - e.T) < 1))];
        if (drops.Length == 0)
        {
            f.Absent("no client was dropped to test rejoining");
        }

        foreach (NetEvent d in drops)
        {
            NetEvent? back = ev.FirstOrDefault(e => e.E == "join" && e.Who == d.Who && e.T >= d.T && e.Rejoin == true);
            f.Check(back is not null && back.T - d.T <= r.RejoinSeconds,
                back is null ? $"{d.Who} dropped at {F(d.T)} s and never rejoined" : $"{d.Who} dropped at {F(d.T)} s, back in {F(back.T - d.T)} s (want {F(r.RejoinSeconds, 0)})");
        }

        return f.Result(6, plan.Server.IsHost ? "Host reopens from its save with the same world; rejoin within 10 s" : "Server restart keeps the world; rejoin within 10 s");
    }

    private static CriterionResult Load(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        LoadRule r = plan.Load;
        if (run.LoadStart is null)
        {
            f.Absent("the server never started a load phase");
            return f.Result(7, "64 bots within the bandwidth budget");
        }

        ParticipantLog[] bots = [.. run.LoadClients];
        int people = bots.Count(b => b.Hello.Human == true);
        f.Check(bots.Length >= r.Bots && people == 0, $"{bots.Length} bot clients joined the load test (want {r.Bots}){(people > 0 ? $", {people} of them people" : "")}");
        int peak = PeakConnected(run, run.LoadStart.Value);
        f.Check(peak >= r.Bots, $"{peak} clients connected at once (want {r.Bots})");
        double seconds = run.End - run.LoadStart.Value;
        f.Check(seconds >= r.Seconds, $"load held {F(seconds, 0)} s (want {F(r.Seconds, 0)})");
        double[] down = [.. bots.SelectMany(b => b.Of("net")).Where(e => e.DownKbps is not null).Select(e => e.DownKbps!.Value)];
        if (down.Length == 0)
        {
            f.Absent("bots logged no bandwidth");
        }
        else
        {
            double perClientMean = bots.Select(b => b.Of("net").Where(e => e.DownKbps is not null).Select(e => e.DownKbps!.Value).DefaultIfEmpty(0).Average()).Max();
            f.Check(perClientMean <= r.AvgDownKbps, $"busiest bot averaged {F(perClientMean, 0)} kbit/s down (want at most {F(r.AvgDownKbps, 0)})");
            f.Check(down.Max() <= r.PeakDownKbps, $"peak second {F(down.Max(), 0)} kbit/s down (want at most {F(r.PeakDownKbps, 0)})");
        }

        return f.Result(7, "64 bots within the bandwidth budget");
    }

    private static int PeakConnected(NetRun run, double from)
    {
        var on = new HashSet<string>(StringComparer.Ordinal);
        int peak = 0;
        foreach (NetEvent e in run.Server.Events)
        {
            if (e.E == "join" && e.Who is not null)
            {
                on.Add(e.Who);
            }
            else if (e.E is "drop" or "leave" && e.Who is not null)
            {
                on.Remove(e.Who);
            }
            else if (e.E == "restart")
            {
                on.Clear();
            }

            if (e.T >= from)
            {
                peak = System.Math.Max(peak, on.Count);
            }
        }

        return peak;
    }

    private static CriterionResult Claude(TestPlan plan, NetRun run)
    {
        var f = new Findings();
        string? by = run.Server.Hello.StartedBy;
        f.Check(by == plan.Claude.StartedBy, $"session started by {by ?? "?"} (want {plan.Claude.StartedBy})");
        HashSet<string> ai = [.. run.MainAi];
        string[] missing = [.. plan.Participants.Where(p => p.App == "AI" ? !ai.Contains(p.Id) : !run.Clients.ContainsKey(p.Id)).Select(p => p.Id)];
        f.Check(missing.Length == 0, missing.Length == 0
            ? $"logs collected from the server and every planned client; every planned AI player ran"
            : $"nothing from {string.Join(", ", missing)}");
        f.Note("this report is the written test report; Claude writes it by running the judge (nettest judge)");
        return f.Result(8, "Claude started it, collected the reports, wrote this");
    }
}
