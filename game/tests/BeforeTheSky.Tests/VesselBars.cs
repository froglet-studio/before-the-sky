using System.Diagnostics;
using BeforeTheSky.Labs;
using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace BeforeTheSky.Tests;

/// <summary>
/// The vessel kits lab in Koto (game/scripts/Labs, scene game/scenes/vessels.kscene): the browser lab's bars
/// (labs/vessel-kits/checks/bars.js), held to the same floors, so the port plays as the lab did.
/// </summary>
[Collection(nameof(LabBudget))]
public class VesselBars
{
    private static readonly char[] Els = KitRules.Order;
    private const double Dt = KitLab.Dt;

    private static void Run(KitLab L, double secs, Func<int, KitInput>? input = null, Action<int>? each = null)
    {
        int n = (int)System.Math.Round(secs / Dt);
        for (int i = 0; i < n; i++)
        {
            L.Step(input?.Invoke(i) ?? new KitInput(), Dt);
            each?.Invoke(i);
        }
    }

    private static KitInput Throttle(double t) => new() { Throttle = t };

    /// <summary>A lab on flat land at height 20, the vessel at (256, z) facing +z, settled; no rigs, no spires.</summary>
    private static KitLab Proving(string vessel, double z, double deg = 0, double mound = 0)
    {
        Land land = Land.Flat(20, deg);
        if (mound > 0)
        {
            // a hill ahead, part of the land as it began (so cutting it counts as removing)
            var op = new LandCast { Kind = ShapeKind.Bump, X = 256, Z = z + mound, R = 7, H = 7 };
            for (int k = 0; k < land.Hts.Length; k++)
            {
                land.Hts[k] += (float)Land.Shape(op, k % Land.N * Land.Cell, k / Land.N * Land.Cell);
            }

            land.Base = (float[])land.Hts.Clone();
        }

        KitLab L = KitLab.Make(1, vessel, land, (256, z, 0), rigs: false, spires: false);
        Run(L, 1);
        return L;
    }

    [Fact]
    public void TheSameSeedAndInputsGiveTheSameLab()
    {
        static string Go()
        {
            KitLab L = KitLab.Make(3, "hauler");
            string?[] acts = ["M", "C", "S", "T", "swap"];
            Run(L, 30, i => new KitInput { Throttle = 1, Steer = System.Math.Sin(i * 0.004), Handbrake = i % 900 < 30, Act = i % 150 == 0 ? acts[i / 150 % acts.Length] : null });
            return L.Hash();
        }

        Assert.Equal(Go(), Go());
    }

    [Fact]
    public void ALabStepLeavesMostOfTheBudgetForTheWorld()
    {
        double worst = 0;
        foreach (VesselDef v in KitRules.Vessels)
        {
            KitLab L = KitLab.Make(4, v.Id);
            L.Free = true;
            Run(L, 2);
            int n = (int)(60 / Dt);
            var sw = Stopwatch.StartNew();
            Run(L, 60, i => new KitInput { Throttle = 1, Steer = System.Math.Sin(i * 0.003), Act = i % 120 == 0 ? Els[i / 120 % 4].ToString() : null });
            worst = System.Math.Max(worst, sw.Elapsed.TotalMilliseconds / n);
        }

        // the browser lab's floor is 0.15 ms; CI machines are slower and shared, so this bar allows the prototype's whole step
        Assert.True(worst < 0.5, $"mean lab step {worst:F3} ms");
    }

    [Fact]
    public void TheVesselsDifferAndNoAbilityIsShared()
    {
        var top = new Dictionary<string, double>();
        foreach (VesselDef v in KitRules.Vessels)
        {
            KitLab L = Proving(v.Id, 60);
            Run(L, 25, _ => Throttle(1));
            top[v.Id] = L.Craft.V.Length;
        }

        Assert.True(CraftSpec.Of("hauler").Mass / CraftSpec.Of("skimmer").Mass >= 2);
        double diff = System.Math.Abs(top["hauler"] - top["racer"]) / System.Math.Max(top["hauler"], top["racer"]);
        Assert.True(diff >= 0.1, $"top speeds {top["hauler"]:F1} and {top["racer"]:F1} m/s");
        string[] ids = [.. KitRules.Vessels.SelectMany(static v => Els.Select(e => v.Kit[e].Id))];
        Assert.Equal(16, ids.Distinct().Count());
    }

    [Theory]
    [InlineData("hauler")]
    [InlineData("racer")]
    [InlineData("strider")]
    [InlineData("runner")]
    public void EachSlotDoesItsElementsJobAndOnlyIt(string vessel)
    {
        var fx = new Dictionary<char, (double Added, double Removed, double Dmg, double Moved)>();
        foreach (char el in Els)
        {
            // a hill 24 m ahead for Space to bite, a still rig 16 m ahead for Charge, flat ground otherwise
            KitLab L = Proving(vessel, 120, mound: 24);
            KitRig rig = L.Rig(256, 136);
            (double a0, double r0) = L.Volume();
            Vec3d p0 = L.Craft.P;
            L.Cast(el);
            Run(L, 1.5);
            (double a1, double r1) = L.Volume();
            fx[el] = (a1 - a0, r1 - r0, KitRules.RigHp - rig.Hp, System.Math.Sqrt(System.Math.Pow(L.Craft.P.X - p0.X, 2) + System.Math.Pow(L.Craft.P.Z - p0.Z, 2)));
        }

        Assert.True(fx['M'].Added >= 100, $"Mass adds {fx['M'].Added:F0} m3");
        Assert.True(fx['S'].Removed >= 100, $"Space removes {fx['S'].Removed:F0} m3");
        Assert.True(fx['C'].Dmg >= 4, $"Charge does {fx['C'].Dmg} to a rig 16 m ahead");
        foreach (char el in Els)
        {
            Assert.True(el == 'M' == (fx[el].Added > 1), $"{el} adds {fx[el].Added:F0} m3");
            Assert.True(el == 'S' == (fx[el].Removed > 1), $"{el} removes {fx[el].Removed:F0} m3");
            Assert.True(el == 'C' == (fx[el].Dmg > 0), $"{el} does {fx[el].Dmg}");
        }

        Assert.True(fx['M'].Moved < 0.5 && fx['C'].Moved < 0.5, $"Mass moved the vessel {fx['M'].Moved:F2} m, Charge {fx['C'].Moved:F2} m");
    }

    [Fact]
    public void TheClampClimbsA48DegreeSlopeTheHaulerCannotOtherwise()
    {
        static double Climb(bool clamp)
        {
            Land land = Land.Flat(20, 48);
            KitLab L = KitLab.Make(1, "hauler", land, (256, 230, 0), rigs: false, spires: false);
            double a = -48 * System.Math.PI / 180;
            L.Craft.Q = new Quatd(System.Math.Sin(a / 2), 0, 0, System.Math.Cos(a / 2));
            L.Craft.P = L.Craft.P with { Y = land.H(256, 230) + 1.2 };
            if (clamp)
            {
                L.Cast('T');
            }

            double y0 = L.Craft.P.Y;
            Run(L, 3, _ => Throttle(1));
            return L.Craft.P.Y - y0;
        }

        double without = Climb(false), with = Climb(true);
        Assert.True(without < 0, $"without the Clamp it climbs {without:F2} m");
        Assert.True(with >= 8, $"with the Clamp it climbs {with:F2} m");
    }

    [Fact]
    public void TheSurgeCoversAtLeast1Point8TimesTheGround()
    {
        static double Go(bool surge)
        {
            KitLab L = Proving("racer", 100);
            L.Craft.V = new Vec3d(0, 0, 20);
            Run(L, 0.25, _ => Throttle(1));
            double z0 = L.Craft.P.Z;
            if (surge)
            {
                L.Cast('T');
            }

            Run(L, 1.5, _ => Throttle(1));
            return L.Craft.P.Z - z0;
        }

        double ratio = Go(true) / Go(false);
        Assert.True(ratio >= 1.8, $"{ratio:F2}x");
    }

    [Theory]
    [InlineData("hauler")]
    [InlineData("racer")]
    public void SpaceCutsWhatMassBuilt(string vessel)
    {
        KitLab L = Proving(vessel, 120);
        L.Cast('M');
        Run(L, 1);
        double built = L.Volume().Added;
        L.Cast('S');
        Run(L, 1);
        double left = L.Volume().Added;
        Assert.True(left / built <= 0.1, $"{left / built:P1} left of {built:F0} m3");
    }

    [Fact]
    public void TheKickerLaunchesAndTheCausewayCarriesTheHaulerUp()
    {
        KitLab L = Proving("racer", 100);
        L.Craft.V = new Vec3d(0, 0, 25);
        Run(L, 0.25, _ => Throttle(1));
        L.Cast('M');
        double air = 0;
        Run(L, 5, _ => Throttle(1), _ => air = System.Math.Max(air, L.Craft.Air));
        Assert.True(air >= 1, $"{air:F2} s in the air");

        KitLab H = Proving("hauler", 100);
        H.Cast('M');
        Run(H, 0.6);
        double up = 0;
        Craft c = H.Craft;
        Run(H, 6, _ => Throttle(0.7), _ => up = System.Math.Max(up, Array.TrueForAll(c.Wheels, static w => w.Contact) ? H.Land.H(c.P.X, c.P.Z) - 20 : 0));
        Assert.True(up >= 2, $"up the Causeway {up:F2} m");
    }

    [Fact]
    public void EveryCastSpendsACrystalAndAnEmptyTankRefuses()
    {
        KitLab L = KitLab.Make(2, "racer", rigs: false);
        Run(L, 0.5);
        foreach (char el in Els)
        {
            for (int n = 0; n < KitRules.Tank + 1; n++)
            {
                L.Cast(el);
                Run(L, KitRules.Gap + 0.05);
            }
        }

        Assert.All(L.Tanks, static t => Assert.Equal(0, t));
        Assert.All(L.Ledger.Casts, static c => Assert.Equal(KitRules.TankStart, c));
        Assert.Equal(4, L.Ledger.Refused);
        double v0 = L.Volume().Added;
        L.Cast('M');
        Run(L, 1);
        Assert.Equal(v0, L.Volume().Added);

        // drive to a spire: it gives one crystal of its element, then regrows
        KitSpire s = L.Spires[0];
        L.Craft.P = new Vec3d(s.X, L.Land.H(s.X, s.Z) + 1.3, s.Z);
        L.Craft.V = Vec3d.Zero;
        Run(L, 0.2);
        int e = Array.IndexOf(Els, s.El);
        Assert.Equal(1, L.Tanks[e]);
        Assert.False(s.Ready);
        Run(L, KitRules.Regrow + 0.5);
        Assert.True(L.Tanks[e] == 2 || s.Ready);
    }

    [Fact]
    public void AKitFollowsItsVesselAcrossSwaps()
    {
        KitLab L = KitLab.Make(2, "hauler", rigs: false, spires: false);
        L.Free = true;
        Run(L, 0.5);
        var ids = new List<string>();
        for (int n = 0; n < 8; n++)
        {
            L.Cast('M');
            ids.Add(L.Events.Last(static e => e.Kind == "cast").Text!);
            L.Step(new KitInput { Act = "swap" });
            Run(L, 0.5);
        }

        Assert.Equal("causeway,kicker,walls,pillar,causeway,kicker,walls,pillar", string.Join(',', ids));
    }

    [Theory]
    [InlineData("hauler")]
    [InlineData("racer")]
    [InlineData("strider")]
    [InlineData("runner")]
    public void AVesselOnItsRoofRightsItself(string vessel)
    {
        KitLab L = Proving(vessel, 120);
        L.Craft.Q = new Quatd(0, 0, 1, 0);
        L.Craft.P = L.Craft.P with { Y = 22.5 };
        double? t = null;
        Run(L, 6, null, i => t ??= L.Craft.Flipped ? null : i * Dt);
        Assert.True(t is <= 3, $"back on its wheels after {t} s");

        KitLab R = Proving(vessel, 120);
        R.Craft.Q = new Quatd(0, 0, 1, 0);
        R.Craft.P = R.Craft.P with { Y = 22.5 };
        Run(R, 0.5);
        R.Step(new KitInput { Act = "right" });
        Run(R, 0.5);
        Assert.False(R.Craft.Flipped);
    }

    [Fact]
    public void EveryAbilityLeavesItsOwnElementInTheLandAndOnlyIt()
    {
        var bad = new List<string>();
        foreach (VesselDef v in KitRules.Vessels)
        {
            foreach (char el in Els)
            {
                KitLab L = Proving(v.Id, 120, mound: 24);
                L.Rig(256, 136);
                L.Cast(el);
                Run(L, 0.6, i => Throttle(el == 'T' && i < 60 ? 1 : 0));
                double[] t = L.Ether.Total();
                int e = Array.IndexOf(Els, el);
                if (!(t[e] > 1) || Enumerable.Range(0, 4).Any(o => o != e && t[o] > 0.01))
                {
                    bad.Add($"{v.Id} {el} [{string.Join(", ", t.Select(static x => x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}]");
                }
            }
        }

        Assert.True(bad.Count == 0, string.Join(" / ", bad));
    }

    [Fact]
    public void AFieldFadesExactlyAndTimeHoldsTheOthers()
    {
        KitLab L = Proving("hauler", 120);
        List<int> a = L.Ether.Disc(Land.Cell, 256, 160, 6), b = L.Ether.Disc(Land.Cell, 256, 200, 6);
        L.Pour('C', a, 1);
        L.Pour('T', b, 1);
        L.Pour('C', b, 1);
        Run(L, KitRules.Life('C'));
        double fade = L.Ether.C[a[0]] * System.Math.E;
        Assert.InRange(fade, 0.95, 1.05);
        Assert.True(L.Ether.C[b[0]] / L.Ether.C[a[0]] >= 1.6);
    }

    [Fact]
    public void ThinnedSpaceTakesExactlyItsShareOfTheWeight()
    {
        KitLab L = Proving("racer", 120);
        L.Pour('S', L.Ether.Disc(Land.Cell, 256, 120, 8), 1);
        L.Craft.P = L.Craft.P with { Y = 23.5 };
        L.Craft.V = Vec3d.Zero;
        Run(L, 0.2);
        double g = -L.Craft.V.Y / 0.2;
        Assert.InRange(g / (Craft.G * (1 - KitRules.SpaceLift)), 0.98, 1.02);
    }

    [Fact]
    public void SlowedTimeSlowsRigsAndChargedGroundShocksThem()
    {
        KitLab R = KitLab.Make(2, "hauler", spires: false);
        KitRig r0 = R.Rigs[0], r1 = R.Rigs[1];
        Run(R, 0.1);
        double a0 = r0.Ang;
        Run(R, 1, null, i =>
        {
            if (i % 6 == 0)
            {
                R.Pour('T', R.Ether.Disc(Land.Cell, r0.X, r0.Z, 6), 1);
                R.Pour('C', R.Ether.Disc(Land.Cell, r1.X, r1.Z, 6), 1);
            }
        });
        Assert.True(System.Math.Abs(r0.Ang - a0) / System.Math.Abs(r0.W) <= 0.4);
        Assert.True(R.Ledger.Dmg >= 2, $"{R.Ledger.Dmg} damage");
    }

    [Fact]
    public void ReactionsConvertBlastAndLens()
    {
        KitLab L = Proving("hauler", 120);
        List<int> cells = L.Ether.Disc(Land.Cell, 256, 160, 6);
        L.Pour('M', cells, 0.6);
        double before = L.Ether.Total()[1] + (cells.Count * 0.4);
        L.Pour('C', cells, 0.4);
        double[] t = L.Ether.Total();
        Assert.InRange((t[0] + t[1]) / before, 0.999, 1.001);
        Assert.Equal(1, L.Ledger.Reactions["C>M"]);

        KitLab H = Proving("hauler", 120);
        H.Pour('M', H.Ether.Disc(Land.Cell, 256, 160, 6), 1);
        H.Pour('S', H.Ether.Disc(Land.Cell, 256, 160, 6), 1);
        t = H.Ether.Total();
        Assert.True(t[2] > t[1]);

        foreach ((string key, char el, double sign) in (ReadOnlySpan<(string, char, double)>)[("M>C", 'M', 1), ("S>C", 'S', -1)])
        {
            KitLab B = Proving("hauler", 120);
            KitRig r = B.Rig(266, 160);
            B.Pour('C', B.Ether.Disc(Land.Cell, 256, 160, 5), 1);
            B.Pour(el, B.Ether.Disc(Land.Cell, 256, 160, 5), 1);
            Assert.Equal(0, B.Ether.Total()[0]);
            Assert.Equal(KitRules.RigHp - KitRules.Reactions[key].BurstDmg, r.Hp);
            Assert.Equal(sign, System.Math.Sign(r.Vx));
        }

        KitLab A = Proving("hauler", 120);
        KitRig far = A.Rig(300, 200);
        A.Pour('S', A.Ether.Disc(Land.Cell, 300, 200, 5), 1);
        A.Pour('S', A.Ether.Disc(Land.Cell, 256, 160, 5), 1);
        A.Pour('C', A.Ether.Disc(Land.Cell, 256, 160, 5), 1);
        Assert.Equal(KitRules.RigHp - KitRules.Reactions["C>S"].LensDmg, far.Hp);
    }

    [Fact]
    public void GroundHoldingMassAndSpaceSpringsTheVesselUp()
    {
        KitLab L = Proving("hauler", 100);
        L.Pour('M', L.Ether.Disc(Land.Cell, 256, 112, 4), 1);
        L.Pour('S', L.Ether.Disc(Land.Cell, 256, 112, 4), 1);
        L.Pour('M', L.Ether.Disc(Land.Cell, 256, 112, 4), 1);
        L.Craft.V = new Vec3d(0, 0, 8);
        double vy = 0;
        Run(L, 3, _ => Throttle(0.5), _ => vy = System.Math.Max(vy, L.Craft.V.Y));
        Assert.True(vy >= 8, $"{vy:F1} m/s up");
    }

    [Theory]
    [InlineData("hauler", "MC", "C>M")]
    [InlineData("racer", "MS", "S>M")]
    [InlineData("strider", "CM", "M>C")]
    [InlineData("runner", "MS", "S>M")]
    public void EachVesselSetsOffAReactionWithItsOwnKit(string vessel, string casts, string key)
    {
        KitLab L = Proving(vessel, 120);
        L.Free = true;
        foreach (char el in casts)
        {
            L.Cast(el);
            Run(L, 0.8);
        }

        Assert.True(L.Ledger.Reactions.GetValueOrDefault(key) >= 1, string.Join(", ", L.Ledger.Reactions.Keys));
    }

    [Fact]
    public void TheSceneOpensAndThePadCastsAndSwaps()
    {
        GameRuntime rt = Start();
        Hold(rt, 120, ("drive", 1));
        Press(rt, "upheaval");
        Hold(rt, 60, ("drive", 1));
        Press(rt, "arc");
        Hold(rt, 30);
        Press(rt, "hop");
        Hold(rt, 30);
        VesselsSession s = Session(rt);
        Assert.Equal("racer", s.Lab.Vessel.Id);
        Assert.True(s.Lab.Ledger.Casts[1] == 1 && s.Lab.Ledger.Casts[0] == 1, string.Join(',', s.Lab.Ledger.Casts));
        Assert.True(s.Lab.Ledger.Added > 50);

        // and the view draws it, with no console of its own to fail
        var frame = new ViewFrame(1280, 720, 1 / 60.0, InputState.None);
        new PlayView().Draw(rt.World, frame);
        Assert.NotEmpty(frame.Draws);
        Assert.Contains(frame.Hud.Items, static i => i.Text?.Contains("RACER", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void TheSceneReplaysToTheSameState()
    {
        static string Play()
        {
            GameRuntime rt = Start();
            Hold(rt, 120, ("drive", 1));
            Press(rt, "fold");
            Hold(rt, 120, ("drive", 1), ("steer", 0.4f));
            Press(rt, "still");
            Hold(rt, 120, ("drive", 1));
            return rt.Hash();
        }

        Assert.Equal(Play(), Play());
    }

    private static VesselsSession Session(GameRuntime rt)
    {
        World w = rt.World;
        Entity e = w.Entities().First(e => w.Has<Vessels>(e));
        return w.Get<Vessels>(e).Live!;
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
        string text = File.ReadAllText(Path.Combine(Root(), "game", "scenes", "vessels.kscene"));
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
