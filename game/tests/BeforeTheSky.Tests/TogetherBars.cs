using System.Text.Json.Nodes;
using BeforeTheSky.Net;
using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.NetPlay;
using Koto.Runtime.Input;
using Koto.Runtime.View;
using Koto.Sim;

namespace BeforeTheSky.Tests;

/// <summary>
/// Overland played together (game/scripts/Sim/Together.cs and game/scripts/Net): a mission with a rider per player
/// runs the same twice, foes go for the nearest rider, a wreck downs one rider who comes back, casts survive the wire
/// exactly, and a hosted match (the host, a copy, two AI) plays: everyone drives, prediction mostly agrees with the
/// host, every copy's land matches the host's, the next mission reaches every copy and the view draws the others.
/// </summary>
public class TogetherBars
{
    private const double Dt = SimLayer.Dt;

    [Fact]
    public void AMissionPlayedTogetherRunsTheSameTwice()
    {
        static (string Hash, Mission M) Run()
        {
            Mission m = Mission.Together(new MissionOptions { Seed = 11, Tier = 2 });
            m.Join(1, Pilot.Charge);
            m.Join(-1, Pilot.Mass);
            m.Join(-2, Pilot.Time);
            var bots = new Dictionary<int, Bot> { [1] = new(), [-1] = new(), [-2] = new() };
            for (int i = 0; i < 120 * 30; i++)
            {
                var inputs = new Dictionary<int, MissionInput>();
                foreach (Rider r in m.Riders!)
                {
                    m.Use(r);
                    inputs[r.Seat] = bots[r.Seat].Input(m, Dt);
                }

                m.StepTogether(seat => inputs.GetValueOrDefault(seat), Dt);
            }

            m.Sync();
            string hash = string.Join(";", m.Riders!.Select(static r => $"{r.Seat}:{r.Craft.P.X:R},{r.Craft.P.Z:R},{r.Hull:R},{r.Score:R}"))
                + $"|{m.Land.Sum():R}|{string.Join(",", m.Foes.Select(static f => $"{f.X:R}"))}|{m.Posts.Count(static p => p.Lit)}";
            return (hash, m);
        }

        (string a, Mission m) = Run();
        (string b, _) = Run();
        Assert.Equal(a, b);
        foreach (Rider r in m.Riders!)
        {
            double went = Flat(r.Craft.P, new Vec3d(m.Start[0], 0, m.Start[1]));
            Assert.True(went > 20 || r.Downs > 0, $"rider {r.Seat} moved {went:F1} m from the start");
        }
    }

    [Fact]
    public void FoesGoForTheNearestRider()
    {
        Mission m = Mission.Together(new MissionOptions { Seed = 3, Tier = 2 });
        Rider near = m.Join(1, Pilot.Charge);
        Rider far = m.Join(2, Pilot.Mass);
        Foe f = m.Foes.First(static x => x.Alive);
        m.Sync();
        near.Craft.P = new Vec3d(f.X + 8, near.Craft.P.Y, f.Z);
        far.Craft.P = new Vec3d(f.X + 80, far.Craft.P.Y, f.Z);
        m.Reload();
        Assert.Same(near.Craft, m.TargetOf(f));
        near.Down = true;
        Assert.Same(far.Craft, m.TargetOf(f));
    }

    [Fact]
    public void AWreckDownsOneRiderWhoComesBack()
    {
        Mission m = Mission.Together(new MissionOptions { Seed = 5, Tier = 1 });
        Rider a = m.Join(1, Pilot.Charge);
        Rider b = m.Join(2, Pilot.Space);
        m.Hurt(1, 999);
        m.StepTogether(static _ => new MissionInput(), Dt);
        Assert.True(a.Down, "the wrecked rider is down");
        Assert.False(b.Down);
        Assert.False(m.Over, "one rider down does not lose the mission");
        for (int i = 0; i < (int)((Mission.RespawnAfter + 0.5) / Dt); i++)
        {
            m.StepTogether(static _ => new MissionInput(), Dt);
        }

        m.Sync();
        Assert.False(a.Down, "back after the wait");
        Assert.True(a.Hull > 0 && a.Hull < a.MaxHull, $"back with part of the hull ({a.Hull:F1} of {a.MaxHull:F1})");
        Assert.Equal(1, a.Downs);

        m.Hurt(1, 999);
        m.Hurt(2, 999);
        Assert.True(m.Over && !m.Won, "every rider down at once loses");
    }

    [Fact]
    public void CastsSurviveTheWireExactly()
    {
        var rng = new Random(7);
        for (int i = 0; i < 500; i++)
        {
            var c = new LandCast
            {
                Kind = (ShapeKind)rng.Next(4),
                X = rng.NextDouble() * Land.Size,
                Z = rng.NextDouble() * Land.Size,
                Yaw = (rng.NextDouble() - 0.5) * 7,
                R = 1 + (rng.NextDouble() * 9),
                H = (rng.NextDouble() - 0.3) * 6,
                Len = rng.NextDouble() * 14,
                Dur = 0.001 + (rng.NextDouble() * 0.6),
            };
            NetCast.Round(c);
            LandCast d = NetCast.Decode(NetCast.Encode(c));
            Assert.Equal((c.Kind, c.X, c.Z, c.Yaw, c.R, c.H, c.Len, c.Dur), (d.Kind, d.X, d.Z, d.Yaw, d.R, d.H, d.Len, d.Dur));
        }

        Land a = Land.Make(4), b = Land.Make(4);
        var cast = new LandCast { Kind = ShapeKind.Ramp, X = 200.123456, Z = 180.98765, Yaw = 0.7, R = 4.2, H = 3.4, Len = 12, Dur = 0.35 };
        NetCast.Round(cast);
        a.Cast(cast);
        b.Cast(NetCast.Decode(NetCast.Encode(cast)));
        for (int i = 0; i < 60; i++)
        {
            a.Step(Dt);
            b.Step(Dt);
        }

        Assert.Equal(a.Hts, b.Hts);
    }

    [Fact]
    public void AHostedMatchPlays()
    {
        var kit = new OverlandKit(new JsonObject { ["seed"] = 9, ["tier"] = 2, ["pilot"] = "charge" });
        using var match = new NetMatch(kit, HostSettings.With(people: 2, ai: 2));
        match.AddCopy();
        // the person drives in a wide circle and raises the land ahead every three seconds
        match.Pad = (tick, client) => NetInput.Encode(new MissionInput { Throttle = 1, Steer = 0.25, Act = tick % 360 < 6 ? "M" : null }, tick, (long)(client.ViewTick * 256));
        var server = (OverlandServer)match.Game;
        var starts = new Dictionary<int, Vec3d>();
        double now = 0;
        for (int i = 0; i < 120 * 40; i++)
        {
            now += Dt;
            match.RunTick(now);
            if (i == 120 * 2)
            {
                server.M.Sync();
                foreach (Rider r in server.M.Riders!)
                {
                    starts[r.Seat] = r.Craft.P;
                }
            }
        }

        server.M.Sync();
        Assert.Equal(4, server.M.Riders!.Count);
        Assert.True(server.CastsSent >= 5, $"{server.CastsSent} casts reached the copies");
        Assert.Equal(Pilot.Charge, server.M.RiderOf(match.Copies[0].Session.ClientId)!.Pilot);
        foreach (Rider r in server.M.Riders)
        {
            double went = Flat(r.Craft.P, starts[r.Seat]);
            Assert.True(went > 20 || r.Downs > 0, $"rider {r.Seat} ({match.NameOf(r.Seat)}) moved {went:F1} m");
        }

        foreach (PlayCopy copy in match.Copies)
        {
            var p = copy.Session.Predictor;
            Assert.Equal(Koto.Net.Session.ClientPhase.Ready, copy.Session.Phase);
            Assert.True(p.Checks > 100, $"{copy.Name}: {p.Checks} checks");
            double rate = p.Corrections / (double)p.Checks;
            Assert.True(rate < 0.25, $"{copy.Name}: {p.Corrections} corrections in {p.Checks} checks ({rate:P0})");
            var game = (OverlandClient)copy.Game;
            Assert.Equal(server.M.Seed, game.M.Seed);
            Assert.Equal(3, game.Others.Count);
            int same = 0, busy = 0;
            foreach (ChunkKey k in server.Land!.Chunks)
            {
                if (server.Land.Busy(k) || copy.Land!.Busy(k))
                {
                    busy++;
                }
                else if (server.Land.Hash(k) == copy.Land.Hash(k))
                {
                    same++;
                }
            }

            int settled = server.Land.Chunks.Count - busy;
            Assert.True(same >= settled - 1, $"{copy.Name}: {same} of {settled} settled chunks match the host's (fixes {copy.Session.Stats.ChunkFixes})");
        }


        // the copy's view draws its world, the other riders and their names
        var view = kit.CreateView(match.Copies[0])!;
        var f = new ViewFrame(1280, 720, 1 / 60.0, InputState.None);
        view.Draw(f, 0.5, match);
        Assert.True(f.Draws.Count > 20, $"{f.Draws.Count} draws");
        int bodies = f.Draws.Count(static d => d.Mesh.Name.StartsWith("craft-", StringComparison.Ordinal));
        Assert.True(bodies >= 4, $"{bodies} craft drawn: the copy's own and the three others");
        Assert.Contains(f.Hud.Items, static i => i.Text?.Contains("4 riding", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void TheNextMissionReachesEveryCopy()
    {
        var kit = new OverlandKit(new JsonObject { ["seed"] = 4, ["tier"] = 1 });
        using var match = new NetMatch(kit, HostSettings.With(people: 2, ai: 1));
        match.AddCopy();
        var server = (OverlandServer)match.Game;
        double now = 0;
        void Run(double seconds)
        {
            for (int i = 0; i < (int)(seconds / Dt); i++)
            {
                now += Dt;
                match.RunTick(now);
            }
        }

        Run(3);
        server.M.Over = true;
        Run(OverlandSystem.NextAfter + 3);
        Assert.Equal(2, server.Runs);
        Assert.Equal(5, server.M.Seed);
        foreach (PlayCopy copy in match.Copies)
        {
            var game = (OverlandClient)copy.Game;
            Assert.Equal(5, game.M.Seed);
            Assert.False(game.M.Over);
            int same = server.Land!.Chunks.Count(k => !server.Land.Busy(k) && server.Land.Hash(k) == copy.Land!.Hash(k));
            Assert.True(same >= server.Land.Chunks.Count - 2, $"{copy.Name}: {same} chunks match the fresh land");
        }
    }

    private static double Flat(Vec3d a, Vec3d b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));
}
