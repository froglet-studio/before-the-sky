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

    /// <summary>How far this contact has pushed its two apart in this substep, metres.</summary>
    public double Moved;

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

        if (a.Shape.Kind == ShapeKind.Cylinder)
        {
            CylinderLand(a, land, into);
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
        bool ca = !sa && a.Shape.Kind == ShapeKind.Cylinder, cb = !sb && b.Shape.Kind == ShapeKind.Cylinder;
        if (sa && sb)
        {
            SphereSphere(a, b, into);
        }
        else if (ca || cb)
        {
            if (sa || sb)
            {
                SphereCylinder(sa ? a : b, sa ? b : a, into, sb);
            }
            else if (ca && cb)
            {
                CylinderCylinder(a, b, into);
            }
            else
            {
                CylinderBox(ca ? a : b, ca ? b : a, into, cb);
            }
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

    /// <summary>Add a contact between p on x and q on y, the normal n pointing from y into x; flip makes y the contact's A.</summary>
    private static void Add(Body x, Body y, Vec3d p, Vec3d q, Vec3d n, int feature, bool flip, List<Contact> into) =>
        into.Add(flip ? Make(y, x, q, p, QMath.Neg(n), feature) : Make(x, y, p, q, n, feature));

    /// <summary>The unit way from a cylinder's axis toward −n, square to the axis; zero when n runs along the axis.</summary>
    private static Vec3d Under(Vec3d axis, Vec3d n)
    {
        var d = (axis * Vec3d.Dot(axis, n)) - n;
        double l = QMath.Len(d);
        return l < 0.02 ? Vec3d.Zero : d * (1 / l);
    }

    /// <summary>
    /// A cylinder against the land: on each rim the point furthest into the ground and one a little ahead and behind it
    /// (so a wheel meets a step before it is in it), or four points round each rim when it lies on its flat side.
    /// </summary>
    private static void CylinderLand(Body a, Land land, List<Contact> into)
    {
        var h = a.HalfExtents;
        if (land.Penetration(a.Position, a.BoundRadius, out var ground) <= 0)
        {
            return;
        }

        var axis = a.Rotation.Rotate(Vec3d.Right);
        var under = Under(axis, ground);
        bool flat = KMath.Abs(Vec3d.Dot(axis, ground)) > 0.9 || under == Vec3d.Zero;
        var u = flat ? a.Rotation.Rotate(Vec3d.Up) : under;
        var v = Vec3d.Cross(axis, u);
        for (int side = 0; side < 2; side++)
        {
            var rim = a.Position.AddScaled(axis, side == 0 ? -h.X : h.X);
            int count = flat ? 4 : 3;
            for (int k = 0; k < count; k++)
            {
                var way = flat
                    ? (k < 2 ? u : v) * ((k & 1) == 0 ? 1 : -1)
                    : k == 0 ? u : (u * 0.8) + (v * (k == 1 ? 0.6 : -0.6));
                var p = rim.AddScaled(way, h.Y);
                double d = land.Penetration(p, 0, out var n);
                if (d > 0)
                {
                    into.Add(Make(a, null, p, p + (n * d), n, 3000 + (side * 8) + k + (flat ? 4 : 0)));
                }
            }
        }
    }

    /// <summary>Sphere s against cylinder c. When flip, the cylinder is the contact's A.</summary>
    private static void SphereCylinder(Body s, Body c, List<Contact> into, bool flip)
    {
        double r = s.BoundRadius;
        var h = c.HalfExtents;
        var p = c.Rotation.InverseRotate(s.Position - c.Position);
        double rho = KMath.Sqrt((p.Y * p.Y) + (p.Z * p.Z));
        double sy = rho > 1e-9 ? p.Y / rho : 1, sz = rho > 1e-9 ? p.Z / rho : 0;
        double qx = KMath.Clamp(p.X, -h.X, h.X), qr = KMath.Min(rho, h.Y);
        var q = new Vec3d(qx, sy * qr, sz * qr);
        var d = p - q;
        double dist = QMath.Len(d), depth;
        Vec3d n;
        if (dist > 1e-9)
        {
            if (dist >= r)
            {
                return;
            }

            n = d * (1 / dist);
            depth = r - dist;
        }
        else if (h.X - KMath.Abs(p.X) < h.Y - rho)
        {
            double way = p.X >= 0 ? 1 : -1;
            n = new Vec3d(way, 0, 0);
            depth = h.X - KMath.Abs(p.X) + r;
            q = new Vec3d(way * h.X, p.Y, p.Z);
        }
        else
        {
            n = new Vec3d(0, sy, sz);
            depth = h.Y - rho + r;
            q = new Vec3d(p.X, sy * h.Y, sz * h.Y);
        }

        var nw = c.Rotation.Rotate(n);
        var on = c.WorldPoint(q);
        Add(s, c, on.AddScaled(nw, -depth), on, nw, 0, flip, into);
    }

    /// <summary>
    /// Cylinder c against box x: separating axes over the box's faces, the cylinder's own axis and the way between their
    /// nearest points. On a box face the cylinder's lowest line, cut to the face, makes the contacts; on the cylinder's flat
    /// end, the box's corners under it; otherwise the nearest points. When flip, the box is the contact's A.
    /// </summary>
    private static void CylinderBox(Body c, Body x, List<Contact> into, bool flip)
    {
        var hc = c.HalfExtents;
        var hx = x.HalfExtents;
        var axis = c.Rotation.Rotate(Vec3d.Right);
        Span<Vec3d> ax = [x.Rotation.Rotate(Vec3d.Right), x.Rotation.Rotate(Vec3d.Up), x.Rotation.Rotate(Vec3d.Forward)];
        var d = c.Position - x.Position;

        // the nearest points of the cylinder's middle line and the box, by going back and forth
        double t = KMath.Clamp(-Vec3d.Dot(d, axis), -hc.X, hc.X);
        var onBox = x.Position;
        for (int k = 0; k < 6; k++)
        {
            var local = x.Rotation.InverseRotate(c.Position.AddScaled(axis, t) - x.Position);
            onBox = x.WorldPoint(new Vec3d(KMath.Clamp(local.X, -hx.X, hx.X), KMath.Clamp(local.Y, -hx.Y, hx.Y), KMath.Clamp(local.Z, -hx.Z, hx.Z)));
            t = KMath.Clamp(Vec3d.Dot(onBox - c.Position, axis), -hc.X, hc.X);
        }

        var gap = c.Position.AddScaled(axis, t) - onBox;
        double apart = QMath.Len(gap);

        double best = double.PositiveInfinity;
        int kind = -1;
        var n = Vec3d.Up;
        for (int k = 0; k < 5; k++)
        {
            Vec3d l;
            if (k < 3)
            {
                l = ax[k];
            }
            else if (k == 3)
            {
                l = axis;
            }
            else
            {
                if (apart < 1e-9)
                {
                    continue;
                }

                l = gap * (1 / apart);
            }

            double along = KMath.Abs(Vec3d.Dot(axis, l));
            double rc = (along * hc.X) + (hc.Y * KMath.Sqrt(KMath.Max(0, 1 - (along * along))));
            double rx = (hx.X * KMath.Abs(Vec3d.Dot(ax[0], l))) + (hx.Y * KMath.Abs(Vec3d.Dot(ax[1], l))) + (hx.Z * KMath.Abs(Vec3d.Dot(ax[2], l)));
            double o = rc + rx - KMath.Abs(Vec3d.Dot(d, l));
            if (o < 0)
            {
                return;
            }

            if (k == 0 || o < (k < 3 ? best : (best * 0.9) - 1e-4))
            {
                best = o;
                kind = k;
                n = Vec3d.Dot(l, d) < 0 ? QMath.Neg(l) : l;
            }
        }

        if (kind == 4)
        {
            var under = Under(axis, n);
            var p = c.Position.AddScaled(axis, t).AddScaled(under, hc.Y);
            double depth = Vec3d.Dot(onBox - p, n);
            if (depth > 0)
            {
                Add(c, x, p, p.AddScaled(n, depth), n, 4100, flip, into);
            }

            return;
        }

        if (kind == 3)
        {
            // the cylinder's flat end faces the box: the box's corners inside the rim, or its nearest point
            var end = c.Position.AddScaled(n, -hc.X);
            int found = 0;
            for (int k = 0; k < Corners.Length; k++)
            {
                var p = x.WorldPoint(Mul(Corners[k], hx));
                double depth = Vec3d.Dot(p - end, n);
                if (depth > 0 && depth < hc.X && QMath.Len2(p - end - (n * depth)) < hc.Y * hc.Y)
                {
                    Add(c, x, p.AddScaled(n, -depth), p, n, 4200 + k, flip, into);
                    found++;
                }
            }

            if (found > 0)
            {
                return;
            }

            // no corner under it: the face is wider than the rim, so the rim's points do
            kind = Best(ax, n);
            n = Vec3d.Dot(ax[kind], n) < 0 ? QMath.Neg(ax[kind]) : ax[kind];
        }

        // a box face: its plane, and the cylinder's points nearest it
        var top = x.Position.AddScaled(n, At(hx, kind));
        double lean = KMath.Abs(Vec3d.Dot(axis, n));
        int a1 = (kind + 1) % 3, a2 = (kind + 2) % 3;
        if (lean > 0.9)
        {
            var end = c.Position.AddScaled(axis, Vec3d.Dot(axis, n) > 0 ? -hc.X : hc.X);
            var u = c.Rotation.Rotate(Vec3d.Up);
            var v = c.Rotation.Rotate(Vec3d.Forward);
            for (int k = 0; k < 8; k++)
            {
                double s = k < 4 ? 1 : 0.70710678;
                var way = k < 4 ? (k < 2 ? u : v) * ((k & 1) == 0 ? 1 : -1) : (u * ((k & 1) == 0 ? s : -s)) + (v * ((k & 2) == 0 ? s : -s));
                FacePoint(c, x, end.AddScaled(way, hc.Y), top, n, ax[a1], ax[a2], At(hx, a1), At(hx, a2), 4300 + k, flip, into);
            }

            // the middle too, for a drum standing on something narrower than its rim
            FacePoint(c, x, end, top, n, ax[a1], ax[a2], At(hx, a1), At(hx, a2), 4308, flip, into);
            return;
        }

        var down = Under(axis, n);
        double lo = -hc.X, hi = hc.X;
        var line = c.Position.AddScaled(down, hc.Y);
        if (!Cut(ref lo, ref hi, Vec3d.Dot(line - x.Position, ax[a1]), Vec3d.Dot(axis, ax[a1]), At(hx, a1)) ||
            !Cut(ref lo, ref hi, Vec3d.Dot(line - x.Position, ax[a2]), Vec3d.Dot(axis, ax[a2]), At(hx, a2)))
        {
            // its lowest line misses the face, so it is on an edge: the nearest points
            if (apart > 1e-9 && apart < hc.Y)
            {
                var m = gap * (1 / apart);
                Add(c, x, c.Position.AddScaled(axis, t).AddScaled(m, -hc.Y), onBox, m, 4101, flip, into);
            }

            return;
        }

        for (int k = 0; k < 2; k++)
        {
            var p = line.AddScaled(axis, k == 0 ? lo : hi);
            double depth = Vec3d.Dot(n, top - p);
            if (depth > 0)
            {
                Add(c, x, p, p.AddScaled(n, depth), n, 4400 + k, flip, into);
            }
        }
    }

    private static void FacePoint(Body c, Body x, Vec3d p, Vec3d top, Vec3d n, Vec3d u, Vec3d v, double hu, double hv, int feature, bool flip, List<Contact> into)
    {
        double depth = Vec3d.Dot(n, top - p);
        var rel = p - x.Position;
        if (depth > 0 && KMath.Abs(Vec3d.Dot(rel, u)) <= hu && KMath.Abs(Vec3d.Dot(rel, v)) <= hv)
        {
            Add(c, x, p, p.AddScaled(n, depth), n, feature, flip, into);
        }
    }

    private static double At(Vec3d v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;

    /// <summary>Keep the part of a line (at + s × slope, s from lo to hi) that lies within ±half; false when none does.</summary>
    private static bool Cut(ref double lo, ref double hi, double at, double slope, double half)
    {
        if (KMath.Abs(slope) < 1e-9)
        {
            return KMath.Abs(at) <= half;
        }

        double s0 = (-half - at) / slope, s1 = (half - at) / slope;
        lo = KMath.Max(lo, KMath.Min(s0, s1));
        hi = KMath.Min(hi, KMath.Max(s0, s1));
        return lo <= hi;
    }

    /// <summary>Two cylinders: side to side along the way between their middle lines, or end to end.</summary>
    private static void CylinderCylinder(Body a, Body b, List<Contact> into)
    {
        var ha = a.HalfExtents;
        var hb = b.HalfExtents;
        var aa = a.Rotation.Rotate(Vec3d.Right);
        var ab = b.Rotation.Rotate(Vec3d.Right);
        var r = a.Position - b.Position;
        double e = Vec3d.Dot(aa, ab), f = Vec3d.Dot(ab, r), c = Vec3d.Dot(aa, r), den = 1 - (e * e);
        double s = den > 1e-6 ? KMath.Clamp(((e * f) - c) / den, -ha.X, ha.X) : KMath.Clamp(-c, -ha.X, ha.X);
        double t = KMath.Clamp((e * s) + f, -hb.X, hb.X);
        s = KMath.Clamp((e * t) - c, -ha.X, ha.X);
        var gap = a.Position.AddScaled(aa, s) - b.Position.AddScaled(ab, t);
        double apart = QMath.Len(gap);
        double best = double.PositiveInfinity;
        int kind = -1;
        var n = Vec3d.Up;
        for (int k = 0; k < 3; k++)
        {
            Vec3d l;
            if (k < 2)
            {
                l = k == 0 ? aa : ab;
            }
            else
            {
                if (apart < 1e-9)
                {
                    continue;
                }

                l = gap * (1 / apart);
            }

            double ka = KMath.Abs(Vec3d.Dot(aa, l)), kb = KMath.Abs(Vec3d.Dot(ab, l));
            double o = (ka * ha.X) + (ha.Y * KMath.Sqrt(KMath.Max(0, 1 - (ka * ka)))) + (kb * hb.X) + (hb.Y * KMath.Sqrt(KMath.Max(0, 1 - (kb * kb)))) - KMath.Abs(Vec3d.Dot(r, l));
            if (o < 0)
            {
                return;
            }

            if (o < best)
            {
                best = o;
                kind = k;
                n = Vec3d.Dot(l, r) < 0 ? QMath.Neg(l) : l;
            }
        }

        if (kind == 2)
        {
            if (den < 0.02)
            {
                // side by side: touch at both ends of the length they share
                double mid = Vec3d.Dot(b.Position - a.Position, aa);
                double lo = KMath.Max(-ha.X, mid - hb.X), hi = KMath.Min(ha.X, mid + hb.X);
                var ua = Under(aa, n);
                for (int k = 0; k < 2 && lo <= hi; k++)
                {
                    var p = a.Position.AddScaled(aa, k == 0 ? lo : hi).AddScaled(ua, ha.Y);
                    into.Add(Make(a, b, p, p.AddScaled(n, best), n, 5000 + k));
                }

                return;
            }

            var pa = a.Position.AddScaled(aa, s).AddScaled(n, -ha.Y);
            var pb = b.Position.AddScaled(ab, t).AddScaled(n, hb.Y);
            if (Vec3d.Dot(pb - pa, n) > 0)
            {
                into.Add(Make(a, b, pa, pb, n, 5002));
            }

            return;
        }

        // an end: the other's rim points that lie over it
        var reference = kind == 0 ? a : b;
        var other = kind == 0 ? b : a;
        var hr = reference.HalfExtents;
        var ho = other.HalfExtents;
        var outward = kind == 0 ? QMath.Neg(n) : n;
        var end = reference.Position.AddScaled(outward, hr.X);
        var oa = other.Rotation.Rotate(Vec3d.Right);
        var rim = other.Position.AddScaled(oa, Vec3d.Dot(oa, outward) > 0 ? -ho.X : ho.X);
        var ru = other.Rotation.Rotate(Vec3d.Up);
        var rv = other.Rotation.Rotate(Vec3d.Forward);
        for (int k = 0; k < 5; k++)
        {
            var p = k == 4 ? rim : rim.AddScaled(k < 2 ? ru : rv, (k & 1) == 0 ? ho.Y : -ho.Y);
            double depth = Vec3d.Dot(end - p, outward);
            if (depth > 0 && QMath.Len2(p + (outward * depth) - end) <= hr.Y * hr.Y)
            {
                var q = p.AddScaled(outward, depth);
                into.Add(kind == 0 ? Make(a, b, q, p, n, 5100 + k) : Make(a, b, p, q, n, 5110 + k));
            }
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
