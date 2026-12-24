using System.Text.Json.Nodes;
using BeforeTheSky.Toys;
using Koto.Core.Ecs;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Play;

/// <summary>
/// The toybox on an entity: a playground, shelves of contraptions, and a hand to take them down, take them apart, stick
/// them together, wire them up and sit in them. In a scene: <c>"Toybox": { "seed": 1 }</c>.
/// </summary>
/// <param name="Seed">Kept for the scene's record.</param>
/// <param name="Live">The player's hand and the world it is in, made on the first tick.</param>
public readonly record struct Toybox(int Seed, Hand? Live)
{
    /// <summary>From a scene's JSON.</summary>
    /// <param name="o">The JSON.</param>
    public static Toybox Read(JsonObject o) => new((int)Json.Num(o["seed"], 1), null);

    /// <summary>To JSON: the seed, and while playing a summary with the world's hash (so the state hash follows it).</summary>
    /// <param name="t">The component.</param>
    public static JsonObject Write(Toybox t)
    {
        var o = new JsonObject { ["seed"] = t.Seed };
        if (t.Live is Hand h)
        {
            o["run"] = new JsonObject
            {
                ["tick"] = h.World.W.Tick,
                ["hash"] = h.World.W.Hash().ToString("x16", System.Globalization.CultureInfo.InvariantCulture),
                ["parts"] = h.World.Pieces.Count,
                ["joins"] = h.World.Links.Count,
                ["wires"] = h.World.Wires.Count,
                ["held"] = h.Held.Count,
                ["seated"] = h.World.Seat is not null,
                ["dare"] = h.Dare?.Name,
                ["note"] = h.Note,
            };
        }

        return o;
    }
}

/// <summary>Plays the toybox: turns the tick's input into what the hands do, and ticks the hand.</summary>
public sealed class ToyboxSystem : ISystem
{
    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        InputState input = tick.Input;
        world.Query((Entity _, ref Toybox t) =>
        {
            Hand h = t.Live ?? new Hand();
            t = t with { Live = h };
            h.Tick(Read(input));
        });
    }

    /// <summary>What the hands did, from the input map's actions.</summary>
    /// <param name="i">The tick's input.</param>
    public static Hands Read(InputState i)
    {
        static double Stick(double v) => System.Math.Abs(v) < 0.12 ? 0 : (v - (0.12 * System.Math.Sign(v))) / 0.88;
        static int Way(double v) => v > 0.5 ? 1 : v < -0.5 ? -1 : 0;
        int px = Way(i.Axis("toy_pad_x")), py = Way(i.Axis("toy_pad_y"));
        return new Hands
        {
            Move = (Stick(i.Axis("toy_move_x")), Stick(i.Axis("toy_move_y"))),
            Look = (Stick(i.Axis("toy_look_x")), Stick(i.Axis("toy_look_y"))),
            Up = System.Math.Clamp(i.Axis("toy_up"), 0, 1),
            Down = System.Math.Clamp(i.Axis("toy_down"), 0, 1),
            A = i.Down("toy_a"),
            X = i.Down("toy_x"),
            ANow = i.Pressed("toy_a"),
            BNow = i.Pressed("toy_b"),
            XNow = i.Pressed("toy_x"),
            YNow = i.Pressed("toy_y"),
            LbNow = i.Pressed("toy_lb"),
            RbNow = i.Pressed("toy_rb"),
            Pad = (px, py),
            PadNow = (i.Pressed("toy_pad_x") ? px : 0, i.Pressed("toy_pad_y") ? py : 0),
            L3Now = i.Pressed("toy_l3"),
            R3Now = i.Pressed("toy_r3"),
            BackNow = i.Pressed("toy_back"),
        };
    }
}
