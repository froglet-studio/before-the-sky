namespace Koto.Render.Assets;

/// <summary>
/// Built-in meshes a scene can name without a file (<c>koto:cube</c>, <c>koto:plane</c>, <c>koto:sphere</c>), for test
/// scenes, blocking out and bars. Each is one unit across, centred on the origin (the plane lies on y = 0).
/// </summary>
public static class Primitives
{
    private static readonly Lazy<MeshData> CubeMesh = new(MakeCube);
    private static readonly Lazy<MeshData> PlaneMesh = new(MakePlane);
    private static readonly Lazy<MeshData> SphereMesh = new(() => MakeSphere(32, 16));

    /// <summary>A 1 m cube.</summary>
    public static MeshData Cube => CubeMesh.Value;

    /// <summary>A 1 m square on y = 0, facing up.</summary>
    public static MeshData Plane => PlaneMesh.Value;

    /// <summary>A sphere 1 m across.</summary>
    public static MeshData Sphere => SphereMesh.Value;

    /// <summary>A built-in mesh by name, or null.</summary>
    /// <param name="name">koto:cube, koto:plane or koto:sphere.</param>
    public static MeshData? Named(string name) => name switch
    {
        "koto:cube" => Cube,
        "koto:plane" => Plane,
        "koto:sphere" => Sphere,
        _ => null,
    };

    private static MeshData MakeCube()
    {
        var v = new List<float>();
        var idx = new List<uint>();

        // each face: normal, then two axes spanning it (u × v = normal, so the winding is counter-clockwise)
        (float[] N, float[] U, float[] V)[] faces =
        [
            ([1, 0, 0], [0, 0, -1], [0, 1, 0]),
            ([-1, 0, 0], [0, 0, 1], [0, 1, 0]),
            ([0, 1, 0], [1, 0, 0], [0, 0, -1]),
            ([0, -1, 0], [1, 0, 0], [0, 0, 1]),
            ([0, 0, 1], [1, 0, 0], [0, 1, 0]),
            ([0, 0, -1], [-1, 0, 0], [0, 1, 0]),
        ];
        foreach ((float[] n, float[] u, float[] w) in faces)
        {
            uint b = (uint)(v.Count / MeshData.VertexFloats);
            foreach ((float su, float sv) in (ReadOnlySpan<(float, float)>)[(-1, -1), (1, -1), (1, 1), (-1, 1)])
            {
                for (int k = 0; k < 3; k++)
                {
                    v.Add((0.5f * n[k]) + (0.5f * su * u[k]) + (0.5f * sv * w[k]));
                }

                v.AddRange(n);
                v.Add((su + 1) / 2);
                v.Add((1 - sv) / 2);
            }

            idx.AddRange([b, b + 1, b + 2, b, b + 2, b + 3]);
        }

        return new MeshData("koto:cube", [.. v], [.. idx]);
    }

    private static MeshData MakePlane() => new(
        "koto:plane",
        [
            -0.5f, 0, 0.5f, 0, 1, 0, 0, 1,
            0.5f, 0, 0.5f, 0, 1, 0, 1, 1,
            0.5f, 0, -0.5f, 0, 1, 0, 1, 0,
            -0.5f, 0, -0.5f, 0, 1, 0, 0, 0,
        ],
        [0, 1, 2, 0, 2, 3]);

    private static MeshData MakeSphere(int segments, int rings)
    {
        var v = new List<float>();
        var idx = new List<uint>();
        for (int r = 0; r <= rings; r++)
        {
            float theta = MathF.PI * r / rings;
            for (int s = 0; s <= segments; s++)
            {
                float phi = 2 * MathF.PI * s / segments;
                float x = MathF.Sin(theta) * MathF.Cos(phi), y = MathF.Cos(theta), z = -MathF.Sin(theta) * MathF.Sin(phi);
                v.AddRange([0.5f * x, 0.5f * y, 0.5f * z, x, y, z, (float)s / segments, (float)r / rings]);
            }
        }

        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                uint a = (uint)((r * (segments + 1)) + s), b = a + (uint)segments + 1;
                idx.AddRange([a, b, a + 1, a + 1, b, b + 1]);
            }
        }

        return new MeshData("koto:sphere", [.. v], [.. idx]);
    }
}
