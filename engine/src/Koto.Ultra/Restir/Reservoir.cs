namespace Koto.Ultra.Restir;

/// <summary>
/// The random numbers a ReSTIR pass uses: a PCG hash, as WGSL will compute it, so a pixel's stream is the same on the
/// CPU twin and the GPU (seeded from pixel, frame and pass).
/// </summary>
public struct PcgRandom
{
    private uint _state;

    /// <summary>A stream from a seed.</summary>
    /// <param name="seed">Any 32 bits.</param>
    public PcgRandom(uint seed) => _state = Hash(seed);

    /// <summary>A stream for one pixel, frame and pass.</summary>
    /// <param name="pixel">Pixel index.</param>
    /// <param name="frame">Frame number.</param>
    /// <param name="pass">Which pass (initial, temporal, spatial...).</param>
    public static PcgRandom For(int pixel, uint frame, uint pass) => new(Hash((uint)pixel ^ Hash(frame ^ Hash(pass + 0x9E3779B9u))));

    /// <summary>PCG's output permutation as a hash (Jarzynski and Olano, "Hash functions for GPU rendering", 2020).</summary>
    /// <param name="v">Input.</param>
    public static uint Hash(uint v)
    {
        uint state = (v * 747796405u) + 2891336453u;
        uint word = ((state >> (int)((state >> 28) + 4u)) ^ state) * 277803737u;
        return (word >> 22) ^ word;
    }

    /// <summary>Next 32 bits.</summary>
    public uint NextUInt()
    {
        _state = (_state * 747796405u) + 2891336453u;
        uint word = ((_state >> (int)((_state >> 28) + 4u)) ^ _state) * 277803737u;
        return (word >> 22) ^ word;
    }

    /// <summary>Uniform in [0, 1), 24 bits, exact in a float.</summary>
    public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

    /// <summary>Uniform integer in [0, n).</summary>
    /// <param name="n">Count.</param>
    public int Next(int n) => (int)(NextFloat() * n);
}

/// <summary>
/// A weighted reservoir: it streams through candidates, keeps one, and remembers enough (the weight sum and how many
/// it saw) to stand for all of them. This is what each pixel stores between ReSTIR passes and frames; the layout is
/// the GPU's (four 32-bit words).
/// </summary>
public struct Reservoir
{
    /// <summary>The kept sample (a light index), or -1 for none.</summary>
    public int Sample;

    /// <summary>Sum of the resampling weights seen.</summary>
    public float WeightSum;

    /// <summary>How many candidates it stands for (a float, so capping can scale it).</summary>
    public float M;

    /// <summary>The kept sample's unbiased contribution weight (1 / its effective pdf), set by <see cref="Finalize"/>.</summary>
    public float W;

    /// <summary>An empty reservoir.</summary>
    public static Reservoir Empty => new() { Sample = -1 };

    /// <summary>Stream one candidate through.</summary>
    /// <param name="sample">The candidate.</param>
    /// <param name="weight">Its resampling weight: target pdf over source pdf.</param>
    /// <param name="u">A uniform random number in [0, 1).</param>
    /// <returns>Whether it was kept.</returns>
    public bool Update(int sample, float weight, float u)
    {
        M += 1;
        return Take(sample, weight, u);
    }

    /// <summary>
    /// Fold another pixel's (or the last frame's) reservoir into this one: its kept sample competes with the weight
    /// it would have here (target pdf here × its W × its M), and this reservoir then stands for its candidates too.
    /// </summary>
    /// <param name="other">The other reservoir, finalized.</param>
    /// <param name="targetHere">The target pdf of the other's sample at this pixel.</param>
    /// <param name="u">A uniform random number in [0, 1).</param>
    /// <param name="mCap">Most candidates the other may stand for (stops old history from drowning new light), or ∞.</param>
    /// <returns>Whether its sample was kept.</returns>
    public bool Merge(in Reservoir other, float targetHere, float u, float mCap = float.PositiveInfinity)
    {
        float m = MathF.Min(other.M, mCap);
        M += m;
        return other.Sample >= 0 && Take(other.Sample, targetHere * other.W * m, u);
    }

    /// <summary>
    /// Set <see cref="W"/> for the kept sample: weight sum over (count × its target pdf here). Pass a smaller count
    /// (the "1/Z" of unbiased ReSTIR) to leave out candidates whose pixels could never have produced the sample.
    /// </summary>
    /// <param name="targetAtSample">Target pdf of the kept sample at this pixel.</param>
    /// <param name="count">The count to divide by; <see cref="M"/> when left out.</param>
    public void Finalize(float targetAtSample, float count = -1)
    {
        float m = count < 0 ? M : count;
        W = Sample >= 0 && targetAtSample > 0 && m > 0 ? WeightSum / (m * targetAtSample) : 0;
    }

    private bool Take(int sample, float weight, float u)
    {
        if (!(weight > 0))
        {
            return false;
        }

        WeightSum += weight;
        if (u * WeightSum < weight)
        {
            Sample = sample;
            return true;
        }

        return false;
    }
}

/// <summary>
/// Whether one pixel may borrow another's reservoir: they must show nearly the same surface. Reuse across a depth edge
/// or a crease bleeds light through walls; temporal reuse onto a surface that moved in leaves ghosts.
/// </summary>
public static class ReuseGate
{
    /// <summary>Smallest cosine between the two normals (about 25°).</summary>
    public const float MinNormalCos = 0.906f;

    /// <summary>Largest depth difference, relative to this pixel's depth.</summary>
    public const float MaxDepthRatio = 0.1f;

    /// <summary>Whether two pixels show close enough surfaces to share samples.</summary>
    /// <param name="normalHere">This pixel's normal (unit).</param>
    /// <param name="depthHere">This pixel's view depth.</param>
    /// <param name="normalThere">The other's normal (unit).</param>
    /// <param name="depthThere">The other's view depth.</param>
    public static bool Similar(System.Numerics.Vector3 normalHere, float depthHere, System.Numerics.Vector3 normalThere, float depthThere) =>
        System.Numerics.Vector3.Dot(normalHere, normalThere) >= MinNormalCos && MathF.Abs(depthHere - depthThere) <= MaxDepthRatio * depthHere;
}
