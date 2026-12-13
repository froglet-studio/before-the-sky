using Koto.Math;

namespace BeforeTheSky.Sim;

#pragma warning disable CS1591 // The state's fields mirror the prototype's mission object one for one; see src/sim/world.js.

/// <summary>Cast ranks by element.</summary>
public sealed class Ranks
{
    public int M = 1, C = 1, S = 1, T = 1;

    /// <summary>The rank of an element.</summary>
    public int this[char el]
    {
        get => el switch { 'M' => M, 'C' => C, 'S' => S, 'T' => T, _ => 0 };
        set
        {
            switch (el)
            {
                case 'M': M = value; break;
                case 'C': C = value; break;
                case 'S': S = value; break;
                case 'T': T = value; break;
                default: break;
            }
        }
    }

    public Ranks Copy() => (Ranks)MemberwiseClone();
}

/// <summary>What the haven's cards have changed: read by <see cref="Mission.Make"/>.</summary>
public sealed class Build
{
    public Ranks Ranks = new();
    public int DiceEl = 1, DiceOmni;
    public double GunDmg = 1, GunHeat = 1;
    public double Hull;
    public int Hops = 1;
    public double Ram = 1, Boost = 1;
    public double Scrap, Reach, TurboRam;
    public int StaticTyres;
    public double OdRate = 1;
    public int HangTime, Afterimage, DeepStill;

    /// <summary>Elements whose second spell is swapped in.</summary>
    public HashSet<char> Variant = [];

    /// <summary>A squadmate, or null.</summary>
    public Pilot? Ally;

    public Build Copy()
    {
        var b = (Build)MemberwiseClone();
        b.Ranks = Ranks.Copy();
        b.Variant = [.. Variant];
        return b;
    }
}

/// <summary>How to make a mission.</summary>
public sealed class MissionOptions
{
    public int Seed = 1;
    public int Tier = 1;
    public Pilot Pilot = Pilot.Charge;
    public string? Kind;
    public string? Vehicle;
    public Build? Build;
    public double? Hull;
    public int? Leg;
    public bool Boss;

    /// <summary>"storm", "quake" or null; when <see cref="WeatherGiven"/> is false a lone tier 3 run picks by seed.</summary>
    public string? Weather;

    public bool WeatherGiven;
    public FoeType? BossType;
    public Pilot? Ally;
    public double Heat;
    public double OdStart;
    public double ClockBonus;
}

public sealed class Post
{
    public int Id;
    public string Kind = "post";
    public double X, Z;
    public bool Lit;

    /// <summary>The foe this goal is (a nest or the boss), or 0.</summary>
    public int Foe;

    /// <summary>Survival: the beat a taken mend cache comes back, or 0.</summary>
    public int Back;
}

public sealed class Foe
{
    public int Id;
    public FoeType Type;
    public double X, Z, Y, Vx, Vz, Yaw, Hp, MaxHp;
    public bool Alive = true;
    public int Still;
    public double Hit;
    public int? Plan;
    public int Spawn;
    public double[]? Home;
    public int? Race;
    public double Pace;
    public double Side;
    public int Under, Surf, Grounded;
    public double[]? Dive;
    public double Lob, LobT;
    public bool Juggled;
    public string? Elite;
    public bool Bare;
    public bool Rage;
    public int Glanced;
    public double? Alt;
    public bool Lanced;

    public FoeDef Def => Defs.Foes[(int)Type];
}

public sealed class Zone
{
    public int Id;
    public int By;
    public ZoneKind Kind;
    public double X, Z, R, Dmg;
    public bool Follows, Planted;
}

public sealed class Convoy
{
    public double X, Z, Y, Yaw, V, Hp, MaxHp;
    public int Next;
    public double Hit;
}

public sealed class Relic
{
    public int Id;
    public double X, Z;
    public string Kind = "rail";
    public double Back;
}

public sealed class Pod
{
    public int Id;
    public double X, Z;
    public bool Up = true;
}

public sealed class Pad
{
    public int Id;
    public double X, Z, Yaw, Cd;
}

public sealed class Ring
{
    public int Id;
    public double X, Y, Z, Yaw, Cd;
}

public sealed class Spire
{
    public int Id;
    public double X, Z;
    public bool Up = true;
}

public sealed class Shell
{
    public int Id;
    public double X, Z, T, At, R, Dmg, Toss, Fx, Fy, Fz;
}

public sealed class Rift
{
    public int Id;
    public double X, Z, Dmg;
}

public sealed class Minted
{
    public char D;
    public int Until;
}

public sealed class Combo
{
    public double N, T, Best;
}

public sealed class BeatState
{
    public int N;
    public double T;
    public bool Planted;
}

public sealed class GunState
{
    public double Heat, Cd, Over;
    public int Fid;
    public double Fn;
}

public sealed class Trick
{
    public double Yaw, Pitch, Roll, T;
}

public sealed class PastSnap
{
    public Vec3d P, V;
    public Quatd Q;
    public double Hull;
}

public sealed class Ally
{
    public Pilot Pilot;
    public char El;
    public double X, Y, Z, Cd;
}

public sealed class RelicHeld
{
    public string Kind = "rail";
    public double T;
}

public sealed class Stats
{
    public double Rams, Kills, Taken, Casts, Dodged, Air, Tricks, Hops, Slams, Shots, Juggles, Drafts, Skykills;
    public double Smashed, Glide, Pads, Relics, Pods, Rings, Aircasts;
}

/// <summary>The kinds of thing that happen, for the view and the sound.</summary>
public enum EventKind
{
    Beat, Roll, Mint, Feat, Combo, ComboEnd, Spawn, Wave, MendBack, Mark, Downbeat, Close, Charge, Land, ConvoyHit,
    Dodge, Hurt, Burst, Post, Win, Lose, Juggle, Glance, Rage, Hit, Die, Skykill, No, Stomp, Glide, Dash, Hop, Od,
    Boost, Aircast, Slam, Fold, Rewind, Arc, Still, Cast, AllyShot, AllyCast, Ring, Draft, Pad, Thud, Ram, Shell,
    Shot, Focus, Overheat, Cooled, DriftTier, Turbo, Trick, Vent, Righted, Strike, Pod, Relic, RelicEnd, Ambush,
    Smash, Shard, Elite, Plant, RivalGate,
}

/// <summary>Something that happened this step.</summary>
/// <param name="Kind">What.</param>
/// <param name="Id">The thing it happened to, or 0.</param>
/// <param name="X">Where.</param>
/// <param name="Y">Where.</param>
/// <param name="Z">Where.</param>
/// <param name="N">How much.</param>
public readonly record struct SimEvent(EventKind Kind, int Id, double X, double Y, double Z, double N);

/// <summary>The mission's named random streams. Each is its own mulberry32 state.</summary>
public enum Stream
{
    Place, Dice, Foes, Stunt, Weather, Spire, Relic, Rig, Pod,
}

/// <summary>A step's input: the craft's, plus a button.</summary>
public sealed class MissionInput
{
    public double Throttle, Steer, Pitch;
    public bool Handbrake, Boost;

    /// <summary>boost, hop, od, right, or an element M, C, S, T; or null.</summary>
    public string? Act;
}
