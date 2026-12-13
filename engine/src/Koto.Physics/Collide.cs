using Koto.Math;

namespace Koto.Physics;

/// <summary>
/// One contact point. The normal points from B into A (pushing A along it separates them); B is null for land.
/// Points are kept in each body's frame, so the solver can see how far each moved within a substep.
/// </summary>
internal struct Contact
{
    public Body A;
    public Body? B;
    public Vec3d LocalA;
    public Vec3d LocalB;
    public Vec3d Normal;
    public double LambdaN;
    public double LambdaT;
    public double PreNormalVelocity;

    /// <summary>Which corner, vertex or edge pair made it, so the same contact is known again next substep.</summary>
    public int Feature;

    /// <summary>Where static friction holds the contact: points on A and on B (B's frame, or the world for land).</summary>
    public Vec3d AnchorA;
    public Vec3d AnchorB;
}

/// <summary>Narrow-phase tests. Each adds contacts (normal from B into A) to the list.</summary>
internal static class Collide
{
    private static readonly Vec3d[] Corners =
    [
        new(-1, -1, -1), new(1, -1, -1), new(-1, 1, -1), new(1, 1, -1),
        new(-1, -1, 1), new(1, -1, 1), new(-1, 1, 1), new(1, 1, 1),
    ];

    private static Vec3d Mul(Vec3d a, Vec3d b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

    private static Contact Make(Body a, Body? b, Vec3d pa, Vec3d pb, Vec3d n, int feature) => new()
    {
        Feature = feature,
        A = a,
        B = b,
        LocalA = a.Rotation.InverseRotate(pa - a.Position),
        LocalB = b is null ? pb : b.Rotation.InverseRotate(pb - b.Position),
        Normal = n,
    };

    /// <summary>A body against the land.</summary>
    public static void BodyLand(Body a, Land land, List<Contact> into)
    {
        if (a.Shape.Kind == ShapeKind.Sphere || a.LockRotation)
        {
            double r = a.BoundRadius;
            double d = land.Penetration(a.Position, r, out var n);
            if (d > 0)
            {
                var pa = a.Position - (n * r);
                into.Add(Make(a, null, pa, pa + (n * d), n, 0));
            }

            return;
        }

        var h = a.HalfExtents;
        for (int k = 0; k < Corners.Length; k++)
        {
            var p = a.WorldPoint(Mul(Corners[k], h));
            double d = land.Penetration(p, 0, out var n);
            if (d > 0)
            {
                into.Add(Make(a, null, p, p + (n * d), n, k));
            }
        }
    }

    /// <summary>Two bodies; returns without contacts when they don't touch.</summary>
    public static void Pair(Body a, Body b, List<Contact> into)
    {
        bool sa = a.Shape.Kind == ShapeKind.Sphere || a.LockRotation;
        bool sb = b.Shape.Kind == ShapeKind.Sphere || b.LockRotation;
        if (sa && sb)
        {
            SphereSphere(a, b, into);
        }
        else if (sa)
        {
            SphereBox(a, b, into, false);
        }
        else if (sb)
        {
            SphereBox(b, a, into, true);
        }
        else
        {
            BoxBox(a, b, into);
        }
    }

    private static void SphereSphere(Body a, Body b, List<Contact> into)
    {
        var d = a.Position - b.Position;
        double dist = QMath.Len(d), ra = a.BoundRadius, rb = b.BoundRadius;
        if (dist >= ra + rb)
        {
            return;
        }

        var n = dist > 1e-12 ? d * (1 / dist) : Vec3d.Up;
        into.Add(Make(a, b, a.Position - (n * ra), b.Position + (n * rb), n, 0));
    }

    /// <summary>Sphere s against box x. When flip, the box is the contact's A.</summary>
    private static void SphereBox(Body s, Body x, List<Contact> into, bool flip)
    {
        double r = s.BoundRadius;
        var h = x.HalfExtents;
        var c = x.Rotation.InverseRotate(s.Position - x.Position);
        var q = new Vec3d(KMath.Clamp(c.X, -h.X, h.X), KMath.Clamp(c.Y, -h.Y, h.Y), KMath.Clamp(c.Z, -h.Z, h.Z));
        var dl = c - q;
        double dist = QMath.Len(dl);
        Vec3d nl;
        double depth;
        if (dist > 1e-12)
        {
            if (dist >= r)
            {
                return;
            }

            nl = dl * (1 / dist);
            depth = r - dist;
        }
        else
        {
            // centre inside the box: out through the nearest face
            double dx = h.X - KMath.Abs(c.X), dy = h.Y - KMath.Abs(c.Y), dz = h.Z - KMath.Abs(c.Z);
            if (dx <= dy && dx <= dz)
            {
                nl = new Vec3d(c.X >= 0 ? 1 : -1, 0, 0);
                q = new Vec3d(c.X >= 0 ? h.X : -h.X, c.Y, c.Z);
                depth = dx + r;
            }
            else if (dy <= dz)
            {
                nl = new Vec3d(0, c.Y >= 0 ? 1 : -1, 0);
                q = new Vec3d(c.X, c.Y >= 0 ? h.Y : -h.Y, c.Z);
                depth = dy + r;
            }
            else
            {
                nl = new Vec3d(0, 0, c.Z >= 0 ? 1 : -1);
                q = new Vec3d(c.X, c.Y, c.Z >= 0 ? h.Z : -h.Z);
                depth = dz + r;
            }
        }

        var n = x.Rotation.Rotate(nl);
        var onBox = x.WorldPoint(q);
        var onSphere = onBox - (n * depth);
        if (flip)
        {
            into.Add(Make(x, s, onBox, onSphere, QMath.Neg(n), 0));
        }
        else
        {
            into.Add(Make(s, x, onSphere, onBox, n, 0));
        }
    }

    /// <summary>
    /// Box against box: separating axes over the 6 face normals and 9 edge crosses. On a face axis, the incident
    /// box's corners past the reference face become contacts, clamped onto the face (which is what clipping gives
    /// for boxes lying flat on each other); on an edge axis, the closest points of the two edges.
    /// </summary>
    private static void BoxBox(Body a, Body b, List<Contact> into)
    {
        Span<Vec3d> ax = [a.Rotation.Rotate(Vec3d.Right), a.Rotation.Rotate(Vec3d.Up), a.Rotation.Rotate(Vec3d.Forward)];
        Span<Vec3d> bx = [b.Rotation.Rotate(Vec3d.Right), b.Rotation.Rotate(Vec3d.Up), b.Rotation.Rotate(Vec3d.Forward)];
        var ha = a.HalfExtents;
        var hb = b.HalfExtents;
        var d = a.Position - b.Position;

        double best = double.PositiveInfinity;
        int bestKind = -1, bestI = 0, bestJ = 0;
        Vec3d bestN = Vec3d.Up;

        // B's faces first; A's face wins only when clearly shallower, so the reference face doesn't flip between
        // the two boxes from one substep to the next while they rest flat on each other
        for (int k = 0; k < 6; k++)
        {
            var l = k < 3 ? bx[k] : ax[k - 3];
            double o = Overlap(l, d, ax, bx, ha, hb);
            if (o < 0)
            {
                return;
            }

            if (k < 3 ? o < best : o < (best * 0.95) - 1e-4)
            {
                best = o;
                bestKind = k < 3 ? 1 : 0;
                bestI = k % 3;
                bestN = Vec3d.Dot(l, d) < 0 ? QMath.Neg(l) : l;
            }
        }

        double faceBest = best;
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                var l = Vec3d.Cross(ax[i], bx[j]);
                double len = QMath.Len(l);
                if (len < 1e-6)
                {
                    continue;
                }

                l *= 1 / len;
                double o = Overlap(l, d, ax, bx, ha, hb);
                if (o < 0)
                {
                    return;
                }

                // prefer faces: an edge axis wins only when clearly shallower
                if (o < (faceBest * 0.95) - 1e-4 && o < best)
                {
                    best = o;
                    bestKind = 2;
                    bestI = i;
                    bestJ = j;
                    bestN = Vec3d.Dot(l, d) < 0 ? QMath.Neg(l) : l;
                }
            }
        }

        if (bestKind == 2)
        {
            EdgeEdge(a, b, ax, bx, ha, hb, bestI, bestJ, bestN, into);
            return;
        }

        // reference face on B (normal from B to A): A's corners are the incident points, and the reverse
        if (bestKind == 1)
        {
            FaceCorners(a, b, bestN, into, false);
        }
        else
        {
            FaceCorners(b, a, QMath.Neg(bestN), into, true);
        }
    }

    private static double Overlap(Vec3d l, Vec3d d, ReadOnlySpan<Vec3d> ax, ReadOnlySpan<Vec3d> bx, Vec3d ha, Vec3d hb)
    {
        double ra = (ha.X * KMath.Abs(Vec3d.Dot(ax[0], l))) + (ha.Y * KMath.Abs(Vec3d.Dot(ax[1], l))) + (ha.Z * KMath.Abs(Vec3d.Dot(ax[2], l)));
        double rb = (hb.X * KMath.Abs(Vec3d.Dot(bx[0], l))) + (hb.Y * KMath.Abs(Vec3d.Dot(bx[1], l))) + (hb.Z * KMath.Abs(Vec3d.Dot(bx[2], l)));
        return ra + rb - KMath.Abs(Vec3d.Dot(d, l));
    }

    /// <summary>
    /// Face contact: the incident box's face most opposed to the reference face is clipped to the reference face's
    /// rectangle (Sutherland–Hodgman), and every clipped point below the reference face is a contact. n is the
    /// reference face's outward normal (from refBody toward inc); flip makes refBody the contact's A, so the normal
    /// always points from B into A.
    /// </summary>
    private static void FaceCorners(Body inc, Body refBody, Vec3d n, List<Contact> into, bool flip)
    {
        Span<Vec3d> ra = [refBody.Rotation.Rotate(Vec3d.Right), refBody.Rotation.Rotate(Vec3d.Up), refBody.Rotation.Rotate(Vec3d.Forward)];
        Span<Vec3d> ia = [inc.Rotation.Rotate(Vec3d.Right), inc.Rotation.Rotate(Vec3d.Up), inc.Rotation.Rotate(Vec3d.Forward)];
        var hr = refBody.HalfExtents;
        var hi = inc.HalfExtents;

        // the reference face: the reference box's axis along n
        int r = Best(ra, n);
        var refCentre = refBody.Position.AddScaled(n, hr[r]);
        int u = (r + 1) % 3, v = (r + 2) % 3;

        // the incident face: the incident box's face that looks most against n
        int k = Best(ia, n);
        double sk = Vec3d.Dot(ia[k], n) > 0 ? -1 : 1;
        var ic = inc.Position.AddScaled(ia[k], sk * hi[k]);
        int iu = (k + 1) % 3, iv = (k + 2) % 3;
        Span<Vec3d> poly = stackalloc Vec3d[16];
        Span<Vec3d> tmp = stackalloc Vec3d[16];
        poly[0] = ic.AddScaled(ia[iu], hi[iu]).AddScaled(ia[iv], hi[iv]);
        poly[1] = ic.AddScaled(ia[iu], -hi[iu]).AddScaled(ia[iv], hi[iv]);
        poly[2] = ic.AddScaled(ia[iu], -hi[iu]).AddScaled(ia[iv], -hi[iv]);
        poly[3] = ic.AddScaled(ia[iu], hi[iu]).AddScaled(ia[iv], -hi[iv]);
        int count = 4;

        // clip by the reference face's four side planes
        count = Clip(poly, count, tmp, ra[u], Vec3d.Dot(ra[u], refCentre) + hr[u]);
        count = Clip(tmp, count, poly, QMath.Neg(ra[u]), -Vec3d.Dot(ra[u], refCentre) + hr[u]);
        count = Clip(poly, count, tmp, ra[v], Vec3d.Dot(ra[v], refCentre) + hr[v]);
        count = Clip(tmp, count, poly, QMath.Neg(ra[v]), -Vec3d.Dot(ra[v], refCentre) + hr[v]);

        for (int i = 0; i < count; i++)
        {
            var p = poly[i];
            double depth = Vec3d.Dot(n, refCentre - p);
            if (depth <= 0)
            {
                continue;
            }

            var q = p.AddScaled(n, depth);
            int feature = 100 + i + (16 * (k + (3 * r))) + (flip ? 1000 : 0);
            if (flip)
            {
                into.Add(Make(refBody, inc, q, p, QMath.Neg(n), feature));
            }
            else
            {
                into.Add(Make(inc, refBody, p, q, n, feature));
            }
        }
    }

    private static int Best(ReadOnlySpan<Vec3d> axes, Vec3d n)
    {
        double x = KMath.Abs(Vec3d.Dot(axes[0], n)), y = KMath.Abs(Vec3d.Dot(axes[1], n)), z = KMath.Abs(Vec3d.Dot(axes[2], n));
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }

    /// <summary>Keep the part of polygon src (count points) where dot(normal, p) ≤ offset; writes dst, returns its count.</summary>
    private static int Clip(Span<Vec3d> src, int count, Span<Vec3d> dst, Vec3d normal, double offset)
    {
        int m = 0;
        for (int i = 0; i < count; i++)
        {
            var a = src[i];
            var b = src[(i + 1) % count];
            double da = Vec3d.Dot(normal, a) - offset, db = Vec3d.Dot(normal, b) - offset;
            if (da <= 0)
            {
                dst[m++] = a;
            }

            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                dst[m++] = a + ((b - a) * (da / (da - db)));
            }
        }

        return m;
    }

    private static void EdgeEdge(Body a, Body b, ReadOnlySpan<Vec3d> ax, ReadOnlySpan<Vec3d> bx, Vec3d ha, Vec3d hb, int i, int j, Vec3d n, List<Contact> into)
    {
        // A's support edge along −n, B's along +n
        var pa = a.Position;
        for (int k = 0; k < 3; k++)
        {
            if (k != i)
            {
                pa = pa.AddScaled(ax[k], Vec3d.Dot(ax[k], n) > 0 ? -ha[k] : ha[k]);
            }
        }

        var pb = b.Position;
        for (int k = 0; k < 3; k++)
        {
            if (k != j)
            {
                pb = pb.AddScaled(bx[k], Vec3d.Dot(bx[k], n) > 0 ? hb[k] : -hb[k]);
            }
        }

        // closest points of the two lines, clamped to the edges
        var da = ax[i];
        var db = bx[j];
        var r = pa - pb;
        double e = Vec3d.Dot(da, db), f = Vec3d.Dot(db, r), c = Vec3d.Dot(da, r);
        double den = 1 - (e * e);
        double s = den > 1e-9 ? KMath.Clamp(((e * f) - c) / den, -ha[i], ha[i]) : 0;
        double t = KMath.Clamp((e * s) + f, -hb[j], hb[j]);
        var ca = pa.AddScaled(da, s);
        var cb = pb.AddScaled(db, t);
        if (Vec3d.Dot(cb - ca, n) <= 0)
        {
            return;
        }

        into.Add(Make(a, b, ca, cb, n, 2000 + (i * 3) + j));
    }
}
