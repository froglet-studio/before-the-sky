using System.Text.Json.Nodes;
using Koto.Editor.Tools;

namespace Koto.Editor.Tests;

/// <summary>
/// Multiplayer from the editor: hosting with AI seats and local copies, moving focus, link conditions, a host restart
/// from its save, the M7 logs and the judge, all through the MCP tools Claude uses.
/// </summary>
public class NetBars
{
    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    [Fact]
    public void Play_clients_hosts_the_editor_player_and_three_bot_driven_copies_and_focus_moves()
    {
        using var tp = new TestProject();
        using var ed = tp.Open();
        J(ed.Run("play.clients", """{"copies":3,"ai":2,"background_fps":0}"""));
        JsonObject s = J(ed.Run("net.step", """{"ticks":480}"""));
        var copies = s["copies"]!.AsArray();
        Assert.Equal(4, copies.Count);
        Assert.All(copies, c => Assert.Equal("Ready", (string)c!["phase"]!));
        Assert.Equal("Person", (string)copies[0]!["driver"]!);
        Assert.Equal(60, (double)copies[0]!["fps"]!);
        Assert.Equal(0, (double)copies[1]!["fps"]!);
        Assert.Equal(6, s["players"]!.AsArray().Count);
        Assert.Equal(2, s["players"]!.AsArray().Count(p => (bool)p!["ai"]!));
        Assert.Throws<ToolException>(() => ed.Run("net.client_spawn", """{"bot":"x.kbot"}"""));

        s = J(ed.Run("net.focus", """{"copy":3}"""));
        Assert.Equal("Bot", (string)s["copies"]![0]!["driver"]!);
        Assert.Equal("Person", (string)s["copies"]![3]!["driver"]!);

        ed.Run("net.conditions", """{"copy":1,"rtt_ms":120,"jitter_ms":10,"loss_pct":2}""");
        s = J(ed.Run("net.step", """{"ticks":600}"""));
        Assert.InRange((double)s["copies"]![1]!["rttMs"]!, 100, 160);
        Assert.Equal("Ready", (string)s["copies"]![1]!["phase"]!);

        J(ed.Run("net.session_stop"));
        Assert.False((bool)J(ed.Run("net.state"))["active"]!);
    }

    [Fact]
    public void An_M7_plan_fills_the_seats_writes_every_log_survives_a_host_restart_and_is_judged()
    {
        using var tp = new TestProject();
        CopyDir(Path.Combine(TestProject.Root, "game", "nettest"), Path.Combine(tp.Dir, "nettest"));
        using var ed = tp.Open();
        JsonObject s = J(ed.Run("net.session_start", """{"plan":"nettest/m7.knettest","copies":1,"ticks":1200}"""));
        Assert.Equal(4, s["players"]!.AsArray().Count(p => p!["id"]!.GetValue<int>() < 0));
        Assert.Equal(["p1", "p2"], s["copies"]!.AsArray().Select(c => (string)c!["name"]!));
        string run = (string)s["runFolder"]!;

        s = J(ed.Run("net.server_restart"));
        Assert.Equal(1, (int)s["restarts"]!);
        s = J(ed.Run("net.step", """{"ticks":600}"""));
        Assert.All(s["copies"]!.AsArray(), c => Assert.Equal("Ready", (string)c!["phase"]!));

        JsonObject logs = J(ed.Run("net.logs_collect"));
        Assert.Equal(["p1.knetlog", "p2.knetlog", "server-2.knetlog", "server.knetlog"], logs["files"]!.AsArray().Select(f => (string)f!));
        string server = File.ReadAllText(Path.Combine(tp.Dir, run, "server.knetlog"));
        Assert.Contains("\"e\":\"restart\",", server);
        Assert.Contains("\"who\":\"ai3\",\"ai\":true", server);
        Assert.Contains("\"dedicated\":false", server);

        ed.Run("net.session_stop");
        JsonObject verdict = J(ed.Run("nettest.judge", $$"""{"plan":"nettest/m7.knettest","run":"{{run}}"}"""));
        Assert.Equal(8, verdict["criteria"]!.AsArray().Count);
        Assert.True(File.Exists(Path.Combine(tp.Dir, run, "report.md")));
    }

    private static void CopyDir(string from, string to)
    {
        foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string dest = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }
}
