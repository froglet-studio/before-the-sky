using System.Numerics;

namespace Koto.Ultra.Upscale;

/// <summary>
/// Sub-pixel camera jitter for temporal upscaling: each frame the projection moves by a different fraction of a
/// render pixel, from the Halton (2, 3) sequence, so over a few frames the samples land all over each output pixel.
/// </summary>
public static class Jitter
{
    /// <summary>The Halton sequence's <paramref name="index"/>-th value in a base: the digits of the index, mirrored behind the point.</summary>
    /// <param name="index">1 or more.</param>
    /// <param name="b">Base (2, 3...).</param>
    public static float Halton(int index, int b)
    {
        float f = 1, r = 0;
        while (index > 0)
        {
            f /= b;
            r += f * (index % b);
            index /= b;
        }

        return r;
    }

    /// <summary>How many jitter phases before the pattern repeats: 8 × (display ÷ render)² (FSR 2's rule), so each output pixel gets about 8 samples.</summary>
    /// <param name="renderWidth">Render width.</param>
    /// <param name="displayWidth">Output width.</param>
    public static int PhaseCount(int renderWidth, int displayWidth)
    {
        float s = (float)displayWidth / renderWidth;
        return (int)MathF.Ceiling(8f * s * s);
    }

    /// <summary>A frame's jitter, in render pixels, each axis in [-0.5, 0.5). Y counts down the screen.</summary>
    /// <param name="frame">Frame number.</param>
    /// <param name="phases">Pattern length (<see cref="PhaseCount"/>).</param>
    public static Vector2 Offset(long frame, int phases)
    {
        int i = (int)(frame % phases) + 1;
        return new Vector2(Halton(i, 2) - 0.5f, Halton(i, 3) - 0.5f);
    }

    /// <summary>
    /// Move a projection by a jitter in render pixels: every projected point shifts by exactly that many pixels, for
    /// perspective and orthographic alike (the shift is scaled by clip w). System.Numerics' row-vector convention.
    /// </summary>
    /// <param name="projection">The projection.</param>
    /// <param name="jitter">Pixels; +x right, +y down.</param>
    /// <param name="renderWidth">Render width.</param>
    /// <param name="renderHeight">Render height.</param>
    public static Matrix4x4 Apply(Matrix4x4 projection, Vector2 jitter, int renderWidth, int renderHeight)
    {
        float dx = 2f * jitter.X / renderWidth, dy = -2f * jitter.Y / renderHeight;
        Matrix4x4 m = projection;
        m.M11 += dx * m.M14;
        m.M21 += dx * m.M24;
        m.M31 += dx * m.M34;
        m.M41 += dx * m.M44;
        m.M12 += dy * m.M14;
        m.M22 += dy * m.M24;
        m.M32 += dy * m.M34;
        m.M42 += dy * m.M44;
        return m;
    }
}
