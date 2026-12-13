using Koto.Math;
using Koto.Net.Prediction;
using Koto.Net.Session;
using Koto.Sim;

namespace Koto.Samples.NetSandbox;

/// <summary>
/// An AI player the host owns: drives to random waypoints and shoots the nearest vessel in range. It runs on the
/// server, sees the present, and needs no connection, so the host can fill any seat with one.
/// </summary>
/// <param name="worldMetres">The land's side, metres.</param>
/// <param name="seed">Its own random stream.</param>
public sealed class SandboxAi(double worldMetres, uint seed) : IAiPilot
{
    private uint _rng = seed;
    private Vec3d _waypoint = new(-1, 0, -1);

    /// <summary>Try to fire every this many ticks (0: never).</summary>
    public int FireEveryTicks { get; set; } = 90;

    /// <summary>Inputs it has given.</summary>
    public int Thoughts { get; private set; }

    /// <inheritdoc/>
    public PlayerInput Think(AiView view)
    {
        Thoughts++;
        var me = view.Self;
        if (me.Id == 0)
        {
            return default;
        }

        var pos = me.Position;
        if (_waypoint.X < 0 || Dist2(pos, _waypoint) < 400)
        {
            _waypoint = new Vec3d(Mulberry32.Next(ref _rng) * worldMetres, 0, Mulberry32.Next(ref _rng) * worldMetres);
        }

        double diff = KMath.Atan2(_waypoint.X - pos.X, _waypoint.Z - pos.Z) - (me.A / 65536.0 * 2 * System.Math.PI);
        diff = System.Math.IEEERemainder(diff, 2 * System.Math.PI);
        short steer = (short)System.Math.Clamp(diff * 40000, -32767, 32767);

        ushort buttons = 0, yaw = 0;
        short pitch = 0;
        if (FireEveryTicks > 0 && view.Tick % (uint)FireEveryTicks == 0)
        {
            var from = pos + new Vec3d(0, 1, 0);
            Vec3d? best = null;
            double bestD = 80 * 80;
            foreach (var e in view.World)
            {
                if (e.State.Kind != Vessel.Kind || e.State.Id == me.Id || Dist2(e.State.Position, from) is var d && d >= bestD)
                {
                    continue;
                }

                bestD = d;
                best = e.State.Position;
            }

            if (best is { } target)
            {
                (yaw, pitch) = PlayerInput.AimOf(target - from);
                buttons |= Vessel.Fire;
            }
        }

        return new PlayerInput(view.Tick, steer, 26000, buttons, yaw, pitch, (long)view.Tick << 8);
    }

    private static double Dist2(Vec3d a, Vec3d b) => ((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z));
}
