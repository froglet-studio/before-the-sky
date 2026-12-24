using Koto.Math;
using Koto.Physics;
using static BeforeTheSky.Toys.Bench;

namespace BeforeTheSky.Toys;

/// <summary>A place a dare points at.</summary>
/// <param name="At">Where.</param>
/// <param name="Radius">How wide.</param>
/// <param name="Done">Whether it has been reached.</param>
public record struct Mark(Vec3d At, double Radius, bool Done);

/// <summary>One go at a dare.</summary>
public sealed class Try
{
    /// <summary>Seconds since it began, by the toybox's clock.</summary>
    public double Seconds { get; set; }

    /// <summary>The score.</summary>
    public double Score { get; set; }

    /// <summary>Whether it is over.</summary>
    public bool Done { get; private set; }

    /// <summary>Whether it was done.</summary>
    public bool Won { get; private set; }

    /// <summary>The things it is about.</summary>
    public List<Piece> Things { get; } = [];

    /// <summary>The places it is about.</summary>
    public List<Mark> Marks { get; } = [];

    /// <summary>When something last happened, seconds.</summary>
    public double Last { get; set; } = -1;

    /// <summary>End it.</summary>
    /// <param name="won">Whether it was done.</param>
    /// <param name="score">The score.</param>
    public void End(bool won, double score)
    {
        Done = true;
        Won = won;
        Score = score;
    }
}

/// <summary>
/// Something to try to do. It says what, sets out what is needed and keeps score; how is the player's business. What it
/// is about is slippery: a hand cannot pick it up, so a contraption has to.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Ask">What it asks.</param>
/// <param name="Tip">One way in.</param>
/// <param name="Unit">What it is scored in.</param>
/// <param name="Less">Whether less is better.</param>
/// <param name="Set">Sets it out.</param>
/// <param name="Watch">Keeps the score, each tick.</param>
public sealed record Dare(string Name, string Ask, string Tip, string Unit, bool Less, Action<Hand, Try> Set, Action<Hand, Try> Watch)
{
    /// <summary>The tag of what no hand can hold.</summary>
    public const string Slippery = "slippery";

    /// <summary>What the player may fairly say about it while it runs.</summary>
    /// <param name="t">The go.</param>
    public string Standing(Try t) => t.Last < 0 && t.Score == 0 ? "take your time" : $"{t.Score:F1} {Unit}";
}

/// <summary>The dares.</summary>
public static class Dares
{
    private static Blueprint Thing(string name, PartSpec p)
    {
        var b = new Bench(name, "Dares", "");
        b.Add(p with { Tag = Dare.Slippery });
        return b.Print;
    }

    private static PartSpec Critter => new()
    {
        Shape = Shape.Sphere(0.2),
        Stuff = Stuff.Rubber,
        Mass = 5,
        At = V(0, 0.2, 0),
        Role = Role.Critter,
        Paint = "#f7c9d4",
        AirCatch = 0.6,
    };

    private static double Ground(Hand h, Vec3d p) => h.World.W.Land!.Surface(p.X, p.Z);

    private static void Put(Hand h, Try t, Blueprint b, double x, double z, double up = 0.01)
    {
        foreach (Piece p in h.World.Put(b, new Vec3d(x, h.World.W.Land!.Surface(x, z) + up, z)))
        {
            if (p.Spec.Tag == Dare.Slippery)
            {
                t.Things.Add(p);
            }
        }
    }

    /// <summary>All of them.</summary>
    public static IReadOnlyList<Dare> All { get; } =
    [
        new("Critter mail", "Send this critter as far down the field as you can. It must arrive alive, which it always does.", "Every thrower on the shelf will take a critter, if you get it to hop in.", "m", false,
            static (h, t) => Put(h, t, Thing("Critter", Critter), 0, -4),
            static (h, t) =>
            {
                Body c = t.Things[0].Body;
                t.Score = KMath.Max(t.Score, c.Position.Z);
                bool still = QMath.Len(c.Velocity) < 0.4 && c.Position.Y < Ground(h, c.Position) + 0.5;
                t.Last = c.Position.Z > 12 && still ? t.Last + SimDt : 0;
                if (t.Last > 1)
                {
                    t.End(true, c.Position.Z);
                }
            }),
        new("The high bell", "Ring the bell. It is fourteen metres up a pole.", "Things that throw. Things that fly. Things that grow very tall.", "s", true,
            static (h, t) =>
            {
                var b = new Bench("High bell", "Dares", "");
                b.Bar(Stuff.Steel, V(0, 0, 0.9), V(0, 14.6, 0.9), 0.3, 0, true);
                b.Bar(Stuff.Steel, V(0, 14.8, 1), V(0, 14.8, -0.2), 0.2, 0, true);
                b.Set(b.Bell(V(0, 14, 0), 0.6), static p => p with { Fixed = true, Tag = Dare.Slippery });
                Put(h, t, b.Print, 0, 30);
            },
            static (_, t) =>
            {
                t.Score = t.Seconds;
                if (t.Things[0].Count > 0)
                {
                    t.End(true, t.Seconds);
                }
            }),
        new("Eggs across", "Get the eggs over the gorge behind you. They are eggs. Bring as many as arrive.", "Slow is smooth. A squeezed clock is slower.", "eggs", false,
            static (h, t) =>
            {
                h.Yaw = KMath.PI;
                h.Eye = new Vec3d(0, 4, -4);
                for (int i = 0; i < 6; i++)
                {
                    Put(h, t, Thing("Egg", new PartSpec { Shape = Shape.Sphere(0.16), Stuff = Stuff.Glass, Mass = 1, At = V(0, 0.16, 0), Role = Role.Fragile, Paint = "#f6efdc" }), ((i % 3) - 1) * 0.36, -13 - (0.36 * (i / 3)));
                }

                t.Marks.Add(new Mark(new Vec3d(0, 0, Playground.GorgeFar - 6), 4, false));
            },
            static (h, t) =>
            {
                int over = 0, whole = 0;
                foreach (Piece p in t.Things)
                {
                    if (!p.Body.Alive)
                    {
                        continue;
                    }

                    whole++;
                    over += p.Body.Position.Z < Playground.GorgeFar - 1 && p.Body.Position.Y > -1 && p.Body.Position.Y < 3 ? 1 : 0;
                }

                t.Score = over;
                t.Last = over > 0 && over == whole ? KMath.Max(0, t.Last) + SimDt : 0;
                if (t.Last > 2 || whole == 0)
                {
                    t.End(over > 0, over);
                }
            }),
        new("Bedtime", "Ten critters. One ring. Get them all in it at once. They do not want to go.", "They are light. Fans, scoops, wells, tunnels.", "s", true,
            static (h, t) =>
            {
                for (int i = 0; i < 10; i++)
                {
                    double a = i * 2.4;
                    Put(h, t, Thing("Critter", Critter), 7 * KMath.Cos(a), 9 + (5 * KMath.Sin(a)));
                }

                t.Marks.Add(new Mark(new Vec3d(0, 0, 24), 3.5, false));
            },
            static (_, t) =>
            {
                t.Score = t.Seconds;
                Mark m = t.Marks[0];
                int home = 0;
                foreach (Piece p in t.Things)
                {
                    Vec3d d = p.Body.Position - m.At;
                    home += KMath.Hypot(d.X, d.Z) < m.Radius ? 1 : 0;
                }

                if (home == t.Things.Count)
                {
                    t.End(true, t.Seconds);
                }
            }),
        new("Do not land", "Get something with a seat off the ground, all of it, and keep it there.", "Two minutes is plenty. A balloon would be cheating, if there were such a thing.", "s", false,
            static (_, _) => { },
            static (h, t) =>
            {
                if (h.World.Seat is Piece seat && t.Things.Count == 0)
                {
                    t.Things.AddRange(h.World.Whole(seat));
                }

                double low = double.PositiveInfinity;
                foreach (Piece p in t.Things)
                {
                    low = p.Spec.Fixed ? 0 : KMath.Min(low, p.Body.Position.Y - p.Body.BoundRadius - Ground(h, p.Body.Position));
                }

                if (t.Things.Count > 0 && low > 0.6)
                {
                    t.Last = 0;
                    t.Score += SimDt;
                }
                else if (t.Score < 3)
                {
                    // a hop does not count
                    t.Score = 0;
                    t.Things.Clear();
                }

                if (t.Score >= 120 || (t.Score >= 3 && low < 0.1))
                {
                    t.End(true, t.Score);
                }
            }),
        new("One good hit", "Six floors of glass, sixty metres away. Ten seconds from the first crack. Break as much as you can.", "Heavy helps. So does fast. So does coming back for more.", "panes", false,
            static (h, t) =>
            {
                Blueprint b = ShelfParts.GlassTower();
                for (int i = 0; i < b.Parts.Count; i++)
                {
                    b.Parts[i] = b.Parts[i] with { Tag = Dare.Slippery };
                }

                Put(h, t, b, 0, 60);
            },
            static (_, t) =>
            {
                int broken = t.Things.Count(static p => !p.Body.Alive);
                if (broken > 0 && t.Last < 0)
                {
                    t.Last = t.Seconds;
                }

                t.Score = broken;
                if ((t.Last >= 0 && t.Seconds - t.Last > 10) || broken == t.Things.Count)
                {
                    t.End(broken > 0, broken);
                }
            }),
        new("Weightlifter", "Two tonnes of stone. Lift it three metres, and hold it there while you count to three.", "It is only two tonnes until you point a lamp at it.", "s", true,
            static (h, t) => Put(h, t, Thing("Stone", new PartSpec { Shape = Shape.Box(V(0.6, 0.6, 0.6)), Stuff = Stuff.Stone, Mass = 2000, At = V(0, 0.6, 0), Paint = "#8f897d" }), 0, 4),
            static (h, t) =>
            {
                Body b = t.Things[0].Body;
                t.Score = t.Seconds;
                t.Last = b.Position.Y - Ground(h, b.Position) > 3.6 ? KMath.Max(0, t.Last) + SimDt : 0;
                if (t.Last > 3)
                {
                    t.End(true, t.Seconds);
                }
            }),
        new("One thing after another", "Make things happen: bangs, rings, smashes, snaps. Every one has to come within two seconds of the last.", "Poppers set off poppers. Bells set off anything you like.", "in a row", false,
            static (_, _) => { },
            static (h, t) =>
            {
                foreach (Happening x in h.World.Happened)
                {
                    if (x.Kind is "ring" or "pop" or "shatter" or "snap")
                    {
                        t.Score++;
                        t.Last = t.Seconds;
                    }
                }

                if (t.Last >= 0 && t.Seconds - t.Last > 2)
                {
                    if (t.Score >= 3)
                    {
                        t.End(true, t.Score);
                    }

                    t.Score = 0;
                    t.Last = -1;
                }
            }),
        new("Round the hill", "Six gates. Any contraption with a seat. The clock starts at the first.", "The ramp is quicker than going round it. Probably.", "s", true,
            static (h, t) =>
            {
                foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(0, 10), (0, 60), (-46, 52), (-46, 2), (-30, -18), (0, -10)])
                {
                    t.Marks.Add(new Mark(new Vec3d(x, h.World.W.Land!.Surface(x, z), z), 5, false));
                }
            },
            static (h, t) =>
            {
                if (h.World.Seat is not Piece s)
                {
                    return;
                }

                int next = t.Marks.FindIndex(static m => !m.Done);
                Mark m = t.Marks[next];
                Vec3d d = s.Body.Position - m.At;
                if (KMath.Hypot(d.X, d.Z) < m.Radius)
                {
                    t.Marks[next] = m with { Done = true };
                    t.Last = next == 0 ? t.Seconds : t.Last;
                    if (next == t.Marks.Count - 1)
                    {
                        t.End(true, t.Seconds - t.Last);
                        return;
                    }
                }

                t.Score = t.Last >= 0 ? t.Seconds - t.Last : 0;
            }),
        new("Moon shot", "Get anything at all as high as you can.", "A broomstick on a broomstick on a broomstick.", "m", false,
            static (_, _) => { },
            static (h, t) =>
            {
                double top = 0;
                foreach (Piece p in h.World.Pieces)
                {
                    if (!h.Held.Contains(p) && !p.Spec.Fixed)
                    {
                        top = KMath.Max(top, p.Body.Position.Y - Ground(h, p.Body.Position));
                    }
                }

                if (top > t.Score && top > 8)
                {
                    t.Score = top;
                    t.Last = t.Seconds;
                }

                if (t.Last >= 0 && t.Seconds - t.Last > 6)
                {
                    t.End(true, t.Score);
                }
            }),
    ];

    private const double SimDt = 1 / 120.0;
}
