using Koto.Sim;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

#pragma warning disable CS1591 // The run's fields mirror the prototype's run object one for one; see src/sim/run.js.

/// <summary>One leg of an expedition.</summary>
public sealed record LegDef(int Tier, string Kind, string? Weather = null, double Heat = 0, double Bonus = 0, bool Boss = false, LegDef? Alt = null);

/// <summary>A leg's result.</summary>
public sealed record LegResult(int Leg, bool Won, int Beats, double Kills, double Tricks, double Taken, double Score, double Combo, double Shards);

/// <summary>A haven event's state.</summary>
public sealed class HavenEvent
{
    public string K = "wreck";
    public bool Done;
    public int Pick = -1;
}

/// <summary>What an event leaves for the next leg.</summary>
public sealed class NextLeg
{
    public double Od;
    public double Clock;
}

/// <summary>
/// An expedition: five legs across rising country, with a haven between them. Port of the prototype's
/// <c>src/sim/run.js</c>. Plain data: it saves and resumes as JSON.
/// </summary>
public sealed class Run
{
    public Pilot Pilot;
    public string Vehicle = "buggy";
    public int Seed = 1;
    public double Heat;
    public int Leg;
    public int Legs = LegsDef.Length;
    public double Hull;
    public Build Build = new();
    public uint RngOffer;
    public uint RngEvent;
    public double Shards;
    public int Picks = 1;
    public int Rerolls;
    public HavenEvent? Event;
    public NextLeg Next = new();
    public List<string>? Offer;
    public List<string> Taken = [];
    public List<LegResult> Results = [];
    public List<int> Road = [];
    public bool Over;
    public bool Won;
    public int Level = 1;
    public int FreeSecond;
    public int Mended;

    /// <summary>The legs. Each crosses a new country; the last holds the boss.</summary>
    public static readonly LegDef[] LegsDef =
    [
        new(1, "posts"),
        new(2, "salvage", Weather: "quake", Alt: new(3, "posts", Weather: "storm", Bonus: 8)),
        new(2, "hunt", Alt: new(3, "convoy", Heat: 1, Bonus: 10)),
        new(3, "convoy", Alt: new(3, "hunt", Weather: "quake", Heat: 1, Bonus: 12)),
        new(3, "boss", Weather: "storm", Boss: true),
    ];

    /// <summary>The haven events, in order.</summary>
    public static readonly string[] Events = ["wreck", "shrine", "brood", "storm", "trader"];

    /// <summary>A new expedition.</summary>
    public static Run Make(Pilot pilot, int seed, double heat = 0, string? vehicle = null)
    {
        int s = seed != 0 ? seed : 1;
        return new Run
        {
            Pilot = pilot,
            Vehicle = vehicle is not null && Array.IndexOf(CraftSpec.Keys, vehicle) >= 0 ? vehicle : Defs.Vehicle(pilot),
            Seed = s,
            Heat = Max(0, Min(5, heat)),
            Hull = Defs.Hull(pilot),
            RngOffer = Mulberry32.Seed((s * 7L) + 5),
            RngEvent = Mulberry32.Seed((s * 23L) + 9),
        };
    }

    public double MaxHull() => Defs.Hull(Pilot) + Build.Hull;

    /// <summary>The leg as the road taken makes it.</summary>
    public LegDef LegOf(int i)
    {
        LegDef L = LegsDef[i];
        if (L.Alt is LegDef alt && i < Road.Count && Road[i] == 1)
        {
            return alt;
        }

        return L;
    }

    /// <summary>Choose the fork before the next leg: 0 the usual way, 1 the harder road.</summary>
    public Run TakeRoad(int pick)
    {
        int i = Leg + 1;
        if (i >= LegsDef.Length || LegsDef[i].Alt is null)
        {
            return this;
        }

        while (Road.Count <= i)
        {
            Road.Add(0);
        }

        Road[i] = pick != 0 ? 1 : 0;
        return this;
    }

    /// <summary>The options for this leg's mission.</summary>
    public MissionOptions MissionOpts()
    {
        LegDef L = LegOf(Leg);
        return new MissionOptions
        {
            Seed = (Seed * 101) + (Leg * 17) + 3,
            Tier = L.Tier,
            Kind = L.Kind,
            BossType = Defs.Bosses[Seed % Defs.Bosses.Length],
            Pilot = Pilot,
            Vehicle = Vehicle,
            Build = Build,
            Hull = Hull,
            Boss = L.Boss,
            Leg = Leg,
            Weather = L.Weather,
            WeatherGiven = true,
            Ally = Build.Ally,
            Heat = Min(5, Heat + L.Heat),
            OdStart = Next.Od,
            ClockBonus = Next.Clock,
        };
    }

    /// <summary>After a leg: carry the hull, count it, and draw the haven's offer and event.</summary>
    public Run Finish(Mission m)
    {
        Results.Add(new LegResult(Leg, m.Won, m.Beat.N, m.Stats.Kills, m.Stats.Tricks, m.Stats.Taken, m.Score, m.Combo.Best, m.Shards));
        Shards += m.Shards;
        LegDef L = LegOf(Leg);
        if (m.Won && L.Bonus != 0)
        {
            Shards += L.Bonus;
        }

        Next = new NextLeg();
        if (!m.Won)
        {
            Over = true;
            Won = false;
            return this;
        }

        if (Leg + 1 >= Legs)
        {
            Over = true;
            Won = true;
            return this;
        }

        double mx = MaxHull();
        Hull = Min(mx, m.Hull + Ceil((mx - m.Hull) / 3));
        Offer = MakeOffer();
        Picks = FreeSecond != 0 ? 2 : 1;
        FreeSecond = 0;
        Rerolls = 0;
        Mended = 0;
        Event = new HavenEvent { K = Events[(int)(Floor(Mulberry32.Next(ref RngEvent) * Events.Length) % Events.Length)] };
        return this;
    }

    // ── the haven's shop ──

    /// <summary>Buy mend, reroll or second. Returns whether it was bought.</summary>
    public bool Buy(string k)
    {
        if (Offer is null)
        {
            return false;
        }

        double cost;
        switch (k)
        {
            case "mend":
                cost = 10;
                if (!(Hull < MaxHull()) || Shards < cost)
                {
                    return false;
                }

                Shards -= cost;
                Hull = Min(MaxHull(), Hull + 8);
                return true;
            case "reroll":
                cost = 8 + (4 * Rerolls);
                if (Offer.Count == 0 || Shards < cost)
                {
                    return false;
                }

                Shards -= cost;
                Rerolls++;
                Offer = MakeOffer();
                return true;
            case "second":
                cost = 40;
                if (!(Picks == 1 && Offer.Count > 1) || Shards < cost)
                {
                    return false;
                }

                Shards -= cost;
                Picks = 2;
                return true;
            default:
                return false;
        }
    }

    // ── haven events ──

    /// <summary>Take side i of the haven's event. Returns whether it could be taken.</summary>
    public bool Resolve(int i)
    {
        if (Event is null || Event.Done || i is < 0 or > 1)
        {
            return false;
        }

        char el = Defs.El(Pilot);
        switch (Event.K, i)
        {
            case ("wreck", 0):
                Shards += 10;
                break;
            case ("wreck", 1):
                Hull = Min(MaxHull(), Hull + 6);
                break;
            case ("shrine", 0):
                if (!(Shards >= 12))
                {
                    return false;
                }

                Shards -= 12;
                if (Build.Ranks[el] < 3)
                {
                    Build.Ranks[el]++;
                }
                else
                {
                    Next.Od = 1;
                }

                break;
            case ("brood", 0):
                if (!(Hull > 5))
                {
                    return false;
                }

                Hull -= 5;
                Shards += 20;
                break;
            case ("storm", 0):
                if (!(Hull > 3))
                {
                    return false;
                }

                Hull -= 3;
                Next.Od = 1;
                break;
            case ("storm", 1):
                Next.Clock = 2;
                break;
            case ("trader", 0):
                if (!(Shards >= 15 && Build.Hull < 18))
                {
                    return false;
                }

                Shards -= 15;
                Build.Hull += 6;
                Hull += 6;
                break;
            case ("trader", 1):
                if (!(Hull > 3))
                {
                    return false;
                }

                Hull -= 3;
                Shards += 8;
                break;
            default:
                break;
        }

        Event.Done = true;
        Event.Pick = i;
        return true;
    }

    // ── the haven's cards ──

    /// <summary>The cards, in the prototype's order.</summary>
    public static readonly string[] Cards =
    [
        "rankM", "rankC", "rankS", "rankT", "awaken", "omni", "barrels", "coolant", "plating", "spikes", "coils",
        "burner", "scrap", "turboRams", "staticTyres", "overcharger", "hangTime", "afterimage", "deepStill", "quake",
        "overload", "blink", "rewind", "allyCharge", "allyMass", "allySpace", "allyTime", "beacon",
    ];

    private static char CardEl(string k) => k switch
    {
        "rankM" or "hangTime" or "quake" or "allyMass" => 'M',
        "rankC" or "staticTyres" or "overload" or "allyCharge" => 'C',
        "rankS" or "afterimage" or "blink" or "allySpace" => 'S',
        "rankT" or "deepStill" or "rewind" or "allyTime" => 'T',
        "awaken" => 'E',
        "omni" or "overcharger" => 'O',
        _ => 'A',
    };

    private static Pilot? CardAlly(string k) => k switch
    {
        "allyCharge" => Sim.Pilot.Charge,
        "allyMass" => Sim.Pilot.Mass,
        "allySpace" => Sim.Pilot.Space,
        "allyTime" => Sim.Pilot.Time,
        _ => null,
    };

    private bool CardOpen(string k)
    {
        Build b = Build;
        if (CardAlly(k) is Pilot p)
        {
            return b.Ally is null && Pilot != p;
        }

        return k switch
        {
            "rankM" => b.Ranks.M < 3,
            "rankC" => b.Ranks.C < 3,
            "rankS" => b.Ranks.S < 3,
            "rankT" => b.Ranks.T < 3,
            "awaken" => b.DiceEl < 3 && b.DiceEl + b.DiceOmni < 3,
            "omni" => b.DiceOmni < 1 && b.DiceEl + b.DiceOmni < 3,
            "barrels" => b.GunDmg < 2,
            "coolant" => b.GunHeat > 0.5,
            "plating" => b.Hull < 18,
            "spikes" => b.Ram < 1.8,
            "coils" => b.Hops < 2,
            "burner" => b.Boost < 1.5,
            "scrap" => b.Scrap == 0,
            "turboRams" => b.TurboRam == 0,
            "staticTyres" => b.StaticTyres == 0,
            "overcharger" => b.OdRate < 1.5,
            "hangTime" => b.HangTime == 0,
            "afterimage" => b.Afterimage == 0,
            "deepStill" => b.DeepStill == 0,
            "quake" => !b.Variant.Contains('M'),
            "overload" => !b.Variant.Contains('C'),
            "blink" => !b.Variant.Contains('S'),
            "rewind" => !b.Variant.Contains('T'),
            "beacon" => b.Reach == 0,
            _ => false,
        };
    }

    private void ApplyCard(string k)
    {
        Build b = Build;
        if (CardAlly(k) is Pilot p)
        {
            b.Ally = p;
            return;
        }

        switch (k)
        {
            case "rankM": b.Ranks.M++; break;
            case "rankC": b.Ranks.C++; break;
            case "rankS": b.Ranks.S++; break;
            case "rankT": b.Ranks.T++; break;
            case "awaken": b.DiceEl++; break;
            case "omni": b.DiceOmni++; break;
            case "barrels": b.GunDmg += 0.5; break;
            case "coolant": b.GunHeat = Round(b.GunHeat * 0.7 * 100) / 100; break;
            case "plating": b.Hull += 6; Hull += 6; break;
            case "spikes": b.Ram = Round((b.Ram + 0.4) * 10) / 10; break;
            case "coils": b.Hops = 2; break;
            case "burner": b.Boost = 1.6; break;
            case "scrap": b.Scrap = 1; break;
            case "turboRams": b.TurboRam = 3; break;
            case "staticTyres": b.StaticTyres = 1; break;
            case "overcharger": b.OdRate = 1.5; break;
            case "hangTime": b.HangTime = 1; break;
            case "afterimage": b.Afterimage = 1; break;
            case "deepStill": b.DeepStill = 1; break;
            case "quake": b.Variant.Add('M'); break;
            case "overload": b.Variant.Add('C'); break;
            case "blink": b.Variant.Add('S'); break;
            case "rewind": b.Variant.Add('T'); break;
            case "beacon": b.Reach = 4; break;
            default: break;
        }
    }

    /// <summary>Three different cards the build can still take; a card of the pilot's own element is likelier.</summary>
    public List<string> MakeOffer()
    {
        char el = Defs.El(Pilot);
        var open = new List<string>();
        foreach (string k in Cards)
        {
            if (CardOpen(k))
            {
                open.Add(k);
            }
        }

        var output = new List<string>();
        while (output.Count < 3 && open.Count > 0)
        {
            double[] w = new double[open.Count];
            double sum = 0;
            for (int j = 0; j < open.Count; j++)
            {
                w[j] = CardEl(open[j]) == el ? 3 : 1;
                sum += w[j];
            }

            double r = Mulberry32.Next(ref RngOffer) * sum;
            int i = 0;
            while (i < w.Length && r > w[i])
            {
                r -= w[i++];
            }

            int pick = System.Math.Min(i, open.Count - 1);
            output.Add(open[pick]);
            open.RemoveAt(pick);
        }

        return output;
    }

    /// <summary>Take offer i; the next leg is ready when the picks are used.</summary>
    public Run Choose(int i)
    {
        if (Offer is null || i < 0 || i >= Offer.Count)
        {
            return this;
        }

        string k = Offer[i];
        ApplyCard(k);
        Hull = Min(MaxHull(), Hull);
        Taken.Add(k);
        Picks--;
        Offer.RemoveAt(i);
        if (Picks > 0 && Offer.Count > 0)
        {
            return this;
        }

        Offer = null;
        Event = null;
        Leg++;
        return this;
    }
}
