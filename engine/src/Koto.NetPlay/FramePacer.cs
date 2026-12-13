namespace Koto.NetPlay;

/// <summary>
/// Shares one PC between local copies: the copy the person is playing draws at <see cref="FocusedFps"/>, the others
/// at <see cref="BackgroundFps"/> (0: they draw nothing and only simulate). Every copy still runs all 120 sim ticks
/// a second, so a background copy's bot plays exactly as it would on its own PC; only drawing is thinned.
/// </summary>
public sealed class FramePacer
{
    private readonly Dictionary<int, double> _next = [];

    /// <summary>The focused copy's frame rate.</summary>
    public double FocusedFps { get; set; } = 60;

    /// <summary>Background copies' frame rate (0: no drawing).</summary>
    public double BackgroundFps { get; set; } = 30;

    /// <summary>Which copy has focus.</summary>
    public int Focused { get; set; }

    /// <summary>The frame rate a copy should draw at now.</summary>
    /// <param name="copy">The copy.</param>
    public double FpsOf(int copy) => copy == Focused ? FocusedFps : BackgroundFps;

    /// <summary>Whether a copy should draw a frame now; if so, its next frame is scheduled.</summary>
    /// <param name="copy">The copy.</param>
    /// <param name="now">Real time, seconds.</param>
    public bool ShouldDraw(int copy, double now)
    {
        double fps = FpsOf(copy);
        if (fps <= 0)
        {
            return false;
        }

        double period = 1 / fps;
        double next = _next.GetValueOrDefault(copy, double.NegativeInfinity);
        if (now + 1e-9 < next)
        {
            return false;
        }

        // Keep to the grid; if a frame came late, start again from now rather than rushing to catch up.
        _next[copy] = now - next > period ? now + period : next + period;
        return true;
    }

    /// <summary>Forget a copy's schedule (focus moved, so it starts at its new rate at once).</summary>
    /// <param name="copy">The copy.</param>
    public void Reset(int copy) => _next.Remove(copy);
}
