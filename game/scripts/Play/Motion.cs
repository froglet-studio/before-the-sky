using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Runtime;

namespace BeforeTheSky.Play;

/// <summary>Turns an entity at a steady rate about an axis (world frame).</summary>
/// <param name="Axis">The axis; need not be unit length.</param>
/// <param name="Rate">Radians per second.</param>
public readonly record struct Spin(Vec3d Axis, double Rate)
{
    /// <summary>From a scene's JSON: <c>{ "axis": [0, 1, 0], "rate": 1 }</c>.</summary>
    /// <param name="o">The JSON.</param>
    public static Spin Read(JsonObject o) => new(Json.Vec(o["axis"], Vec3d.Up), Json.Num(o["rate"], 1));

    /// <summary>To JSON.</summary>
    /// <param name="s">The component.</param>
    public static JsonObject Write(Spin s) => new() { ["axis"] = Json.Vec(s.Axis), ["rate"] = s.Rate };
}

/// <summary>Moves an entity at a steady velocity, wrapping back after a distance (a test mover, not physics).</summary>
/// <param name="Velocity">Metres per second.</param>
/// <param name="Range">After moving this far it jumps back to where it started; 0 never.</param>
/// <param name="Travelled">How far it has moved since it last started.</param>
public readonly record struct Drift(Vec3d Velocity, double Range, double Travelled)
{
    /// <summary>From a scene's JSON: <c>{ "velocity": [1, 0, 0], "range": 4 }</c>.</summary>
    /// <param name="o">The JSON.</param>
    public static Drift Read(JsonObject o) => new(Json.Vec(o["velocity"], Vec3d.Zero), Json.Num(o["range"], 0), Json.Num(o["travelled"], 0));

    /// <summary>To JSON (<c>travelled</c> only once it has moved).</summary>
    /// <param name="d">The component.</param>
    public static JsonObject Write(Drift d)
    {
        var o = new JsonObject { ["velocity"] = Json.Vec(d.Velocity), ["range"] = d.Range };
        if (d.Travelled != 0)
        {
            o["travelled"] = d.Travelled;
        }

        return o;
    }
}

/// <summary>Turns every <see cref="Spin"/>.</summary>
public sealed class SpinSystem : ISystem
{
    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        double dt = tick.Dt;
        world.Query((Entity _, ref Spin s, ref Transform t) =>
            t = t with { Rotation = t.Rotation.Step(s.Axis.Normalized * s.Rate, dt) });
    }
}

/// <summary>Moves every <see cref="Drift"/>.</summary>
public sealed class DriftSystem : ISystem
{
    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        double dt = tick.Dt;
        world.Query((Entity _, ref Drift d, ref Transform t) =>
        {
            Vec3d step = d.Velocity * dt;
            double travelled = d.Travelled + step.Length;
            if (d.Range > 0 && travelled > d.Range)
            {
                t = t with { Position = t.Position - (d.Velocity * (d.Travelled / System.Math.Max(d.Velocity.Length, 1e-12))) };
                d = d with { Travelled = 0 };
                return;
            }

            t = t with { Position = t.Position + step };
            d = d with { Travelled = travelled };
        });
    }
}

/// <summary>Small JSON readers for components.</summary>
internal static class Json
{
    public static double Num(JsonNode? n, double fallback) =>
        n is not JsonValue v ? fallback
        : v.TryGetValue(out double d) ? d
        : v.TryGetValue(out int i) ? i
        : v.TryGetValue(out long l) ? l
        : fallback;

    public static Vec3d Vec(JsonNode? n, Vec3d fallback) =>
        n is JsonArray { Count: 3 } a ? new Vec3d(Num(a[0], 0), Num(a[1], 0), Num(a[2], 0)) : fallback;

    public static JsonArray Vec(Vec3d v) => new(v.X, v.Y, v.Z);
}
