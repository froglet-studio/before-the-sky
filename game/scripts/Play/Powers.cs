using System.Numerics;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Runtime.View;
using Koto.Sim;

namespace BeforeTheSky.Play;

/// <summary>
/// A lump of soft ore on the land that keeps every dent (plastic, like the engine's plastic material): ramming it or
/// sinking the ground under it presses it in where it was struck, and once it is pressed in far enough it cracks open
/// for shards.
/// </summary>
public sealed class Boulder
{
    /// <summary>Rings and segments of its sphere.</summary>
    public const int Rings = 12, Segs = 20;

    /// <summary>Its id.</summary>
    public int Id;

    /// <summary>Where its centre is.</summary>
    public double X, Y, Z;

    /// <summary>Radius, metres.</summary>
    public double R;

    /// <summary>How far each vertex is pressed in, metres.</summary>
    public float[] Dent = new float[(Rings + 1) * (Segs + 1)];

    /// <summary>Bumped on every dent, so the view rebuilds its mesh.</summary>
    public int Version;

    /// <summary>Seconds before it can be dented again by the craft.</summary>
    public double Cool;

    /// <summary>Cracked open (gone).</summary>
    public bool Cracked;

    /// <summary>A vertex's unit direction from the centre.</summary>
    /// <param name="r">Ring.</param>
    /// <param name="s">Segment.</param>
    public static Vector3 Dir(int r, int s)
    {
        float phi = r / (float)Rings * MathF.PI, th = s / (float)Segs * MathF.Tau;
        return new Vector3(MathF.Sin(phi) * MathF.Sin(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Cos(th));
    }

    /// <summary>The mean dent as a share of the radius.</summary>
    public double Pressed => Dent.Average() / R;

    /// <summary>Press it in around a direction (from the centre toward the blow).</summary>
    /// <param name="toward">Unit direction from the centre to where it was struck.</param>
    /// <param name="depth">How deep at the centre of the blow, metres.</param>
    /// <param name="spread">Higher is a narrower blow.</param>
    public void Press(Vector3 toward, float depth, float spread = 3)
    {
        for (int r = 0; r <= Rings; r++)
        {
            for (int s = 0; s <= Segs; s++)
            {
                float d = Vector3.Dot(Dir(r, s), toward);
                if (d <= 0)
                {
                    continue;
                }

                int k = (r * (Segs + 1)) + s;
                Dent[k] = MathF.Min((float)R * 0.6f, Dent[k] + (depth * MathF.Pow(d, spread)));
            }
        }

        Version++;
    }

    /// <summary>Its mesh as it is now: the sphere with every dent, normals from the dented faces.</summary>
    public ViewMesh Mesh()
    {
        int n = (Rings + 1) * (Segs + 1);
        var pos = new Vector3[n];
        for (int r = 0; r <= Rings; r++)
        {
            for (int s = 0; s <= Segs; s++)
            {
                int k = (r * (Segs + 1)) + s;
                pos[k] = Dir(r, s) * ((float)R - Dent[k]);
            }
        }

        var idx = new List<uint>();
        for (int r = 0; r < Rings; r++)
        {
            for (int s = 0; s < Segs; s++)
            {
                uint a = (uint)((r * (Segs + 1)) + s), b = a + Segs + 1;
                idx.AddRange([a, b, a + 1, a + 1, b, b + 1]);
            }
        }

        var nrm = new Vector3[n];
        for (int i = 0; i < idx.Count; i += 3)
        {
            Vector3 p0 = pos[idx[i]], p1 = pos[idx[i + 1]], p2 = pos[idx[i + 2]];
            Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
            nrm[idx[i]] += fn;
            nrm[idx[i + 1]] += fn;
            nrm[idx[i + 2]] += fn;
        }

        var v = new float[n * 8];
        for (int k = 0; k < n; k++)
        {
            Vector3 nn = nrm[k].LengthSquared() > 1e-12f ? Vector3.Normalize(nrm[k]) : Vector3.Normalize(pos[k] + new Vector3(0, 1e-3f, 0));
            v[k * 8] = pos[k].X;
            v[(k * 8) + 1] = pos[k].Y;
            v[(k * 8) + 2] = pos[k].Z;
            v[(k * 8) + 3] = nn.X;
            v[(k * 8) + 4] = nn.Y;
            v[(k * 8) + 5] = nn.Z;
        }

        return new MeshBuilder($"boulder-{Id}").Raw(0, v, [.. idx]).Build();
    }
}

/// <summary>A workshop on the land: drive into its ring and hold still to craft its recipe.</summary>
public sealed class Workshop
{
    /// <summary>Its id.</summary>
    public int Id;

    /// <summary>Where.</summary>
    public double X, Z;

    /// <summary>What it makes.</summary>
    public required Recipe Recipe;

    /// <summary>Seconds held still in its ring (crafting at <see cref="Recipe.Seconds"/>).</summary>
    public double Held;

    /// <summary>The ring's radius, metres.</summary>
    public const double Radius = 7;
}

/// <summary>A recipe: what it costs and what it does.</summary>
/// <param name="Name">What the HUD calls it.</param>
/// <param name="Element">The element its structure belongs to (M, C, S, T): its colour.</param>
/// <param name="Ore">Ore it costs.</param>
/// <param name="Shards">Shards it costs.</param>
/// <param name="Does">One line on what it does.</param>
/// <param name="Seconds">How long to hold still for it.</param>
public sealed record Recipe(string Name, char Element, int Ore, int Shards, string Does, double Seconds = 1.2)
{
    /// <summary>Hull plating: mends a third of the hull.</summary>
    public static readonly Recipe Plating = new("Hull plating", 'M', 2, 0, "mends a third of the hull");

    /// <summary>A charge cell: one more element charge held, and a charge now.</summary>
    public static readonly Recipe Cell = new("Charge cell", 'C', 1, 10, "+1 element charge you can hold");

    /// <summary>A time spring: Time's haste lasts longer.</summary>
    public static readonly Recipe Spring = new("Time spring", 'T', 3, 0, "Time haste lasts 2 s longer");

    /// <summary>A fold lens: Space carves a wider pit.</summary>
    public static readonly Recipe Lens = new("Fold lens", 'S', 2, 5, "Space carves wider and deeper");

    /// <summary>Every recipe, in the order workshops are laid.</summary>
    public static readonly Recipe[] All = [Plating, Cell, Spring, Lens];
}

/// <summary>
/// The element powers, Koto's own on top of the prototype's sim, each shaping the world as its element does:
/// <b>Mass</b> grows the land (a ramp rises ahead of the craft), <b>Space</b> carves it away (a pit drops ahead that
/// stuns and hurts foes in it and crushes ore), <b>Time</b> hastens the craft for a few seconds. Charge is the
/// prototype's Arc cast. Soft ore boulders across the land deform where they are struck and crack for ore; workshops
/// turn ore and shards into a few simple upgrades. Charges: three to start, one back on every beat.
/// </summary>
public sealed class ShapePowers
{
    /// <summary>Charges held at most to start (cells raise it).</summary>
    public const int MaxCharges = 3;

    /// <summary>Charges held at most now.</summary>
    public int Cap = MaxCharges;

    /// <summary>Charges now.</summary>
    public int Charges = 2;

    /// <summary>Ore carried (the inventory, with what was crafted).</summary>
    public int Ore;

    /// <summary>What was crafted this mission, by name, with counts.</summary>
    public SortedDictionary<string, int> Crafted = new(StringComparer.Ordinal);

    /// <summary>The workshops.</summary>
    public List<Workshop> Workshops = [];

    /// <summary>Seconds of Time haste left.</summary>
    public double Haste;

    /// <summary>How long a haste lasts.</summary>
    public double HasteFor = 4;

    /// <summary>Space's pit radius.</summary>
    public double PitR = 6.5;

    /// <summary>The last thing crafted, for the HUD, or null.</summary>
    public string? Made;

    /// <summary>The ore boulders.</summary>
    public List<Boulder> Boulders = [];

    /// <summary>The last power used ("raise", "sink") and seconds since, for the HUD.</summary>
    public string? Last;

    /// <summary>Seconds since the last power.</summary>
    public double LastT = 99;

    /// <summary>Ore cracked this mission.</summary>
    public int Cracked;

    private int beat;

    /// <summary>Lay the boulders for a mission, from its seed (their own stream, so the sim's streams never move).</summary>
    /// <param name="m">The mission.</param>
    public static ShapePowers For(Mission m)
    {
        var p = new ShapePowers { beat = m.Beat.N };
        uint rng = (uint)((m.Seed * 7919) ^ 0x5eed0b1d);
        int id = 1;
        for (int tries = 0; tries < 200 && p.Boulders.Count < 12; tries++)
        {
            double x = 60 + (Mulberry32.Next(ref rng) * 392), z = 60 + (Mulberry32.Next(ref rng) * 392);
            double r = 2.2 + (Mulberry32.Next(ref rng) * 1.6);
            double h = m.Land.H(x, z);
            bool clear = System.Math.Abs(x - m.Craft.P.X) + System.Math.Abs(z - m.Craft.P.Z) > 30 && m.Posts.TrueForAll(q => System.Math.Abs(q.X - x) + System.Math.Abs(q.Z - z) > 20);
            if (h < m.Land.Water + 1.5 || !clear)
            {
                continue;
            }

            p.Boulders.Add(new Boulder { Id = id++, X = x, Y = h + (r * 0.55), Z = z, R = r });
        }

        // a workshop of each kind, on open, dry ground away from the start and the goals
        for (int tries = 0; tries < 400 && p.Workshops.Count < Recipe.All.Length; tries++)
        {
            double x = 70 + (Mulberry32.Next(ref rng) * 372), z = 70 + (Mulberry32.Next(ref rng) * 372);
            double h = m.Land.H(x, z);
            double slope = System.Math.Abs(m.Land.H(x + 6, z) - m.Land.H(x - 6, z)) + System.Math.Abs(m.Land.H(x, z + 6) - m.Land.H(x, z - 6));
            bool clear = System.Math.Abs(x - m.Craft.P.X) + System.Math.Abs(z - m.Craft.P.Z) > 40 && m.Posts.TrueForAll(q => System.Math.Abs(q.X - x) + System.Math.Abs(q.Z - z) > 30) &&
                p.Workshops.TrueForAll(w => System.Math.Abs(w.X - x) + System.Math.Abs(w.Z - z) > 80);
            if (h < m.Land.Water + 1.5 || slope > 4 || !clear)
            {
                continue;
            }

            p.Workshops.Add(new Workshop { Id = p.Workshops.Count + 1, X = x, Z = z, Recipe = Recipe.All[p.Workshops.Count] });
        }

        return p;
    }

    /// <summary>One step: charges back on the beat, a power if one was pressed, and the craft against the ore.</summary>
    /// <param name="m">The mission.</param>
    /// <param name="power">"mass", "space", "time" or null.</param>
    /// <param name="dt">Seconds.</param>
    public void Step(Mission m, string? power, double dt)
    {
        LastT += dt;
        if (m.Beat.N != beat)
        {
            beat = m.Beat.N;
            Charges = System.Math.Min(Cap, Charges + 1);
        }

        Craft c = m.Craft;
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double hl = System.Math.Max(1e-6, System.Math.Sqrt((fwd.X * fwd.X) + (fwd.Z * fwd.Z)));
        double fx = fwd.X / hl, fz = fwd.Z / hl, yaw = System.Math.Atan2(fx, fz);
        if (power is not null && Charges > 0)
        {
            Charges--;
            Last = power;
            LastT = 0;
            if (power == "time")
            {
                Haste = HasteFor;
                m.Tell(EventKind.Turbo, c.P.X, c.P.Y, c.P.Z, 1);
            }
            else if (power == "mass")
            {
                m.Land.Cast(new LandCast { Kind = ShapeKind.Ramp, X = c.P.X + (fx * 15), Z = c.P.Z + (fz * 15), Yaw = yaw, R = 4.2, H = 3.4, Len = 12, Dur = 0.35 });
                m.Tell(EventKind.Cast, c.P.X + (fx * 15), c.P.Y, c.P.Z + (fz * 15), 1);
            }
            else
            {
                double x = c.P.X + (fx * 13), z = c.P.Z + (fz * 13);
                m.Land.Cast(new LandCast { Kind = ShapeKind.Crater, X = x, Z = z, R = PitR, H = PitR * 0.5, Dur = 0.25 });
                m.Tell(EventKind.Slam, x, m.Land.H(x, z), z, 2);
                foreach (Foe f in m.Foes)
                {
                    if (f.Alive && Dist(f.X, f.Z, x, z) < PitR + 2)
                    {
                        f.Still = System.Math.Max(f.Still, 1);
                        m.Strike(f, f.Def.Boss ? 2 : 3, "sink");
                    }
                }

                foreach (Boulder b in Boulders)
                {
                    double d = Dist(b.X, b.Z, x, z);
                    if (!b.Cracked && d < 10)
                    {
                        // the ground drops out from under it: it is pressed from below and from the pit's side
                        b.Press(new Vector3(0, -1, 0), (float)(b.R * 0.5));
                        b.Press(Vector3.Normalize(new Vector3((float)(x - b.X), 0.01f, (float)(z - b.Z))), (float)(b.R * 0.35 * (1 - (d / 10))));
                        Crack(m, b);
                    }
                }
            }
        }

        // Time: the craft runs fast; a push along the nose while the throttle is open, up to 12 m/s over its pace
        if (Haste > 0)
        {
            Haste -= dt;
            double sp = System.Math.Sqrt((c.V.X * c.V.X) + (c.V.Z * c.V.Z));
            if (sp < 45)
            {
                c.V = new Vec3d(c.V.X + (fx * 9 * dt), c.V.Y, c.V.Z + (fz * 9 * dt));
            }
        }

        StepWorkshops(m, dt);
        foreach (Boulder b in Boulders)
        {
            if (b.Cracked)
            {
                continue;
            }

            b.Cool = System.Math.Max(0, b.Cool - dt);
            double dx = b.X - c.P.X, dz = b.Z - c.P.Z, dy = b.Y - c.P.Y;
            double reach = b.R + 1.4;
            double d = System.Math.Sqrt((dx * dx) + (dz * dz));
            if (d >= reach || System.Math.Abs(dy) > b.R + 1.5 || d < 1e-6)
            {
                continue;
            }

            double nx = dx / d, nz = dz / d;
            double closing = (c.V.X * nx) + (c.V.Z * nz);

            // keep the craft out of the ore, and take away its speed into it
            c.P = new Vec3d(c.P.X - (nx * (reach - d)), c.P.Y, c.P.Z - (nz * (reach - d)));
            if (closing > 0)
            {
                c.V = new Vec3d(c.V.X - (nx * closing * 1.3), c.V.Y, c.V.Z - (nz * closing * 1.3));
            }

            if (closing > 4 && b.Cool <= 0)
            {
                // a plastic dent: deeper the faster the ram, more under boost
                float depth = (float)System.Math.Min(b.R * 0.4, closing * 0.05 * (c.Boost > 0 ? 1.8 : 1));
                b.Press(Vector3.Normalize(new Vector3((float)-nx, 0.15f, (float)-nz)), depth);
                b.Cool = 0.35;
                m.Tell(EventKind.Ram, b.X, b.Y, b.Z, closing);
                Crack(m, b);
            }
        }
    }

    private void Crack(Mission m, Boulder b)
    {
        if (b.Cracked || b.Pressed < 0.16)
        {
            return;
        }

        b.Cracked = true;
        Cracked++;
        Ore += 2;
        m.Shards += 3;
        m.Score += 40;
        m.Tell(EventKind.Shard, b.X, b.Y, b.Z, 3);
    }

    /// <summary>Whether a recipe can be paid for now.</summary>
    /// <param name="m">The mission.</param>
    /// <param name="r">The recipe.</param>
    public bool Affords(Mission m, Recipe r) => Ore >= r.Ore && m.Shards >= r.Shards;

    private void StepWorkshops(Mission m, double dt)
    {
        Craft c = m.Craft;
        double sp = System.Math.Sqrt((c.V.X * c.V.X) + (c.V.Z * c.V.Z));
        foreach (Workshop w in Workshops)
        {
            bool inRing = Dist(w.X, w.Z, c.P.X, c.P.Z) < Workshop.Radius;
            if (!inRing || sp > 4 || !Affords(m, w.Recipe))
            {
                w.Held = 0;
                continue;
            }

            w.Held += dt;
            if (w.Held < w.Recipe.Seconds)
            {
                continue;
            }

            w.Held = -2;
            Ore -= w.Recipe.Ore;
            m.Shards -= w.Recipe.Shards;
            Crafted[w.Recipe.Name] = Crafted.GetValueOrDefault(w.Recipe.Name) + 1;
            Made = w.Recipe.Name;
            if (w.Recipe == Recipe.Plating)
            {
                m.Hull = System.Math.Min(m.MaxHull, m.Hull + (m.MaxHull / 3));
            }
            else if (w.Recipe == Recipe.Cell)
            {
                Cap++;
                Charges = System.Math.Min(Cap, Charges + 1);
            }
            else if (w.Recipe == Recipe.Spring)
            {
                HasteFor += 2;
            }
            else if (w.Recipe == Recipe.Lens)
            {
                PitR += 1.5;
            }

            m.Tell(EventKind.Mint, w.X, m.Land.H(w.X, w.Z), w.Z, 1);
        }
    }

    private static double Dist(double ax, double az, double bx, double bz) => System.Math.Sqrt(((ax - bx) * (ax - bx)) + ((az - bz) * (az - bz)));
}
