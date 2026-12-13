using System.Numerics;

namespace Koto.Render.Post;

/// <summary>
/// AgX tonemapping (Troy Sobotka's, in the minimal polynomial form Blender's look is often matched with): the HDR
/// scene goes through an inset matrix, a log2 curve over about 16.5 stops and a sigmoid, then back. Bright colours
/// slide toward white instead of skewing hue, which is why the spec picked it. CPU twin of <c>tonemap.wgsl</c>.
/// </summary>
public static class AgX
{
    private const float MinEv = -12.47393f;
    private const float MaxEv = 4.026069f;

    /// <summary>The look's contrast (Blender's Punchy is 1.35).</summary>
    public const float Power = 1.2f;

    /// <summary>The look's saturation (Punchy is 1.4).</summary>
    public const float Saturation = 1.15f;

    /// <summary>Scene-linear RGB to display-encoded RGB in 0..1.</summary>
    /// <param name="c">Scene-linear colour.</param>
    public static Vector3 Map(Vector3 c)
    {
        // inset (the matrix is given by columns, as in GLSL)
        var v = new Vector3(
            (0.842479062253094f * c.X) + (0.0784335999999992f * c.Y) + (0.0792237451477643f * c.Z),
            (0.0423282422610123f * c.X) + (0.878468636469772f * c.Y) + (0.0791661274605434f * c.Z),
            (0.0423756549057051f * c.X) + (0.0784336f * c.Y) + (0.879142973793104f * c.Z));
        v = new Vector3(Curve(v.X), Curve(v.Y), Curve(v.Z));

        // the look: a little more contrast and saturation than base AgX, in its log-encoded space
        v = new Vector3(MathF.Pow(MathF.Max(v.X, 0), Power), MathF.Pow(MathF.Max(v.Y, 0), Power), MathF.Pow(MathF.Max(v.Z, 0), Power));
        float luma = Vector3.Dot(v, new Vector3(0.2126f, 0.7152f, 0.0722f));
        v = new Vector3(luma) + (Saturation * (v - new Vector3(luma)));

        // outset
        var o = new Vector3(
            (1.19687900512017f * v.X) + (-0.0980208811401368f * v.Y) + (-0.0990297440797205f * v.Z),
            (-0.0528968517574562f * v.X) + (1.15190312990417f * v.Y) + (-0.0989611768448433f * v.Z),
            (-0.0529716355144438f * v.X) + (-0.0980434501171241f * v.Y) + (1.15107367264116f * v.Z));
        return Vector3.Clamp(o, Vector3.Zero, Vector3.One);
    }

    private static float Curve(float x)
    {
        float l = System.Math.Clamp(MathF.Log2(MathF.Max(x, 1e-10f)), MinEv, MaxEv);
        float t = (l - MinEv) / (MaxEv - MinEv);
        float t2 = t * t, t4 = t2 * t2;
        return (15.5f * t4 * t2) - (40.14f * t4 * t) + (31.96f * t4) - (6.868f * t2 * t) + (0.4298f * t2) + (0.1191f * t) - 0.00232f;
    }
}
