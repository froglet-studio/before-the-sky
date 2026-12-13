using System.Numerics;
using Koto.Core;
using Koto.Editor.Model;

namespace Koto.Editor.Ui;

/// <summary>World matrices for the scene view (single precision, display only; the sim never reads them).</summary>
public static class SceneMath
{
    /// <summary>A transform as a matrix (System.Numerics: scale, then rotate, then move).</summary>
    /// <param name="t">The transform.</param>
    public static Matrix4x4 Local(Transform t) =>
        Matrix4x4.CreateScale((float)t.Scale.X, (float)t.Scale.Y, (float)t.Scale.Z)
        * Matrix4x4.CreateFromQuaternion(new Quaternion((float)t.Rotation.X, (float)t.Rotation.Y, (float)t.Rotation.Z, (float)t.Rotation.W))
        * Matrix4x4.CreateTranslation((float)t.Position.X, (float)t.Position.Y, (float)t.Position.Z);

    /// <summary>An entity's transform, or its preview while being dragged.</summary>
    /// <param name="s">The scene.</param>
    /// <param name="id">The entity.</param>
    /// <param name="preview">Transforms being dragged.</param>
    public static Transform TransformOf(SceneDocument s, Guid id, IReadOnlyDictionary<Guid, Transform>? preview)
    {
        if (preview is not null && preview.TryGetValue(id, out Transform p))
        {
            return p;
        }

        var e = s.Entities[id];
        return s.World.Has<Transform>(e) ? s.World.Get<Transform>(e) : Transform.Identity;
    }

    /// <summary>An entity's world matrix.</summary>
    /// <param name="s">The scene.</param>
    /// <param name="id">The entity.</param>
    /// <param name="preview">Transforms being dragged.</param>
    public static Matrix4x4 World(SceneDocument s, Guid id, IReadOnlyDictionary<Guid, Transform>? preview)
    {
        Matrix4x4 m = Local(TransformOf(s, id, preview));
        for (Guid? p = s.ParentOf(id); p is Guid pg; p = s.ParentOf(pg))
        {
            m *= Local(TransformOf(s, pg, preview));
        }

        return m;
    }

    /// <summary>The parent's world matrix (identity at the top).</summary>
    /// <param name="s">The scene.</param>
    /// <param name="id">The entity.</param>
    /// <param name="preview">Transforms being dragged.</param>
    public static Matrix4x4 ParentWorld(SceneDocument s, Guid id, IReadOnlyDictionary<Guid, Transform>? preview) =>
        s.ParentOf(id) is Guid p ? World(s, p, preview) : Matrix4x4.Identity;

    /// <summary>An entity's position in the world.</summary>
    /// <param name="s">The scene.</param>
    /// <param name="id">The entity.</param>
    /// <param name="preview">Transforms being dragged.</param>
    public static Vector3 WorldPosition(SceneDocument s, Guid id, IReadOnlyDictionary<Guid, Transform>? preview) => World(s, id, preview).Translation;

    /// <summary>Turn a world matrix back into a local transform under a parent.</summary>
    /// <param name="world">The world matrix.</param>
    /// <param name="parentWorld">The parent's.</param>
    public static Transform ToLocal(Matrix4x4 world, Matrix4x4 parentWorld)
    {
        Matrix4x4 local = Matrix4x4.Invert(parentWorld, out Matrix4x4 inv) ? world * inv : world;
        Matrix4x4.Decompose(local, out Vector3 s, out Quaternion r, out Vector3 t);
        r = Quaternion.Normalize(r);
        return new Transform(new Koto.Math.Vec3d(Round(t.X), Round(t.Y), Round(t.Z)), new Koto.Math.Quatd(Round(r.X), Round(r.Y), Round(r.Z), Round(r.W)), new Koto.Math.Vec3d(Round(s.X), Round(s.Y), Round(s.Z)));
    }

    /// <summary>Round a single-precision value to what it means (6 significant digits), so files do not fill with float noise.</summary>
    /// <param name="v">The value.</param>
    public static double Round(float v) => double.Parse(v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A unit quaternion from Euler angles in degrees (X then Y then Z, as Unity shows them).</summary>
    /// <param name="deg">The angles.</param>
    public static Quaternion FromEuler(Vector3 deg)
    {
        Vector3 r = deg * (MathF.PI / 180f);
        Matrix4x4 m = Matrix4x4.CreateRotationZ(r.Z) * Matrix4x4.CreateRotationX(r.X) * Matrix4x4.CreateRotationY(r.Y);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }

    /// <summary>Euler angles in degrees from a quaternion (the inverse of <see cref="FromEuler"/>).</summary>
    /// <param name="q">The rotation.</param>
    public static Vector3 ToEuler(Quaternion q)
    {
        Matrix4x4 m = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(q));
        float x = MathF.Asin(System.Math.Clamp(-m.M32, -1f, 1f));
        float y, z;
        if (MathF.Abs(m.M32) < 0.9999f)
        {
            y = MathF.Atan2(m.M31, m.M33);
            z = MathF.Atan2(m.M12, m.M22);
        }
        else
        {
            y = MathF.Atan2(-m.M13, m.M11);
            z = 0;
        }

        return new Vector3(x, y, z) * (180f / MathF.PI);
    }
}
