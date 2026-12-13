using System.Numerics;
using Koto.Render.Frame;

namespace Koto.Render.Lighting;

/// <summary>
/// The sun's cascaded shadow maps: the view is cut into slices by distance, each slice gets its own shadow map, sharp
/// near the camera and coarser far away. Each cascade is a box around a sphere that holds its slice, so its size never
/// changes as the camera turns, and its centre snaps to whole shadow texels, so edges don't crawl as the camera moves.
/// </summary>
public static class ShadowCascades
{
    /// <summary>Cascades the renderer draws.</summary>
    public const int Count = 4;

    /// <summary>Where each cascade ends, in metres from the camera: a blend of even and logarithmic spacing.</summary>
    /// <param name="near">Camera near plane.</param>
    /// <param name="far">How far shadows reach.</param>
    /// <param name="count">Cascades.</param>
    /// <param name="lambda">0 for even spacing, 1 for logarithmic.</param>
    public static float[] Splits(float near, float far, int count = Count, float lambda = 0.8f)
    {
        var s = new float[count];
        for (int i = 1; i <= count; i++)
        {
            float f = (float)i / count;
            float log = near * MathF.Pow(far / near, f);
            float even = near + ((far - near) * f);
            s[i - 1] = (lambda * log) + ((1 - lambda) * even);
        }

        s[count - 1] = far;
        return s;
    }

    /// <summary>The light's view: looking along the sunlight.</summary>
    /// <param name="toSun">Points toward the sun.</param>
    public static Matrix4x4 LightView(Vector3 toSun)
    {
        Vector3 d = Vector3.Normalize(toSun);
        Vector3 up = System.Math.Abs(d.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;
        return Matrix4x4.CreateLookAt(Vector3.Zero, -d, up);
    }

    /// <summary>The 8 world-space corners of the camera's view between two depths.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="aspect">Width over height.</param>
    /// <param name="d0">Near depth.</param>
    /// <param name="d1">Far depth.</param>
    public static Vector3[] SliceCorners(RenderCamera camera, float aspect, float d0, float d1)
    {
        Vector3 fwd = Vector3.Normalize(camera.Target - camera.Position);
        Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, camera.Up));
        Vector3 up = Vector3.Cross(right, fwd);
        float ty = MathF.Tan(camera.FovY / 2), tx = ty * aspect;
        var c = new Vector3[8];
        int k = 0;
        foreach (float d in (ReadOnlySpan<float>)[d0, d1])
        {
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sy = (i & 2) == 0 ? -1 : 1;
                c[k++] = camera.Position + (fwd * d) + (right * (sx * d * tx)) + (up * (sy * d * ty));
            }
        }

        return c;
    }

    /// <summary>Fit every cascade: world to shadow clip space (x, y in -1..1, depth 0..1).</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="aspect">Width over height.</param>
    /// <param name="toSun">Points toward the sun.</param>
    /// <param name="splits">From <see cref="Splits"/>.</param>
    /// <param name="resolution">Shadow map texels per side.</param>
    /// <param name="scene">World box around every shadow caster, so casters outside the view still cast.</param>
    public static Matrix4x4[] Fit(RenderCamera camera, float aspect, Vector3 toSun, float[] splits, int resolution, (Vector3 Min, Vector3 Max) scene)
    {
        Matrix4x4 lv = LightView(toSun);

        // how far along the light the scene reaches, in light view space (looking down -Z)
        float sceneNear = float.MaxValue, sceneFar = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? scene.Min.X : scene.Max.X, (i & 2) == 0 ? scene.Min.Y : scene.Max.Y, (i & 4) == 0 ? scene.Min.Z : scene.Max.Z);
            float z = -Vector3.Transform(c, lv).Z;
            sceneNear = MathF.Min(sceneNear, z);
            sceneFar = MathF.Max(sceneFar, z);
        }

        var result = new Matrix4x4[splits.Length];
        for (int i = 0; i < splits.Length; i++)
        {
            Vector3[] corners = SliceCorners(camera, aspect, i == 0 ? camera.Near : splits[i - 1], splits[i]);
            Vector3 centre = Vector3.Zero;
            foreach (Vector3 c in corners)
            {
                centre += c;
            }

            centre /= 8;
            float radius = 0;
            foreach (Vector3 c in corners)
            {
                radius = MathF.Max(radius, Vector3.Distance(c, centre));
            }

            // round the radius up so it is the same every frame for the same camera lens
            radius = MathF.Ceiling(radius * 16f) / 16f;
            float texel = 2 * radius / resolution;
            Vector3 lc = Vector3.Transform(centre, lv);
            lc.X = MathF.Floor(lc.X / texel) * texel;
            lc.Y = MathF.Floor(lc.Y / texel) * texel;
            float zNear = MathF.Min(sceneNear, -lc.Z - radius) - 1f;
            float zFar = MathF.Max(sceneFar, -lc.Z + radius) + 1f;
            Matrix4x4 ortho = Matrix4x4.CreateOrthographicOffCenter(lc.X - radius, lc.X + radius, lc.Y - radius, lc.Y + radius, zNear, zFar);
            result[i] = lv * ortho;
        }

        return result;
    }
}
