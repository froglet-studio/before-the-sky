namespace Koto.NetTest.Tests;

/// <summary>
/// Bars for the judge: a clean rehearsal of the M7 plan passes all eight criteria, each fault fails exactly the
/// criterion it breaks, the verdict is the same every time, and the report says what happened.
/// </summary>
public class JudgeBars
{
    private static readonly Lazy<TestPlan> Plan = new(() => TestPlan.Read(Repo.Text("nettest/m7.knettest")));

    private static Verdict Judged(Fault fault) =>
        Judge.Decide(Plan.Value, NetRun.FromLogs(Rehearsal.Run(Plan.Value, fault).Select(kv => (kv.Key, kv.Value))));

    private static string Explain(Verdict v) =>
        string.Join("\n", v.Criteria.Select(c => $"{c.Number} {c.Status}: {string.Join(" | ", c.Findings.Take(3))}"));

    [Fact]
    public void ACleanRehearsalPassesEveryCriterion()
    {
        Verdict v = Judged(Fault.None);
        Assert.True(v.Passed, Explain(v));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], v.Criteria.Select(c => c.Number));
    }

    public static TheoryData<Fault, int> Faults => new()
    {
        { Fault.MissingPlayer, 1 },
        { Fault.NoTrench, 2 },
        { Fault.MissedHits, 3 },
        { Fault.Desync, 4 },
        { Fault.SlowFrames, 5 },
        { Fault.RestartLosesEdits, 6 },
        { Fault.LateRejoin, 6 },
        { Fault.OverBudget, 7 },
        { Fault.StartedByHand, 8 },
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public void EachFaultFailsItsCriterion(Fault fault, int criterion)
    {
        Verdict v = Judged(fault);
        Assert.False(v.Passed);
        CriterionResult hit = v.Criteria.Single(c => c.Number == criterion);
        Assert.NotEqual(Status.Pass, hit.Status);
        if (fault == Fault.MissingPlayer)
        {
            // a missing player also leaves no log for criterion 8 to collect
            Assert.Equal([1, 8], v.Criteria.Where(c => c.Status != Status.Pass).Select(c => c.Number));
        }
        else
        {
            Assert.True(v.Criteria.Where(c => c.Number != criterion).All(c => c.Status == Status.Pass), Explain(v));
        }
    }

    [Fact]
    public void EightPeopleAndNoBotsPassToo()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        string[] pcs = ["A", "B", "C", "D", "E", "F", "G", "H"];
        for (int i = 0; i < plan.Participants.Count; i++)
        {
            plan.Participants[i].Human = true;
            plan.Participants[i].Bot = null;
            plan.Participants[i].App = i < 2 ? "KotoEditor" : "Game";
            plan.Participants[i].Link = i == 0 ? "local" : "relay";
            plan.Participants[i].Machine = pcs[i];
        }

        Verdict v = Judge.Decide(plan, NetRun.FromLogs(Rehearsal.Run(plan).Select(kv => (kv.Key, kv.Value))));
        Assert.True(v.Passed, Explain(v));
    }

    [Fact]
    public void AiPlayersCountAsSeatsAndMustPlay()
    {
        Verdict v = Judged(Fault.None);
        Assert.Contains(v.Criteria[0].Findings, f => f.Contains("4 connected, 4 AI run by the server", StringComparison.Ordinal));
        Assert.Contains(v.Criteria[1].Findings, f => f.StartsWith("ok: ai3 did", StringComparison.Ordinal));
    }

    [Fact]
    public void ADedicatedServerFailsAHostedPlan()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        TestPlan dedicated = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        dedicated.Server.Mode = "dedicated";
        dedicated.Server.Os = "linux";
        var logs = Rehearsal.Run(dedicated).Select(kv => (kv.Key, kv.Value)).ToList();
        Assert.Equal(Status.Pass, Judge.Decide(dedicated, NetRun.FromLogs(logs)).Criteria[0].Status);
        Assert.Equal(Status.Fail, Judge.Decide(plan, NetRun.FromLogs(logs)).Criteria[0].Status);
    }

    [Fact]
    public void TwoEditorsOnOnePcFailTheRoster()
    {
        TestPlan crowded = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        crowded.Participants.Single(p => p.Id == "p2").Machine = "A";
        Verdict v = Judge.Decide(crowded, NetRun.FromLogs(Rehearsal.Run(crowded).Select(kv => (kv.Key, kv.Value))));
        Assert.Equal(Status.Fail, v.Criteria[0].Status);
        Assert.Contains(v.Criteria[0].Findings, f => f.StartsWith("FAIL: PC A runs 2 editor(s) and 2 clients", StringComparison.Ordinal));
    }

    [Fact]
    public void SlowBotsDoNotCountWhenOnlyPeopleAreChecked()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        var logs = Rehearsal.Run(plan, Fault.SlowFrames).Select(kv => (kv.Key, kv.Value)).ToList();
        Assert.Equal(Status.Fail, Judge.Decide(plan, NetRun.FromLogs(logs)).Criteria[4].Status);

        // the same slow client, made a bot, is no longer checked
        plan.Participants[1].Human = false;
        plan.Participants[1].Bot = "bots/m7-player.kbot";
        plan.Roster.MinHumans = 3;
        var botLogs = Rehearsal.Run(plan, Fault.SlowFrames).Select(kv => (kv.Key, kv.Value)).ToList();
        Assert.Equal(Status.Pass, Judge.Decide(plan, NetRun.FromLogs(botLogs)).Criteria[4].Status);
    }

    [Fact]
    public void AMissingStepIsNoEvidenceNotAPass()
    {
        Verdict v = Judged(Fault.NoTrench);
        Assert.Equal(Status.NoEvidence, v.Criteria[1].Status);
        Assert.Contains(v.Criteria[1].Findings, f => f.StartsWith("MISSING", StringComparison.Ordinal));
    }

    [Fact]
    public void TheVerdictAndReportAreTheSameEveryTime()
    {
        Verdict a = Judged(Fault.Desync);
        Verdict b = Judged(Fault.Desync);
        Assert.Equal(Report.Markdown(a, "run"), Report.Markdown(b, "run"));
        Assert.Equal(Report.Json(a), Report.Json(b));
    }

    [Fact]
    public void TheReportNamesEveryCriterionAndPlayer()
    {
        Verdict v = Judged(Fault.SlowFrames);
        string md = Report.Markdown(v, "rehearsal");
        Assert.Contains("NOT PASSED", md, StringComparison.Ordinal);
        Assert.Contains("A rehearsal", md, StringComparison.Ordinal);
        Assert.Contains("| 5 | 60 fps at 1080p on the minimum GPU | FAIL |", md, StringComparison.Ordinal);
        foreach (PlannedParticipant p in Plan.Value.Participants)
        {
            Assert.Contains($"| {p.Id} |", md, StringComparison.Ordinal);
        }

        Assert.Contains("\"passed\": false", Report.Json(v), StringComparison.Ordinal);
    }

    [Fact]
    public void P95IsTheUpperEdgeOfItsBucket()
    {
        // 95 frames at 12.0 ms, 5 at 30.0 ms: p95 is 12.1 (the 12.0 bucket's upper edge)
        Assert.Equal(12.1, Judge.P95(new Dictionary<int, long> { [120] = 95, [300] = 5 }), 9);
        // one more slow frame pushes p95 into the slow bucket
        Assert.Equal(30.1, Judge.P95(new Dictionary<int, long> { [120] = 94, [300] = 6 }), 9);
    }

    [Fact]
    public void ARunNeedsOneServerAndHellosFirst()
    {
        string client = NetLog.Line(new NetEvent { E = "hello", Participant = "p1", Role = "client", App = "Game" }) + "\n";
        Assert.Throws<FormatException>(() => NetRun.FromLogs([("p1.knetlog", client)]));
        string noHello = NetLog.Line(new NetEvent { E = "net", T = 1 }) + "\n";
        Assert.Throws<FormatException>(() => NetRun.FromLogs([("x.knetlog", noHello)]));
        Assert.Throws<FormatException>(() => NetLog.Parse("{\"e\":\"net\"}\nnot json\n"));
    }

    [Fact]
    public void LogLinesRoundTrip()
    {
        var e = new NetEvent { E = "frames", T = 3.5, Hist = new() { ["120"] = 58, ["171"] = 2 } };
        NetEvent back = NetLog.Parse(NetLog.Line(e))[0];
        Assert.Equal(NetLog.Line(e), NetLog.Line(back));
        Assert.DoesNotContain("rttMs", NetLog.Line(e), StringComparison.Ordinal);

        var sw = new StringWriter();
        using (var w = new NetLogWriter(sw))
        {
            w.Write(e);
            w.Write(new NetEvent { E = "act", T = 4, Kind = "dig" });
        }

        Assert.Equal(2, NetLog.Parse(sw.ToString()).Count);
    }
}
