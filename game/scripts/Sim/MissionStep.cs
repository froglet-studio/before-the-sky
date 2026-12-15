using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

public sealed partial class Mission
{
    // ── the beat ──

    private void BeatBegin()
    {
        Beat.N++;
        Beat.T = 0;
        Beat.Planted = false;
        Emit(EventKind.Beat, 0, 0, 0, Beat.N);
        Hops = HopsPerBeat != 0 ? HopsPerBeat : 1;
        Mint = Mint.FindAll(x => x.Until >= Beat.N);
        Roll();
        if (Kind == "survive")
        {
            Survive();
        }

        TierDef T = Defs.Tiers[Tier];
        int alive = 0;
        foreach (Foe f in Foes)
        {
            if (f.Alive && f.Type != FoeType.Nest)
            {
                alive++;
            }
        }

        int count = Foes.Count;
        for (int i = 0; i < count; i++)
        {
            Foe n = Foes[i];
            if (n.Alive && IsBoss(n) && Beat.N % 3 == 0 && alive < T.Cap)
            {
                for (int k = 0; k < 2; k++)
                {
                    double a = Rand(Stream.Foes) * PI * 2;
                    AddFoe(k != 0 ? FoeType.Lead : FoeType.Melee, n.X + (Cos(a) * 9), n.Z + (Sin(a) * 9));
                }

                Emit(EventKind.Spawn, n.X, 0, n.Z, 1);
            }

            if (!n.Alive || n.Type != FoeType.Nest)
            {
                continue;
            }

            n.Spawn = (n.Spawn + 1) % T.Every;
            if (n.Spawn != 0 || alive >= T.Cap)
            {
                continue;
            }

            FoeType kind = T.Kinds[(int)Floor(Rand(Stream.Foes) * T.Kinds.Length)];
            double a2 = Rand(Stream.Foes) * PI * 2;
            AddFoe(kind, n.X + (Cos(a2) * 6), n.Z + (Sin(a2) * 6));
            Emit(EventKind.Spawn, n.X, 0, n.Z);
        }
    }

    private void Survive()
    {
        foreach (Post p in Posts)
        {
            if (p.Lit && p.Back != 0 && Beat.N >= p.Back)
            {
                p.Lit = false;
                p.Back = 0;
                Emit(EventKind.MendBack, p.X, 0, p.Z, 0, p.Id);
            }
        }

        if (Beat.N % 4 != 1)
        {
            return;
        }

        Wave++;
        Craft c = Craft;
        var pool = new List<FoeType>();
        foreach ((int w, FoeType t) in WaveKinds)
        {
            if (w <= Wave)
            {
                pool.Add(t);
            }
        }

        int alive = Foes.Count(static f => f.Alive);
        double n = Min(2 + Wave, Max(0, 16 - alive));
        var made = new List<Foe>();
        for (int i = 0; i < n; i++)
        {
            double a = Rand(Stream.Foes) * PI * 2;
            double r = 55 + (Rand(Stream.Foes) * 25);
            double x = Clamp(c.P.X + (Cos(a) * r), 40, 472);
            double z = Clamp(c.P.Z + (Sin(a) * r), 40, 472);
            Foe f = AddFoe(pool[(int)Floor(Rand(Stream.Foes) * pool.Count)], x, z);
            f.Hp = f.MaxHp = Round(f.MaxHp * (1 + (0.12 * Wave)) * 10) / 10;
            made.Add(f);
        }

        if (Wave % 4 == 0 && made.Count > 0)
        {
            MakeElite(made[0]);
        }

        if (Wave >= 10 && made.Count > 1)
        {
            MakeElite(made[1]);
        }

        Emit(EventKind.Wave, 0, 0, 0, Wave);
    }

    private void PlanFoe(Foe f)
    {
        FoeDef d = f.Def;
        Craft c = TargetOf(f);
        double dist = Hypot(c.P.X - f.X, c.P.Z - f.Z);
        Convoy? v = Convoy;
        double dv = v is not null ? Hypot(v.X - f.X, v.Z - f.Z) : double.PositiveInfinity;
        if (f.Still != 0 || d.Zone == 0 || Min(dist, dv) > d.Reach)
        {
            return;
        }

        if (f.Type == FoeType.Heavy)
        {
            AddZone(f, f.X, f.Z, true);
            return;
        }

        if (f.Type == FoeType.Burrow)
        {
            f.Under = 1;
            AddZone(f, c.P.X, c.P.Z, true);
            return;
        }

        if (f.Type is FoeType.Charger or FoeType.Rig or FoeType.HeavyRig)
        {
            bool rig = f.Type == FoeType.Rig;
            bool jug = f.Type == FoeType.HeavyRig;
            double tx = c.P.X + (c.V.X * 0.5) - f.X;
            double tz = c.P.Z + (c.V.Z * 0.5) - f.Z;
            double l = Or(Hypot(tx, tz), 1);
            double len = Min(rig ? 85 : jug ? 42 : 70, l + (rig ? 22 : jug ? 10 : 14));
            if (rig)
            {
                f.Yaw = Atan2(tx, tz);
            }

            for (int k = 1; k * 7 <= len; k++)
            {
                AddZone(f, f.X + (tx / l * k * 7), f.Z + (tz / l * k * 7), false, rig ? 4 : jug ? 6 : 3.5, jug ? 6 : 4, ZoneKind.Lance);
            }

            return;
        }

        if (f.Type == FoeType.BossRig)
        {
            if (Beat.N % (f.Rage ? 2 : 3) == 0)
            {
                double tx = c.P.X + (c.V.X * 0.5) - f.X;
                double tz = c.P.Z + (c.V.Z * 0.5) - f.Z;
                double l = Or(Hypot(tx, tz), 1);
                double len = Min(110, l + 25);
                f.Yaw = Atan2(tx, tz);
                for (int k = 1; k * 8 <= len; k++)
                {
                    AddZone(f, f.X + (tx / l * k * 8), f.Z + (tz / l * k * 8), false, 4.5, 5, ZoneKind.Lance);
                }

                return;
            }

            double px = c.P.X + (c.V.X * 0.8);
            double pz = c.P.Z + (c.V.Z * 0.8);
            double sp = Hypot(c.V.X, c.V.Z);
            double ux = sp > 2 ? c.V.X / sp : px - f.X;
            double uz = sp > 2 ? c.V.Z / sp : pz - f.Z;
            double ul = Or(Hypot(ux, uz), 1);
            double gap = Floor(Rand(Stream.Foes) * 7);
            for (int k = 0; k < 7; k++)
            {
                if (k == gap)
                {
                    continue;
                }

                double o = (k - 3) * 6.5;
                AddZone(f, px - (uz / ul * o), pz + (ux / ul * o), false, 4.5, 4, ZoneKind.Broadside);
            }

            return;
        }

        if (f.Type == FoeType.BossFlyer)
        {
            double px = c.P.X + (c.V.X * 0.7);
            double pz = c.P.Z + (c.V.Z * 0.7);
            if (Beat.N % (f.Rage ? 2 : 3) == 0)
            {
                f.Dive = [px, pz];
                AddZone(f, px, pz, false, 10, 6, ZoneKind.Dive);
                return;
            }

            double gap = Floor(Rand(Stream.Foes) * 8);
            for (int k = 0; k < 8; k++)
            {
                if (k == gap)
                {
                    continue;
                }

                double a = k / 8.0 * PI * 2;
                AddZone(f, px + (Cos(a) * 10), pz + (Sin(a) * 10), false, 4.5, 4, ZoneKind.Cage);
            }

            AddZone(f, px, pz, false, 5, 4, ZoneKind.Cage);
            return;
        }

        if (f.Type == FoeType.BossSerpent)
        {
            if (Beat.N % 4 == 0)
            {
                f.Under = 1;
                AddZone(f, c.P.X + c.V.X, c.P.Z + c.V.Z, false, 8, 6, ZoneKind.Rise);
                return;
            }

            List<double[]> w = Wake ?? [];
            for (int k = f.Rage ? 2 : 3; k <= 11 && k < w.Count; k += 2)
            {
                double[] p = w[w.Count - 1 - k];
                AddZone(f, p[0], p[1], false, 4, 4, ZoneKind.Wake);
            }

            AddZone(f, c.P.X + (c.V.X * 1.2), c.P.Z + (c.V.Z * 1.2), false, 4, 4, ZoneKind.Wake);
            return;
        }

        if (f.Type == FoeType.BossStomp)
        {
            if (Beat.N % (f.Rage ? 2 : 3) == 0)
            {
                double tx = c.P.X + (c.V.X * 0.8) - f.X;
                double tz = c.P.Z + (c.V.Z * 0.8) - f.Z;
                double l = Or(Hypot(tx, tz), 1);
                for (int k = 0; k < 8; k++)
                {
                    double dd = 10 + (k * 9.5);
                    AddZone(f, f.X + (tx / l * dd), f.Z + (tz / l * dd), false, 5, 5, ZoneKind.Furrow);
                }

                return;
            }

            AddZone(f, c.P.X + (c.V.X * 0.8), c.P.Z + (c.V.Z * 0.8), false);
            return;
        }

        double lead = Or(d.LeadT, f.Type == FoeType.Ranged ? 1.2 : 0.6);
        if (v is not null && dv < d.Reach && (dv < dist || dist > d.Reach || Rand(Stream.Foes) < 0.33))
        {
            double t = Defs.Beat - Beat.T;
            double wx = v.X;
            double wz = v.Z;
            if (v.Next < Posts.Count)
            {
                wx = Posts[v.Next].X;
                wz = Posts[v.Next].Z;
            }

            double go = Min(v.V * t, Hypot(wx - v.X, wz - v.Z));
            double a = Atan2(wx - v.X, wz - v.Z);
            AddZone(f, v.X + (Sin(a) * go), v.Z + (Cos(a) * go), false);
            return;
        }

        AddZone(f, c.P.X + (c.V.X * lead), c.P.Z + (c.V.Z * lead), false);
    }

    private void Hazard(double x, double z, double r, double dmg, ZoneKind kind)
    {
        Zones.Add(new Zone { Id = ++Uid, By = 0, Kind = kind, X = Clamp(x, 20, 492), Z = Clamp(z, 20, 492), R = r, Dmg = dmg });
        Emit(EventKind.Mark, 0, 0, 0, (int)kind);
    }

    private void StepWeather()
    {
        Craft c = Craft;
        if (Weather == "storm" && Beat.N >= 2)
        {
            Hazard(c.P.X + (c.V.X * 1.0), c.P.Z + (c.V.Z * 1.0), 4.5, 3, ZoneKind.Bolt);
            double a = Rand(Stream.Weather) * PI * 2;
            double d = 8 + (Rand(Stream.Weather) * 22);
            Hazard(c.P.X + (Cos(a) * d), c.P.Z + (Sin(a) * d), 4.5, 3, ZoneKind.Bolt);
        }

        if (Weather == "quake" && Beat.N >= 2 && Beat.N % 4 == 0)
        {
            double h = Atan2(c.V.X, c.V.Z);
            if (h == 0 || double.IsNaN(h))
            {
                h = Rand(Stream.Weather) * 6.28;
            }

            double cx = c.P.X + (Sin(h) * 14);
            double cz = c.P.Z + (Cos(h) * 14);
            double px = Cos(h);
            double pz = -Sin(h);
            double off = (Rand(Stream.Weather) - 0.5) * 10;
            for (int k = -4; k <= 4; k++)
            {
                Hazard(cx + (px * ((k * 8) + off)), cz + (pz * ((k * 8) + off)), 4.5, 2, ZoneKind.Fault);
            }
        }
    }

    private void AddZone(Foe f, double x, double z, bool follows, double r = 0, double dmg = 0, ZoneKind? kind = null)
    {
        FoeDef d = f.Def;
        var zn = new Zone
        {
            Id = ++Uid,
            By = f.Id,
            Kind = kind ?? (ZoneKind)(int)f.Type,
            X = x,
            Z = z,
            R = Or(r, d.Zone),
            Dmg = Or(dmg, d.Dmg),
            Follows = follows,
        };
        Zones.Add(zn);
        f.Plan = zn.Id;
        Emit(EventKind.Mark, x, 0, z, (int)zn.Kind, zn.Id);
    }

    private void Downbeat()
    {
        AllyCast();
        Craft c = Craft;
        double above = c.P.Y - Land.H(c.P.X, c.P.Z);
        bool airborne = c.Air > 0.15 && above > 2.0;
        Emit(EventKind.Downbeat, 0, 0, 0, Beat.N);
        List<Zone> zones = Zones;
        for (int zi = 0; zi < zones.Count; zi++)
        {
            Zone zn = zones[zi];
            Foe? f = zn.By != 0 ? FindFoe(zn.By) : null;
            if (zn.By != 0 && (f is null || !f.Alive || f.Still != 0))
            {
                continue;
            }

            if (zn.By == 0)
            {
                for (int gi = 0; gi < Foes.Count; gi++)
                {
                    Foe g = Foes[gi];
                    if (g.Alive && !IsBoss(g) && g.Type != FoeType.Nest && Hypot(g.X - zn.X, g.Z - zn.Z) < zn.R)
                    {
                        HurtFoe(g, 4, "storm");
                    }
                }

                if (zn.Kind == ZoneKind.Fault)
                {
                    Land.Cast(new LandCast { Kind = ShapeKind.Bump, X = zn.X, Z = zn.Z, R = 5, H = 1.6, Dur = 0.3 });
                }
            }

            double dz0 = Hypot(c.P.X - zn.X, c.P.Z - zn.Z);
            bool inside = dz0 < zn.R + 1.2;
            if (!inside && dz0 < zn.R + 4.5 && !Close)
            {
                Close = true;
                Feat(150, 1, "close");
                Emit(EventKind.Close, c.P.X, 0, c.P.Z);
            }

            if (zn.By != 0)
            {
                for (int pi = 0; pi < Pods.Count; pi++)
                {
                    Pod p = Pods[pi];
                    if (p.Up && Hypot(p.X - zn.X, p.Z - zn.Z) < zn.R)
                    {
                        Burst(p);
                    }
                }
            }

            if (zn.Kind == ZoneKind.Melee)
            {
                f!.X = zn.X - ((zn.X - f.X) * 0.15);
                f.Z = zn.Z - ((zn.Z - f.Z) * 0.15);
            }

            if (zn.Kind == ZoneKind.Ranged)
            {
                Land.Cast(new LandCast { Kind = ShapeKind.Crater, X = zn.X, Z = zn.Z, R = 4.5, H = 1.6, Dur = 0.25 });
            }

            if (zn.Kind == ZoneKind.Lance && !f!.Lanced)
            {
                Zone last = zn;
                foreach (Zone z2 in Zones)
                {
                    if (z2.By == f.Id)
                    {
                        last = z2;
                    }
                }

                Emit(EventKind.Charge, last.X, 0, last.Z, 0, f.Id);
                f.X = last.X;
                f.Z = last.Z;
                f.Lanced = true;
            }

            if (zn.Kind is ZoneKind.Burrow or ZoneKind.Rise)
            {
                f!.X = zn.X;
                f.Z = zn.Z;
                f.Under = 0;
                f.Surf = 2;
            }

            if (zn.Kind == ZoneKind.Dive)
            {
                f!.X = zn.X;
                f.Z = zn.Z;
                f.Grounded = 2;
                Land.Cast(new LandCast { Kind = ShapeKind.Crater, X = zn.X, Z = zn.Z, R = 5, H = 1.8, Dur = 0.25 });
            }

            if (zn.Kind is ZoneKind.BossStomp or ZoneKind.Furrow)
            {
                Land.Cast(new LandCast { Kind = ShapeKind.Crater, X = zn.X, Z = zn.Z, R = zn.R * 0.45, H = zn.Kind == ZoneKind.BossStomp ? 2.2 : 1.2, Dur = 0.25 });
            }

            if (zn.Kind is ZoneKind.Heavy or ZoneKind.BossStomp)
            {
                Land.Cast(new LandCast { Kind = ShapeKind.Bump, X = zn.X, Z = zn.Z, R = 5, H = 1.8, Dur = 0.3 });
                if (inside && !airborne)
                {
                    double dx = c.P.X - zn.X;
                    double dz = c.P.Z - zn.Z;
                    double l = Or(Hypot(dx, dz), 1);
                    c.V = new Vec3d(c.V.X + (dx / l * 9), c.V.Y, c.V.Z + (dz / l * 9));
                    c.V = c.V with { Y = c.V.Y + 7 };
                }
            }

            Emit(EventKind.Land, zn.X, 0, zn.Z, zn.R);
            Convoy? v = Convoy;
            if (v is not null && Hypot(v.X - zn.X, v.Z - zn.Z) < zn.R + 2)
            {
                v.Hp -= zn.Dmg;
                v.Hit = T;
                Emit(EventKind.ConvoyHit, v.X, v.Y + 2, v.Z, zn.Dmg);
                if (v.Hp <= 0)
                {
                    v.Hp = 0;
                    End(false, EndReason.ConvoyLost);
                }
            }

            if (!inside)
            {
                continue;
            }

            if (airborne)
            {
                Stats.Dodged++;
                Feat(200, 1, "dodge");
                Emit(EventKind.Dodge, c.P.X, 0, c.P.Z);
                continue;
            }

            HurtCraft(zn.Dmg);
        }

        Zones = [];
        foreach (Foe f in Foes)
        {
            f.Lanced = false;
        }

        Close = false;
        foreach (Rift r in Rifts)
        {
            Emit(EventKind.Burst, r.X, 0, r.Z, 8);
            for (int i = 0; i < Foes.Count; i++)
            {
                Foe f = Foes[i];
                if (f.Alive && Hypot(f.X - r.X, f.Z - r.Z) < 8)
                {
                    HurtFoe(f, r.Dmg, "rift");
                }
            }
        }

        Rifts = [];
        foreach (Foe f in Foes)
        {
            f.Plan = null;
            if (f.Still != 0)
            {
                f.Still--;
            }

            if (f.Grounded != 0)
            {
                f.Grounded--;
            }

            if (f.Surf != 0)
            {
                f.Surf--;
            }
        }

        foreach (Post p in Posts)
        {
            if (p.Lit || p.Kind != "post")
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) < Defs.PostR + Build.Reach)
            {
                p.Lit = true;
                Hull = Min(MaxHull, Hull + 4);
                Feat(500, 1, "post");
                AddShard(2, p.X, p.Z);
                Emit(EventKind.Post, p.X, 0, p.Z, 0, p.Id);
            }
        }

        if (Kind != "survive" && Posts.TrueForAll(static p => p.Lit))
        {
            End(true, EndReason.Won);
            return;
        }

        if (Kind != "survive")
        {
            Clock--;
        }

        if (Clock <= 0)
        {
            End(false, EndReason.Night);
        }
    }

    private void HurtCraft(double n)
    {
        if (Over)
        {
            return;
        }

        Hull = Max(0, Hull - n);
        Stats.Taken += n;
        Emit(EventKind.Hurt, Craft.P.X, Craft.P.Y, Craft.P.Z, n);
        if (Hull <= 0)
        {
            End(false, EndReason.Wrecked);
        }
    }

    private static void Toss(Foe f, double t)
    {
        if (f.Def.Fly != 0 || f.Under != 0)
        {
            return;
        }

        f.Lob = Max(f.Lob, t);
        f.LobT = f.Lob;
        f.Juggled = false;
    }

    private void HurtFoe(Foe f, double n, string how)
    {
        if (!f.Alive)
        {
            return;
        }

        FoeDef d = f.Def;
        if (f.Lob > 0 && how != "od" && how != "quake" && how != "slam")
        {
            n *= JUGGLE;
            if (!f.Juggled)
            {
                f.Juggled = true;
                Stats.Juggles++;
                Feat(80, 1, "juggle");
                Emit(EventKind.Juggle, f.X, f.Y, f.Z, 0, f.Id);
            }
        }

        if (d.Armour != 0 && how == "gun")
        {
            n *= d.Armour;
        }

        if (d.Front != 0 && (how == "gun" || how == "ram"))
        {
            Craft c = Craft;
            double dx = c.P.X - f.X;
            double dz = c.P.Z - f.Z;
            double dl = Or(Hypot(dx, dz), 1);
            if (((dx * Sin(f.Yaw)) + (dz * Cos(f.Yaw))) / dl > 0.5)
            {
                n *= d.Front;
                f.Glanced++;
                if (f.Glanced % 6 == 1)
                {
                    Emit(EventKind.Glance, f.X, f.Y, f.Z, 0, f.Id);
                }
            }
        }

        if (f.Elite == "warded" && how != "gun" && how != "ram")
        {
            n *= 0.6;
        }

        if (f.Under != 0)
        {
            n *= 0.5;
        }

        if (IsBoss(f))
        {
            int unlit = 0;
            foreach (Post p in Posts)
            {
                if (p.Kind == "post" && !p.Lit)
                {
                    unlit++;
                }
            }

            n /= 1 + unlit;
        }

        f.Hp -= n;
        f.Hit = T;
        if (IsBoss(f) && !f.Rage && f.Hp > 0 && f.Hp <= f.MaxHp / 2)
        {
            f.Rage = true;
            if (f.Type == FoeType.BossRig)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Foe r = AddFoe(FoeType.Rig, f.X + (s * 14), f.Z);
                    r.Yaw = f.Yaw;
                    r.Side = s;
                }
            }
            else
            {
                for (int k = 0; k < 3; k++)
                {
                    double a = k / 3.0 * PI * 2;
                    AddFoe(k != 0 ? FoeType.Lead : FoeType.Melee, f.X + (Cos(a) * 10), f.Z + (Sin(a) * 10));
                }
            }

            Emit(EventKind.Rage, f.X, f.Y, f.Z, 0, f.Id);
        }

        Emit(EventKind.Hit, f.X, f.Y, f.Z, n, f.Id);
        if (f.Hp <= 0)
        {
            f.Alive = false;
            Stats.Kills++;
            Feat(d.Points * (f.Elite is not null ? 2 : 1), 1, how);
            if (!f.Bare && how != "pod")
            {
                AddShard(d.Shards + (f.Elite is not null ? 5 : 0), f.X, f.Z);
            }

            if (f.Elite == "splitting")
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    AddFoe(FoeType.Melee, f.X + (s * 3), f.Z - (s * 2));
                }
            }

            if (Build.Scrap != 0 && f.Type != FoeType.Nest)
            {
                Hull = Min(MaxHull, Hull + Build.Scrap);
            }

            int id = f.Id;
            Zones = Zones.FindAll(z => z.By != id);
            Emit(EventKind.Die, f.X, f.Y, f.Z, 0, f.Id);
            Craft c = Craft;
            if (c.Air > 0.3 && !c.Flipped && c.P.Y - Land.H(c.P.X, c.P.Z) > 2.5 && f.Type != FoeType.Nest)
            {
                Stats.Skykills++;
                Feat(150, 1, "skykill");
                Emit(EventKind.Skykill, f.X, f.Y, f.Z);
            }
        }
    }

    private void End(bool won, EndReason why)
    {
        if (Over)
        {
            return;
        }

        if (!won && Riders is not null && why is EndReason.Wrecked or EndReason.Sank)
        {
            // played together: a wreck downs that rider, and the mission goes on for the others
            Downed(why);
            return;
        }

        Over = true;
        Won = won;
        Why = won ? EndReason.Won : why;
        Emit(won ? EventKind.Win : EventKind.Lose, 0, 0, 0, (int)Why);
    }

    // ── the convoy, the squadmate, the glide, gates, rings, drafts, pads ──

    private void StepConvoy(double dt)
    {
        Convoy? v = Convoy;
        if (v is null || Over)
        {
            return;
        }

        Craft c = Craft;
        if (v.Next >= Posts.Count)
        {
            return;
        }

        Post way = Posts[v.Next];
        bool near = Hypot(c.P.X - v.X, c.P.Z - v.Z) < CONVOY_NEAR;
        double want = near ? CONVOY_SPEED : 0;
        v.V += Clamp(want - v.V, -6 * dt, 3 * dt);
        double dx = way.X - v.X;
        double dz = way.Z - v.Z;
        double d = Or(Hypot(dx, dz), 1);
        double turn = WrapAngle(Atan2(dx, dz) - v.Yaw);
        v.Yaw += Clamp(turn, -1.2 * dt, 1.2 * dt);
        v.X += Sin(v.Yaw) * v.V * dt;
        v.Z += Cos(v.Yaw) * v.V * dt;
        v.Y = Max(Land.H(v.X, v.Z), Land.Water + 0.3);
        if (d < 9)
        {
            way.Lit = true;
            v.Next++;
            Hull = Min(MaxHull, Hull + 3);
            Feat(500, 1, "post");
            AddShard(2, way.X, way.Z);
            Emit(EventKind.Post, way.X, 0, way.Z, 0, way.Id);
            if (v.Next >= Posts.Count)
            {
                End(true, EndReason.Won);
            }
        }
    }

    /// <summary>The prototype's <c>TO.wrapAngle</c>: an angle into (-π, π].</summary>
    public static double WrapAngle(double a) => Atan2(Sin(a), Cos(a));

    private void StepAlly(double dt)
    {
        Ally? A = Ally;
        if (A is null)
        {
            return;
        }

        Craft c = Craft;
        Vec3d f = c.Q.Rotate(Vec3d.Forward);
        double fl = Or(Hypot(f.X, f.Z), 1);
        double tx = c.P.X - (f.X / fl * 8) - (f.Z / fl * 6);
        double tz = c.P.Z - (f.Z / fl * 8) + (f.X / fl * 6);
        double k = Min(1, dt * 4);
        A.X += (tx - A.X) * k;
        A.Z += (tz - A.Z) * k;
        A.Y = Max(Land.H(A.X, A.Z), Land.Water) + 5;
        A.Cd = Max(0, A.Cd - dt);
        if (A.Cd > 0)
        {
            return;
        }

        Foe? best = null;
        double bd = 40;
        foreach (Foe g in Foes)
        {
            if (!g.Alive || g.Under != 0)
            {
                continue;
            }

            double d = Hypot(g.X - A.X, g.Z - A.Z);
            if (d < bd)
            {
                bd = d;
                best = g;
            }
        }

        if (best is null)
        {
            return;
        }

        A.Cd = 0.5;
        Emit(EventKind.AllyShot, best.X, best.Y + 1, best.Z);
        HurtFoe(best, best.Still != 0 ? 2 : 1, "ally");
    }

    private void AllyCast()
    {
        Ally? A = Ally;
        if (A is null || Beat.N % 3 != 0)
        {
            return;
        }

        Craft c = Craft;
        double cx = c.P.X;
        double cz = c.P.Z;
        List<Foe> near = Foes.FindAll(g => g.Alive && g.Type != FoeType.Nest && Hypot(g.X - cx, g.Z - cz) < 40);
        StableSort(near, (a, b) => Hypot(a.X - cx, a.Z - cz) - Hypot(b.X - cx, b.Z - cz));
        if (near.Count == 0)
        {
            return;
        }

        if (A.El == 'M')
        {
            foreach (Foe g in near)
            {
                if (Hypot(g.X - c.P.X, g.Z - c.P.Z) < 12)
                {
                    HurtFoe(g, 4, "ally");
                    if (g.Alive && !IsBoss(g))
                    {
                        g.Vx += (g.X - c.P.X) * 1.2;
                        g.Vz += (g.Z - c.P.Z) * 1.2;
                    }
                }
            }

            Emit(EventKind.Slam, c.P.X, 0, c.P.Z, 12);
        }
        else if (A.El == 'C')
        {
            for (int i = 0; i < near.Count && i < 3; i++)
            {
                Foe g = near[i];
                Emit(EventKind.Arc, g.X, g.Y, g.Z, 0, g.Id);
                HurtFoe(g, 4, "ally");
            }
        }
        else if (A.El == 'S')
        {
            Rifts.Add(new Rift { Id = ++Uid, X = near[0].X, Z = near[0].Z, Dmg = 6 });
        }
        else
        {
            for (int i = 0; i < near.Count && i < 2; i++)
            {
                Foe g = near[i];
                g.Still = 1;
                int id = g.Id;
                Zones = Zones.FindAll(z => z.By != id);
            }

            Emit(EventKind.Still, c.P.X, 0, c.P.Z, System.Math.Min(2, near.Count));
        }

        Emit(EventKind.AllyCast);
    }

    private static void StepGlide(Craft c, double dt)
    {
        if (c.Air == 0)
        {
            c.Glided = false;
        }

        if (!(c.Glide > 0))
        {
            return;
        }

        c.Glide = Max(0, c.Glide - dt);
        if (c.Air == 0 || c.Flipped)
        {
            c.Glide = 0;
            return;
        }

        c.V = c.V with { Y = Max(c.V.Y + (G * 0.72 * dt), -3.2) };
        double k = Exp(-dt * 3);
        c.W = new Vec3d(c.W.X * k, c.W.Y, c.W.Z * k);
    }

    private void StepRally()
    {
        if (RallyNext is not int next || Over)
        {
            return;
        }

        if (next >= Posts.Count)
        {
            return;
        }

        Post g = Posts[next];
        Craft c = Craft;
        if (Hypot(c.P.X - g.X, c.P.Z - g.Z) > GATE_R)
        {
            return;
        }

        g.Lit = true;
        RallyNext = next + 1;
        Feat(300, 1, "gate");
        AddShard(1, g.X, g.Z);
        Emit(EventKind.Post, g.X, 0, g.Z, 0, g.Id);
        if (RallyNext >= Posts.Count)
        {
            End(true, EndReason.Won);
        }
    }

    private void StepRings(Vec3d prev)
    {
        Craft c = Craft;
        foreach (Ring r in Rings)
        {
            if (T < r.Cd)
            {
                continue;
            }

            double fx = Sin(r.Yaw);
            double fz = Cos(r.Yaw);
            double a = ((prev.X - r.X) * fx) + ((prev.Z - r.Z) * fz);
            double b = ((c.P.X - r.X) * fx) + ((c.P.Z - r.Z) * fz);
            if ((a < 0) == (b < 0))
            {
                continue;
            }

            double u = a / Or(a - b, 1);
            double px = prev.X + ((c.P.X - prev.X) * u);
            double py = prev.Y + ((c.P.Y - prev.Y) * u);
            double pz = prev.Z + ((c.P.Z - prev.Z) * u);
            if (Hypot(px - r.X, py - r.Y, pz - r.Z) > RING_R)
            {
                continue;
            }

            r.Cd = T + 3;
            c.Boost = Max(c.Boost, 1.4);
            Stats.Rings++;
            Feat(250, 1, "ring");
            Emit(EventKind.Ring, r.X, r.Y, r.Z, 0, r.Id);
        }
    }

    private void StepDraft(double dt)
    {
        Craft c = Craft;
        double sp = Hypot(c.V.X, c.V.Z);
        bool inWake = false;
        if (sp > 14 && c.Air == 0)
        {
            foreach (Foe f in Foes)
            {
                if (f.Hp <= 0 || !f.Def.Car)
                {
                    continue;
                }

                double fx = Sin(f.Yaw);
                double fz = Cos(f.Yaw);
                double dx = c.P.X - f.X;
                double dz = c.P.Z - f.Z;
                double back = -((dx * fx) + (dz * fz));
                double side = Abs((dx * fz) - (dz * fx));
                if (back > 3 && back < 20 && side < 3.2 + (back * 0.12))
                {
                    inWake = true;
                    break;
                }
            }
        }

        if (!inWake)
        {
            Draft = Draft < 0 ? Min(0, Draft + dt) : Max(0, Draft - (dt * 2));
            return;
        }

        Draft += dt;
        if (Draft >= DRAFT_T)
        {
            Draft = -1.5;
            c.Boost = Max(c.Boost, 1.2);
            Stats.Drafts++;
            Feat(150, 1, "draft");
            Emit(EventKind.Draft, c.P.X, 0, c.P.Z);
        }
    }

    private void StepPads()
    {
        Craft c = Craft;
        foreach (Pad p in Pads)
        {
            if (T < p.Cd)
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) > 3.6)
            {
                continue;
            }

            if (c.P.Y - Land.H(c.P.X, c.P.Z) > 3)
            {
                continue;
            }

            p.Cd = T + 1.5;
            c.Boost = Max(c.Boost, 1.1);
            double fx = Sin(p.Yaw);
            double fz = Cos(p.Yaw);
            c.V = new Vec3d(c.V.X + (fx * 6), c.V.Y, c.V.Z + (fz * 6));
            Stats.Pads++;
            Feat(100, 1, "pad");
            Emit(EventKind.Pad, p.X, 0, p.Z, 0, p.Id);
        }
    }

    // ── foes ──

    private void StepFoes(double dt)
    {
        for (int fi = 0; fi < Foes.Count; fi++)
        {
            Foe f = Foes[fi];
            if (!f.Alive)
            {
                continue;
            }

            FoeDef d = f.Def;
            f.Y = Land.H(f.X, f.Z);
            if (f.Lob > 0)
            {
                f.Lob = Max(0, f.Lob - dt);
                double u = 1 - (f.Lob / Or(f.LobT, 1));
                f.Y += 4 * TOSS_H * u * (1 - u);
                if (f.Lob == 0)
                {
                    f.LobT = 0;
                    Emit(EventKind.Thud, f.X, f.Y, f.Z, 0, f.Id);
                }
            }

            if (d.Fly != 0)
            {
                double alt = f.Alt ?? d.Fly;
                f.Alt = alt + (((f.Grounded != 0 ? 0 : d.Fly) - alt) * Min(1, dt * 3));
                f.Y += f.Alt.Value;
            }

            if (f.Elite == "mending" && T - f.Hit > 2 && f.Hp < f.MaxHp)
            {
                f.Hp = Min(f.MaxHp, f.Hp + (f.MaxHp * 0.08 * dt));
            }

            if (f.Lob > 0)
            {
                f.Vx *= 1 - (dt * 0.6);
                f.Vz *= 1 - (dt * 0.6);
                f.X = Clamp(f.X + (f.Vx * dt), 35, 477);
                f.Z = Clamp(f.Z + (f.Vz * dt), 35, 477);
                continue;
            }

            if (d.Speed == 0 || f.Still != 0 || f.Grounded != 0 || f.Surf != 0)
            {
                f.Vx *= 0.8;
                f.Vz *= 0.8;
                continue;
            }

            if (d.Car)
            {
                DriveRig(f, d, dt);
                continue;
            }

            Craft c = TargetOf(f);
            double dx = c.P.X - f.X;
            double dz = c.P.Z - f.Z;
            double dist = Or(Hypot(dx, dz), 1);
            double tx = dx / dist;
            double tz = dz / dist;
            double want = d.Speed * (f.Elite == "swift" ? 1.5 : 1) * (f.Rage ? (f.Type == FoeType.BossSerpent ? 1.1 : 1.25) : 1);
            if (d.Keep != 0)
            {
                if (dist < d.Keep - 6)
                {
                    tx = -tx;
                    tz = -tz;
                }
                else if (dist < d.Keep + 6)
                {
                    want = 2;
                }
            }

            if (dist > 150)
            {
                want *= 0.35;
            }

            if (d.Leash != 0 && f.Home is not null)
            {
                double hx = f.Home[0] - f.X;
                double hz = f.Home[1] - f.Z;
                double hd = Hypot(hx, hz);
                if (hd > d.Leash)
                {
                    tx = hx / hd;
                    tz = hz / hd;
                }
            }

            if (!IsBoss(f))
            {
                foreach (Rift r in Rifts)
                {
                    double rx = r.X - f.X;
                    double rz = r.Z - f.Z;
                    double rd = Hypot(rx, rz);
                    if (rd < 16 && rd > 0.5)
                    {
                        tx = rx / rd * 3;
                        tz = rz / rd * 3;
                        want = Max(want, 9);
                    }
                }
            }

            foreach (Foe o in Foes)
            {
                if (o == f || !o.Alive)
                {
                    continue;
                }

                double ox = f.X - o.X;
                double oz = f.Z - o.Z;
                double od = Hypot(ox, oz);
                if (od > 0 && od < 5)
                {
                    tx += ox / od * (5 - od) * 0.4;
                    tz += oz / od * (5 - od) * 0.4;
                }
            }

            double tl = Or(Hypot(tx, tz), 1);
            double water = Land.H(f.X, f.Z) < Land.Water ? 0.45 : 1;
            double ax = (tx / tl * want * water) - f.Vx;
            double az = (tz / tl * want * water) - f.Vz;
            double k = Min(1, dt * 3);
            f.Vx += ax * k;
            f.Vz += az * k;
            f.X = Clamp(f.X + (f.Vx * dt), 35, 477);
            f.Z = Clamp(f.Z + (f.Vz * dt), 35, 477);
            if (Hypot(f.Vx, f.Vz) > 0.5)
            {
                f.Yaw = Atan2(f.Vx, f.Vz);
            }
        }
    }

    private void DriveRig(Foe f, FoeDef d, double dt)
    {
        Craft c = TargetOf(f);
        double dx = c.P.X - f.X;
        double dz = c.P.Z - f.Z;
        double dist = Or(Hypot(dx, dz), 1);
        if (f.Side == 0 || double.IsNaN(f.Side))
        {
            f.Side = f.Id % 2 != 0 ? 1 : -1;
        }

        double side = f.Side;
        double gx = c.P.X - (dz / dist * d.Keep * side) - (dx / dist * (dist < d.Keep ? d.Keep : 0));
        double gz = c.P.Z + (dx / dist * d.Keep * side) - (dz / dist * (dist < d.Keep ? d.Keep : 0));
        bool race = false;
        if (f.Race is int rc && rc < Posts.Count)
        {
            race = true;
            Post g = Posts[rc];
            gx = g.X;
            gz = g.Z;
            if (Hypot(g.X - f.X, g.Z - f.Z) < 9)
            {
                f.Race = rc + 1;
                Emit(EventKind.RivalGate, 0, 0, 0, rc + 1, f.Id);
                if (rc + 1 >= Posts.Count)
                {
                    End(false, EndReason.RivalWon);
                    return;
                }
            }
        }
        else if (dist > 150)
        {
            gx = f.Home is not null ? f.Home[0] : f.X;
            gz = f.Home is not null ? f.Home[1] : f.Z;
        }

        double want = Atan2(gx - f.X, gz - f.Z);
        double turn = want - f.Yaw;
        while (turn > PI)
        {
            turn -= PI * 2;
        }

        while (turn < -PI)
        {
            turn += PI * 2;
        }

        double tr = RIG_TURN * Or(d.Turn, 1);
        f.Yaw += Clamp(turn, -tr * dt, tr * dt);
        double water = Land.H(f.X, f.Z) < Land.Water ? 0.45 : 1;
        double top = race
            ? d.Speed * 1.5 * f.Pace * water
            : d.Speed * (f.Elite == "swift" ? 1.5 : 1) * (f.Rage ? 1.2 : 1) * water * (dist > 150 ? 0.3 : 1);
        double sp = top * (1 - (0.45 * Min(1, Abs(turn) / 1.2)));
        double k = Min(1, dt * 2);
        f.Vx += ((Sin(f.Yaw) * sp) - f.Vx) * k;
        f.Vz += ((Cos(f.Yaw) * sp) - f.Vz) * k;
        foreach (Rift r in Rifts)
        {
            double rx = r.X - f.X;
            double rz = r.Z - f.Z;
            double rd = Hypot(rx, rz);
            if (rd < 16 && rd > 0.5)
            {
                f.Vx += rx / rd * 20 * dt;
                f.Vz += rz / rd * 20 * dt;
            }
        }

        f.X = Clamp(f.X + (f.Vx * dt), 35, 477);
        f.Z = Clamp(f.Z + (f.Vz * dt), 35, 477);
        if (f.X <= 35 || f.X >= 477 || f.Z <= 35 || f.Z >= 477)
        {
            f.Yaw += PI * dt;
        }
    }

    private void Collide()
    {
        Craft c = Craft;
        for (int fi = 0; fi < Foes.Count; fi++)
        {
            Foe f = Foes[fi];
            if (!f.Alive)
            {
                continue;
            }

            FoeDef d = f.Def;
            double dx = f.X - c.P.X;
            double dz = f.Z - c.P.Z;
            double dy = f.Y + (d.R * 0.6) - c.P.Y;
            double dist = Hypot(dx, dz);
            if (dist > d.R + 1.8 || Abs(dy) > d.R + 1.5)
            {
                continue;
            }

            double nx = dx / Or(dist, 1);
            double nz = dz / Or(dist, 1);
            double closing = ((c.V.X - f.Vx) * nx) + ((c.V.Z - f.Vz) * nz);
            double own = (c.V.X * nx) + (c.V.Z * nz);
            if (closing <= 1 || own < 4)
            {
                f.X = c.P.X + (nx * (d.R + 1.8));
                f.Z = c.P.Z + (nz * (d.R + 1.8));
                continue;
            }

            double n = Max(1, Round((Floor((closing - 4) / 3.2) + (c.Boost > 0 ? 2 : 0)) * c.RamFactor * Build.Ram));
            if (Charged > 0)
            {
                n += 3;
            }

            if (c.Boost > 0)
            {
                n += Build.TurboRam;
            }

            if (f.Still != 0)
            {
                n *= 2;
            }

            Stats.Rams++;
            Emit(EventKind.Ram, f.X, f.Y + (d.R * 0.5), f.Z, n, f.Id);
            HurtFoe(f, n, "ram");
            if (Charged > 0)
            {
                Foe? o = Nearest(f.X, f.Z, 25, f);
                if (o is not null)
                {
                    Emit(EventKind.Arc, o.X, o.Y, o.Z, 0, o.Id);
                    HurtFoe(o, 3, "arc");
                }
            }

            bool heavy = f.Type is FoeType.Heavy or FoeType.Nest or FoeType.Armoured or FoeType.HeavyRig or FoeType.BossRig || IsBoss(f);
            double keep = f.Alive ? (heavy ? 0.25 : 0.6) : heavy ? 0.5 : 0.85;
            c.V = new Vec3d(c.V.X - (nx * closing * (1 - keep)), c.V.Y, c.V.Z - (nz * closing * (1 - keep)));
            if (f.Alive && f.Type != FoeType.Nest && !IsBoss(f))
            {
                f.Vx += nx * closing * 0.8;
                f.Vz += nz * closing * 0.8;
                f.X += nx * 2;
                f.Z += nz * 2;
            }

            if (heavy && f.Alive && !IsBoss(f) && c.RamFactor < 1.5)
            {
                HurtCraft(1);
            }
        }
    }

    private Foe? Nearest(double x, double z, double r, Foe? not)
    {
        Foe? best = null;
        double bd = r;
        foreach (Foe f in Foes)
        {
            if (!f.Alive || f == not)
            {
                continue;
            }

            double d = Hypot(f.X - x, f.Z - z);
            if (d < bd)
            {
                bd = d;
                best = f;
            }
        }

        return best;
    }

    private void Goals()
    {
        Craft c = Craft;
        foreach (Post p in Posts)
        {
            if (p.Lit)
            {
                continue;
            }

            if (p.Kind == "cache")
            {
                if (Hypot(c.P.X - p.X, c.P.Z - p.Z) < 6 + (Build.Reach * 0.5))
                {
                    p.Lit = true;
                    Hull = Min(MaxHull, Hull + (Kind == "survive" ? 4 : 1));
                    if (Kind == "survive")
                    {
                        p.Back = Beat.N + 8;
                    }

                    Feat(200, 1, "cache");
                    AddShard(2, p.X, p.Z);
                    MintDie('A');
                    Emit(EventKind.Post, p.X, 0, p.Z, 0, p.Id);
                }
            }
            else if (p.Foe != 0)
            {
                Foe? f = FindFoe(p.Foe);
                if (f is not null)
                {
                    p.X = f.X;
                    p.Z = f.Z;
                }

                if (f is null || !f.Alive)
                {
                    p.Lit = true;
                    Emit(EventKind.Post, p.X, 0, p.Z, 0, p.Id);
                }
            }
        }

        if (Kind != "posts" && Kind != "boss" && Kind != "survive" && Posts.TrueForAll(static p => p.Lit))
        {
            End(true, EndReason.Won);
        }

        if (Kind == "boss" && Posts.TrueForAll(static p => p.Lit))
        {
            End(true, EndReason.Won);
        }
    }

    // ── the gun ──

    private void FireGun(double dt)
    {
        GunDef G = Borrowed is not null ? Defs.Relic(Borrowed.Kind) : Defs.Gun(Vehicle);
        GunState g = Gun;
        Craft c = Craft;
        g.Cd = Max(0, g.Cd - dt);
        if (g.Over > 0)
        {
            g.Over = Max(0, g.Over - dt);
            g.Heat = g.Over / OVERHEAT;
            if (g.Over == 0)
            {
                Emit(EventKind.Cooled);
            }
        }
        else
        {
            g.Heat = Max(0, g.Heat - (dt * 0.25));
        }

        foreach (Shell s in Shells)
        {
            s.T += dt;
        }

        foreach (Shell s in Shells.FindAll(static s => s.T >= s.At))
        {
            Emit(EventKind.Shell, s.X, 0, s.Z, s.R);
            for (int pi = 0; pi < Pods.Count; pi++)
            {
                Pod p = Pods[pi];
                if (p.Up && Hypot(p.X - s.X, p.Z - s.Z) < s.R)
                {
                    Burst(p);
                }
            }

            for (int fi = 0; fi < Foes.Count; fi++)
            {
                Foe f = Foes[fi];
                if (f.Alive && Hypot(f.X - s.X, f.Z - s.Z) < s.R)
                {
                    HurtFoe(f, s.Dmg * (f.Still != 0 ? 2 : 1) * Build.GunDmg, "gun");
                    if (s.Toss != 0 && f.Alive)
                    {
                        Toss(f, s.Toss);
                    }
                }
            }
        }

        Shells = Shells.FindAll(static s => s.T < s.At);
        if (g.Over != 0 || g.Cd > 0)
        {
            return;
        }

        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double fl = Or(Hypot(fwd.X, fwd.Z), 1);
        double fx = fwd.X / fl;
        double fz = fwd.Z / fl;
        Foe? best = null;
        double bs = double.PositiveInfinity;
        foreach (Foe f in Foes)
        {
            if (!f.Alive)
            {
                continue;
            }

            double dx = f.X - c.P.X;
            double dz = f.Z - c.P.Z;
            double d = Hypot(dx, dz);
            if (d > G.Range || d < 1 || f.Under != 0)
            {
                continue;
            }

            double a = Acos(Clamp(((dx * fx) + (dz * fz)) / d, -1, 1));
            if (a > G.Cone)
            {
                continue;
            }

            double s = d + (a * 40);
            if (s < bs)
            {
                bs = s;
                best = f;
            }
        }

        for (int pi = 0; pi < Pods.Count; pi++)
        {
            Pod p = Pods[pi];
            if (!p.Up)
            {
                continue;
            }

            double dx = p.X - c.P.X;
            double dz = p.Z - c.P.Z;
            double d = Hypot(dx, dz);
            if (d > G.Range || d < 4)
            {
                continue;
            }

            if (Acos(Clamp(((dx * fx) + (dz * fz)) / d, -1, 1)) > G.Cone)
            {
                continue;
            }

            int nearN = 0;
            foreach (Foe f in Foes)
            {
                if (f.Alive && f.Under == 0 && Hypot(f.X - p.X, f.Z - p.Z) < POD_R)
                {
                    nearN++;
                }
            }

            if (nearN < 2)
            {
                continue;
            }

            g.Cd = G.Every;
            Emit(EventKind.Shot, p.X, Land.H(p.X, p.Z), p.Z);
            Burst(p);
            return;
        }

        if (best is null)
        {
            return;
        }

        bool ol = Overload > 0;
        g.Cd = G.Every * (ol ? 0.5 : 1);
        if (!ol && Borrowed is null)
        {
            g.Heat += G.Heat * Build.GunHeat;
        }

        Stats.Shots++;
        double Mul(Foe f) => (f.Still != 0 ? 2 : 1) * Build.GunDmg * (ol ? 1.25 : 1);
        double fromY = c.P.Y + 0.9;
        if (G.Kind == "mortar")
        {
            Shells.Add(new Shell
            {
                Id = ++Uid,
                X = best.X + (best.Vx * G.Flight),
                Z = best.Z + (best.Vz * G.Flight),
                T = 0,
                At = G.Flight,
                R = G.SplashR,
                Dmg = G.Dmg,
                Toss = G.Toss,
                Fx = c.P.X,
                Fy = fromY,
                Fz = c.P.Z,
            });
            Emit(EventKind.Shot, best.X, best.Y, best.Z);
        }
        else if (G.Kind == "lance")
        {
            double dx = best.X - c.P.X;
            double dz = best.Z - c.P.Z;
            double d = Hypot(dx, dz);
            double ux = dx / d;
            double uz = dz / d;
            Emit(EventKind.Shot, c.P.X + (ux * G.Range), best.Y, c.P.Z + (uz * G.Range));
            bool focus = Borrowed is null;
            if (focus)
            {
                double was = g.Fn;
                g.Fn = g.Fid == best.Id ? Min(FOCUS_MAX, g.Fn + 1) : 0;
                g.Fid = best.Id;
                if (g.Fn == FOCUS_MAX && was < FOCUS_MAX)
                {
                    Emit(EventKind.Focus, best.X, best.Y, best.Z);
                }
            }

            for (int fi = 0; fi < Foes.Count; fi++)
            {
                Foe f = Foes[fi];
                if (!f.Alive)
                {
                    continue;
                }

                double px = f.X - c.P.X;
                double pz = f.Z - c.P.Z;
                double along = (px * ux) + (pz * uz);
                if (along < 0 || along > G.Range)
                {
                    continue;
                }

                if (Abs((px * uz) - (pz * ux)) < f.Def.R + 0.6)
                {
                    HurtFoe(f, G.Dmg * Mul(f) * (focus && f == best ? 1 + (0.15 * g.Fn) : 1), "gun");
                }
            }
        }
        else
        {
            Emit(EventKind.Shot, best.X, best.Y, best.Z);
            HurtFoe(best, G.Dmg * Mul(best), "gun");
            if (G.Splash != 0)
            {
                for (int fi = 0; fi < Foes.Count; fi++)
                {
                    Foe f = Foes[fi];
                    if (f.Alive && f != best && Hypot(f.X - best.X, f.Z - best.Z) < G.SplashR)
                    {
                        HurtFoe(f, G.Splash * Mul(f), "gun");
                    }
                }
            }
        }

        if (g.Heat >= 1)
        {
            g.Heat = 1;
            g.Over = OVERHEAT;
            Emit(EventKind.Overheat);
        }
    }

    // ── the drift, the slam, tricks ──

    private void DriftTurbo(MissionInput input, double dt)
    {
        Craft c = Craft;
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        Vec3d right = c.Q.Rotate(Vec3d.Right);
        double side = Abs(Vec3d.Dot(c.V, right));
        double along = Vec3d.Dot(c.V, fwd);
        int contacts = 0;
        foreach (Wheel w in c.Wheels)
        {
            if (w.Contact)
            {
                contacts++;
            }
        }

        bool ground = contacts >= 2 || (c.Spec.Hover && c.Air == 0);
        if (input.Handbrake && ground && along > 9 && side > 2.5)
        {
            double before = Drift;
            Drift += dt;
            foreach (double tier in (ReadOnlySpan<double>)[0.8, 1.6, 2.6])
            {
                if (before < tier && Drift >= tier)
                {
                    Emit(EventKind.DriftTier, 0, 0, 0, tier < 1 ? 1 : tier < 2 ? 2 : 3);
                }
            }
        }
        else if (!input.Handbrake && Drift > 0)
        {
            int tier = Drift >= 2.6 ? 3 : Drift >= 1.6 ? 2 : Drift >= 0.8 ? 1 : 0;
            Drift = 0;
            if (tier != 0)
            {
                double[] boosts = [0, 0.7, 1.3, 2.0];
                c.Boost = Max(c.Boost, boosts[tier]);
                Emit(EventKind.Turbo, 0, 0, 0, tier);
                if (tier >= 2)
                {
                    Feat(100 * tier, 1, "drift");
                }

                if (tier >= 2 && Build.StaticTyres != 0)
                {
                    double cx = c.P.X;
                    double cz = c.P.Z;
                    List<Foe> near = Foes.FindAll(f => f.Alive && Hypot(f.X - cx, f.Z - cz) < 30);
                    StableSort(near, (a, z) => Hypot(a.X - cx, a.Z - cz) - Hypot(z.X - cx, z.Z - cz));
                    for (int i = 0; i < near.Count && i < tier; i++)
                    {
                        Foe f = near[i];
                        Emit(EventKind.Arc, f.X, f.Y, f.Z, 0, f.Id);
                        HurtFoe(f, 4, "arc");
                    }
                }
            }
        }
        else if (!ground || along < 6)
        {
            Drift = Max(0, Drift - (dt * 2));
        }
    }

    private void DoSlam(double air)
    {
        Craft c = Craft;
        int stomp = Stomp;
        Stomp = 0;
        bool armed = Slam > 0 || stomp != 0 || (Build.HangTime != 0 && air >= 1.0);
        if (air < (stomp != 0 ? 0.2 : armed ? 0.5 : 1.2))
        {
            return;
        }

        double r = armed ? 8 + (2 * Ranks.M) : 6;
        double dmg = armed ? 3 + (2 * Ranks.M) : 2;
        Slam = 0;
        Stats.Slams++;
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
            HurtFoe(f, dmg * (f.Still != 0 ? 2 : 1), "slam");
            if (f.Alive && f.Type != FoeType.Nest && !IsBoss(f))
            {
                f.Vx += dx / Or(d, 1) * 14;
                f.Vz += dz / Or(d, 1) * 14;
                Toss(f, 0.6);
            }
        }

        Emit(EventKind.Slam, c.P.X, 0, c.P.Z, r);
    }

    private void StepTricks(double dt)
    {
        Craft c = Craft;
        if (c.Air > 0.15)
        {
            Trick ??= new Trick();
            Vec3d wb = c.Q.InverseRotate(c.W);
            Trick.Pitch += wb.X * dt;
            Trick.Yaw += wb.Y * dt;
            Trick.Roll += wb.Z * dt;
            Trick.T = c.Air;
        }
        else if (Trick is not null && c.Air == 0)
        {
            Trick t = Trick;
            Trick = null;
            if (!c.Flipped)
            {
                DoSlam(t.T);
            }

            if (c.Flipped || t.T < 0.6)
            {
                return;
            }

            double spin = Turns(t.Yaw);
            double flip = Turns(t.Pitch);
            double barrel = Turns(t.Roll);
            int names = (spin != 0 ? 1 : 0) + (flip != 0 ? 1 : 0) + (barrel != 0 ? 1 : 0);
            bool big = t.T >= 1.6;
            if (names == 0 && !big)
            {
                return;
            }

            Stats.Tricks++;
            Feat(150 * Max(1, spin + (flip * 2) + (barrel * 2)), System.Math.Max(1, names), "trick");
            double score = spin + (flip * 2) + (barrel * 2) + (big ? 1 : 0);
            Emit(EventKind.Trick, 0, 0, 0, score);
            if (big || names != 0)
            {
                MintDie('A');
            }

            if (names != 0)
            {
                MintDie('O');
            }

            if (score >= 4)
            {
                MintDie('O');
            }

            if (names != 0 && (Gun.Heat > 0 || Gun.Over != 0))
            {
                Gun.Heat = 0;
                Gun.Over = 0;
                Emit(EventKind.Vent);
            }
        }

        static double Turns(double x) => Floor((Abs(x) / (PI * 2)) + 0.3);
    }

    // ── one step ──

    /// <summary>Advance the mission one step.</summary>
    /// <param name="input">This step's input (null: none).</param>
    /// <param name="dt">The step, seconds.</param>
    public Mission Step(MissionInput? input, double dt)
    {
        Events = [];
        if (Over)
        {
            return this;
        }

        input ??= new MissionInput();
        SteerIn = input.Steer;
        if (input.Act is not null)
        {
            Act(input.Act);
        }

        T += dt;
        Tick++;
        Vec3d prevP = Craft.P;
        Craft.Step(Land, new CraftInput { Throttle = input.Throttle, Steer = input.Steer, Pitch = input.Pitch, Handbrake = input.Handbrake, Boost = input.Boost }, dt);
        StepRings(prevP);
        StepRally();
        StepDraft(dt);
        if (Craft.Glide > 0 && Craft.Air > 0)
        {
            Stats.Glide += dt;
        }

        StepGlide(Craft, dt);
        StepTricks(dt);
        Land.Step(dt);
        StepPads();
        StepSpires();
        StepRelics(dt);
        StepPods();
        if (Wake is not null && T >= WakeT)
        {
            WakeT = T + 0.25;
            Wake.Add([Craft.P.X, Craft.P.Z]);
            if (Wake.Count > 16)
            {
                Wake.RemoveAt(0);
            }
        }

        StepConvoy(dt);
        StepAlly(dt);
        if (Craft.Air > 0)
        {
            Stats.Air += dt;
        }

        Craft cs = Craft;
        FlipT = cs.Flipped && Hypot(cs.V.X, cs.V.Z) < 4 ? FlipT + dt : 0;
        if (FlipT > 1.2)
        {
            cs.Right(Land);
            FlipT = 0;
            Emit(EventKind.Righted);
        }

        StepFoes(dt);
        Collide();
        FireGun(dt);
        Goals();
        if (Tempest > 0)
        {
            Tempest = Max(0, Tempest - dt);
            TempestT -= dt;
            if (TempestT <= 0)
            {
                TempestT = 1.0 / 3;
                Craft c = Craft;
                double cx = c.P.X;
                double cz = c.P.Z;
                List<Foe> live = Foes.FindAll(f => f.Alive && Hypot(f.X - cx, f.Z - cz) < 60);
                if (live.Count > 0)
                {
                    Foe f = live[(int)Floor(Rand(Stream.Foes) * live.Count)];
                    Emit(EventKind.Strike, f.X, f.Y, f.Z, 0, f.Id);
                    HurtFoe(f, 3 * (f.Still != 0 ? 2 : 1), "od");
                }
            }
        }

        DriftTurbo(input, dt);
        if (Combo.T > 0)
        {
            Combo.T = Max(0, Combo.T - dt);
            if (Combo.T == 0)
            {
                if (Combo.N >= 3)
                {
                    Emit(EventKind.ComboEnd, 0, 0, 0, Combo.N);
                }

                Combo.N = 0;
            }
        }

        if (Over)
        {
            return this;
        }

        Charged = Max(0, Charged - dt);
        Overload = Max(0, Overload - dt);
        if (Tick % 30 == 0)
        {
            Craft c = Craft;
            Past.Add(new PastSnap { P = c.P, V = c.V, Q = c.Q, Hull = Hull });
            if (Past.Count > 17)
            {
                Past.RemoveAt(0);
            }
        }

        if (Slam > 0 && Craft.Air == 0 && Trick is null)
        {
            Slam = Max(0, Slam - dt);
        }

        BeatState b = Beat;
        double before = b.T / Defs.Beat;
        b.T += dt;
        double now = b.T / Defs.Beat;
        if (before < 0.3 && now >= 0.3)
        {
            for (int fi = 0; fi < Foes.Count; fi++)
            {
                Foe f = Foes[fi];
                if (f.Alive && f.Plan is null)
                {
                    PlanFoe(f);
                }
            }

            StepWeather();
        }

        if (!b.Planted)
        {
            Craft c = Craft;
            foreach (Zone zn in Zones)
            {
                if (!zn.Follows || zn.Kind == ZoneKind.Heavy)
                {
                    continue;
                }

                zn.X += (c.P.X + (c.V.X * 1.2) - zn.X) * Min(1, dt * 1.6);
                zn.Z += (c.P.Z + (c.V.Z * 1.2) - zn.Z) * Min(1, dt * 1.6);
            }
        }

        foreach (Zone zn in Zones)
        {
            if (zn.Kind != ZoneKind.Heavy)
            {
                continue;
            }

            Foe? f = FindFoe(zn.By);
            if (f is not null && !b.Planted)
            {
                zn.X = f.X;
                zn.Z = f.Z;
            }
        }

        if (before < Defs.Plant && now >= Defs.Plant)
        {
            b.Planted = true;
            foreach (Zone z in Zones)
            {
                z.Planted = true;
            }

            Emit(EventKind.Plant);
        }

        if (b.T >= Defs.Beat)
        {
            Downbeat();
            if (!Over)
            {
                BeatBegin();
            }
        }

        if (Craft.P.Y < Land.Water - 6)
        {
            End(false, EndReason.Sank);
        }

        return this;
    }
}
