using System.Numerics;
using Koto.Render.Frame;

namespace Koto.Render.Lighting;

/// <summary>
/// The sky as a function of direction (the CPU twin of <c>sky</c> in <c>common.wgsl</c>), and its ambient light as
/// nine spherical-harmonic coefficients: the sky is projected once per change, then any surface's diffuse sky light
/// is a short sum. The Krieger sky graph replaces this function when graphs compile to WGSL; the SH step stays.
/// </summary>
public static class SkyModel
{
    /// <summary>Sky radiance seen along a direction (no sun disk; the sky pass adds that).</summary>
    /// <param name="env">The mood.</param>
    /// <param name="d">The direction (unit).</param>
    public static Vector3 Radiance(EnvironmentSettings env, Vector3 d)
    {
        float t = System.Math.Clamp(d.Y, 0f, 1f);
        Vector3 c = Vector3.Lerp(env.Horizon, env.Zenith, MathF.Pow(t, 0.45f));
        float g = System.Math.Clamp(-d.Y * 4f, 0f, 1f);
        c = Vector3.Lerp(c, env.Ground, g);
        float mu = MathF.Max(Vector3.Dot(d, env.SunDirection), 0f);
        return c + (env.SunColor * (env.SunGlow * (MathF.Pow(mu, 8f) + (0.5f * MathF.Pow(mu, 64f)))));
    }

    /// <summary>The nine real SH basis functions at a direction.</summary>
    /// <param name="n">The direction (unit).</param>
    public static float[] Basis(Vector3 n) =>
    [
        0.282095f,
        0.488603f * n.Y,
        0.488603f * n.Z,
        0.488603f * n.X,
        1.092548f * n.X * n.Y,
        1.092548f * n.Y * n.Z,
        0.315392f * ((3 * n.Z * n.Z) - 1),
        1.092548f * n.X * n.Z,
        0.546274f * ((n.X * n.X) - (n.Y * n.Y)),
    ];

    /// <summary>Project radiance over the sphere and convolve it with the cosine lobe: the result evaluates to
    /// irradiance (<see cref="Irradiance"/>). Fixed quadrature, so the same sky always gives the same numbers.</summary>
    /// <param name="radiance">Radiance by direction.</param>
    /// <param name="steps">Quadrature steps in latitude (twice as many in longitude).</param>
    public static Vector3[] ProjectIrradiance(Func<Vector3, Vector3> radiance, int steps = 64)
    {
        var sh = new Vector3[9];
        int phiSteps = steps * 2;
        float dTheta = MathF.PI / steps, dPhi = 2 * MathF.PI / phiSteps;
        for (int i = 0; i < steps; i++)
        {
            float theta = (i + 0.5f) * dTheta, st = MathF.Sin(theta), ct = MathF.Cos(theta);
            for (int j = 0; j < phiSteps; j++)
            {
                float phi = (j + 0.5f) * dPhi;
                var d = new Vector3(st * MathF.Cos(phi), ct, st * MathF.Sin(phi));
                Vector3 l = radiance(d);
                float w = st * dTheta * dPhi;
                float[] y = Basis(d);
                for (int k = 0; k < 9; k++)
                {
                    sh[k] += l * (y[k] * w);
                }
            }
        }

        // cosine lobe convolution: A0 = pi, A1 = 2pi/3, A2 = pi/4
        for (int k = 0; k < 9; k++)
        {
            sh[k] *= k == 0 ? MathF.PI : k < 4 ? 2 * MathF.PI / 3 : MathF.PI / 4;
        }

        return sh;
    }

    /// <summary>Irradiance arriving at a surface facing a direction, from projected coefficients.</summary>
    /// <param name="sh">From <see cref="ProjectIrradiance"/>.</param>
    /// <param name="n">Surface normal (unit).</param>
    public static Vector3 Irradiance(Vector3[] sh, Vector3 n)
    {
        float[] y = Basis(n);
        Vector3 e = Vector3.Zero;
        for (int k = 0; k < 9; k++)
        {
            e += sh[k] * y[k];
        }

        return Vector3.Max(e, Vector3.Zero);
    }
}
