using System.IO.Compression;
using System.Numerics;
using Koto.Gpu;
using Koto.Runtime.View;

namespace Koto.Present;

/// <summary>The HUD's font: a baked atlas of ASCII glyphs with their advances (see engine/tools/make-hud-font.py).</summary>
internal sealed class HudFont
{
    private HudFont(int cell, int cols, int rows, int first, byte[] advances, int baseline, byte[] coverage)
    {
        Cell = cell;
        Cols = cols;
        Rows = rows;
        First = first;
        Advances = advances;
        Baseline = baseline;
        Coverage = coverage;
    }

    public int Cell { get; }

    public int Cols { get; }

    public int Rows { get; }

    public int First { get; }

    public byte[] Advances { get; }

    public int Baseline { get; }

    public byte[] Coverage { get; }

    public int Width => Cols * Cell;

    public int Height => Rows * Cell;

    /// <summary>The engine's HUD font, from the embedded atlas.</summary>
    public static HudFont Load()
    {
        using Stream s = typeof(HudFont).Assembly.GetManifestResourceStream("Koto.Present.Fonts.hud-font.bin") ?? throw new InvalidDataException("the HUD font is not embedded");
        using var r = new BinaryReader(s);
        if (new string(r.ReadChars(4)) != "KFNT")
        {
            throw new InvalidDataException("the HUD font has the wrong magic");
        }

        int cell = r.ReadUInt16(), cols = r.ReadUInt16(), rows = r.ReadUInt16(), first = r.ReadUInt16(), count = r.ReadUInt16(), baseline = r.ReadUInt16();
        byte[] adv = r.ReadBytes(count);
        using var z = new DeflateStream(s, CompressionMode.Decompress);
        byte[] cov = new byte[cols * cell * rows * cell];
        z.ReadExactly(cov);
        return new HudFont(cell, cols, rows, first, adv, baseline, cov);
    }

    /// <summary>How far the pen moves for a character, in cell units (1 = the cell's height).</summary>
    public float Advance(char c)
    {
        int i = c - First;
        return (i >= 0 && i < Advances.Length ? Advances[i] : Advances['?' - First]) / (float)Cell;
    }

    /// <summary>The width of a line, in cell units.</summary>
    public float Measure(string text)
    {
        float w = 0;
        foreach (char c in text)
        {
            w += Advance(c);
        }

        return w;
    }
}

/// <summary>
/// Draws a <see cref="Hud"/> over a frame: its rectangles and text become one textured triangle list (the font atlas,
/// with a white patch for rectangles), recorded with alpha over what the target holds.
/// </summary>
public sealed unsafe class HudPainter : IDisposable
{
    private const int Pad = 4;
    private readonly UiRenderer ui;
    private readonly HudFont font;
    private readonly ulong atlas;

    /// <summary>A painter on a device.</summary>
    /// <param name="gpu">The device.</param>
    public HudPainter(GpuDevice gpu)
    {
        ui = new UiRenderer(gpu);
        font = HudFont.Load();
        byte[] rgba = new byte[font.Width * font.Height * 4];
        for (int i = 0; i < font.Coverage.Length; i++)
        {
            rgba[(i * 4) + 0] = 255;
            rgba[(i * 4) + 1] = 255;
            rgba[(i * 4) + 2] = 255;
            rgba[(i * 4) + 3] = font.Coverage[i];
        }

        // a solid patch in the space glyph's empty cell, for rectangles
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                rgba[(((y * font.Width) + x) * 4) + 3] = 255;
            }
        }

        atlas = ui.CreateTexture(font.Width, font.Height, rgba);
    }

    /// <summary>How wide a line of HUD text is at a size, pixels (the painter's real measure).</summary>
    /// <param name="text">The text.</param>
    /// <param name="size">Cell height, pixels.</param>
    public float Measure(string text, float size) => font.Measure(text) * size;

    /// <summary>Draw a HUD over a target.</summary>
    /// <param name="hud">The HUD.</param>
    /// <param name="targetView">The target's view.</param>
    /// <param name="format">Its format.</param>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    public void Draw(Hud hud, nint targetView, uint format, int width, int height)
    {
        if (hud.Items.Count == 0)
        {
            return;
        }

        var vtx = new List<UiVertex>();
        var idx = new List<ushort>();
        var cmds = new List<UiDrawCmd>();
        var clip = new Vector4(0, 0, width, height);
        Vector2 white = new(2f / font.Width, 2f / font.Height);
        uint firstIndex = 0, firstVertex = 0;
        void Flush()
        {
            if (idx.Count > firstIndex)
            {
                cmds.Add(new UiDrawCmd(atlas, clip, firstIndex, (uint)idx.Count - firstIndex, firstVertex));
            }
        }

        void Quad(float x0, float y0, float x1, float y1, Vector2 uv0, Vector2 uv1, uint col)
        {
            // 16-bit indices: start a new draw before they run out
            if (vtx.Count - firstVertex > 65000)
            {
                Flush();
                firstIndex = (uint)idx.Count;
                firstVertex = (uint)vtx.Count;
            }

            ushort b = (ushort)(vtx.Count - firstVertex);
            vtx.Add(new UiVertex(new Vector2(x0, y0), uv0, col));
            vtx.Add(new UiVertex(new Vector2(x1, y0), new Vector2(uv1.X, uv0.Y), col));
            vtx.Add(new UiVertex(new Vector2(x1, y1), uv1, col));
            vtx.Add(new UiVertex(new Vector2(x0, y1), new Vector2(uv0.X, uv1.Y), col));
            idx.AddRange([b, (ushort)(b + 1), (ushort)(b + 2), b, (ushort)(b + 2), (ushort)(b + 3)]);
        }

        foreach (HudItem it in hud.Items)
        {
            uint col = Pack(it.Color);
            if (it.Text is null)
            {
                Quad(it.X, it.Y, it.X + it.W, it.Y + it.H, white, white, col);
                continue;
            }

            float k = it.H / font.Cell;
            float w = font.Measure(it.Text) * it.H;
            float pen = it.Align switch
            {
                HudAlign.Center => it.X - (w / 2),
                HudAlign.Right => it.X - w,
                _ => it.X,
            };
            foreach (char ch in it.Text)
            {
                int g = ch - font.First;
                if (g < 0 || g >= font.Advances.Length)
                {
                    g = '?' - font.First;
                }

                if (ch != ' ')
                {
                    float gx = (g % font.Cols) * font.Cell, gy = (g / font.Cols) * font.Cell;
                    float x0 = pen - (Pad * k), y0 = it.Y;
                    Quad(x0, y0, x0 + (font.Cell * k), y0 + (font.Cell * k), new Vector2(gx / font.Width, gy / font.Height),
                        new Vector2((gx + font.Cell) / font.Width, (gy + font.Cell) / font.Height), col);
                }

                pen += font.Advance(ch) * it.H;
            }
        }

        Flush();
        ui.Begin();
        ui.Add(vtx.ToArray(), idx.ToArray(), cmds.ToArray());
        nint enc = Koto.Gpu.Native.DeviceCreateCommandEncoder(ui.Gpu.Device, null);
        ui.Record(enc, targetView, format, width, height, Vector2.Zero, Vector2.One, null);
        ui.Gpu.Submit(enc);
    }

    /// <inheritdoc/>
    public void Dispose() => ui.Dispose();

    private static uint Pack(Vector4 c)
    {
        static uint B(float v) => (uint)System.Math.Clamp((int)MathF.Round(v * 255), 0, 255);
        return B(c.X) | (B(c.Y) << 8) | (B(c.Z) << 16) | (B(c.W) << 24);
    }
}
