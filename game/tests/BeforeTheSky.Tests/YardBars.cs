using BeforeTheSky.Play;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace BeforeTheSky.Tests;

/// <summary>
/// The contraptions yard (game/scenes/yard.kscene): four lamps the player aims, and set pieces that show what a line
/// does to weight, size, clocks and charge, and how steel and glass fail. Each bar plays it with a pad's input.
/// </summary>
public class YardBars
{
    [Fact]
    public void TheYardReplaysToTheSameStateUnderTheSameInput()
    {
        static string Play()
        {
            GameRuntime rt = Start();
            Hold(rt, 120, ("brake", 1));
            Press(rt, "hop");
            Press(rt, "arc");
            Press(rt, "upheaval");
            Hold(rt, 240);
            return rt.Hash();
        }

        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void SqueezingTheWeightLampAndOpeningItsLineMakesTheBoulderLightSoAShoveSendsItFurther()
    {
        // the same shove on the boulder at its own weight, and under the light line
        GameRuntime plain = Start();
        Hold(plain, 300);
        Press(plain, "arc");
        Hold(plain, 240);
        YardSession a = Session(plain);
        Assert.InRange(a.Boulder!.Mass, 499, 501);

        GameRuntime light = Start();
        Hold(light, 120, ("brake", 1));
        Press(light, "hop");
        Press(light, "boost");
        Hold(light, 180);
        YardSession b = Session(light);
        Assert.InRange(b.Held.Strain, -1, -0.99);
        Assert.True(b.Boulder!.Mass < 50, $"under the channel the boulder weighs {b.Boulder.Mass:F0} kg");
        Press(light, "arc");
        Hold(light, 240);

        double far = -a.Boulder.Position.Z, further = -b.Boulder.Position.Z;
        Assert.True(far > 0.2, $"at its own weight the shove rolls it {far:F2} m");
        Assert.True(further > 4 * far, $"made light it rolls {further:F2} m, against {far:F2} m");
    }

    [Fact]
    public void TheSizeLampGrowsTheFeltBlockUntilTheGlassPostsSnap()
    {
        GameRuntime rt = Start();
        YardSession s = Session(rt);
        int joints = s.W.Joints.Count;
        Press(rt, "time");
        Assert.Equal("Size lamp", s.Held.Name);
        Hold(rt, 120, ("drive", 1));
        Press(rt, "hop");
        Hold(rt, 360);
        Assert.True(s.Block!.SizeScale > 1.3, $"the block grew to x{s.Block.SizeScale:F2}");
        Assert.Equal(joints - 2, s.W.Joints.Count);
    }

    [Fact]
    public void TheClockLampSlowsTheBobAndLettingTheClampRestGivesItItsClockBack()
    {
        GameRuntime rt = Start();
        YardSession s = Session(rt);
        Press(rt, "time");
        Press(rt, "time");
        Hold(rt, 120, ("brake", 1));
        Press(rt, "hop");
        Hold(rt, 240);
        Assert.InRange(s.Bob!.ClockRate, 0.5, 0.75);

        Press(rt, "fold");
        Hold(rt, 240);
        Assert.Equal(1, s.Bob.ClockRate, 3);
    }

    [Fact]
    public void TheChargeLampFloatsTheCrateOverThePlateAndItComesDownWhenTheLineShuts()
    {
        GameRuntime rt = Start();
        YardSession s = Session(rt);
        Press(rt, "space");
        Assert.Equal("Charge lamp", s.Held.Name);
        Hold(rt, 120, ("drive", 1));
        Press(rt, "hop");
        Hold(rt, 900);
        Assert.True(s.Floater!.Charge > 5e-5, "the line charged the crate");
        Assert.InRange(s.Floater.Position.Y, 0.5, 1.4);

        Press(rt, "hop");
        Hold(rt, 480);
        Assert.InRange(s.Floater.Position.Y, 0.2, 0.3);
    }

    [Fact]
    public void AWoodenCrateLeavesTheSteelShelfStraightASteelOneBendsItForGoodAndGlassSnaps()
    {
        GameRuntime rt = Start();
        YardSession s = Session(rt);
        Press(rt, "upheaval");
        Hold(rt, 360);
        Assert.True(s.SteelShelf!.Bend < 0.02, $"under the wooden crate the steel bent {s.SteelShelf.Bend:F3} rad");

        Press(rt, "upheaval");
        Hold(rt, 480);
        Assert.Equal(4, s.SteelShelf.Intact);
        Assert.True(s.SteelShelf.Bend > 0.3, $"under the steel crate it kept {s.SteelShelf.Bend:F2} rad");
        Assert.Contains("bent", s.Note, StringComparison.Ordinal);

        Assert.Equal(4, s.GlassShelf!.Intact);
        Press(rt, "overdrive");
        Hold(rt, 360);
        Assert.True(s.GlassShelf.Intact < 4, "the glass shelf snapped");
        Assert.Equal(0, s.GlassShelf.Bend);
    }

    [Fact]
    public void TheViewDrawsTheYardALineALabelAndTheLampInHand()
    {
        GameRuntime rt = Start();
        Hold(rt, 120, ("brake", 1));
        Press(rt, "hop");
        Hold(rt, 240);
        IGameView view = rt.View!;
        var f = new ViewFrame(1280, 720, 1 / 60.0, InputState.None);
        view.Draw(rt.World, f);
        Assert.True(f.Draws.Count > 30, $"{f.Draws.Count} draws");
        Assert.Contains(f.Hud.Items, static i => i.Text == "WEIGHT LAMP");
        Assert.Contains(f.Hud.Items, static i => i.Text?.EndsWith(" kg", StringComparison.Ordinal) == true);
        Assert.Contains(f.Hud.Items, static i => i.Text == "squeezed: makes things light");
    }

    private static void Hold(GameRuntime rt, int ticks, params (string Action, float Value)[] held)
    {
        var values = new SortedDictionary<string, float>();
        foreach ((string action, float value) in held)
        {
            values[action] = value;
        }

        rt.Input = new InputState(values, []);
        rt.Run(ticks);
        rt.Input = InputState.None;
    }

    private static void Press(GameRuntime rt, string action)
    {
        rt.Input = new InputState([], [action]);
        rt.Step();
        rt.Input = InputState.None;
    }

    private static YardSession Session(GameRuntime rt)
    {
        World w = rt.World;
        Entity e = w.Entities().First(e => w.Has<Yard>(e));
        if (w.Get<Yard>(e).Live is null)
        {
            rt.Step();
        }

        return w.Get<Yard>(e).Live!;
    }

    private static GameRuntime Start()
    {
        string text = File.ReadAllText(Path.Combine(Root(), "game", "scenes", "yard.kscene"));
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
