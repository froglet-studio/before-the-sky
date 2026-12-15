using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;

namespace BeforeTheSky.Net;

/// <summary>
/// A rider's controls on the wire: steer, throttle (below zero brakes) and air pitch as axes, and one bit per button.
/// A button's press is the tick its bit goes on, so a press survives a repeated input and is seen once.
/// </summary>
public static class NetInput
{
    /// <summary>Hop (A).</summary>
    public const ushort Hop = 1;

    /// <summary>Boost (RB).</summary>
    public const ushort Boost = 2;

    /// <summary>The handbrake, held (drift).</summary>
    public const ushort Drift = 4;

    /// <summary>Upheaval, the mass cast (Y).</summary>
    public const ushort Upheaval = 8;

    /// <summary>Arc, the charge cast (X).</summary>
    public const ushort Arc = 16;

    /// <summary>Fold, the space cast (B).</summary>
    public const ushort Fold = 32;

    /// <summary>Still, the time cast (LB).</summary>
    public const ushort Still = 64;

    /// <summary>Overdrive.</summary>
    public const ushort Overdrive = 128;

    /// <summary>Right the craft.</summary>
    public const ushort Right = 256;

    private static readonly (ushort Bit, string Act)[] Acts =
    [
        (Hop, "hop"), (Boost, "boost"), (Upheaval, "M"), (Arc, "C"), (Fold, "S"), (Still, "T"), (Overdrive, "od"), (Right, "right"),
    ];

    /// <summary>The mission's input for a tick from the wire's, given the buttons held the tick before.</summary>
    /// <param name="input">This tick's input.</param>
    /// <param name="before">The buttons held the tick before (presses are the bits that came on).</param>
    public static MissionInput Decode(in PlayerInput input, ushort before)
    {
        ushort pressed = (ushort)(input.Buttons & ~before);
        string? act = null;
        foreach ((ushort bit, string a) in Acts)
        {
            if ((pressed & bit) != 0)
            {
                act = a;
                break;
            }
        }

        double throttle = input.MoveY / 32767.0;
        return new MissionInput
        {
            Throttle = System.Math.Clamp(throttle, -1, 1),
            Steer = System.Math.Clamp(input.MoveX / 32767.0, -1, 1),
            Pitch = System.Math.Clamp(input.AimPitch / 32767.0, -1, 1),
            Handbrake = (input.Buttons & Drift) != 0,
            Act = act,
        };
    }

    /// <summary>The wire's input from the mission's: axes, the handbrake held, and the act's button on this tick.</summary>
    /// <param name="mi">The mission's input.</param>
    /// <param name="tick">The tick.</param>
    /// <param name="viewTick">The client's view tick, × 256.</param>
    public static PlayerInput Encode(MissionInput mi, uint tick, long viewTick = 0)
    {
        ushort buttons = mi.Handbrake ? Drift : (ushort)0;
        foreach ((ushort bit, string a) in Acts)
        {
            if (mi.Act == a)
            {
                buttons |= bit;
            }
        }

        return new PlayerInput(tick, Axis(mi.Steer), Axis(mi.Throttle), buttons, 0, Axis(mi.Pitch), viewTick);
    }

    private static short Axis(double v) => (short)System.Math.Round(System.Math.Clamp(v, -1, 1) * 32767);
}

/// <summary>How a rider's craft and share of the mission travel as one replicated entity.</summary>
/// <remarks>
/// Position, velocity and rotation are the craft's. Field A packs what the player's screen and prediction need: hull
/// (tenths, 12 bits), hops left (3), boost dice (3), down (1), vehicle (3), pilot (2), and in the air, boosting and
/// flipped (1 each). Field B is the score.
/// </remarks>
public static class RiderState
{
    /// <summary>The entity kind for riders.</summary>
    public const ushort Kind = 1;

    /// <summary>A seat's entity id: people (positive seats) even, the host's AI (negative) odd.</summary>
    /// <param name="seat">The seat (the player id).</param>
    public static uint IdOf(int seat) => seat >= 0 ? 0x100u + ((uint)seat * 2) : 0x101u + ((uint)(-seat) * 2);

    /// <summary>The seat of a rider's entity id.</summary>
    /// <param name="id">The id.</param>
    public static int SeatOf(uint id) => (id - 0x100u) % 2 == 0 ? (int)((id - 0x100u) / 2) : -(int)((id - 0x101u) / 2);

    /// <summary>A rider as its entity.</summary>
    /// <param name="r">The rider.</param>
    /// <param name="id">Its entity id.</param>
    public static EntityState Of(Rider r, uint id)
    {
        Craft c = r.Craft;
        int vehicle = System.Math.Max(0, Array.IndexOf(CraftSpec.Keys, r.Vehicle));
        int a = System.Math.Clamp((int)System.Math.Round(r.Hull * 10), 0, 4095)
            | (System.Math.Clamp(r.Hops, 0, 7) << 12)
            | (System.Math.Min(Boosts(r), 7) << 15)
            | ((r.Down ? 1 : 0) << 18)
            | ((vehicle & 7) << 19)
            | (((int)r.Pilot & 3) << 22)
            | ((c.Air > 0.15 ? 1 : 0) << 24)
            | ((c.Boost > 0 ? 1 : 0) << 25)
            | ((c.Flipped ? 1 : 0) << 26);
        int b = (int)System.Math.Clamp(r.Score, 0, int.MaxValue);
        return EntityState.From(id, Kind, c.P, c.Q, c.V, a, b);
    }

    /// <summary>The boost dice a rider can spend (an AP die held or minted).</summary>
    /// <param name="r">The rider.</param>
    public static int Boosts(Rider r) => r.Held.Count(static d => d == 'A') + r.Mint.Count(static m => m.D == 'A');

    /// <summary>Hull, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static double Hull(int a) => (a & 4095) / 10.0;

    /// <summary>Hops left, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static int Hops(int a) => (a >> 12) & 7;

    /// <summary>Boost dice, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static int BoostDice(int a) => (a >> 15) & 7;

    /// <summary>Down, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static bool Down(int a) => ((a >> 18) & 1) != 0;

    /// <summary>The vehicle, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static string Vehicle(int a) => CraftSpec.Keys[System.Math.Min(CraftSpec.Keys.Length - 1, (a >> 19) & 7)];

    /// <summary>The pilot, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static Pilot PilotOf(int a) => (Pilot)((a >> 22) & 3);

    /// <summary>Boosting, from field A.</summary>
    /// <param name="a">Field A.</param>
    public static bool Boosting(int a) => ((a >> 25) & 1) != 0;
}

/// <summary>
/// The mission's world on the wire: foes, posts, the beat's marks, shells, and one entity for the beat and the clock.
/// Ids: riders from 0x100, foes 0x10000 + id, posts 0x20000 + id, marks 0x30000 + id, shells 0x40000 + id.
/// </summary>
public static class WorldState
{
    /// <summary>Foes.</summary>
    public const ushort FoeKind = 2;

    /// <summary>Posts, caches, nests and the boss's mark.</summary>
    public const ushort PostKind = 3;

    /// <summary>The beat's marks.</summary>
    public const ushort ZoneKind_ = 4;

    /// <summary>Shells in flight.</summary>
    public const ushort ShellKind = 5;

    /// <summary>The beat and the clock.</summary>
    public const ushort InfoKind = 6;

    /// <summary>The beat entity's id.</summary>
    public const uint InfoId = 0x7FFF0000;

    /// <summary>Post kinds by number.</summary>
    public static readonly string[] PostKinds = ["post", "cache", "nest", "mark", "boss", "way", "gate"];

    /// <summary>A foe.</summary>
    /// <param name="f">The foe.</param>
    public static EntityState Foe(Foe f)
    {
        int hp = f.MaxHp > 0 ? (int)System.Math.Clamp(System.Math.Round(f.Hp / f.MaxHp * 255), 0, 255) : 255;
        int a = ((int)f.Type & 255) | (hp << 8) | ((f.Rage ? 1 : 0) << 16) | ((f.Elite is null ? 0 : 1) << 17) | ((f.Still != 0 ? 1 : 0) << 18);
        return EntityState.From(0x10000u + (uint)f.Id, FoeKind, new Vec3d(f.X, f.Y, f.Z), Quatd.Yaw(f.Yaw), new Vec3d(f.Vx, 0, f.Vz), a, f.Id);
    }

    /// <summary>A post.</summary>
    /// <param name="p">The post.</param>
    /// <param name="y">The ground under it.</param>
    public static EntityState Post(Post p, double y)
    {
        int kind = System.Math.Max(0, Array.IndexOf(PostKinds, p.Kind));
        return EntityState.From(0x20000u + (uint)p.Id, PostKind, new Vec3d(p.X, y, p.Z), Quatd.Identity, Vec3d.Zero, kind | ((p.Lit ? 1 : 0) << 8), p.Id);
    }

    /// <summary>A mark.</summary>
    /// <param name="z">The mark.</param>
    /// <param name="y">The ground under it.</param>
    public static EntityState Zone(Zone z, double y)
    {
        int a = System.Math.Clamp((int)System.Math.Round(z.R * 100), 0, 65535) | (((int)z.Kind & 255) << 16) | ((z.Planted ? 1 : 0) << 24) | ((z.Follows ? 1 : 0) << 25);
        return EntityState.From(0x30000u + (uint)z.Id, ZoneKind_, new Vec3d(z.X, y, z.Z), Quatd.Identity, Vec3d.Zero, a, z.By);
    }

    /// <summary>A shell: where it lands (x, z), the height it was fired from (y), where it was fired from (vx, vz), its
    /// whole flight in seconds (vy), its radius (A, cm) and the milliseconds left (B).</summary>
    /// <param name="s">The shell.</param>
    public static EntityState Shell(Shell s)
    {
        int left = (int)System.Math.Clamp(System.Math.Round((s.At - s.T) * 1000), 0, int.MaxValue);
        return EntityState.From(0x40000u + (uint)s.Id, ShellKind, new Vec3d(s.X, s.Fy, s.Z), Quatd.Identity, new Vec3d(s.Fx, s.At, s.Fz), (int)System.Math.Round(s.R * 100), left);
    }

    /// <summary>
    /// The beat, the clock and how the mission stands: flags in A (over, won, why, posts lit and posts), the seed in B,
    /// the beat's milliseconds, number and the clock's tenths in the velocity, and which spires (low 32 bits) and pods
    /// (high 32) are up in the rotation's bits.
    /// </summary>
    /// <param name="m">The mission.</param>
    public static EntityState Info(Mission m)
    {
        int lit = m.Posts.Count(static p => p.Lit);
        int flags = (m.Over ? 1 : 0) | ((m.Won ? 1 : 0) << 1) | (((int)m.Why & 15) << 2) | ((lit & 255) << 8) | ((m.Posts.Count & 255) << 16);
        var s = EntityState.From(InfoId, InfoKind, new Vec3d(Land.Size / 2, 0, Land.Size / 2), Quatd.Identity, Vec3d.Zero, flags, m.Seed);
        ulong up = 0;
        for (int i = 0; i < m.Spires.Count && i < 32; i++)
        {
            up |= m.Spires[i].Up ? 1UL << i : 0;
        }

        for (int i = 0; i < m.Pods.Count && i < 32; i++)
        {
            up |= m.Pods[i].Up ? 1UL << (32 + i) : 0;
        }

        return s with { Rot = up, Vx = (int)System.Math.Round(m.Beat.T * 1000), Vy = m.Beat.N, Vz = (int)System.Math.Round(m.Clock * 10) };
    }
}

/// <summary>
/// The land's reshapings on the wire, as land edits: every copy applies each cast the host made, in the host's order.
/// The host rounds a cast to what the wire carries before it takes effect, so every copy reshapes alike. Op 99 starts
/// a fresh land from a seed (the next mission).
/// </summary>
public static class NetCast
{
    /// <summary>The first cast op (plus the shape kind).</summary>
    public const byte CastOp = 10;

    /// <summary>A fresh land: X is the seed.</summary>
    public const byte ResetOp = 99;

    /// <summary>A cast as an edit.</summary>
    /// <param name="c">The cast.</param>
    public static EditCommand Encode(LandCast c)
    {
        int yaw = (int)System.Math.Round(c.Yaw / (2 * System.Math.PI) * 65536) & 0xFFFF;
        int len = System.Math.Clamp((int)System.Math.Round(c.Len * 100), 0, 0xFFFF);
        int h = System.Math.Clamp((int)System.Math.Round(c.H * 1000), short.MinValue, short.MaxValue) & 0xFFFF;
        int dur = System.Math.Clamp((int)System.Math.Round(c.Dur * 1000), 1, 0x7FFF);
        return new EditCommand((byte)(CastOp + (int)c.Kind), (int)System.Math.Round(c.X * 1000), (yaw << 16) | len, (int)System.Math.Round(c.Z * 1000), (int)System.Math.Round(c.R * 1000), h | (dur << 16));
    }

    /// <summary>The cast an edit carries.</summary>
    /// <param name="e">The edit.</param>
    public static LandCast Decode(in EditCommand e) => new()
    {
        Kind = (ShapeKind)(e.Op - CastOp),
        X = e.X / 1000.0,
        Z = e.Z / 1000.0,
        Yaw = ((e.Y >> 16) & 0xFFFF) / 65536.0 * 2 * System.Math.PI,
        Len = (e.Y & 0xFFFF) / 100.0,
        R = e.Radius / 1000.0,
        H = (short)(e.Amount & 0xFFFF) / 1000.0,
        Dur = ((e.Amount >> 16) & 0x7FFF) / 1000.0,
    };

    /// <summary>Round a cast, in place, to what the wire carries.</summary>
    /// <param name="c">The cast.</param>
    public static void Round(LandCast c)
    {
        LandCast r = Decode(Encode(c));
        c.X = r.X;
        c.Z = r.Z;
        c.Yaw = r.Yaw;
        c.Len = r.Len;
        c.R = r.R;
        c.H = r.H;
        c.Dur = r.Dur;
    }

    /// <summary>The edit that starts a fresh land.</summary>
    /// <param name="seed">The next mission's seed.</param>
    public static EditCommand Reset(int seed) => new(ResetOp, seed, 0, 0, 1, 0);
}
