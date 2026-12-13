namespace Koto.Net.Prediction;

/// <summary>
/// The server's queue of one client's inputs, by tick. Inputs arrive a little early (the client runs ahead by half a
/// round trip plus a margin) and are taken on their tick. A tick with no input repeats the last one, and counts as
/// a miss: the client will have predicted with the real input, so a miss usually means a correction.
/// </summary>
/// <param name="validate">The game's check of one input (clamp, cooldowns, costs); returns what the server will use.</param>
public sealed class InputBuffer(Func<PlayerInput, PlayerInput>? validate = null)
{
    private readonly SortedDictionary<uint, PlayerInput> _queue = [];
    private PlayerInput _last;

    /// <summary>Ticks that had no input when the server reached them.</summary>
    public int Missed { get; private set; }

    /// <summary>Inputs that arrived after their tick had passed.</summary>
    public int Late { get; private set; }

    /// <summary>The newest tick received.</summary>
    public uint Newest { get; private set; }

    /// <summary>Add an input that arrived (duplicates and late ones are ignored).</summary>
    /// <param name="input">The input.</param>
    /// <param name="serverTick">The server's tick now; inputs for ticks already run are late.</param>
    /// <param name="maxAhead">Inputs more than this many ticks ahead are refused.</param>
    public void Add(PlayerInput input, uint serverTick, int maxAhead = 240)
    {
        if (input.Tick <= serverTick)
        {
            if (!_queue.ContainsKey(input.Tick) && input.Tick + 16 > serverTick && input.Tick > Newest)
            {
                Late++;
            }

            return;
        }

        if (input.Tick > serverTick + (uint)maxAhead || _queue.ContainsKey(input.Tick))
        {
            return;
        }

        _queue[input.Tick] = validate is null ? input : validate(input);
        if (input.Tick > Newest)
        {
            Newest = input.Tick;
        }
    }

    /// <summary>The input for a tick, or a repeat of the last one when none came.</summary>
    /// <param name="tick">The tick being run.</param>
    public PlayerInput Take(uint tick)
    {
        while (_queue.Count > 0)
        {
            var first = _queue.First();
            if (first.Key > tick)
            {
                break;
            }

            _queue.Remove(first.Key);
            if (first.Key == tick)
            {
                _last = first.Value;
                return first.Value;
            }
        }

        if (Newest > 0)
        {
            Missed++;
        }

        _last = _last with { Tick = tick };
        return _last;
    }
}
