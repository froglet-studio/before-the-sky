using Koto.NetTest;

namespace Koto.NetTest.Cli;

/// <summary>
/// <c>nettest judge &lt;plan.knettest&gt; &lt;run-folder&gt;</c> writes report.md and verdict.json into the run folder and
/// exits 0 only if every criterion passed. <c>nettest rehearse &lt;plan&gt; &lt;run-folder&gt; [fault]</c> writes a synthetic
/// run. <c>nettest faults</c> lists the faults.
/// </summary>
public static class Program
{
    /// <summary>Entry point.</summary>
    /// <param name="args">The command and its arguments.</param>
    public static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["judge", string plan, string run] => Judge(plan, run),
                ["rehearse", string plan, string run] => Rehearse(plan, run, Fault.None),
                ["rehearse", string plan, string run, string fault] => Rehearse(plan, run, Enum.Parse<Fault>(fault, ignoreCase: true)),
                ["faults"] => Faults(),
                _ => Usage(),
            };
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("nettest: " + ex.Message);
            return 2;
        }
    }

    private static int Judge(string planPath, string run)
    {
        TestPlan plan = TestPlan.Read(File.ReadAllText(planPath));
        Verdict v = Koto.NetTest.Judge.Decide(plan, NetRun.Load(run));
        string md = Report.Markdown(v, Path.GetFileName(Path.GetFullPath(run).TrimEnd(Path.DirectorySeparatorChar)));
        File.WriteAllText(Path.Combine(run, "report.md"), md);
        File.WriteAllText(Path.Combine(run, "verdict.json"), Report.Json(v));
        foreach (CriterionResult c in v.Criteria)
        {
            Console.WriteLine($"{c.Number}. {c.Status,-10} {c.Title}");
        }

        Console.WriteLine(v.Passed ? "PASSED" : "NOT PASSED");
        Console.WriteLine("report: " + Path.Combine(run, "report.md"));
        return v.Passed ? 0 : 1;
    }

    private static int Rehearse(string planPath, string run, Fault fault)
    {
        TestPlan plan = TestPlan.Read(File.ReadAllText(planPath));
        Rehearsal.WriteTo(plan, run, fault);
        Console.WriteLine($"wrote a rehearsal run ({fault}) to {run}");
        return 0;
    }

    private static int Faults()
    {
        foreach (string n in Enum.GetNames<Fault>())
        {
            Console.WriteLine(n);
        }

        return 0;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("usage: nettest judge <plan.knettest> <run-folder>\n       nettest rehearse <plan.knettest> <run-folder> [fault]\n       nettest faults");
        return 2;
    }
}
