using System.Globalization;
using System.Text;
using System.Text.Json;
using Koto.Math;

namespace Koto.Sim.Tests;

/// <summary>
/// Koto.Math is bit-exact with the JS prototype's maths (V8: fdlibm for the transcendentals, its own hypot and
/// round): every value in golden/math.json, written by tools/koto-math-golden.js from Node, must match to the bit.
/// </summary>
public class MathBars
{
    private static readonly Lazy<JsonElement> Golden = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "math.json"))).RootElement);

    private static double D(JsonElement e) => BitConverter.UInt64BitsToDouble(ulong.Parse(e.GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static string Bits(double x) => BitConverter.DoubleToUInt64Bits(x).ToString("x16", CultureInfo.InvariantCulture);

    public static TheoryData<string> OneArg => new("sin", "cos", "tan", "atan", "acos", "exp", "expm1", "tanh", "round");

    private static Func<double, double> Fn(string name) => name switch
    {
        "sin" => KMath.Sin,
        "cos" => KMath.Cos,
        "tan" => KMath.Tan,
        "atan" => KMath.Atan,
        "acos" => KMath.Acos,
        "exp" => KMath.Exp,
        "expm1" => KMath.Expm1,
        "tanh" => KMath.Tanh,
        "round" => KMath.Round,
        _ => throw new ArgumentException(name),
    };

    [Theory]
    [MemberData(nameof(OneArg))]
    public void OneArgumentFunctionsMatchV8(string name)
    {
        Func<double, double> f = Fn(name);
        var bad = new List<string>();
        foreach (JsonElement row in Golden.Value.GetProperty(name).EnumerateArray())
        {
            double x = D(row[0]);
            string want = row[1].GetString()!;
            string got = Bits(f(x));
            if (got != want && !(double.IsNaN(f(x)) && double.IsNaN(D(row[1]))))
            {
                bad.Add($"{name}({x:R}) = {got}, V8 {want}");
            }
        }

        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(10)));
    }

    [Fact]
    public void Atan2AndHypotMatchV8()
    {
        var bad = new List<string>();
        void Check(string name, Func<double[], double> f)
        {
            foreach (JsonElement row in Golden.Value.GetProperty(name).EnumerateArray())
            {
                double[] args = [.. row.EnumerateArray().SkipLast(1).Select(D)];
                double got = f(args);
                double want = D(row[row.GetArrayLength() - 1]);
                if (Bits(got) != Bits(want) && !(double.IsNaN(got) && double.IsNaN(want)))
                {
                    bad.Add($"{name}({string.Join(", ", args)}) = {got:R}, V8 {want:R}");
                }
            }
        }

        Check("atan2", static a => KMath.Atan2(a[0], a[1]));
        Check("hypot2", static a => KMath.Hypot(a[0], a[1]));
        Check("hypot3", static a => KMath.Hypot(a[0], a[1], a[2]));
        Check("hypot4", static a => KMath.Hypot(a[0], a[1], a[2], a[3]));
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(10)));
    }

    [Fact]
    public void NumbersAreWrittenAsJsWritesThem()
    {
        foreach (JsonElement row in Golden.Value.GetProperty("text").EnumerateArray())
        {
            double x = D(row[0]);
            string want = row[1].GetString()!;
            Assert.Equal(want, JsonHash.JsNumber(x));
        }
    }

    [Fact]
    public void Mulberry32MatchesThePrototype()
    {
        foreach (JsonElement s in Golden.Value.GetProperty("mulberry").EnumerateArray())
        {
            uint state = Mulberry32.Seed(s.GetProperty("seed").GetInt64());
            foreach (JsonElement d in s.GetProperty("draws").EnumerateArray())
            {
                Assert.Equal(d.GetString(), Bits(Mulberry32.Next(ref state)));
            }

            Assert.Equal(s.GetProperty("state").GetUInt32(), state);
        }
    }

    [Fact]
    public void JsonHashMatchesThePrototype()
    {
        foreach (JsonElement h in Golden.Value.GetProperty("hash").EnumerateArray())
        {
            Assert.Equal(h.GetProperty("hash").GetString(), JsonHash.Fnv32Hex(h.GetProperty("json").GetString()!));
        }

        // and the C# writer gives the same text for the same values
        var sb = new StringBuilder("{\"p\":");
        JsonHash.AppendArray(sb, [256.1234567, -0.0000004, 1e-9]);
        sb.Append(",\"v\":");
        JsonHash.AppendArray(sb, [0.1, 0.2, 0.30000000000000004]);
        sb.Append(",\"q\":");
        JsonHash.AppendArray(sb, [0, 0.7071067811865476, 0, 0.7071067811865476]);
        sb.Append('}');
        Assert.Equal(Golden.Value.GetProperty("hash")[1].GetProperty("json").GetString(), sb.ToString());
    }

    [Fact]
    public void VectorsAndQuaternionsKeepThePrototypesOrder()
    {
        var q = Quatd.Yaw(0.7);
        Vec3d f = q.Rotate(Vec3d.Forward);
        Assert.Equal(KMath.Sin(0.7), f.X, 15);
        Assert.Equal(KMath.Cos(0.7), f.Z, 15);
        Vec3d back = q.InverseRotate(f);
        Assert.Equal(0, back.X, 15);
        Assert.Equal(1, back.Z, 15);
        Quatd spun = Quatd.Identity.Step(new Vec3d(0, 1, 0), 0.5);
        Assert.Equal(1, KMath.Hypot(spun.X, spun.Y, spun.Z, spun.W), 15);
    }
}

/// <summary>The fixed step: never more than the cap per frame, and the remainder carried.</summary>
public class ClockBars
{
    [Fact]
    public void StepsAtOneHundredTwentyHertzAndCarries()
    {
        var c = new SimClock();
        Assert.Equal(2, c.Advance(2.5 / 120));
        Assert.Equal(0.5, c.Alpha, 9);
        Assert.Equal(1, c.Advance(0.6 / 120));
        Assert.Equal(3, c.Tick);
    }

    [Fact]
    public void ALongFrameIsCapped()
    {
        var c = new SimClock(maxTicksPerAdvance: 8);
        Assert.Equal(8, c.Advance(1.0));
        Assert.Equal(8, c.Tick);
    }

    [Fact]
    public void StateHasherSeesEveryBit()
    {
        var a = new StateHasher();
        var b = new StateHasher();
        a.Add(0.0);
        b.Add(-0.0);
        Assert.NotEqual(a.Value, b.Value);
        var c = new StateHasher();
        c.Add(0.0);
        Assert.Equal(a.Hex, c.Hex);
    }
}
