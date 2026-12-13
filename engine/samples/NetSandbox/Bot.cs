using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.Sim;

namespace Koto.Samples.NetSandbox;

/// <summary>
/// An autopilot player: drives toward random waypoints, digs and raises land now and then, and shoots at the
/// nearest vessel it can see, aiming exactly where its screen draws it. Load tests run dozens of these.
/// </summary>
/// <param name="land">This bot's copy of the land.</param>
/// <param name="seed">Its own random stream.</param>
public sealed class Bot(SandboxLand land, uint seed) : IClientGame
{
    private uint _rng = seed;
    private Vec3d _waypoint = new(-1, 0, -1);

    /// <summary>Dig or raise every this many ticks (0: never).</summary>
    public int EditEveryTicks { get; set; }

    /// <summary>Try to fire every this many ticks (0: never).</summary>
    public int FireEveryTicks { get; set; }

    /// <summary>Hold still (a target practice dummy's shooter).</summary>
    public bool Parked { get; set; }

    /// <summary>Drive in a circle (a moving target).</summary>
    public bool Circle { get; set; }

    /// <inheritdoc/>
    public EntityState Predict(EntityState state, PlayerInput input) => Vessel.Step(state, input, (int)(land.SizeMetres * 1000));

    /// <inheritdoc/>
    public PlayerInput Sample(uint tick, ClientSession client)
    {
        if (!client.Predictor.Started)
        {
            return default;
        }

        var me = client.Predictor.Current;
        short steer = 0, throttle = 0;
        if (Circle)
        {
            steer = 9000;
            throttle = 32767;
        }
        else if (!Parked)
        {
            var pos = me.Position;
            if (_waypoint.X < 0 || Dist2(pos, _waypoint) < 400)
            {
                _waypoint = new Vec3d(Mulberry32.Next(ref _rng) * land.SizeMetres, 0, Mulberry32.Next(ref _rng) * land.SizeMetres);
            }

            double want = KMath.Atan2(_waypoint.X - pos.X, _waypoint.Z - pos.Z);
            double have = me.A / 65536.0 * 2 * System.Math.PI;
            double diff = want - have;
            while (diff > System.Math.PI)
            {
                diff -= 2 * System.Math.PI;
            }

            while (diff < -System.Math.PI)
            {
                diff += 2 * System.Math.PI;
            }

            steer = (short)System.Math.Clamp(diff * 40000, -32767, 32767);
            throttle = 26000;
        }

        if (EditEveryTicks > 0 && tick % (uint)EditEveryTicks == 0 && client.Phase == ClientPhase.Ready)
        {
            var p = me.Position;
            client.RequestEdit(new EditCommand(
                Mulberry32.Next(ref _rng) < 0.6 ? (byte)1 : (byte)2,
                (int)(p.X * 1000) + 3000, 0, (int)(p.Z * 1000) + 3000,
                2000 + (int)(Mulberry32.Next(ref _rng) * 3000),
                300 + (int)(Mulberry32.Next(ref _rng) * 900)));
        }

        ushort buttons = 0, yaw = 0;
        short pitch = 0;
        if (FireEveryTicks > 0 && tick % (uint)FireEveryTicks == 0)
        {
            var from = me.Position + new Vec3d(0, 1, 0);
            Vec3d? best = null;
            double bestD = 80 * 80;
            foreach (var (id, ip) in client.Remote)
            {
                if (ip.Latest.Kind != Vessel.Kind || client.DrawPosition(id) is not { } p)
                {
                    continue;
                }

                double d = Dist2(p, from);
                if (d < bestD)
                {
                    bestD = d;
                    best = p;
                }
            }

            if (best is { } target)
            {
                (yaw, pitch) = PlayerInput.AimOf(target - from);
                buttons |= Vessel.Fire;
            }
        }

        return new PlayerInput(tick, steer, throttle, buttons, yaw, pitch, (long)System.Math.Round(client.ViewTick * 256));
    }

    private static double Dist2(Vec3d a, Vec3d b) => ((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z));
}
