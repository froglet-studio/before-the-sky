using System.Text;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Sim;
using static Koto.Math.KMath;

namespace BeforeTheSky.Tests;

/// <summary>
/// The prototype's 22 physics bars (checks/physics.check.js), in C#: each measured against what the textbook says
/// it should be, with the same floors.
/// </summary>
public class PhysicsBars
{
    private const double Dt = 1.0 / 120;

    public static TheoryData<string> Vehicles => new(CraftSpec.Keys);

    private static void Run(Craft c, Land land, CraftInput input, double secs, Action<int>? each = null)
    {
        for (int i = 0; i < Round(secs / Dt); i++)
        {
            c.Step(land, input, Dt);
            each?.Invoke(i);
        }
    }

    [Fact]
    public void FreeFallErrorUnderOnePercent()
    {
        Land land = Land.Flat(-1000);
        Craft c = Craft.Make(new CraftSpec(), new Vec3d(256, 100, 256), 0);
        Run(c, land, new CraftInput(), 1);
        double err = Abs(100 - c.P.Y - (0.5 * Craft.G)) / (0.5 * Craft.G);
        Assert.True(err * 100 <= 1, $"free fall error {err * 100:F4}%");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void RestSagErrorUnderThreePercent(string vehicle)
    {
        Land land = Land.Flat(0);
        Craft c = Craft.Make(CraftSpec.Of(vehicle), new Vec3d(256, 1.0, 256), 0);
        Run(c, land, new CraftInput(), 6);
        CraftSpec s = c.Spec;
        double want = s.Mass * Craft.G / (4 * s.K);
        double got = c.Wheels.Sum(static w => w.Comp) / 4;
        double err = Abs(got - want) / want * 100;
        Assert.True(err <= 3, $"{vehicle} rest sag error {err:F4}%");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void TopSpeedErrorUnderFivePercent(string vehicle)
    {
        Land land = Land.Flat(0);
        Craft c = Craft.Make(CraftSpec.Of(vehicle), new Vec3d(256, 1.0, 20), 0);
        Run(c, land, new CraftInput { Throttle = 1 }, 1);
        Run(c, land, new CraftInput { Throttle = 1 }, 40);
        CraftSpec s = c.Spec;
        double a = 1, b = 200;
        for (int i = 0; i < 60; i++)
        {
            double m = (a + b) / 2;
            if (s.Power / m > (s.Cd * m * m) + (s.Crr * s.Mass * Craft.G))
            {
                a = m;
            }
            else
            {
                b = m;
            }
        }

        double got = c.V.Length;
        double err = Abs(got - a) / a * 100;
        Assert.True(err <= 5, $"{vehicle} top speed {got:F2} m/s, want {a:F2} ({err:F4}%)");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void BrakeHoldsOnFifteenDegrees(string vehicle)
    {
        Land land = Land.Flat(0, 15);
        Craft c = Craft.Make(CraftSpec.Of(vehicle), new Vec3d(256, 2.5, 256), 0);
        Run(c, land, new CraftInput(), 2);
        Vec3d p0 = c.P;
        Run(c, land, new CraftInput(), 10);
        double slide = Hypot(c.P.X - p0.X, c.P.Z - p0.Z);
        Assert.True(slide <= 0.25, $"{vehicle} brake hold slide {slide:F4} m");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void NoFreeEnergy(string vehicle)
    {
        Land land = Land.Flat(0);
        Craft c = Craft.Make(CraftSpec.Of(vehicle), new Vec3d(256, 3, 256), 0.3);
        c.W = new Vec3d(0.6, 0.4, 0.8);
        c.V = new Vec3d(1.5, 0, 2.5);
        double e0 = c.Energy();
        double worst = 0, prev = e0;
        Run(c, land, new CraftInput(), 20, _ =>
        {
            double e = c.Energy();
            worst = Max(worst, (e - prev) / e0);
            prev = Min(prev, e);
        });
        Assert.True(worst * 100 <= 1, $"{vehicle} energy rise {worst * 100:F4}%");
    }

    /// <summary>The same inputs twice, a minute of weaving at speed over real country; and the very hash the prototype prints.</summary>
    [Fact]
    public void DeterminismMatchesThePrototype()
    {
        Assert.Equal(Go(), Go());
        Assert.Equal("13245a4c", Go());

        static string Go()
        {
            Land land = Land.Make(5);
            Craft c = Craft.Make(new CraftSpec(), new Vec3d(256, land.H(256, 256) + 1.5, 256), 0);
            for (int i = 0; i < 60 / Dt; i++)
            {
                c.Step(land, new CraftInput { Throttle = 1, Steer = Sin(i * 0.01), Handbrake = i % 600 < 40 }, Dt);
            }

            // TO.hash({ p, v, q })
            var sb = new StringBuilder("{\"p\":");
            JsonHash.AppendArray(sb, [c.P.X, c.P.Y, c.P.Z]);
            sb.Append(",\"v\":");
            JsonHash.AppendArray(sb, [c.V.X, c.V.Y, c.V.Z]);
            sb.Append(",\"q\":");
            JsonHash.AppendArray(sb, [c.Q.X, c.Q.Y, c.Q.Z, c.Q.W]);
            sb.Append('}');
            return JsonHash.Fnv32Hex(sb.ToString());
        }
    }
}
