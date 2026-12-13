using Koto.Net.Wire;

namespace Koto.Net.Prediction;

/// <summary>
/// What a player pressed on one tick: the only thing a client ever tells the server about play. Axes are
/// -32767..32767, aim is yaw and pitch in 1/65536 turns, and <see cref="ViewTick"/> is the server time (in 1/256
/// ticks) the client was drawing other things at, which lag compensation rewinds to.
/// </summary>
/// <param name="Tick">The tick this input is for.</param>
/// <param name="MoveX">Steer or strafe.</param>
/// <param name="MoveY">Throttle or forward.</param>
/// <param name="Buttons">Button bits; the game names them.</param>
/// <param name="AimYaw">Aim yaw, 1/65536 turns.</param>
/// <param name="AimPitch">Aim pitch, 1/65536 turns.</param>
/// <param name="ViewTick">What the player saw, server ticks × 256.</param>
public readonly record struct PlayerInput(uint Tick, short MoveX, short MoveY, ushort Buttons, ushort AimYaw, short AimPitch, long ViewTick)
{
    /// <summary>
    /// The client's own id for a shot fired on this tick (0: none), counted per player. The server echoes it in its
    /// verdict, so a lost fire input leaves a gap rather than shifting every later shot's id.
    /// </summary>
    public uint Shot { get; init; }

    /// <summary>The aim as a unit vector (yaw about +y from +z, pitch up).</summary>
    public Koto.Math.Vec3d AimDirection
    {
        get
        {
            double yaw = AimYaw / 65536.0 * 2 * System.Math.PI;
            double pitch = AimPitch / 65536.0 * 2 * System.Math.PI;
            double c = System.Math.Cos(pitch);
            return new Koto.Math.Vec3d(System.Math.Sin(yaw) * c, System.Math.Sin(pitch), System.Math.Cos(yaw) * c);
        }
    }

    /// <summary>Yaw and pitch, in 1/65536 turns, for a direction.</summary>
    /// <param name="dir">The direction (any length).</param>
    public static (ushort Yaw, short Pitch) AimOf(Koto.Math.Vec3d dir)
    {
        double yaw = System.Math.Atan2(dir.X, dir.Z);
        double pitch = System.Math.Atan2(dir.Y, System.Math.Sqrt((dir.X * dir.X) + (dir.Z * dir.Z)));
        return (unchecked((ushort)(int)System.Math.Round(yaw / (2 * System.Math.PI) * 65536)),
            (short)System.Math.Clamp(System.Math.Round(pitch / (2 * System.Math.PI) * 65536), -16384, 16384));
    }

    internal void Write(ByteWriter w)
    {
        w.VarS(MoveX);
        w.VarS(MoveY);
        w.VarU(Buttons);
        w.U16(AimYaw);
        w.VarS(AimPitch);
        w.VarS(ViewTick - ((long)Tick << 8));
        w.VarU(Shot);
    }

    internal static PlayerInput Read(ref ByteReader r, uint tick)
    {
        int mx = r.VarS32();
        int my = r.VarS32();
        ulong buttons = r.VarU();
        ushort yaw = r.U16();
        int pitch = r.VarS32();
        long view = r.VarS() + ((long)tick << 8);
        ulong shot = r.VarU();
        return new PlayerInput(tick, (short)System.Math.Clamp(mx, -32767, 32767), (short)System.Math.Clamp(my, -32767, 32767),
            (ushort)System.Math.Min(buttons, ushort.MaxValue), yaw, (short)System.Math.Clamp(pitch, -16384, 16384), view)
        { Shot = (uint)System.Math.Min(shot, uint.MaxValue) };
    }
}
