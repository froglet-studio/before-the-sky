namespace BeforeTheSky.Labs;

/// <summary>
/// Etherion in the land, for the vessel kits lab (ported from labs/vessel-kits/src/ether.js). Each cell of the land
/// holds four fields (Charge, Mass, Space, Time), 0 to <see cref="KitRules.Cap"/>. A cast pours its element into the
/// cells it touches; fields fade to 1/e in their element's life, exactly; fields act on what stands in them; and an
/// element poured onto ground holding another reacts (<see cref="KitRules.Reactions"/>).
/// </summary>
public sealed class KitEther
{
    private readonly int n;

    /// <summary>Fields for a land of <paramref name="cells"/> cells.</summary>
    /// <param name="cells">Cells in the land.</param>
    /// <param name="side">Cells a side.</param>
    public KitEther(int cells, int side)
    {
        n = side;
        C = new float[cells];
        M = new float[cells];
        S = new float[cells];
        T = new float[cells];
        Live = new bool[cells];
    }

    /// <summary>Charge in each cell.</summary>
    public float[] C { get; }

    /// <summary>Mass in each cell.</summary>
    public float[] M { get; }

    /// <summary>Space in each cell.</summary>
    public float[] S { get; }

    /// <summary>Time in each cell.</summary>
    public float[] T { get; }

    /// <summary>Whether a cell holds any field.</summary>
    public bool[] Live { get; }

    /// <summary>The cells holding any field.</summary>
    public List<int> List { get; private set; } = [];

    /// <summary>Seconds since the last fade.</summary>
    public double Tick { get; set; }

    /// <summary>Seconds until the vessel can be sprung again.</summary>
    public double Spring { get; set; }

    /// <summary>Each reaction's key and when it was last announced (a held effect pours often; announce once a second).</summary>
    public Dictionary<string, double> Seen { get; } = [];

    /// <summary>Bumped on any change, for the view.</summary>
    public int Version { get; set; }

    /// <summary>Cells a side.</summary>
    public int Side => n;

    /// <summary>One element's field.</summary>
    /// <param name="el">C, M, S or T.</param>
    public float[] F(char el) => el switch
    {
        'C' => C,
        'M' => M,
        'S' => S,
        _ => T,
    };

    /// <summary>The sum of each field over the land, in C, M, S, T order (for the bars).</summary>
    public double[] Total()
    {
        double[] o = new double[4];
        for (int e = 0; e < 4; e++)
        {
            float[] f = F(KitRules.Order[e]);
            foreach (int k in List)
            {
                o[e] += f[k];
            }
        }

        return o;
    }

    /// <summary>Fade the fields, a tick at a time (Time slows the fade of the others where it lies).</summary>
    /// <param name="dt">Seconds.</param>
    public void Fade(double dt)
    {
        Tick += dt;
        if (List.Count == 0)
        {
            Tick = 0;
            return;
        }

        if (Tick < KitRules.FadeTick)
        {
            return;
        }

        double t = Tick;
        Tick = 0;
        double fc = System.Math.Exp(-t / KitRules.Life('C')), fm = System.Math.Exp(-t / KitRules.Life('M'));
        double fs = System.Math.Exp(-t / KitRules.Life('S')), ft = System.Math.Exp(-t / KitRules.Life('T'));
        var keep = new List<int>(List.Count);
        foreach (int k in List)
        {
            double held = System.Math.Min(1, T[k]) * KitRules.TimeHold;
            bool any = FadeOne(C, k, 1 - ((1 - fc) * (1 - held)));
            any |= FadeOne(M, k, 1 - ((1 - fm) * (1 - held)));
            any |= FadeOne(S, k, 1 - ((1 - fs) * (1 - held)));
            any |= FadeOne(T, k, ft);
            if (any)
            {
                keep.Add(k);
            }
            else
            {
                Live[k] = false;
            }
        }

        List = keep;
        Version++;
    }

    private static bool FadeOne(float[] f, int k, double by)
    {
        double v = f[k];
        if (v == 0)
        {
            return false;
        }

        v *= by;
        if (v < KitRules.Floor)
        {
            v = 0;
        }

        f[k] = (float)v;
        return v != 0;
    }

    /// <summary>Mark a cell as holding a field.</summary>
    /// <param name="k">The cell.</param>
    public void Touch(int k)
    {
        if (!Live[k])
        {
            Live[k] = true;
            List.Add(k);
        }
    }

    /// <summary>Every cell within r of (x, z), on a grid of <paramref name="cell"/> metres.</summary>
    /// <param name="cell">Metres a cell.</param>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    /// <param name="r">Radius, metres.</param>
    public List<int> Disc(double cell, double x, double z, double r)
    {
        var o = new List<int>();
        int i0 = System.Math.Max(0, (int)System.Math.Floor((x - r) / cell));
        int i1 = System.Math.Min(n - 1, (int)System.Math.Ceiling((x + r) / cell));
        int j0 = System.Math.Max(0, (int)System.Math.Floor((z - r) / cell));
        int j1 = System.Math.Min(n - 1, (int)System.Math.Ceiling((z + r) / cell));
        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                double dx = (i * cell) - x, dz = (j * cell) - z;
                if ((dx * dx) + (dz * dz) <= r * r)
                {
                    o.Add((j * n) + i);
                }
            }
        }

        return o;
    }
}
