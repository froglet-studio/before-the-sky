using System.Text.Json;
using System.Text.Json.Serialization;

namespace Koto.NetTest.Bots;

/// <summary>
/// An autopilot script (<c>.kbot</c>): the steps one bot client plays, in order. Bots stand in for people in the
/// multiplayer test and fill the server in the load test, so their steps are the test's own actions: move, dig,
/// raise, shoot at moving targets, wander.
/// </summary>
public sealed class BotScript
{
    /// <summary>The format and version.</summary>
    [JsonPropertyName("format")]
    public string Format { get; set; } = "koto.bot/0";

    /// <summary>A name for logs.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>Start again from the first step after the last.</summary>
    [JsonPropertyName("loop")]
    public bool Loop { get; set; }

    /// <summary>The steps.</summary>
    [JsonPropertyName("steps")]
    public List<BotStep> Steps { get; set; } = [];

    /// <summary>Read a script's text.</summary>
    /// <param name="json">The .kbot file.</param>
    public static BotScript Read(string json)
    {
        var s = JsonSerializer.Deserialize<BotScript>(json) ?? throw new FormatException("empty bot script");
        if (s.Format != "koto.bot/0")
        {
            throw new FormatException($"unknown bot format '{s.Format}'");
        }

        foreach (BotStep step in s.Steps)
        {
            step.Validate();
        }

        return s;
    }
}

/// <summary>One step of a bot script. <see cref="Do"/> picks the step; the other fields are its arguments.</summary>
public sealed class BotStep
{
    /// <summary>goto, dig, raise, shoot, wander or wait.</summary>
    [JsonPropertyName("do")]
    public string Do { get; set; } = "";

    /// <summary>goto: where to; dig, raise: where to start.</summary>
    [JsonPropertyName("to")]
    public double[]? To { get; set; }

    /// <summary>dig: the direction to dig along (a point the trench runs toward).</summary>
    [JsonPropertyName("toward")]
    public double[]? Toward { get; set; }

    /// <summary>goto, wander: walk or drive.</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "walk";

    /// <summary>goto: close enough, in metres.</summary>
    [JsonPropertyName("within")]
    public double Within { get; set; } = 1.5;

    /// <summary>dig, raise: how many strokes.</summary>
    [JsonPropertyName("strokes")]
    public int Strokes { get; set; } = 8;

    /// <summary>dig, raise, shoot: seconds between strokes or shots.</summary>
    [JsonPropertyName("interval")]
    public double Interval { get; set; } = 0.5;

    /// <summary>shoot: targets whose id starts with this.</summary>
    [JsonPropertyName("targets")]
    public string Targets { get; set; } = "";

    /// <summary>shoot: how many shots.</summary>
    [JsonPropertyName("shots")]
    public int Shots { get; set; } = 20;

    /// <summary>shoot: aim error, standard deviation in radians.</summary>
    [JsonPropertyName("aimError")]
    public double AimError { get; set; }

    /// <summary>shoot: projectile speed in m/s; 0 is a hitscan weapon (no lead).</summary>
    [JsonPropertyName("projectileSpeed")]
    public double ProjectileSpeed { get; set; }

    /// <summary>wander, wait: how long, in seconds. goto: give up after this long (0: never).</summary>
    [JsonPropertyName("seconds")]
    public double Seconds { get; set; }

    /// <summary>wander: radius around where the step began.</summary>
    [JsonPropertyName("radius")]
    public double Radius { get; set; } = 10;

    internal void Validate()
    {
        bool ok = Do switch
        {
            "goto" => To is { Length: 3 },
            "dig" => To is { Length: 3 } && Toward is { Length: 3 } && Strokes > 0 && Interval > 0,
            "raise" => To is { Length: 3 } && Strokes > 0 && Interval > 0,
            "shoot" => Shots > 0 && Interval > 0 && AimError >= 0 && ProjectileSpeed >= 0,
            "wander" => Seconds > 0 && Radius > 0,
            "wait" => Seconds > 0,
            _ => false,
        };
        if (!ok || (Mode != "walk" && Mode != "drive"))
        {
            throw new FormatException($"bad bot step '{Do}'");
        }
    }
}
