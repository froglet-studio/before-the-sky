using System.Numerics;

namespace Koto.Runtime.View;

/// <summary>A run of a mesh's indices drawn with one material.</summary>
/// <param name="FirstIndex">First index.</param>
/// <param name="IndexCount">How many.</param>
/// <param name="Material">Which of the draw's materials.</param>
public readonly record struct ViewSubMesh(int FirstIndex, int IndexCount, int Material);

/// <summary>
/// A mesh a game's view built: interleaved vertices (position, normal, uv: 8 floats, the renderer's layout), 32-bit
/// indices with counter-clockwise front faces, and runs by material. The host uploads it once and keeps it by
/// reference until the view drops it.
/// </summary>
/// <param name="Name">Its name, for reports.</param>
/// <param name="Vertices">Interleaved position, normal, uv.</param>
/// <param name="Indices">Triangles.</param>
/// <param name="SubMeshes">Runs by material.</param>
public sealed record ViewMesh(string Name, float[] Vertices, uint[] Indices, IReadOnlyList<ViewSubMesh> SubMeshes);

/// <summary>
/// Builds a <see cref="ViewMesh"/> from simple solids (boxes, cylinders, cones, spheres, tori, rings, tubes), each
/// placed by a matrix and given a material slot. A model built from parts becomes one mesh with one run per slot.
/// </summary>
/// <param name="name">The mesh's name.</param>
public sealed class MeshBuilder(string name)
{
    private readonly SortedDictionary<int, (List<float> V, List<uint> I)> slots = [];

    /// <summary>Add a box.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="size">Full size on each axis.</param>
    /// <param name="at">Where (applied after the size).</param>
    public MeshBuilder Box(int slot, Vector3 size, Matrix4x4 at)
    {
        Vector3 h = size / 2;
        ReadOnlySpan<Vector3> n = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        foreach (Vector3 f in n)
        {
            Vector3 u = MathF.Abs(f.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 v = Vector3.Cross(f, u);
            u = Vector3.Cross(v, f);
            Vector3 c = f * h;
            Vector3 hu = u * Vector3.Dot(Vector3.Abs(u), h);
            Vector3 hv = v * Vector3.Dot(Vector3.Abs(v), h);
            Quad(slot, at, c - hu - hv, c + hu - hv, c + hu + hv, c - hu + hv, f);
        }

        return this;
    }

    /// <summary>Add a cylinder or cone frustum along +y, centred on the origin.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="bottom">Radius at the bottom.</param>
    /// <param name="top">Radius at the top.</param>
    /// <param name="height">Height.</param>
    /// <param name="segments">Sides.</param>
    /// <param name="at">Where.</param>
    /// <param name="caps">Close the ends.</param>
    public MeshBuilder Cylinder(int slot, float bottom, float top, float height, int segments, Matrix4x4 at, bool caps = true)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        float y0 = -height / 2, y1 = height / 2;
        float slope = (bottom - top) / height;
        uint start = (uint)(vs.Count / 8);
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * MathF.Tau;
            float cx = MathF.Sin(a), cz = MathF.Cos(a);
            var nrm = Vector3.Normalize(new Vector3(cx, slope, cz));
            Vert(vs, at, new Vector3(cx * bottom, y0, cz * bottom), nrm, new Vector2(i / (float)segments, 1));
            Vert(vs, at, new Vector3(cx * top, y1, cz * top), nrm, new Vector2(i / (float)segments, 0));
        }

        for (int i = 0; i < segments; i++)
        {
            uint a = start + (uint)(i * 2), b = a + 2;
            ids.AddRange([a, b, a + 1, b, b + 1, a + 1]);
        }

        if (caps)
        {
            if (bottom > 0)
            {
                Fan(slot, at, y0, bottom, segments, -Vector3.UnitY);
            }

            if (top > 0)
            {
                Fan(slot, at, y1, top, segments, Vector3.UnitY);
            }
        }

        return this;
    }

    /// <summary>Add a sphere (or a squashed one, through the matrix).</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="radius">Radius.</param>
    /// <param name="segments">Around; half as many rings.</param>
    /// <param name="at">Where.</param>
    public MeshBuilder Sphere(int slot, float radius, int segments, Matrix4x4 at)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        int rings = System.Math.Max(3, segments / 2);
        uint start = (uint)(vs.Count / 8);
        for (int r = 0; r <= rings; r++)
        {
            float phi = r / (float)rings * MathF.PI;
            for (int s = 0; s <= segments; s++)
            {
                float th = s / (float)segments * MathF.Tau;
                var n = new Vector3(MathF.Sin(phi) * MathF.Sin(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Cos(th));
                Vert(vs, at, n * radius, n, new Vector2(s / (float)segments, r / (float)rings));
            }
        }

        uint row = (uint)segments + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                uint a = start + ((uint)r * row) + (uint)s, b = a + row;
                ids.AddRange([a, b, a + 1, a + 1, b, b + 1]);
            }
        }

        return this;
    }

    /// <summary>Add a torus lying in the xz plane.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="radius">Ring radius.</param>
    /// <param name="tube">Tube radius.</param>
    /// <param name="segments">Around the ring.</param>
    /// <param name="sides">Around the tube.</param>
    /// <param name="at">Where.</param>
    public MeshBuilder Torus(int slot, float radius, float tube, int segments, int sides, Matrix4x4 at)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        uint start = (uint)(vs.Count / 8);
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * MathF.Tau;
            var c = new Vector3(MathF.Sin(a), 0, MathF.Cos(a));
            for (int j = 0; j <= sides; j++)
            {
                float b = j / (float)sides * MathF.Tau;
                Vector3 n = (c * MathF.Cos(b)) + (Vector3.UnitY * MathF.Sin(b));
                Vert(vs, at, (c * radius) + (n * tube), n, new Vector2(i / (float)segments, j / (float)sides));
            }
        }

        uint row = (uint)sides + 1;
        for (int i = 0; i < segments; i++)
        {
            for (int j = 0; j < sides; j++)
            {
                uint a = start + ((uint)i * row) + (uint)j, b = a + row;
                ids.AddRange([a, b, a + 1, a + 1, b, b + 1]);
            }
        }

        return this;
    }

    /// <summary>Add a flat ring (an annulus) in the xz plane, facing up; dashes when <paramref name="dashes"/> is above 0.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="inner">Inner radius.</param>
    /// <param name="outer">Outer radius.</param>
    /// <param name="segments">Steps around.</param>
    /// <param name="at">Where.</param>
    /// <param name="dashes">Gaps: every other step of this many is left out; 0 for a solid ring.</param>
    public MeshBuilder Ring(int slot, float inner, float outer, int segments, Matrix4x4 at, int dashes = 0)
    {
        for (int i = 0; i < segments; i++)
        {
            if (dashes > 0 && (i * dashes * 2 / segments) % 2 == 1)
            {
                continue;
            }

            float a0 = i / (float)segments * MathF.Tau, a1 = (i + 1) / (float)segments * MathF.Tau;
            Vector3 d0 = new(MathF.Sin(a0), 0, MathF.Cos(a0)), d1 = new(MathF.Sin(a1), 0, MathF.Cos(a1));
            Quad(slot, at, d0 * inner, d0 * outer, d1 * outer, d1 * inner, Vector3.UnitY);
        }

        return this;
    }

    /// <summary>Add a round tube from one point to another.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="a">One end.</param>
    /// <param name="b">The other.</param>
    /// <param name="radius">Radius.</param>
    /// <param name="segments">Sides.</param>
    /// <param name="at">Where (applied after placing the tube).</param>
    public MeshBuilder Tube(int slot, Vector3 a, Vector3 b, float radius, int segments, Matrix4x4 at)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-6f)
        {
            return this;
        }

        Matrix4x4 place = Matrix4x4.CreateFromQuaternion(FromTo(Vector3.UnitY, d / len)) * Matrix4x4.CreateTranslation((a + b) / 2);
        return Cylinder(slot, radius, radius, len, segments, place * at);
    }

    /// <summary>Add a quad (two triangles), corners counter-clockwise seen from the front.</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="at">Where.</param>
    /// <param name="p0">Corner.</param>
    /// <param name="p1">Corner.</param>
    /// <param name="p2">Corner.</param>
    /// <param name="p3">Corner.</param>
    /// <param name="normal">Facing.</param>
    public MeshBuilder Quad(int slot, Matrix4x4 at, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        uint s = (uint)(vs.Count / 8);
        Vert(vs, at, p0, normal, new Vector2(0, 0));
        Vert(vs, at, p1, normal, new Vector2(1, 0));
        Vert(vs, at, p2, normal, new Vector2(1, 1));
        Vert(vs, at, p3, normal, new Vector2(0, 1));
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) >= 0)
        {
            ids.AddRange([s, s + 1, s + 2, s, s + 2, s + 3]);
        }
        else
        {
            ids.AddRange([s, s + 2, s + 1, s, s + 3, s + 2]);
        }

        return this;
    }

    /// <summary>Add raw vertices and triangles to a slot (a height field, a custom shape).</summary>
    /// <param name="slot">Material slot.</param>
    /// <param name="vertices">Interleaved position, normal, uv.</param>
    /// <param name="indices">Triangles, from 0 for these vertices.</param>
    public MeshBuilder Raw(int slot, ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        uint s = (uint)(vs.Count / 8);
        foreach (float f in vertices)
        {
            vs.Add(f);
        }

        foreach (uint i in indices)
        {
            ids.Add(i + s);
        }

        return this;
    }

    /// <summary>The mesh.</summary>
    public ViewMesh Build()
    {
        var v = new List<float>();
        var idx = new List<uint>();
        var subs = new List<ViewSubMesh>();
        foreach ((int slot, (List<float> vs, List<uint> ids)) in slots)
        {
            uint baseVertex = (uint)(v.Count / 8);
            subs.Add(new ViewSubMesh(idx.Count, ids.Count, slot));
            v.AddRange(vs);
            foreach (uint i in ids)
            {
                idx.Add(i + baseVertex);
            }
        }

        return new ViewMesh(name, [.. v], [.. idx], subs);
    }

    /// <summary>The rotation taking one unit direction to another.</summary>
    /// <param name="from">From.</param>
    /// <param name="to">To.</param>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        float d = Vector3.Dot(from, to);
        if (d > 0.99999f)
        {
            return Quaternion.Identity;
        }

        if (d < -0.99999f)
        {
            Vector3 axis = MathF.Abs(from.X) < 0.9f ? Vector3.Cross(Vector3.UnitX, from) : Vector3.Cross(Vector3.UnitZ, from);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
        }

        Vector3 c = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(c, 1 + d));
    }

    private void Fan(int slot, Matrix4x4 at, float y, float r, int segments, Vector3 n)
    {
        (List<float> vs, List<uint> ids) = Slot(slot);
        uint c = (uint)(vs.Count / 8);
        Vert(vs, at, new Vector3(0, y, 0), n, new Vector2(0.5f, 0.5f));
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * MathF.Tau;
            Vert(vs, at, new Vector3(MathF.Sin(a) * r, y, MathF.Cos(a) * r), n, new Vector2(0.5f + (MathF.Sin(a) / 2), 0.5f + (MathF.Cos(a) / 2)));
        }

        for (int i = 0; i < segments; i++)
        {
            uint a = c + 1 + (uint)i;
            if (n.Y > 0)
            {
                ids.AddRange([c, a, a + 1]);
            }
            else
            {
                ids.AddRange([c, a + 1, a]);
            }
        }
    }

    private (List<float> V, List<uint> I) Slot(int slot)
    {
        if (!slots.TryGetValue(slot, out var s))
        {
            s = ([], []);
            slots[slot] = s;
        }

        return s;
    }

    private static void Vert(List<float> vs, Matrix4x4 at, Vector3 p, Vector3 n, Vector2 uv)
    {
        Vector3 wp = Vector3.Transform(p, at);
        Vector3 wn = Vector3.TransformNormal(n, at);
        float l = wn.Length();
        wn = l > 1e-8f ? wn / l : Vector3.UnitY;
        vs.AddRange([wp.X, wp.Y, wp.Z, wn.X, wn.Y, wn.Z, uv.X, uv.Y]);
    }
}
