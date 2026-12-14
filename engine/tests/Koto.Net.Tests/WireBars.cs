using Koto.Math;
using Koto.Net.Replication;
using Koto.Net.Wire;
using Koto.Sim;

namespace Koto.Net.Tests;

/// <summary>The wire format: varints, quantization and delta coding round-trip, and bad input only ever throws WireException.</summary>
public class WireBars
{
    [Fact]
    public void Varints_round_trip_and_small_values_take_one_byte()
    {
        long[] values = [0, 1, -1, 63, -64, 64, 300, -300, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue];
        var w = new ByteWriter();
        foreach (long v in values)
        {
            w.VarS(v);
        }

        var r = new ByteReader(w.Span);
        foreach (long v in values)
        {
            Assert.Equal(v, r.VarS());
        }

        var one = new ByteWriter();
        one.VarS(-1);
        Assert.Equal(1, one.Length);
    }

    [Fact]
    public void Short_or_hostile_input_throws_only_WireException()
    {
        uint rng = 5;
        for (int i = 0; i < 20000; i++)
        {
            var bytes = new byte[(int)(Mulberry32.Next(ref rng) * 24)];
            for (int k = 0; k < bytes.Length; k++)
            {
                bytes[k] = (byte)(Mulberry32.Next(ref rng) * 256);
            }

            try
            {
                var r = new ByteReader(bytes);
                r.VarS();
                r.Blob(64);
                r.VarCount(10);
                r.U64();
            }
            catch (WireException)
            {
            }
        }
    }

    [Fact]
    public void Positions_quantize_to_the_millimetre()
    {
        uint rng = 9;
        for (int i = 0; i < 10000; i++)
        {
            double m = (Mulberry32.Next(ref rng) - 0.5) * 20000;
            Assert.True(System.Math.Abs(Quantize.Metres(Quantize.Mm(m)) - m) <= 0.0005 + 1e-12);
        }
    }

    [Fact]
    public void Smallest_three_rotations_are_within_a_hundredth_of_a_degree()
    {
        uint rng = 3;
        double worst = 0;
        for (int i = 0; i < 20000; i++)
        {
            var q = new Quatd(Mulberry32.Next(ref rng) - 0.5, Mulberry32.Next(ref rng) - 0.5, Mulberry32.Next(ref rng) - 0.5, Mulberry32.Next(ref rng) - 0.5);
            double len = System.Math.Sqrt((q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W));
            q = new Quatd(q.X / len, q.Y / len, q.Z / len, q.W / len);
            ulong bits = Quantize.PackRotation(q);
            Assert.True(bits < 1UL << 47);
            worst = System.Math.Max(worst, Quantize.AngleBetween(q, Quantize.UnpackRotation(bits)));
        }

        Assert.True(worst * 180 / System.Math.PI < 0.01, $"worst {worst * 180 / System.Math.PI}°");
    }

    [Fact]
    public void Deltas_round_trip_and_a_resting_entity_costs_two_bytes()
    {
        uint rng = 17;
        var w = new ByteWriter();
        for (int i = 0; i < 2000; i++)
        {
            var a = Random(ref rng, 7);
            var b = Mulberry32.Next(ref rng) < 0.3 ? a : Random(ref rng, 7);
            w.Clear();
            DeltaCodec.Write(w, b, a);
            var r = new ByteReader(w.Span);
            Assert.Equal(b, DeltaCodec.Read(ref r, 7, a));
            w.Clear();
            DeltaCodec.Write(w, b, null);
            r = new ByteReader(w.Span);
            Assert.Equal(b, DeltaCodec.Read(ref r, 7, null));
        }

        var s = Random(ref rng, 7);
        w.Clear();
        DeltaCodec.Write(w, s, s);
        Assert.True(w.Length <= 2);
    }

    private static EntityState Random(ref uint rng, uint id) =>
        EntityState.From(id, 1, new Vec3d(Mulberry32.Next(ref rng) * 1000, Mulberry32.Next(ref rng) * 50, Mulberry32.Next(ref rng) * 1000),
            Quatd.Yaw(Mulberry32.Next(ref rng) * 6), new Vec3d(Mulberry32.Next(ref rng) * 30, 0, Mulberry32.Next(ref rng) * 30), (int)(Mulberry32.Next(ref rng) * 100));
}
