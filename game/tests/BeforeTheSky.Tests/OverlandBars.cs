using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Runtime.View;
using Koto.Sim;

namespace BeforeTheSky.Tests;

/// <summary>
/// The playable game in Koto (game/scripts/Play): the overland scene runs the prototype's sim with the player's input,
/// the element powers shape the land and the ore, the workshops craft, and the view draws a frame and a HUD.
/// </summary>
public class OverlandBars
{
    private const double Dt = SimLayer.Dt;

    [Fact]
    public void TheAutopilotPlaysTheSameRunTwice()
    {
        GameRuntime a = Start(autopilot: true), b = Start(autopilot: true);
        a.Run(2);
        Vec3d from = Session(a).M.Craft.P;
        a.Run(1198);
        b.Run(1200);
        Assert.Equal(a.Hash(), b.Hash());
        Assert.True(Flat(Session(a).M.Craft.P, from) > 20, "the autopilot drives");
    }

    [Fact]
    public void HoldingDriveMovesTheCraft()
    {
        GameRuntime idle = Start(), driven = Start();
        idle.Run(2);
        driven.Run(2);
        Vec3d from = Session(driven).M.Craft.P;
        var map = InputMap.FromProject(File.ReadAllText(Path.Combine(Root(), "game", "BeforeTheSky.kotoproj")));
        var sampler = new InputSampler(map);
        var raw = new RawInput();
        raw.Key("w", true);
        for (int i = 0; i < 600; i++)
        {
            sampler.Frame(raw);
            driven.Input = sampler.Tick();
            driven.Step();
            idle.Step();
        }

        double went = Flat(Session(driven).M.Craft.P, from), stayed = Flat(Session(idle).M.Craft.P, from);
        Assert.True(went > 20, $"W for 5 s moved the craft {went:F1} m (floor 20)");
        Assert.True(went > stayed + 10, $"driven {went:F1} m, idle {stayed:F1} m");
    }

    [Fact]
    public void MassRaisesTheLandAheadAndSpaceSinksIt()
    {
        Mission m = Mission.Make(new MissionOptions { Seed = 7, Tier = 1, Pilot = Pilot.Charge });
        ShapePowers p = ShapePowers.For(m);
        p.Charges = 3;
        Craft c = m.Craft;
        (double x, double z) ahead = Ahead(c, 25); // the ramp starts 15 m ahead and climbs for 12 m
        double before = m.Land.H(ahead.x, ahead.z);
        Steps(m, p, "mass", 60);
        double raised = m.Land.H(ahead.x, ahead.z);
        Assert.True(raised > before + 1, $"mass: {before:F2} m -> {raised:F2} m");

        (double x, double z) pit = Ahead(c, 13);
        double top = m.Land.H(pit.x, pit.z);
        Steps(m, p, "space", 60);
        double sunk = m.Land.H(pit.x, pit.z);
        Assert.True(sunk < top - 1, $"space: {top:F2} m -> {sunk:F2} m");
        Assert.Equal(1, p.Charges);
    }

    [Fact]
    public void TimeSpeedsTheCraftUp()
    {
        Mission m = Mission.Make(new MissionOptions { Seed = 7, Tier = 1, Pilot = Pilot.Charge });
        ShapePowers p = ShapePowers.For(m);
        Steps(m, p, "time", 1);
        Assert.True(p.Haste > 0);
        double v0 = System.Math.Sqrt((m.Craft.V.X * m.Craft.V.X) + (m.Craft.V.Z * m.Craft.V.Z));
        Steps(m, p, null, 60);
        double v1 = System.Math.Sqrt((m.Craft.V.X * m.Craft.V.X) + (m.Craft.V.Z * m.Craft.V.Z));
        Assert.True(v1 > v0 + 3, $"haste: {v0:F1} -> {v1:F1} m/s");
    }

    [Fact]
    public void RammedOreDentsThenCracksForOre()
    {
        Mission m = Mission.Make(new MissionOptions { Seed = 7, Tier = 1, Pilot = Pilot.Charge });
        ShapePowers p = ShapePowers.For(m);
        Assert.NotEmpty(p.Boulders);
        Boulder b = p.Boulders[0];
        int version = b.Version;
        double shards = m.Shards;
        for (int ram = 0; ram < 40 && !b.Cracked; ram++)
        {
            m.Craft.P = new Vec3d(b.X - (b.R + 1.2), b.Y, b.Z);
            m.Craft.V = new Vec3d(20, 0, 0);
            p.Step(m, null, 0.4);
        }

        Assert.True(b.Version > version, "the ore dents where it is rammed");
        Assert.True(b.Cracked, $"cracked after rams (pressed {b.Pressed:P0})");
        Assert.Equal(2, p.Ore);
        Assert.Equal(shards + 3, m.Shards);
    }

    [Fact]
    public void StoppingAtAWorkshopCrafts()
    {
        Mission m = Mission.Make(new MissionOptions { Seed = 7, Tier = 1, Pilot = Pilot.Charge });
        ShapePowers p = ShapePowers.For(m);
        Workshop w = p.Workshops.First(static w => w.Recipe == Recipe.Spring);
        p.Ore = 3;
        m.Craft.P = new Vec3d(w.X, m.Land.H(w.X, w.Z) + 1, w.Z);
        m.Craft.V = Vec3d.Zero;
        double hasteFor = p.HasteFor;
        for (int i = 0; i < 200 && p.Crafted.Count == 0; i++)
        {
            p.Step(m, null, Dt);
            m.Craft.V = Vec3d.Zero;
        }

        Assert.Equal(1, p.Crafted.GetValueOrDefault(Recipe.Spring.Name));
        Assert.Equal(0, p.Ore);
        Assert.Equal(hasteFor + 2, p.HasteFor);
    }

    [Fact]
    public void TheViewDrawsTheWorldAndAHud()
    {
        GameRuntime rt = Start();
        rt.Run(120);
        IGameView view = rt.View!;
        var f = new ViewFrame(1280, 720, 1 / 60.0, InputState.None);
        view.Draw(rt.World, f);
        Assert.True(f.Draws.Count > 20, $"{f.Draws.Count} draws");
        Assert.Single(f.AssetDraws); // the pilot, by GUID, with a stand-in
        Assert.Contains(f.Hud.Items, static i => i.Text?.Contains("POSTS", StringComparison.Ordinal) == true);
        Assert.NotNull(f.DayTime);
    }

    private static void Steps(Mission m, ShapePowers p, string? power, int n)
    {
        for (int i = 0; i < n; i++)
        {
            p.Step(m, i == 0 ? power : null, Dt);
            m.Land.Step(Dt);
        }
    }

    private static (double X, double Z) Ahead(Craft c, double d)
    {
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double h = System.Math.Sqrt((fwd.X * fwd.X) + (fwd.Z * fwd.Z));
        return (c.P.X + (fwd.X / h * d), c.P.Z + (fwd.Z / h * d));
    }

    private static double Flat(Vec3d a, Vec3d b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    private static OverlandSession Session(GameRuntime rt)
    {
        World w = rt.World;
        Entity e = w.Entities().First(e => w.Has<Overland>(e));
        return w.Get<Overland>(e).Live!;
    }

    private static GameRuntime Start(bool autopilot = false)
    {
        string text = File.ReadAllText(Path.Combine(Root(), "game", "scenes", "overland.kscene"));
        if (autopilot)
        {
            text = text.Replace("\"seed\": 7,", "\"autopilot\": true, \"seed\": 7,", StringComparison.Ordinal);
        }

        SceneDoc doc = KotoFiles.ReadScene(text);
        var world = new World();
        SceneLoader.Load(doc, static r => throw new FileNotFoundException(r.Path), world);
        return new GameRuntime(world, doc.Seed, new GameModule());
    }

    private static string Root()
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
