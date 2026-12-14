using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

/// <summary>
/// The autopilot: plays a mission with the same inputs a player has (port of the prototype's bot.js).
/// It is the measuring stick for the "winnable" and "not trivial" bars, so it plays plainly: it drives to the
/// nearest unlit post, waits beside it for the downbeat, steps out of planted marks, and spends dice when a
/// simple rule says so. It never reads the dice to come.
/// </summary>
public sealed class Bot
{
    private double stuck, backing, cool, runup;

    /// <summary>What the autopilot would press this step.</summary>
    /// <param name="m">The mission.</param>
    /// <param name="dt">The step, in seconds.</param>
    /// <returns>The input.</returns>
    public MissionInput Input(Mission m, double dt)
    {
        Craft c = m.Craft;
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        double yaw = Atan2(fwd.X, fwd.Z);
        double speed = Vec3d.Dot(c.V, fwd);
        double tBeat = m.Beat.T / Defs.Beat;
        double toDown = Defs.Beat - m.Beat.T;
        var o = new MissionInput();
        cool = Max(0, cool - dt);
        if (c.Flipped && Hypot(c.V.X, c.V.Z) < 3)
        {
            o.Act = "right";
            return o;
        }

        var unlit = m.Posts.Where(static p => !p.Lit).ToList();
        if (unlit.Count == 0)
        {
            return o;
        }

        // the boss last: its anchors first
        if (unlit.Exists(static p => p.Kind != "boss"))
        {
            unlit = unlit.Where(static p => p.Kind != "boss").ToList();
        }

        Post post;
        if (m.Convoy is not null)
        {
            post = m.Convoy.Next < m.Posts.Count ? m.Posts[m.Convoy.Next] : unlit[0];
        }
        else if (m.RallyNext is int rn)
        {
            post = rn < m.Posts.Count ? m.Posts[rn] : unlit[0];
        }
        else
        {
            // the nearest, counting a turn as distance (the first of equals, as a stable sort gives)
            post = unlit[0];
            double best = Cost(post);
            for (int i = 1; i < unlit.Count; i++)
            {
                double k = Cost(unlit[i]);
                if (k < best)
                {
                    best = k;
                    post = unlit[i];
                }
            }
        }

        double tx = post.X;
        double tz = post.Z;
        if (m.Convoy is Convoy v)
        {
            // ride a little ahead of the convoy and sweep the foes in front of it
            double lx = post.X - v.X;
            double lz = post.Z - v.Z;
            double l = Or(Hypot(lx, lz), 1);
            Foe? foe = null;
            double fBest = 0;
            foreach (Foe f in m.Foes)
            {
                if (!f.Alive || f.Type == FoeType.Nest || !(Hypot(f.X - v.X, f.Z - v.Z) < 55) || !OnRoad(f))
                {
                    continue;
                }

                double d = Hypot(f.X - c.P.X, f.Z - c.P.Z);
                if (foe is null || d < fBest)
                {
                    foe = f;
                    fBest = d;
                }
            }

            if (foe is null)
            {
                foreach (Foe f in m.Foes)
                {
                    if (!f.Alive || f.Type == FoeType.Nest || !(Hypot(f.X - v.X, f.Z - v.Z) < 30))
                    {
                        continue;
                    }

                    double d = Hypot(f.X - v.X, f.Z - v.Z);
                    if (foe is null || d < fBest)
                    {
                        foe = f;
                        fBest = d;
                    }
                }
            }

            tx = foe is not null ? foe.X : v.X + (lx / l * 16);
            tz = foe is not null ? foe.Z : v.Z + (lz / l * 16);
            if (Hypot(tx - v.X, tz - v.Z) > 55)
            {
                tx = v.X + (lx / l * 16);
                tz = v.Z + (lz / l * 16);
            }

            bool OnRoad(Foe f)
            {
                foreach (Zone zn in m.Zones)
                {
                    if (zn.By == f.Id && Hypot(zn.X - v.X, zn.Z - v.Z) < 50 && Hypot(zn.X - c.P.X, zn.Z - c.P.Z) > zn.R + 3)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        double dPost = Hypot(post.X - c.P.X, post.Z - c.P.Z);

        // a big foe is rammed from a run-up: too close, drive off to the side and come again
        if (post.Foe != 0 && post.Kind == "boss")
        {
            if (dPost < 13 && runup == 0)
            {
                runup = 2.6;
            }

            if (runup > 0)
            {
                runup = Max(0, runup - dt);
                tx = c.P.X + ((c.P.X - post.X) * 3) + ((post.Z - c.P.Z) * 0.8);
                tz = c.P.Z + ((c.P.Z - post.Z) * 3) - ((post.X - c.P.X) * 0.8);
            }
        }

        bool waits = post.Kind == "post"; // a post is lit at the downbeat; anything else is driven into
        bool near = waits && dPost < Defs.PostR + 4;

        // a planted mark it stands in: find the nearest spot clear of every mark (inside the post's circle if near)
        double look = Min(toDown, 1.2);
        bool marked = m.Beat.Planted && (InMark(c.P.X, c.P.Z) || InMark(c.P.X + (c.V.X * look), c.P.Z + (c.V.Z * look)));
        if (marked)
        {
            bool found = false;
            double bx = 0, bz = 0, bd = 0;
            double[] radii = [6, 10, 14, 20];
            for (int k = 0; k < 16; k++)
            {
                double a = k / 16.0 * PI * 2;
                foreach (double r in radii)
                {
                    double x = (near ? post.X : c.P.X) + (Cos(a) * (near ? Min(r, Defs.PostR - 2) : r));
                    double z = (near ? post.Z : c.P.Z) + (Sin(a) * (near ? Min(r, Defs.PostR - 2) : r));
                    if (InMark(x, z))
                    {
                        continue;
                    }

                    double d = Hypot(x - c.P.X, z - c.P.Z);
                    if (!found || d < bd)
                    {
                        found = true;
                        bx = x;
                        bz = z;
                        bd = d;
                    }
                }
            }

            if (found)
            {
                tx = bx;
                tz = bz;
            }
        }

        // a full weapon crate close by and roughly on the way is worth the detour
        if (m.Borrowed is null && m.RallyNext is null)
        {
            double gx = tx - c.P.X;
            double gz = tz - c.P.Z;
            double gl = Or(Hypot(gx, gz), 1);
            foreach (Relic r in m.Relics)
            {
                if (r.Back > m.T)
                {
                    continue;
                }

                double rx = r.X - c.P.X;
                double rz = r.Z - c.P.Z;
                double rl = Hypot(rx, rz);
                if (rl > 34 || rl > gl)
                {
                    continue;
                }

                if (((rx * gx) + (rz * gz)) / Or(rl * gl, 1) < 0.4)
                {
                    continue;
                }

                if (InMark(r.X, r.Z))
                {
                    continue;
                }

                tx = r.X;
                tz = r.Z;
                break;
            }
        }

        double dx = tx - c.P.X;
        double dz = tz - c.P.Z;
        double dist = Hypot(dx, dz);

        // steer around heavy foes that lie ahead: ramming them hurts the craft too
        foreach (Foe f in m.Foes)
        {
            if (!f.Alive || (f.Type != FoeType.Heavy && f.Type != FoeType.Nest && !f.Def.Boss && f.Type != FoeType.Armoured) || f.Id == post.Foe)
            {
                continue;
            }

            double fx = f.X - c.P.X;
            double fz = f.Z - c.P.Z;
            double fd = Hypot(fx, fz);
            if (fd > 26 || fd > dist + 4)
            {
                continue;
            }

            double ahead = ((fx * dx) + (fz * dz)) / Or(fd * dist, 1);
            if (ahead < 0.3)
            {
                continue;
            }

            // push the aim sideways, away from the foe, harder the closer it is
            double side = Or(Sign((fx * dz) - (fz * dx)), 1);
            double w = (26 - fd) / 26 * 1.4;
            double ox = dx;
            dx += -side * dz * w;
            dz += side * ox * w;
        }

        double err = Mission.WrapAngle(Atan2(dx, dz) - yaw);
        o.Steer = Clamp(-err * 2.2, -1, 1);
        if (near && !marked)
        {
            // beside the post: settle and wait for the downbeat
            o.Throttle = speed > 3 ? -1 : dist > 5 ? 0.4 : 0;
        }
        else
        {
            // brake to arrive: slow for the turn, and for the stop if the downbeat is close
            double turnSlow = Abs(err) > 0.9 ? 0.25 : 1;
            o.Throttle = speed > (30 * turnSlow) + 6 ? -0.6 : 1;
            if (waits && dist < 30 && speed > 18 && !marked)
            {
                o.Throttle = -1;
            }

            if (Abs(err) > 1.4 && speed > 12)
            {
                o.Handbrake = true;
            }
        }

        // unstick: no progress while driving, so back up with the wheel turned
        if (o.Throttle > 0 && Abs(speed) < 1.2)
        {
            stuck += dt;
        }
        else
        {
            stuck = Max(0, stuck - dt);
        }

        if (stuck > 1.8)
        {
            backing = 1.4;
            stuck = 0;
        }

        if (backing > 0)
        {
            backing -= dt;
            o.Throttle = -1;
            o.Steer = Or(-o.Steer, 1);
            o.Handbrake = false;
        }

        // a hop timed to the drum lifts the craft clear of a mark it cannot leave
        if (marked && toDown < 0.75 && toDown > 0.45 && m.Hops > 0 && c.Air == 0 &&
            InMark(c.P.X + (c.V.X * toDown), c.P.Z + (c.V.Z * toDown)))
        {
            o.Act = "hop";
            return o;
        }

        // overdrive when it would land on a crowd, or on a boss
        if (m.Od >= 1 && cool == 0)
        {
            int crowd = 0;
            bool boss = false;
            foreach (Foe f in m.Foes)
            {
                if (f.Alive && Hypot(f.X - c.P.X, f.Z - c.P.Z) < 30)
                {
                    crowd++;
                    boss |= f.Def.Boss;
                }
            }

            if (crowd >= 3 || boss)
            {
                o.Act = "od";
                cool = 0.5;
                return o;
            }
        }

        // the dice
        if (cool == 0)
        {
            string? a = null;
            if (marked && toDown < 1.4 && speed > 14 && m.Can('M') && !near)
            {
                a = "M";
            }
            else if (Within(45) >= 2 && m.Can('C'))
            {
                a = "C";
            }
            else if (m.Beat.Planted && Within(40) >= 3 && m.Can('T'))
            {
                a = "T";
            }
            else if (!near && dPost > 70 && Abs(err) < 0.15 && m.Can('S'))
            {
                a = "S";
            }
            else if (!near && dPost > 90 && Abs(err) < 0.2 && speed > 12 && c.Boost <= 0 && m.Held.Count(static x => x == 'A') >= 2)
            {
                a = "boost";
            }
            else if (Within(25) >= 1 && m.Can('C') && tBeat > 0.4)
            {
                a = "C";
            }

            if (a is not null)
            {
                o.Act = a;
                cool = 0.5;
            }
        }

        return o;

        double Cost(Post p)
        {
            double d = Hypot(p.X - c.P.X, p.Z - c.P.Z);
            double turn = Abs(Mission.WrapAngle(Atan2(p.X - c.P.X, p.Z - c.P.Z) - yaw));
            return d + (turn * 25);
        }

        bool InMark(double x, double z)
        {
            foreach (Zone zn in m.Zones)
            {
                if (Hypot(x - zn.X, z - zn.Z) < zn.R + 2.5)
                {
                    return true;
                }
            }

            return false;
        }

        int Within(double r)
        {
            int n = 0;
            foreach (Foe f in m.Foes)
            {
                if (f.Alive && f.Type != FoeType.Nest && Hypot(f.X - c.P.X, f.Z - c.P.Z) < r)
                {
                    n++;
                }
            }

            return n;
        }
    }

    /// <summary>JS <c>x || d</c> for a number.</summary>
    private static double Or(double x, double d) => x == 0 || double.IsNaN(x) ? d : x;
}
