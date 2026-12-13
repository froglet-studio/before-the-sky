using Koto.Math;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Wire;

namespace Koto.Samples.NetSandbox;

/// <summary>
/// A hover vessel: steer turns it, throttle pulls its velocity toward a top speed along its heading. Integer state
/// (mm, mm/s, heading in 1/65536 turns in field A, hits taken in field B) and V8-exact maths, so the client's
/// prediction and the server's step give the same numbers. Both call <see cref="Step"/>.
/// </summary>
public static class Vessel
{
    /// <summary>Kind id for vessels.</summary>
    public const ushort Kind = 1;

    /// <summary>Top speed, mm/s.</summary>
    public const int TopSpeed = 30_000;

    /// <summary>Fire button bit.</summary>
    public const ushort Fire = 1;

    /// <summary>One tick of a vessel.</summary>
    /// <param name="s">Before.</param>
    /// <param name="input">The input.</param>
    /// <param name="worldMm">The land's edge, mm (vessels stay inside).</param>
    public static EntityState Step(EntityState s, PlayerInput input, int worldMm)
    {
        int heading = s.A + (input.MoveX * 300 / 32767);
        heading &= 0xFFFF;
        double yaw = heading / 65536.0 * 2 * System.Math.PI;
        double target = input.MoveY / 32767.0 * TopSpeed;
        double fx = KMath.Sin(yaw), fz = KMath.Cos(yaw);
        int vx = s.Vx + (int)KMath.Round(((fx * target) - s.Vx) * 0.05);
        int vz = s.Vz + (int)KMath.Round(((fz * target) - s.Vz) * 0.05);
        int x = s.X + (int)KMath.Round(vx / 120.0);
        int z = s.Z + (int)KMath.Round(vz / 120.0);
        if (x < 0 || x > worldMm)
        {
            x = System.Math.Clamp(x, 0, worldMm);
            vx = 0;
        }

        if (z < 0 || z > worldMm)
        {
            z = System.Math.Clamp(z, 0, worldMm);
            vz = 0;
        }

        return s with { X = x, Z = z, Vx = vx, Vz = vz, A = heading, Rot = Quantize.PackRotation(Quatd.Yaw(yaw)) };
    }
}
