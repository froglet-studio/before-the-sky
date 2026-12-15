using System.Numerics;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// The prototype's chase camera, for the labs' views (the overland game keeps its own): behind the craft and along its
/// motion, above the ground, with RS to look round, a wider view at speed and a shake to kick.
/// </summary>
public sealed class ChaseCam
{
    private Vector3 pos, look;
    private bool set;
    private float fov = 62, lookYaw, lookPitch, t;

    /// <summary>Screen shake, 0 to about 1.2; fades by itself.</summary>
    public float Shake { get; set; }

    /// <summary>Extra field of view, degrees; fades by itself.</summary>
    public float Kick { get; set; }

    /// <summary>Put the camera where it would have eased to, next frame (after a jump cut).</summary>
    public void Cut() => set = false;

    /// <summary>Aim the frame's camera at the craft.</summary>
    /// <param name="c">The craft.</param>
    /// <param name="ground">The ground's height at (x, z).</param>
    /// <param name="f">The frame.</param>
    /// <param name="dt">Seconds since the last frame.</param>
    public void Aim(Craft c, Func<double, double, double> ground, ViewFrame f, float dt)
    {
        t += dt;
        var p = new Vector3((float)c.P.X, (float)c.P.Y, (float)c.P.Z);
        float lx = f.Input.Axis("look_x"), ly = f.Input.Axis("look_y");
        lx = MathF.Abs(lx) > 0.2f ? lx : 0;
        ly = MathF.Abs(ly) > 0.2f ? ly : 0;
        lookYaw += ((lx * MathF.PI * 0.95f) - lookYaw) * (1 - MathF.Exp(-dt * 8));
        lookPitch += (-ly - lookPitch) * (1 - MathF.Exp(-dt * 8));
        float speed = (float)System.Math.Sqrt((c.V.X * c.V.X) + (c.V.Z * c.V.Z));
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        float hx = (float)fwd.X, hz = (float)fwd.Z;
        if (speed > 6)
        {
            float k = System.Math.Clamp((speed - 6) / 12, 0, 0.6f);
            hx = (hx * (1 - k)) + ((float)c.V.X / speed * k);
            hz = (hz * (1 - k)) + ((float)c.V.Z / speed * k);
        }

        float hl = MathF.Max(1e-4f, MathF.Sqrt((hx * hx) + (hz * hz)));
        hx /= hl;
        hz /= hl;
        if (MathF.Abs(lookYaw) > 0.001f)
        {
            float cy = MathF.Cos(lookYaw), sy = MathF.Sin(lookYaw);
            (hx, hz) = ((hx * cy) + (hz * sy), (-hx * sy) + (hz * cy));
        }

        float half = (float)c.Spec.Half.Z;
        float dist = 7.5f + half + (speed * 0.09f);
        float height = 2.8f + (half * 0.4f) + ((float)c.Spec.Rest * 0.8f) + (speed * 0.03f) + (lookPitch * 4);
        var want = new Vector3(p.X - (hx * dist), p.Y + height, p.Z - (hz * dist));
        want.Y = MathF.Max(want.Y, (float)ground(want.X, want.Z) + 1.6f);
        if (c.Flipped || c.Air > 0.5)
        {
            want.Y = MathF.Max(want.Y, p.Y + 3);
        }

        var at = new Vector3(p.X + (hx * 5), p.Y + 1.1f, p.Z + (hz * 5));
        if (!set)
        {
            pos = want;
            look = at;
            set = true;
        }

        pos = Vector3.Lerp(pos, want, 1 - MathF.Exp(-dt * 5));
        look = Vector3.Lerp(look, at, 1 - MathF.Exp(-dt * 10));
        float wantFov = 60 + (System.Math.Clamp(speed / 40, 0, 1) * 12) + (c.Boost > 0 ? 8 : 0);
        fov += (wantFov - fov) * (1 - MathF.Exp(-dt * 3));
        Kick *= MathF.Exp(-dt * 4);
        fov = MathF.Min(95, fov + (Kick * dt * 8));
        Shake = MathF.Max(0, Shake - (dt * 2.2f));
        float s2 = Shake * Shake * 0.45f;
        var jitter = new Vector3(MathF.Sin(t * 71) * s2, MathF.Sin((t * 53) + 1) * s2, MathF.Sin((t * 61) + 2) * s2);
        f.CameraPosition = pos + jitter;
        f.CameraTarget = look;
        f.FovY = fov * MathF.PI / 180;
    }

    /// <summary>The frame's view-projection, for putting world points on the HUD.</summary>
    /// <param name="f">The frame, once aimed.</param>
    public static Matrix4x4 ViewProj(ViewFrame f) =>
        Matrix4x4.CreateLookAt(f.CameraPosition, f.CameraTarget, Vector3.UnitY) *
        Matrix4x4.CreatePerspectiveFieldOfView(f.FovY, f.Width / (float)System.Math.Max(1, f.Height), 0.3f, f.Far);

    /// <summary>Where a world point falls on the screen, or null behind the camera.</summary>
    /// <param name="vp">The view-projection.</param>
    /// <param name="f">The frame.</param>
    /// <param name="p">The point.</param>
    public static Vector2? Screen(Matrix4x4 vp, ViewFrame f, Vector3 p)
    {
        Vector4 c = Vector4.Transform(new Vector4(p, 1), vp);
        if (c.W <= 0.1f)
        {
            return null;
        }

        return new Vector2(((c.X / c.W) + 1) * 0.5f * f.Width, (1 - (c.Y / c.W)) * 0.5f * f.Height);
    }
}
