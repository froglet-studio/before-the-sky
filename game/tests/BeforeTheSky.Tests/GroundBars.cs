using System.Diagnostics;
using BeforeTheSky.Labs;
using BeforeTheSky.Play;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace BeforeTheSky.Tests;

/// <summary>The labs' timing bars run alone, after the others, so other bars don't share their cores.</summary>
[CollectionDefinition(nameof(LabBudget), DisableParallelization = true)]
public class LabBudget;

/// <summary>
/// The living land lab in Koto (game/scripts/Labs/GroundLab.cs, scene game/scenes/land.kscene): the browser lab's bars
/// (labs/living-land/checks/bars.js) on Koto's layered columns and water, held to the same floors.
/// </summary>
[Collection(nameof(LabBudget))]
public class GroundBars
{
    private const double Dt = GroundLab.Dt;

    private static double XAtG(double gEarth)
    {
        double a = Math.Log10(GroundField.Pole), b = Math.Log10(GroundField.Rim);
        return GroundField.From + ((Math.Log10(gEarth) - a) / (b - a) * (GroundField.To - GroundField.From));
    }

    private static void Run(GroundLab W, int steps, Func<int, GroundInput>? input = null)
    {
        for (int s = 0; s < steps; s++)
        {
            W.Step(input?.Invoke(s) ?? new GroundInput(), Dt);
        }
    }

    [Fact]
    public void SameCastsAndInputsGiveTheSameWorldAndTheLogAloneRebuildsTheLand()
    {
        static GroundLab Once()
        {
            GroundLab W = GroundLab.Make(3);
            for (int s = 0; s < 20 * 120; s++)
            {
                switch (s)
                {
                    case 100: W.Cast("ramp"); break;
                    case 700: W.Cast("trench"); break;
                    case 900: W.Cast("pour"); break;
                    case 1300: W.Cast("bore"); break;
                    case 1800: W.Cast("fill"); break;
                    default: break;
                }

                W.Step(new GroundInput { Throttle = 0.7, Steer = Math.Sin(s / 300.0) * 0.5 });
            }

            return W;
        }

        GroundLab a = Once(), b = Once();
        Assert.Equal(a.Hash(), b.Hash());
        Assert.Equal(5, a.Log.Count);
        Assert.Equal(a.Land.Hash(), GroundLab.Replay(3, a.Log, a.Steps).Hash());
    }

    [Fact]
    public void DigAndFillTwentyTimesAMinuteKeepsTheLedgerExactAndTheStepCheap()
    {
        GroundLab W = GroundLab.Make(1);
        double y0 = W.Ground(40, 99, 52);
        W.AddWater(40, 46, 120);
        double water = W.Water.Volume();
        var steps = new List<double>();
        for (int s = 0; s < 60 * 120; s++)
        {
            if (s % 180 == 0)
            {
                W.CastAt(s / 180 % 2 == 1 ? "fill" : "trench", 40, 52, 0, y0);
            }

            long t0 = Stopwatch.GetTimestamp();
            W.Step(new GroundInput { Throttle = 0.5, Steer = 0.35 });
            steps.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }

        Assert.True(Math.Abs(W.LedgerError()) < 1e-6, $"ledger off by {W.LedgerError()} m3");
        Assert.True(W.Hold >= -1e-9, $"hold {W.Hold}");
        Assert.InRange(W.Water.Volume() / water, 1 - 1e-9, 1 + 1e-9);
        // the browser lab's floor is 0.5 ms with a lake flowing; the fastest two seconds are timed, so a busy
        // machine running other suites at the same time does not fail the bar (every window holds a cast and
        // eight water steps, so the cheapest window is still a full workload)
        double mean = Enumerable.Range(0, (steps.Count - 120) / 240)
            .Min(w => steps.Skip(120 + w * 240).Take(240).Average());
        Assert.True(mean < 0.5, $"mean step over the fastest 2 s {mean:F3} ms");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.3)]
    public void ABoredTunnelCanBeDrivenThroughUnderTheRidge(double gEarth)
    {
        double x = XAtG(gEarth);
        GroundLab W = GroundLab.Make(1, foes: 0, start: (x, 72));
        Run(W, 120);
        Assert.True(W.Cast("bore"));
        Run(W, 240);
        double ridgeTop = W.Ground(x, 99, 96), maxY = -1;
        bool flipped = false;
        for (int s = 0; s < 14 * 120 && W.Craft.P.Z < 118; s++)
        {
            double yaw = W.Craft.YawOf();
            double steer = Math.Clamp(((W.Craft.P.X - x) * 0.25) + (yaw * 2.5), -1, 1);
            W.Step(new GroundInput { Throttle = 0.55, Steer = steer });
            if (W.Craft.P.Z is > 88 and < 104)
            {
                maxY = Math.Max(maxY, W.Craft.P.Y);
            }

            flipped |= W.Craft.Flipped;
        }

        Assert.True(W.Craft.P.Z >= 116 && !flipped && maxY < ridgeTop - 3, $"z {W.Craft.P.Z:F1}, highest {maxY:F1} m under a {ridgeTop:F1} m ridge, flipped {flipped}");
    }

    [Fact]
    public void ThreeStackedTunnelsInOneColumn()
    {
        GroundLab W = GroundLab.Make(1, foes: 0);
        double y = W.Ground(30.5, 99, 72);
        foreach (double dy in (ReadOnlySpan<double>)[0.3, 3.8, 7.3])
        {
            W.CastAt("bore", 30.5, 72, 0, y + dy, h: 2.8);
        }

        Run(W, 240);
        Assert.True(W.Land.VoidCount(30, 96) >= 3, $"{W.Land.VoidCount(30, 96)} voids");
    }

    [Fact]
    public void TheRampThrowsTheCraftWhichLandsOnItsWheelsAndItsTroughsPayForIt()
    {
        double x = XAtG(1);
        GroundLab W = GroundLab.Make(1, foes: 0, start: (x, 78), yaw: Math.PI);
        Run(W, (int)(120 * 2.2), _ => new GroundInput { Throttle = 1 });
        Assert.True(W.Cast("ramp"));
        double air = 0, up = -1;
        bool flipped = false;
        for (int s = 0; s < 120 * 14; s++)
        {
            W.Step(new GroundInput { Throttle = 0.3 });
            air = Math.Max(air, W.Craft.Air);
            flipped |= W.Craft.Flipped;
            if (W.Craft.Air == 0 && air > 0.3)
            {
                Run(W, 120);
                up = W.Craft.Q.Rotate(Vec3d.Up).Y;
                break;
            }
        }

        Assert.True(air >= 0.6, $"{air:F2} s in the air");
        Assert.True(!flipped && up > 0.8, $"up {up:F2}, flipped {flipped}");
        Assert.True(Math.Abs(W.LedgerError()) < 1e-6, $"ledger off by {W.LedgerError()} m3");
    }

    [Fact]
    public void NothingLeavesTheArenaOrSinksIntoTheLandAtATenthOfG()
    {
        double x = XAtG(0.1);
        GroundLab W = GroundLab.Make(1, start: (x, 64), yaw: Math.PI / 2);
        int outside = 0, under = 0;
        const double lo = GroundLab.Edge - 0.01, hi = GroundLab.N - 1 - GroundLab.Edge + 0.01;
        for (int s = 0; s < 120 * 40; s++)
        {
            if (s % 600 == 300)
            {
                W.Cast("ramp");
            }

            W.Step(new GroundInput { Throttle = 1, Steer = Math.Sin(s / 500.0) * 0.4, Hop = s % 240 == 0 });
            foreach (Vec3d p in W.Foes.Select(static f => f.P).Append(W.Craft.P))
            {
                if (p.X < lo || p.X > hi || p.Z < lo || p.Z > hi)
                {
                    outside++;
                }
            }

            Vec3d c = W.Craft.P;
            if (c.Y < W.Ground(c.X, c.Y + 1, c.Z) - 1.5)
            {
                under++;
            }
        }

        Assert.Equal(0, outside);
        Assert.Equal(0, under);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1)]
    [InlineData(0.1)]
    public void TheCraftFallsAsTheFieldSays(double gEarth)
    {
        double x = XAtG(gEarth);
        GroundLab W = GroundLab.Make(1, foes: 0, start: (x, 64));
        W.Craft.P = W.Craft.P with { Y = 50 };
        double g = GroundField.GAt(x);
        int n = (int)Math.Round(Math.Min(1, 10 / g) / Dt);
        Run(W, n);
        double drop = 50 - W.Craft.P.Y, want = 0.5 * g * Math.Pow(n * Dt, 2);
        Assert.True(Math.Abs(drop - want) / want < 0.01, $"fell {drop:F3} m, g t^2/2 is {want:F3} m");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1)]
    [InlineData(0.1)]
    public void AFoeHopsAsHighAsTheFieldSays(double gEarth)
    {
        double x = XAtG(gEarth);
        GroundLab W = GroundLab.Make(1, foes: 1, start: (x, 64));
        GroundFoe f = W.Foes[0];
        f.P = new Vec3d(x, W.Ground(x, 99, 50) + GroundLab.FoeR, 50);
        f.HopT = 0;
        W.Craft.P = new Vec3d(x, 40, 50);
        double apex = 0;
        for (int s = 0; s < 120 * 12 && apex == 0; s++)
        {
            W.Step(new GroundInput());
            if (f.V.Y < 0 && f.Apex > f.Y0)
            {
                apex = f.Apex - f.Y0;
            }
        }

        double want = GroundLab.FoeHop * GroundLab.FoeHop / (2 * GroundField.GAt(x));
        Assert.True(Math.Abs(apex - want) / want < 0.02, $"hopped {apex:F3} m, v^2/2g is {want:F3} m");
    }

    [Fact]
    public void PouredWaterIsNeverMadeOrLost()
    {
        GroundLab W = GroundLab.Make(1, foes: 0);
        W.CastAt("pour", 64, 40, 0, 0);
        Run(W, 120 * 3);
        double v = W.Water.Volume();
        Assert.InRange(v, Math.Abs(W.Poured) - 1e-6, Math.Abs(W.Poured) + 1e-6);
        Assert.InRange(W.Poured, 59.999, 60.001);
        W.CastAt("trench", 64, 34, 0, W.Ground(64, 99, 34));
        Run(W, 120 * 20);
        Assert.InRange(W.Water.Volume() / v, 1 - 1e-9, 1 + 1e-9);
    }

    [Fact]
    public void TheSceneOpensAndThePadDigsRaisesAndMovesThroughTheField()
    {
        GameRuntime rt = Start();
        Hold(rt, 120, ("drive", 1));
        Press(rt, "upheaval");
        Hold(rt, 120, ("drive", 1));
        Press(rt, "fold");
        Hold(rt, 120);
        GroundSession s = Session(rt);
        Assert.Equal(2, s.Lab.Log.Count);
        Assert.True(Math.Abs(s.Lab.LedgerError()) < 1e-6);
        double x0 = s.Lab.Craft.P.X;
        Press(rt, "time");
        Assert.InRange(s.Lab.Craft.P.X - x0, 15, 17);

        var frame = new ViewFrame(1280, 720, 1 / 60.0, InputState.None);
        new PlayView().Draw(rt.World, frame);
        Assert.NotEmpty(frame.Draws);
        Assert.Contains(frame.Hud.Items, static i => i.Text?.Contains("LIVING LAND", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void TheSceneReplaysToTheSameState()
    {
        static string Play()
        {
            GameRuntime rt = Start();
            Hold(rt, 120, ("drive", 1));
            Press(rt, "arc");
            Hold(rt, 240, ("drive", 0.6f));
            Press(rt, "boost");
            Hold(rt, 120);
            return rt.Hash();
        }

        Assert.Equal(Play(), Play());
    }

    private static GroundSession Session(GameRuntime rt)
    {
        World w = rt.World;
        Entity e = w.Entities().First(e => w.Has<Ground>(e));
        return w.Get<Ground>(e).Live!;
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

    private static GameRuntime Start()
    {
        string text = File.ReadAllText(Path.Combine(Root(), "game", "scenes", "land.kscene"));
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
