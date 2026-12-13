using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

public sealed partial class Mission
{
    private bool No()
    {
        Emit(EventKind.No);
        return false;
    }

    /// <summary>Press a button: boost, hop, od, right, or an element's cast (M, C, S, T). Returns whether it worked.</summary>
    /// <param name="a">The button.</param>
    public bool Act(string a)
    {
        Craft c = Craft;
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double yaw = Atan2(fwd.X, fwd.Z);
        if (a == "right")
        {
            if (!c.Flipped)
            {
                return No();
            }

            c.Right(Land);
            return true;
        }

        if (a == "hop")
        {
            int touch = 0;
            foreach (Wheel w in c.Wheels)
            {
                if (w.Contact)
                {
                    touch++;
                }
            }

            bool grounded = touch >= 2 || c.InWater;
            MoveDef move = Defs.Move(Vehicle);
            double above = c.P.Y - Land.H(c.P.X, c.P.Z);
            if (move.Air && !grounded && above > 2)
            {
                if (Hops <= 0)
                {
                    return No();
                }

                Hops--;
                Stats.Hops++;
                c.V = new Vec3d(c.V.X * 0.5, Min(c.V.Y, -24), c.V.Z * 0.5);
                Stomp = 1;
                Emit(EventKind.Stomp, c.P.X, c.P.Y, c.P.Z);
                return true;
            }

            if (move.Glide != 0 && !grounded && above > 1.5)
            {
                if (c.Glided)
                {
                    return No();
                }

                c.Glided = true;
                c.Glide = move.Glide;
                c.V = c.V with { Y = Max(c.V.Y, -1) };
                Emit(EventKind.Glide, c.P.X, c.P.Y, c.P.Z);
                return true;
            }

            if (!grounded)
            {
                return No();
            }

            if (Hops <= 0)
            {
                return No();
            }

            Hops--;
            Stats.Hops++;
            if (move.Dash != 0)
            {
                Vec3d f = c.Q.Rotate(Vec3d.Forward);
                double rx = f.Z;
                double rz = -f.X;
                double side = Abs(SteerIn) > 0.3 ? -Sign(SteerIn) : 0;
                double dx = side != 0 ? rx * side : f.X;
                double dz = side != 0 ? rz * side : f.Z;
                c.V = new Vec3d(c.V.X + (dx * move.Dash), c.V.Y + 2.5, c.V.Z + (dz * move.Dash));
                Emit(EventKind.Dash, c.P.X, c.P.Y, c.P.Z, side);
                return true;
            }

            Vec3d up = c.Q.Rotate(Vec3d.Up);
            double k = Or(c.Spec.Hop, 8.6) * (c.InWater ? 0.75 : 1) * Or(move.Hop, 1);
            c.V = new Vec3d(c.V.X + (up.X * k), c.V.Y + (up.Y * k), c.V.Z + (up.Z * k));
            Emit(EventKind.Hop, c.P.X, c.P.Y, c.P.Z);
            return true;
        }

        if (a == "od")
        {
            if (Od < 1)
            {
                return No();
            }

            Od = 0;
            char el = Defs.El(Pilot);
            if (el == 'M')
            {
                for (int fi = 0; fi < Foes.Count; fi++)
                {
                    Foe f = Foes[fi];
                    if (!f.Alive)
                    {
                        continue;
                    }

                    double dx = f.X - c.P.X;
                    double dz = f.Z - c.P.Z;
                    double d = Hypot(dx, dz);
                    if (d > 28)
                    {
                        continue;
                    }

                    HurtFoe(f, 8 * (f.Still != 0 ? 2 : 1), "od");
                    if (f.Alive && f.Type != FoeType.Nest && !IsBoss(f))
                    {
                        f.Vx += dx / Or(d, 1) * 22;
                        f.Vz += dz / Or(d, 1) * 22;
                        Toss(f, 1.1);
                    }
                }

                for (int k = 0; k < 8; k++)
                {
                    double ang = k / 8.0 * PI * 2;
                    Land.Cast(new LandCast { Kind = ShapeKind.Bump, X = c.P.X + (Cos(ang) * 16), Z = c.P.Z + (Sin(ang) * 16), R = 4, H = 2.2, Dur = 0.3 });
                }
            }
            else if (el == 'C')
            {
                Tempest = 5;
                TempestT = 0;
            }
            else if (el == 'S')
            {
                for (int k = 1; k <= 3; k++)
                {
                    Rifts.Add(new Rift
                    {
                        Id = ++Uid,
                        X = Clamp(c.P.X + (Sin(yaw) * 22 * k), 35, 477),
                        Z = Clamp(c.P.Z + (Cos(yaw) * 22 * k), 35, 477),
                        Dmg = 10,
                    });
                }
            }
            else
            {
                foreach (Foe f in Foes)
                {
                    if (!f.Alive || f.Type == FoeType.Nest || Hypot(f.X - c.P.X, f.Z - c.P.Z) > 90)
                    {
                        continue;
                    }

                    f.Still = 1;
                    int id = f.Id;
                    Zones = Zones.FindAll(z => z.By != id);
                }
            }

            Emit(EventKind.Od, c.P.X, c.P.Y, c.P.Z);
            return true;
        }

        if (a == "boost")
        {
            if (c.Boost > 0)
            {
                return No();
            }

            if (!Spend('A'))
            {
                return No();
            }

            c.Boost = 2.5 * Build.Boost;
            Emit(EventKind.Boost);
            return true;
        }

        if (a.Length != 1 || Array.IndexOf(Defs.Els, a[0]) < 0)
        {
            return false;
        }

        char e = a[0];
        bool lofted = c.Air > 0.3 && c.P.Y - Land.H(c.P.X, c.P.Z) > 3 && !c.Flipped;
        if (!lofted)
        {
            return CastNow(e);
        }

        Ranks ranks = Ranks;
        Ranks = ranks.Copy();
        Ranks[e] = ranks[e] + 1;
        bool ok;
        try
        {
            ok = CastNow(e);
        }
        finally
        {
            Ranks = ranks;
        }

        if (ok)
        {
            Stats.Aircasts++;
            Feat(120, 1, "aircast");
            Emit(EventKind.Aircast, c.P.X, c.P.Y, c.P.Z);
        }

        return ok;
    }

    private bool CastNow(char a)
    {
        Craft c = Craft;
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double yaw = Atan2(fwd.X, fwd.Z);
        if (!Can(a))
        {
            return No();
        }

        bool vr = Build.Variant.Contains(a);
        if (vr && a == 'M')
        {
            double r = 10 + (2 * Ranks.M);
            int n = 0;
            for (int fi = 0; fi < Foes.Count; fi++)
            {
                Foe f = Foes[fi];
                if (!f.Alive)
                {
                    continue;
                }

                double dx = f.X - c.P.X;
                double dz = f.Z - c.P.Z;
                double d = Hypot(dx, dz);
                if (d > r)
                {
                    continue;
                }

                n++;
                HurtFoe(f, (2 + (2 * Ranks.M)) * (f.Still != 0 ? 2 : 1), "quake");
                if (f.Alive && f.Type != FoeType.Nest && !IsBoss(f))
                {
                    f.Vx += dx / Or(d, 1) * 16;
                    f.Vz += dz / Or(d, 1) * 16;
                    Toss(f, 0.9);
                }
            }

            for (int k = 0; k < 6; k++)
            {
                double ang = k / 6.0 * PI * 2;
                Land.Cast(new LandCast { Kind = ShapeKind.Bump, X = c.P.X + (Cos(ang) * r * 0.7), Z = c.P.Z + (Sin(ang) * r * 0.7), R = 3, H = 1.4, Dur = 0.25 });
            }

            Emit(EventKind.Slam, c.P.X, 0, c.P.Z, r);
        }

        if (vr && a == 'C')
        {
            Overload = 3 + Ranks.C;
            Gun.Heat = 0;
            Gun.Over = 0;
        }

        if (vr && a == 'S')
        {
            double cx = c.P.X;
            double cz = c.P.Z;
            var cands = new List<(Foe F, double S)>();
            foreach (Foe f in Foes)
            {
                if (f.Alive && Hypot(f.X - cx, f.Z - cz) < 40)
                {
                    double dx = f.X - cx;
                    double dz = f.Z - cz;
                    double d = Hypot(dx, dz);
                    cands.Add((f, d - (((dx * fwd.X) + (dz * fwd.Z)) / Or(d, 1) * 15)));
                }
            }

            StableSort(cands, static (x, y) => x.S - y.S);
            if (cands.Count == 0)
            {
                return No();
            }

            Foe tf = cands[0].F;
            Vec3d from = c.P;
            Rifts.Add(new Rift { Id = ++Uid, X = from.X, Z = from.Z, Dmg = 2 + (2 * Ranks.S) });
            double tdx = tf.X - c.P.X;
            double tdz = tf.Z - c.P.Z;
            double td = Or(Hypot(tdx, tdz), 1);
            double px = tf.X - (tdx / td * 4);
            double pz = tf.Z - (tdz / td * 4);
            c.P = new Vec3d(px, Max(c.P.Y, Land.H(px, pz) + 1.2), pz);
            double sp = Max(14, c.V.Length);
            c.V = new Vec3d(tdx / td * sp, 0, tdz / td * sp);
            double ya = Atan2(tdx, tdz);
            c.Q = new Quatd(0, Sin(ya / 2), 0, Cos(ya / 2));
            c.W = Vec3d.Zero;
            HurtFoe(tf, (6 + (2 * Ranks.S)) * (tf.Still != 0 ? 2 : 1), "blink");
            if (tf.Alive && tf.Type != FoeType.Nest && !IsBoss(tf))
            {
                tf.Vx += tdx / td * 14;
                tf.Vz += tdz / td * 14;
                Toss(tf, 0.8);
            }

            Emit(EventKind.Fold, c.P.X, c.P.Y, c.P.Z);
        }

        if (vr && a == 'T')
        {
            int back = (int)Round((1 + Ranks.T) / 0.25);
            int idx = System.Math.Max(0, Past.Count - back);
            if (idx >= Past.Count)
            {
                return No();
            }

            PastSnap snap = Past[idx];
            c.P = snap.P;
            c.V = snap.V;
            c.Q = snap.Q;
            c.W = Vec3d.Zero;
            Hull = Max(Hull, Min(MaxHull, snap.Hull));
            Past = Past.GetRange(0, System.Math.Max(0, Past.Count - back));
            Emit(EventKind.Rewind, c.P.X, c.P.Y, c.P.Z);
        }

        if (!vr && a == 'M')
        {
            double sp = Max(8, c.V.Length);
            double ahead = Clamp(sp * 0.45, 7, 18);
            Land.Cast(new LandCast
            {
                Kind = ShapeKind.Ramp,
                X = c.P.X + (Sin(yaw) * ahead),
                Z = c.P.Z + (Cos(yaw) * ahead),
                Yaw = yaw,
                R = 3.8,
                H = 3.6,
                Len = 11,
                Dur = 0.35,
            });
            Slam = 5;
        }

        if (!vr && a == 'C')
        {
            double cx = c.P.X;
            double cz = c.P.Z;
            var cands = new List<(Foe F, double S)>();
            foreach (Foe f in Foes)
            {
                if (f.Alive && Hypot(f.X - cx, f.Z - cz) < 50)
                {
                    double dx = f.X - cx;
                    double dz = f.Z - cz;
                    double d = Hypot(dx, dz);
                    double ah = ((dx * fwd.X) + (dz * fwd.Z)) / Or(d, 1);
                    cands.Add((f, d - (ah * 25)));
                }
            }

            StableSort(cands, static (x, y) => x.S - y.S);
            int take = System.Math.Min(cands.Count, 2 + Ranks.C);
            if (take == 0)
            {
                return No();
            }

            for (int i = 0; i < take; i++)
            {
                Foe f = cands[i].F;
                Emit(EventKind.Arc, f.X, f.Y, f.Z, 0, f.Id);
                HurtFoe(f, 5, "arc");
            }

            Charged = 2 + Ranks.C;
        }

        if (!vr && a == 'S')
        {
            double d = 30;
            while (d > 5)
            {
                double x = c.P.X + (Sin(yaw) * d);
                double z = c.P.Z + (Cos(yaw) * d);
                if (x > 30 && x < 482 && z > 30 && z < 482)
                {
                    break;
                }

                d -= 5;
            }

            Vec3d from = c.P;
            Rifts.Add(new Rift { Id = ++Uid, X = from.X, Z = from.Z, Dmg = 2 + (2 * Ranks.S) });
            double nx = c.P.X + (Sin(yaw) * d);
            double nz = c.P.Z + (Cos(yaw) * d);
            c.P = new Vec3d(nx, Max(c.P.Y, Land.H(nx, nz) + 1.2), nz);
            int count = Foes.Count;
            for (int fi = 0; fi < count; fi++)
            {
                Foe f = Foes[fi];
                if (!f.Alive || f.Type == FoeType.Nest || IsBoss(f))
                {
                    continue;
                }

                double dx = f.X - c.P.X;
                double dz = f.Z - c.P.Z;
                double dd = Hypot(dx, dz);
                if (dd < 8)
                {
                    f.X += dx / Or(dd, 1) * 10;
                    f.Z += dz / Or(dd, 1) * 10;
                    HurtFoe(f, 2, "fold");
                }
            }

            if (Build.Afterimage != 0)
            {
                Rifts.Add(new Rift { Id = ++Uid, X = c.P.X, Z = c.P.Z, Dmg = 2 + (2 * Ranks.S) });
            }

            Emit(EventKind.Fold, c.P.X, c.P.Y, c.P.Z);
        }

        if (!vr && a == 'T')
        {
            int n = 0;
            int count = Foes.Count;
            for (int fi = 0; fi < count; fi++)
            {
                Foe f = Foes[fi];
                if (!f.Alive || f.Type == FoeType.Nest || Hypot(f.X - c.P.X, f.Z - c.P.Z) > 35 + (5 * Ranks.T))
                {
                    continue;
                }

                f.Still = 1 + Build.DeepStill;
                n++;
                int id = f.Id;
                Zones = Zones.FindAll(z => z.By != id);
            }

            if (n == 0)
            {
                return No();
            }

            Emit(EventKind.Still, c.P.X, 0, c.P.Z, n);
        }

        Spend(a);
        Stats.Casts++;
        Emit(EventKind.Cast, c.P.X, c.P.Y, c.P.Z);
        return true;
    }
}
