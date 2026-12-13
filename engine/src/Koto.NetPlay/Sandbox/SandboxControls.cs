using Koto.Math;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.NetTest.Bots;

namespace Koto.NetPlay.Sandbox;

/// <summary>
/// The sandbox's bot controls: steer the vessel toward the bot's move direction, fire at its aim point, and dig or
/// raise a little ahead of the vessel. Every vessel but the bot's own is a target named "target-" and its id.
/// </summary>
public sealed class SandboxControls : IBotControls
{
    /// <summary>The one instance (it holds no state).</summary>
    public static readonly SandboxControls Instance = new();

    /// <inheritdoc/>
    public PlayerInput Pad(in BotInput bot, in EntityState self, uint tick, long viewTick)
    {
        var move = new Vec3d(bot.Move.X, 0, bot.Move.Z);
        double len = System.Math.Min(1, move.Length);
        short steer = 0, throttle = 0;
        if (len > 1e-6)
        {
            double diff = KMath.Atan2(move.X, move.Z) - (self.A / 65536.0 * 2 * System.Math.PI);
            diff = System.Math.IEEERemainder(diff, 2 * System.Math.PI);
            steer = (short)System.Math.Clamp(diff * 40000, -32767, 32767);
            throttle = (short)System.Math.Round(len * 32767);
        }

        ushort buttons = 0, yaw = 0;
        short pitch = 0;
        if ((bot.Buttons & BotButtons.Fire) != 0)
        {
            (yaw, pitch) = PlayerInput.AimOf(bot.Aim - (self.Position + new Vec3d(0, 1, 0)));
            buttons |= Vessel.Fire;
        }

        return new PlayerInput(tick, steer, throttle, buttons, yaw, pitch, viewTick);
    }

    /// <inheritdoc/>
    public EditCommand? Edit(in BotInput bot, in EntityState self)
    {
        byte op = (bot.Buttons & BotButtons.Dig) != 0 ? (byte)1 : (bot.Buttons & BotButtons.Raise) != 0 ? (byte)2 : (byte)0;
        if (op == 0)
        {
            return null;
        }

        double yaw = self.A / 65536.0 * 2 * System.Math.PI;
        int x = self.X + (int)KMath.Round(KMath.Sin(yaw) * 3000);
        int z = self.Z + (int)KMath.Round(KMath.Cos(yaw) * 3000);
        return new EditCommand(op, x, 0, z, 2500, 600);
    }

    /// <inheritdoc/>
    public string? Name(in EntityState e) => e.Kind == Vessel.Kind ? $"target-{e.Id}" : null;
}
