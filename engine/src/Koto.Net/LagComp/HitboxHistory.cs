using Koto.Math;

namespace Koto.Net.LagComp;

/// <summary>One thing that can be hit: a sphere, for now.</summary>
/// <param name="Id">Network id.</param>
/// <param name="Center">Centre, metres.</param>
/// <param name="Radius">Radius, metres.</param>
public readonly record struct Hitbox(uint Id, Vec3d Center, double Radius);

/// <summary>
/// The server's memory of where every hitbox was for the last <see cref="NetConfig.LagCompTicks"/> ticks (250 ms),
/// so a shot can be judged against what the shooter saw. The rewind time is the server's to decide: it takes the
/// client's claim only when it sits near the server's own estimate (from the measured round trip), and never
/// further back than the history.
/// </summary>
/// <param name="ticks">How many ticks to keep.</param>
public sealed class HitboxHistory(int ticks = 30)
{
    private readonly (uint Tick, Hitbox[] Boxes)[] _ring = new (uint, Hitbox[])[ticks + 1];
    private uint _newest;

    /// <summary>Ticks kept.</summary>
    public int Ticks => ticks;

    /// <summary>Record every hitbox as it is after a tick.</summary>
    /// <param name="tick">The tick.</param>
    /// <param name="boxes">The hitboxes.</param>
    public void Record(uint tick, IEnumerable<Hitbox> boxes)
    {
        _ring[tick % _ring.Length] = (tick, [.. boxes]);
        _newest = tick;
    }

    /// <summary>
    /// The tick (×256, fractional) to judge a shot at. The estimate is now − (half the round trip + the interpolation
    /// delay); the client's claimed view time is used if within <paramref name="toleranceTicks"/> of it; the result is
    /// clamped to the history.
    /// </summary>
    /// <param name="now">The server tick now.</param>
    /// <param name="roundTripSeconds">The server's measured round trip to the shooter.</param>
    /// <param name="interpolationTicks">The clients' interpolation delay.</param>
    /// <param name="claimedViewTick">What the client says it saw, ticks × 256.</param>
    /// <param name="toleranceTicks">How far the claim may sit from the estimate.</param>
    /// <param name="tickHz">Ticks a second.</param>
    public long RewindTo(uint now, double roundTripSeconds, int interpolationTicks, long claimedViewTick, int toleranceTicks, int tickHz)
    {
        double est = now - (roundTripSeconds / 2 * tickHz) - interpolationTicks;
        double claim = claimedViewTick / 256.0;
        double t = System.Math.Clamp(claim, est - toleranceTicks, est + toleranceTicks);
        t = System.Math.Clamp(t, (double)now - ticks, now);
        return (long)System.Math.Round(t * 256);
    }

    /// <summary>The hitboxes at a fractional tick (×256), between the two recorded ticks around it.</summary>
    /// <param name="tick256">The tick × 256.</param>
    /// <param name="into">Gets the hitboxes.</param>
    public void At(long tick256, List<Hitbox> into)
    {
        long oldestKept = System.Math.Max(0, (long)_newest - ticks);
        double t = System.Math.Clamp(tick256 / 256.0, oldestKept, _newest);
        uint t0 = (uint)System.Math.Floor(t);
        uint t1 = System.Math.Min(t0 + 1, _newest);
        double k = t - t0;
        var a = _ring[t0 % _ring.Length];
        var b = _ring[t1 % _ring.Length];
        if (a.Boxes is null || a.Tick != t0)
        {
            return;
        }

        foreach (var box in a.Boxes)
        {
            var c = box.Center;
            if (k > 0 && b.Boxes is not null && b.Tick == t1)
            {
                foreach (var nb in b.Boxes)
                {
                    if (nb.Id == box.Id)
                    {
                        c += (nb.Center - box.Center) * k;
                        break;
                    }
                }
            }

            into.Add(box with { Center = c });
        }
    }

    /// <summary>The first hitbox a ray meets, at a (fractional) tick, or null.</summary>
    /// <param name="tick256">The tick × 256 (from <see cref="RewindTo"/>).</param>
    /// <param name="origin">Ray start.</param>
    /// <param name="dir">Ray direction (unit).</param>
    /// <param name="maxDistance">Ray length.</param>
    /// <param name="ignore">An id to skip (the shooter).</param>
    public uint? Raycast(long tick256, Vec3d origin, Vec3d dir, double maxDistance, uint ignore)
    {
        var boxes = new List<Hitbox>();
        At(tick256, boxes);
        return Raycast(boxes, origin, dir, maxDistance, ignore);
    }

    /// <summary>The first sphere a ray meets in a list, or null.</summary>
    /// <param name="boxes">The spheres.</param>
    /// <param name="origin">Ray start.</param>
    /// <param name="dir">Ray direction (unit).</param>
    /// <param name="maxDistance">Ray length.</param>
    /// <param name="ignore">An id to skip.</param>
    public static uint? Raycast(List<Hitbox> boxes, Vec3d origin, Vec3d dir, double maxDistance, uint ignore)
    {
        uint? best = null;
        double bestT = maxDistance;
        foreach (var h in boxes)
        {
            if (h.Id == ignore)
            {
                continue;
            }

            var oc = origin - h.Center;
            double b = Vec3d.Dot(oc, dir);
            double c = Vec3d.Dot(oc, oc) - (h.Radius * h.Radius);
            double disc = (b * b) - c;
            if (disc < 0)
            {
                continue;
            }

            double t = -b - System.Math.Sqrt(disc);
            if (t < 0)
            {
                t = -b + System.Math.Sqrt(disc);
            }

            if (t >= 0 && t < bestT)
            {
                bestT = t;
                best = h.Id;
            }
        }

        return best;
    }
}
