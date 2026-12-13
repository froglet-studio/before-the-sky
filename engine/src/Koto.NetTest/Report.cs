using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.NetTest;

/// <summary>
/// Turns a verdict into the written test report (Markdown, for people and the PR) and a small JSON summary (for
/// Claude and CI). Both are deterministic for the same verdict.
/// </summary>
public static class Report
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Mark(Status s) => s switch
    {
        Status.Pass => "PASS",
        Status.Fail => "FAIL",
        _ => "NO EVIDENCE",
    };

    /// <summary>The Markdown report.</summary>
    /// <param name="v">The verdict.</param>
    /// <param name="title">A title line, such as the run's folder name.</param>
    public static string Markdown(Verdict v, string title)
    {
        var sb = new StringBuilder();
        NetRun run = v.Run;
        sb.Append(Inv, $"# {v.Plan.Name}: {title}\n\n");
        if (run.Server.Hello.Build == Rehearsal.Build)
        {
            sb.Append("> A rehearsal: synthetic logs written by `nettest rehearse`, not a real session.\n\n");
        }

        sb.Append(Inv, $"**{(v.Passed ? "PASSED" : "NOT PASSED")}**: {v.Criteria.Count(c => c.Status == Status.Pass)} of {v.Criteria.Count} criteria met.\n\n");
        sb.Append(Inv, $"Main session {Min(run.MainEnd - run.MainStart)} min");
        if (run.LoadStart is { } ls)
        {
            sb.Append(Inv, $", load test {Min(run.End - ls)} min");
        }

        NetEvent sh = run.Server.Hello;
        string where = sh.Dedicated == true ? $"dedicated, {sh.Os ?? "?"}" : $"hosted by a player's {sh.App ?? "?"} on PC {sh.Machine ?? "?"}";
        sb.Append(Inv, $". Server: {where}, started by {sh.StartedBy ?? "?"}.\n\n");
        sb.Append("| # | Criterion | Result |\n|---|---|---|\n");
        foreach (CriterionResult c in v.Criteria)
        {
            sb.Append(Inv, $"| {c.Number} | {c.Title} | {Mark(c.Status)} |\n");
        }

        sb.Append("\n## Players\n\n| Id | App | Player | PC | Link | GPU | Injected |\n|---|---|---|---|---|---|---|\n");
        foreach (ParticipantLog p in run.MainClients)
        {
            NetEvent h = p.Hello;
            string injected = h.Conditions is { } k ? $"{k.RttMs:F0} ms, {k.LossPct:F1}% loss" : "";
            sb.Append(Inv, $"| {p.Id} | {h.App} | {(h.Human == true ? "person" : "bot")} | {h.Machine} | {h.Link} | {h.Gpu}{(h.MinSpecGpu == true ? " (min spec)" : "")} | {injected} |\n");
        }

        foreach (string id in run.MainAi)
        {
            sb.Append(Inv, $"| {id} | AI on the server | bot | | | | |\n");
        }

        int bots = run.LoadClients.Count();
        if (bots > 0)
        {
            sb.Append(Inv, $"\nLoad test: {bots} bot clients.\n");
        }

        foreach (CriterionResult c in v.Criteria)
        {
            sb.Append(Inv, $"\n## {c.Number}. {c.Title}: {Mark(c.Status)}\n\n");
            foreach (string line in c.Findings)
            {
                sb.Append("- ").Append(line).Append('\n');
            }
        }

        sb.Append("\nWritten by the Koto net test judge from the run's .knetlog files.\n");
        return sb.ToString();
    }

    private static string Min(double seconds) => (seconds / 60).ToString("F1", Inv);

    /// <summary>The JSON summary: passed, and each criterion's status and findings.</summary>
    /// <param name="v">The verdict.</param>
    public static string Json(Verdict v)
    {
        var criteria = new JsonArray();
        foreach (CriterionResult c in v.Criteria)
        {
            criteria.Add(new JsonObject
            {
                ["number"] = c.Number,
                ["title"] = c.Title,
                ["status"] = c.Status switch { Status.Pass => "pass", Status.Fail => "fail", _ => "no-evidence" },
                ["findings"] = new JsonArray([.. c.Findings.Select(x => (JsonNode)x)]),
            });
        }

        var root = new JsonObject
        {
            ["format"] = "koto.netverdict/0",
            ["plan"] = v.Plan.Name,
            ["passed"] = v.Passed,
            ["criteria"] = criteria,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}
