using System.Numerics;

namespace Koto.Render.Lighting;

/// <summary>
/// The surface model, the CPU twin of <c>pbr.wgsl</c>: GGX microfacets with height-correlated Smith visibility and
/// Schlick Fresnel for the gloss, Lambert for the diffuse (weighted by what the gloss leaves on the way in and out),
/// mixed by metallic. Base colour, roughness and metallic are
/// all a material sets; light does the rest, so one material holds in every mood.
/// </summary>
public static class Brdf
{
    /// <summary>The smallest GGX alpha (roughness squared); keeps a mirror's highlight finite.</summary>
    public const float MinAlpha = 0.002f;

    /// <summary>The reflectance of every non-metal at normal incidence (4%).</summary>
    public const float DielectricF0 = 0.04f;

    /// <summary>How much light comes off toward V for light arriving from L, per unit of irradiance (no cosine).</summary>
    /// <param name="n">Surface normal (unit).</param>
    /// <param name="v">Toward the viewer (unit).</param>
    /// <param name="l">Toward the light (unit).</param>
    /// <param name="baseColor">Linear base colour.</param>
    /// <param name="roughness">0 smooth to 1 matte.</param>
    /// <param name="metallic">0 paint to 1 metal.</param>
    public static Vector3 Evaluate(Vector3 n, Vector3 v, Vector3 l, Vector3 baseColor, float roughness, float metallic)
    {
        float nl = Vector3.Dot(n, l), nv = Vector3.Dot(n, v);
        if (nl <= 0 || nv <= 0)
        {
            return Vector3.Zero;
        }

        Vector3 h = Vector3.Normalize(v + l);
        float nh = MathF.Max(Vector3.Dot(n, h), 0), vh = MathF.Max(Vector3.Dot(v, h), 0);
        float a = MathF.Max(roughness * roughness, MinAlpha), a2 = a * a;
        float dd = (nh * nh * (a2 - 1)) + 1;
        float d = a2 / (MathF.PI * dd * dd);
        float vis = 0.5f / ((nl * MathF.Sqrt((nv * nv * (1 - a2)) + a2)) + (nv * MathF.Sqrt((nl * nl * (1 - a2)) + a2)));
        Vector3 f0 = Vector3.Lerp(new Vector3(DielectricF0), baseColor, metallic);
        Vector3 f = f0 + ((Vector3.One - f0) * MathF.Pow(1 - vh, 5));
        // diffuse loses what the gloss takes on the way in and on the way out (symmetric, so reciprocal), scaled so
        // a surface seen and lit head-on keeps 1 - F0 of its base colour
        Vector3 kd = (Vector3.One - Schlick(f0, nv)) * (Vector3.One - Schlick(f0, nl)) / Vector3.Max(Vector3.One - f0, new Vector3(1e-4f));
        Vector3 diffuse = kd * (1 - metallic) * baseColor / MathF.PI;
        return diffuse + (f * (d * vis));
    }

    private static Vector3 Schlick(Vector3 f0, float cos) => f0 + ((Vector3.One - f0) * MathF.Pow(1 - cos, 5));

    /// <summary>The split-sum environment term's scale and bias for F0 (Karis's fitted curve), for sky reflections.</summary>
    /// <param name="nv">Cosine between normal and view.</param>
    /// <param name="roughness">Roughness.</param>
    public static Vector2 EnvironmentScaleBias(float nv, float roughness)
    {
        var c0 = new Vector4(-1, -0.0275f, -0.572f, 0.022f);
        var c1 = new Vector4(1, 0.0425f, 1.04f, -0.04f);
        Vector4 r = (roughness * c0) + c1;
        float a004 = (MathF.Min(r.X * r.X, MathF.Pow(2, -9.28f * nv)) * r.X) + r.Y;
        return (new Vector2(-1.04f, 1.04f) * a004) + new Vector2(r.Z, r.W);
    }
}
