using Koto.Math;
using Koto.World.Precision;

namespace Koto.World.Tests;

/// <summary>M9 spike bars for precision far from the origin: what the GPU sees with and without camera-relative positions.</summary>
public class PrecisionBars
{
    [Theory]
    [InlineData(1_000, 0.0001)]
    [InlineData(10_000, 0.001)]
    [InlineData(100_000, 0.008)]
    public void A_float_steps_by_millimetres_far_out(double distance, double about)
    {
        var step = CameraRelative.FloatStep(distance);
        Assert.InRange(step, about / 2, about * 1.1);
    }

    // The worst error, in metres, between where a small part's vertices should be relative to a slowly sliding camera
    // and where the GPU puts them.
    private static double WorstError(double distanceKm, Func<Vec3d, Vec3d, Vec3f> toGpu)
    {
        var origin = new Vec3d(distanceKm * 1000, 3, distanceKm * 1000);
        Vec3d[] part = [new(0, 0, 0), new(0.06, 0, 0), new(0.06, 0.02, 0.03), new(0, 0.02, 0.03)];
        var worst = 0.0;
        for (var f = 0; f < 240; f++)
        {
            var camera = origin + new Vec3d(-2 + (f * 0.0007), 1.5, -4);
            foreach (var v in part)
            {
                var exact = origin + v - camera;
                var got = toGpu(origin + v, camera).ToDouble();
                worst = System.Math.Max(worst, (got - exact).Length);
            }
        }

        return worst;
    }

    [Fact]
    public void World_floats_jitter_by_millimetres_at_100_km()
    {
        Assert.True(WorstError(100, CameraRelative.WorldFloat) > 0.002);
    }

    [Fact]
    public void Camera_relative_stays_under_a_micrometre_at_100_km_and_at_the_origin()
    {
        Assert.True(WorstError(100, CameraRelative.ToGpu) < 1e-6);
        Assert.True(WorstError(0, CameraRelative.ToGpu) < 1e-6);
    }
}
