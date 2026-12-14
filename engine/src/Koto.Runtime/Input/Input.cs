using System.Text.Json.Nodes;

namespace Koto.Runtime.Input;

/// <summary>
/// What the devices are doing right now, by binding name, as a host reads them: keys (<c>key/w</c>), pad buttons and
/// sticks (<c>pad/a</c>, <c>pad/rt</c>, <c>pad/ls_x</c>), mouse buttons and motion (<c>mouse/left</c>,
/// <c>mouse/dx</c>). The editor fills it from ImGui, Game.exe from its window and XInput, a bar or Claude by hand.
/// </summary>
public sealed class RawInput
{
    private readonly HashSet<string> keys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> pad = new(StringComparer.Ordinal);
    private readonly HashSet<string> mouse = new(StringComparer.Ordinal);

    /// <summary>Keys held, by name (<c>w</c>, <c>space</c>, <c>left_shift</c>, <c>1</c>, <c>up</c>).</summary>
    public IReadOnlySet<string> Keys => keys;

    /// <summary>Pad buttons (0 or 1, triggers 0 to 1) and sticks (-1 to 1, +y up), by name.</summary>
    public IReadOnlyDictionary<string, float> Pad => pad;

    /// <summary>Mouse motion since the last frame, pixels.</summary>
    public float MouseDx { get; set; }

    /// <summary>Mouse motion since the last frame, pixels, down positive.</summary>
    public float MouseDy { get; set; }

    /// <summary>Whether a pad is connected.</summary>
    public bool PadConnected { get; set; }

    /// <summary>Hold or let go of a key.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="down">Held.</param>
    public void Key(string name, bool down)
    {
        if (down)
        {
            keys.Add(name);
        }
        else
        {
            keys.Remove(name);
        }
    }

    /// <summary>Set a pad button or stick.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="value">Its value; 0 removes it.</param>
    public void SetPad(string name, float value)
    {
        if (value == 0)
        {
            pad.Remove(name);
        }
        else
        {
            pad[name] = value;
        }
    }

    /// <summary>Hold or let go of a mouse button.</summary>
    /// <param name="name">left, right or middle.</param>
    /// <param name="down">Held.</param>
    public void MouseButton(string name, bool down)
    {
        if (down)
        {
            mouse.Add(name);
        }
        else
        {
            mouse.Remove(name);
        }
    }

    /// <summary>Let go of everything (the window lost focus).</summary>
    public void Clear()
    {
        keys.Clear();
        pad.Clear();
        mouse.Clear();
        MouseDx = MouseDy = 0;
    }

    /// <summary>Clear the pad's state, before reading it afresh.</summary>
    public void ClearPad() => pad.Clear();

    /// <summary>One binding's value now: 0 or 1 for keys and buttons, an analog value for triggers and sticks.</summary>
    /// <param name="binding"><c>key/w</c>, <c>pad/rt</c>, <c>mouse/dx</c>; a leading <c>-</c> negates it.</param>
    public float Value(string binding)
    {
        bool neg = binding.StartsWith('-');
        string b = neg ? binding[1..] : binding;
        int slash = b.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return 0;
        }

        string device = b[..slash], name = b[(slash + 1)..];
        float v = device switch
        {
            "key" => keys.Contains(name) ? 1 : 0,
            "pad" => pad.GetValueOrDefault(name),
            "mouse" => name switch
            {
                "dx" => MouseDx,
                "dy" => MouseDy,
                _ => mouse.Contains(name) ? 1 : 0,
            },
            _ => 0,
        };
        return neg ? -v : v;
    }
}

/// <summary>
/// A project's input map: each action's bindings (the <c>input</c> block of a <c>.kotoproj</c>). An action's value
/// is its binding with the largest magnitude this frame, so a stick and two keys can share one axis
/// (<c>"steer": ["pad/ls_x", "key/d", "-key/a"]</c>).
/// </summary>
public sealed class InputMap
{
    private readonly SortedDictionary<string, string[]> actions = new(StringComparer.Ordinal);

    /// <summary>The actions and their bindings.</summary>
    public IReadOnlyDictionary<string, string[]> Actions => actions;

    /// <summary>Read a project's <c>input</c> block.</summary>
    /// <param name="input">The block, or null for an empty map.</param>
    public static InputMap From(JsonObject? input)
    {
        var map = new InputMap();
        if (input is null)
        {
            return map;
        }

        foreach ((string action, JsonNode? list) in input)
        {
            if (list is JsonArray a)
            {
                map.actions[action] = [.. a.Select(static n => (string?)n).OfType<string>()];
            }
        }

        return map;
    }

    /// <summary>Read the <c>input</c> block of a project file's text.</summary>
    /// <param name="projectJson">The <c>.kotoproj</c>'s text.</param>
    public static InputMap FromProject(string projectJson) => From(JsonNode.Parse(projectJson)?["input"] as JsonObject);

    /// <summary>Add or replace an action.</summary>
    /// <param name="action">Its name.</param>
    /// <param name="bindings">Its bindings.</param>
    public InputMap Bind(string action, params string[] bindings)
    {
        actions[action] = bindings;
        return this;
    }

    /// <summary>Every action's value now.</summary>
    /// <param name="raw">The devices.</param>
    public SortedDictionary<string, float> Evaluate(RawInput raw)
    {
        var values = new SortedDictionary<string, float>(StringComparer.Ordinal);
        foreach ((string action, string[] bindings) in actions)
        {
            float best = 0;
            foreach (string b in bindings)
            {
                float v = raw.Value(b);
                if (System.Math.Abs(v) > System.Math.Abs(best))
                {
                    best = v;
                }
            }

            values[action] = best;
        }

        return values;
    }
}

/// <summary>
/// The input one tick sees, by action: each action's value, whether it is held, and whether it was pressed since the
/// last tick. It is part of the tick's input, like the seed: the same states in the same order give the same game.
/// </summary>
public sealed class InputState
{
    /// <summary>An action counts as held from this magnitude.</summary>
    public const float Threshold = 0.5f;

    private readonly SortedDictionary<string, float> values;
    private readonly SortedSet<string> pressed;

    /// <summary>A state.</summary>
    /// <param name="values">Each action's value.</param>
    /// <param name="pressed">The actions pressed since the last tick.</param>
    public InputState(SortedDictionary<string, float> values, SortedSet<string> pressed)
    {
        this.values = values;
        this.pressed = pressed;
    }

    /// <summary>Nothing held, nothing pressed.</summary>
    public static InputState None { get; } = new([], []);

    /// <summary>Each action's value.</summary>
    public IReadOnlyDictionary<string, float> Values => values;

    /// <summary>The actions pressed since the last tick.</summary>
    public IReadOnlySet<string> PressedSet => pressed;

    /// <summary>An action's value: -1 to 1 for axes, 0 to 1 for buttons and triggers.</summary>
    /// <param name="action">Its name.</param>
    public float Axis(string action) => values.GetValueOrDefault(action);

    /// <summary>Whether an action is held.</summary>
    /// <param name="action">Its name.</param>
    public bool Down(string action) => System.Math.Abs(Axis(action)) >= Threshold;

    /// <summary>Whether an action went down since the last tick (once per press, however short).</summary>
    /// <param name="action">Its name.</param>
    public bool Pressed(string action) => pressed.Contains(action);
}

/// <summary>
/// Turns a host's frames of device state into one <see cref="InputState"/> per tick. The host calls
/// <see cref="Frame"/> once a frame and <see cref="Tick"/> before each tick it runs; a press that comes and goes within
/// one frame, or a frame that runs no tick, is still seen by the next tick, once.
/// </summary>
/// <param name="map">The project's input map.</param>
public sealed class InputSampler(InputMap map)
{
    private SortedDictionary<string, float> values = new(StringComparer.Ordinal);
    private readonly SortedSet<string> held = new(StringComparer.Ordinal);
    private readonly SortedSet<string> latched = new(StringComparer.Ordinal);

    /// <summary>The map.</summary>
    public InputMap Map { get; } = map;

    /// <summary>Read the devices for this frame.</summary>
    /// <param name="raw">What they are doing.</param>
    public void Frame(RawInput raw)
    {
        values = Map.Evaluate(raw);
        foreach ((string action, float v) in values)
        {
            bool down = System.Math.Abs(v) >= InputState.Threshold;
            if (down && held.Add(action))
            {
                latched.Add(action);
            }
            else if (!down)
            {
                held.Remove(action);
            }
        }
    }

    /// <summary>The next tick's input: this frame's values and every press not yet seen by a tick.</summary>
    public InputState Tick()
    {
        var state = new InputState(new SortedDictionary<string, float>(values, StringComparer.Ordinal), new SortedSet<string>(latched, StringComparer.Ordinal));
        latched.Clear();
        return state;
    }
}
