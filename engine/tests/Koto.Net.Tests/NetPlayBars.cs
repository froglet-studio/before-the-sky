using Koto.Net.Session;
using Koto.NetPlay;
using Koto.NetPlay.Sandbox;
using Koto.NetTest;

namespace Koto.Net.Tests;

/// <summary>
/// The host page, AI players that play .kbot scripts, local play with up to three copies and focus-based frame
/// rates, and the M7 logs every participant writes.
/// </summary>
public class NetPlayBars
{
    private const double Dt = 1.0 / 120;

    private static string Bots => Path.Combine(FindRoot(), "game", "nettest", "bots");

    [Fact]
    public void The_host_page_fills_AI_seats_inside_the_host_and_limits_people_to_their_seats()
    {
        using var m = new NetMatch(new SandboxKit(), HostSettings.With(people: 2, ai: 3));
        Run(m, 3);
        Assert.Equal(2, m.Host.Server.PersonSeats);
        Assert.Equal(3, m.Host.Server.AiIds.Count);
        Assert.Single(m.Host.Server.ClientIds);
        Assert.Equal(["ai1", "ai2", "ai3"], m.Host.Server.AiIds.Select(m.NameOf).Order());

        // One more person fits; a copy beyond that is turned away as full.
        var second = m.AddCopy();
        Run(m, 2);
        Assert.Equal(ClientPhase.Ready, second.Session.Phase);
        var third = m.AddCopy();
        Run(m, 2);
        Assert.Equal(ClientPhase.Denied, third.Session.Phase);
    }

    [Fact]
    public void AI_players_play_the_M7_script_and_their_edits_reach_the_land()
    {
        string dir = Temp();
        using (var m = new NetMatch(new SandboxKit(), HostSettings.With(1, 2, Path.Combine(Bots, "m7-player.kbot")), logDir: dir))
        {
            Run(m, 40);
            Assert.True(m.Host.Server.Stats.Edits > 0, "the AI dug or raised land");
            Assert.Equal(0, m.Copies[0].Session.Stats.ChunkMismatches);
        }

        var server = NetLog.Parse(File.ReadAllText(Path.Combine(dir, "server.knetlog")));
        Assert.Equal("hello", server[0].E);
        Assert.Equal("server", server[0].Role);
        Assert.False(server[0].Dedicated);
        Assert.Equal(2, server.Count(e => e.E == "join" && e.Ai == true));
        Assert.Contains(server, e => e.E == "act" && e.Who == "ai1" && e.Kind == "drive");
        Assert.Contains(server, e => e.E == "act" && e.Who == "ai2" && e.Kind == "dig");
        Assert.Contains(server, e => e.E == "hash" && e.Chunk == "c0_0");
    }

    [Fact]
    public void One_editor_and_three_copies_share_the_PC_and_focus_moves_the_frame_rate_and_the_pad()
    {
        string dir = Temp();
        using (var m = new NetMatch(new SandboxKit(), HostSettings.With(people: 4, ai: 0), logDir: dir))
        {
            for (int i = 0; i < 3; i++)
            {
                m.AddCopy();
            }

            Assert.Throws<InvalidOperationException>(() => m.AddCopy());
            int padTicks = 0;
            m.Pad = (tick, _) =>
            {
                padTicks++;
                return new Koto.Net.Prediction.PlayerInput(tick, 0, 32767, 0, 0, 0, 0);
            };

            Run(m, 3);
            Assert.All(m.Copies, c => Assert.Equal(ClientPhase.Ready, c.Session.Phase));
            Assert.Equal(Driver.Person, m.Copies[0].Driver);
            Assert.All(m.Copies.Skip(1), c => Assert.Equal(Driver.Bot, c.Driver));

            // One second of frames: the focused copy draws 60, each background copy 30.
            Assert.Equal([60, 30, 30, 30], Frames(m, 1));

            m.FocusOn(2);
            Assert.Equal(Driver.Person, m.Copies[2].Driver);
            Assert.Equal(Driver.Bot, m.Copies[0].Driver);
            Assert.Equal([30, 30, 60, 30], Frames(m, 1));
            int before = padTicks;
            Run(m, 1);
            Assert.InRange(padTicks - before, 115, 125);

            // Background copies that draw nothing still play.
            m.Pacer.BackgroundFps = 0;
            Assert.Equal([0, 0, 60, 0], Frames(m, 1));
            var p = m.Copies[1].Session.Predictor.Current.Position;
            Run(m, 2);
            Assert.NotEqual(p, m.Copies[1].Session.Predictor.Current.Position);
        }

        var names = Directory.GetFiles(dir).Select(Path.GetFileName).Order().ToArray();
        Assert.Equal(["host.knetlog", "p2.knetlog", "p3.knetlog", "p4.knetlog", "server.knetlog"], names);
        var host = NetLog.Parse(File.ReadAllText(Path.Combine(dir, "host.knetlog")));
        Assert.Equal("local", host[0].Link);
        Assert.Contains(host, e => e.E == "net" && e.DownKbps > 0);
        Assert.Contains(host, e => e.E == "frames");
    }

    [Fact]
    public void Hit_lines_carry_the_shooter_s_own_shot_ids_even_over_a_lossy_link()
    {
        string dir = Temp();
        string script = Path.Combine(dir, "shooter.kbot");
        File.WriteAllText(script, """
            { "format": "koto.bot/0", "name": "shooter", "loop": true,
              "steps": [ { "do": "shoot", "targets": "target-", "shots": 1000, "interval": 0.5 } ] }
            """);
        using (var m = new NetMatch(new SandboxKit(chunks: 2), HostSettings.With(people: 2, ai: 3), logDir: dir))
        {
            var gunner = m.AddCopy("Game", script);
            gunner.Link.Conditions = new Koto.Net.Transport.LinkConditions(120, 10, 5);
            Run(m, 40);
        }

        var shots = NetLog.Parse(File.ReadAllText(Path.Combine(dir, "p2.knetlog"))).Where(e => e.E == "shot").Select(e => e.Shot!.Value).ToHashSet();
        var hits = NetLog.Parse(File.ReadAllText(Path.Combine(dir, "server.knetlog"))).Where(e => e.E == "hit" && e.Shooter == "p2").Select(e => e.Shot!.Value).ToList();
        Assert.True(shots.Count >= 10, $"{shots.Count} shots");
        Assert.NotEmpty(hits);
        Assert.All(hits, id => Assert.Contains(id, shots));
        Assert.Equal(hits.Count, hits.Distinct().Count());
    }

    [Fact]
    public void A_held_seat_plays_on_while_its_person_is_away()
    {
        using var m = new NetMatch(new SandboxKit(), HostSettings.With(people: 2, ai: 0));
        Assert.NotNull(m.Host.Server.SeatHolder);
        Assert.Equal("ai7", m.NameOf(m.AddAi("ai7")));
        Run(m, 1);
        Assert.Single(m.AiPlayers);
    }

    private double _wall = 1000;

    private int[] Frames(NetMatch m, double seconds)
    {
        var counts = new int[m.Copies.Count];
        for (int f = 0; f < (int)(seconds * 240); f++)
        {
            double now = _wall += 1 / 240.0;
            for (int c = 0; c < counts.Length; c++)
            {
                if (m.Pacer.ShouldDraw(c, now))
                {
                    counts[c]++;
                    m.Copies[c].Log?.Frame(c == m.Focus ? 16.6 : 33.3);
                }
            }
        }

        return counts;
    }

    private static void Run(NetMatch m, double seconds)
    {
        for (int i = 0; i < (int)System.Math.Round(seconds * 120); i++)
        {
            m.RunTick((m.Host.Server.Tick + 1) * Dt);
        }
    }

    private static string Temp()
    {
        string d = Path.Combine(Path.GetTempPath(), "koto-netplay-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }
}
