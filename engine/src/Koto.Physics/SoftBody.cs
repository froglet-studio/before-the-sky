using Koto.Math;

namespace Koto.Physics;

/// <summary>A block of soft or plastic material: a lattice of point particles held by links.</summary>
/// <param name="Particles">Particles by index x + nx·(y + ny·z).</param>
/// <param name="Links">The links between them.</param>
/// <param name="Nx">Particles along x.</param>
/// <param name="Ny">Particles along y.</param>
/// <param name="Nz">Particles along z.</param>
public sealed record SoftLattice(Body[] Particles, Joint[] Links, int Nx, int Ny, int Nz)
{
    /// <summary>The particle at a lattice index.</summary>
    /// <param name="x">0 to Nx − 1.</param>
    /// <param name="y">0 to Ny − 1.</param>
    /// <param name="z">0 to Nz − 1.</param>
    public Body At(int x, int y, int z) => Particles[x + (Nx * (y + (Ny * z)))];

    /// <summary>How many links have not broken.</summary>
    public int Intact
    {
        get
        {
            int n = 0;
            foreach (var l in Links)
            {
                n += l.Broken ? 0 : 1;
            }

            return n;
        }
    }
}

/// <summary>Builds soft and plastic material from a physics material.</summary>
public static class SoftBody
{
    private static readonly (int X, int Y, int Z)[] Offsets =
    [
        (1, 0, 0), (0, 1, 0), (0, 0, 1),
        (1, 1, 0), (1, -1, 0), (1, 0, 1), (1, 0, -1), (0, 1, 1), (0, 1, -1),
        (1, 1, 1), (1, 1, -1), (1, -1, 1), (1, -1, -1),
    ];

    /// <summary>
    /// A block of nx·ny·nz particles at a spacing, linked to their neighbours along the axes and the diagonals.
    /// Each link's stiffness comes from the material's Young's modulus (k = E·A / L with A the spacing squared); its
    /// yield and break strains from the material's yield and break stresses. Below yield it springs back; past yield
    /// the rest shape moves (a dent stays); past break the link snaps.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="min">The block's low corner (the first particle's centre).</param>
    /// <param name="nx">Particles along x.</param>
    /// <param name="ny">Particles along y.</param>
    /// <param name="nz">Particles along z.</param>
    /// <param name="spacing">Metres between particles.</param>
    /// <param name="material">The material.</param>
    public static SoftLattice Block(PhysicsWorld world, Vec3d min, int nx, int ny, int nz, double spacing, PhysMaterial material)
    {
        int group = world.NewGroup();
        double mass = material.Density * spacing * spacing * spacing;
        var ps = new Body[nx * ny * nz];
        for (int z = 0; z < nz; z++)
        {
            for (int y = 0; y < ny; y++)
            {
                for (int x = 0; x < nx; x++)
                {
                    var b = world.AddBody(Shape.Sphere(spacing * 0.5), min + new Vec3d(x * spacing, y * spacing, z * spacing), material, mass);
                    b.LockRotation = true;
                    b.Group = group;
                    ps[x + (nx * (y + (ny * z)))] = b;
                }
            }
        }

        var links = new List<Joint>();
        for (int z = 0; z < nz; z++)
        {
            for (int y = 0; y < ny; y++)
            {
                for (int x = 0; x < nx; x++)
                {
                    foreach (var (dx, dy, dz) in Offsets)
                    {
                        int x2 = x + dx, y2 = y + dy, z2 = z + dz;
                        if (x2 < 0 || x2 >= nx || y2 < 0 || y2 >= ny || z2 < 0 || z2 >= nz)
                        {
                            continue;
                        }

                        var j = world.AddJoint(JointKind.Link, ps[x + (nx * (y + (ny * z)))], ps[x2 + (nx * (y2 + (ny * z2)))], Vec3d.Zero, Vec3d.Zero);
                        j.Compliance = material.Stiffness > 0 ? j.RestLength / (material.Stiffness * spacing * spacing) : 0;
                        j.YieldStrain = material.YieldStrain;
                        j.BreakStrain = material.BreakStrain;
                        links.Add(j);
                    }
                }
            }
        }

        return new SoftLattice(ps, [.. links], nx, ny, nz);
    }
}
