using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.ImGuizmo;
using Koto.Gpu;

namespace Koto.Editor.Ui;

/// <summary>
/// Dear ImGui for one editor: its context, input, frames, and handing each frame's draw data and textures to the
/// wgpu <see cref="UiRenderer"/>. Runs without a renderer too (headless bars): frames are laid out and input works,
/// nothing is drawn.
/// </summary>
public sealed unsafe class ImGuiHost : IDisposable
{
    private readonly ImGuiContextPtr context;
    private readonly List<UiVertex> vtx = [];
    private readonly List<UiDrawCmd> draws = [];

    /// <summary>Make a context.</summary>
    /// <param name="renderer">The renderer, or null to run without drawing.</param>
    public ImGuiHost(UiRenderer? renderer)
    {
        Renderer = renderer;
        context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        ImGuizmo.SetImGuiContext(context);
        ImGuiIOPtr io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable | ImGuiConfigFlags.NavEnableKeyboard;
        // with no renderer the host still takes ImGui's textures (and drops them), so layout runs headless and in bars
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures;

        io.IniFilename = null;
        io.ConfigWindowsMoveFromTitleBarOnly = true;
        Theme.Apply();
    }

    /// <summary>The renderer, or null.</summary>
    public UiRenderer? Renderer { get; }

    /// <summary>The colour behind every window.</summary>
    public Vector4 Clear { get; set; } = new(0.09f, 0.09f, 0.10f, 1f);

    /// <summary>Make this the current ImGui context.</summary>
    public void MakeCurrent()
    {
        ImGui.SetCurrentContext(context);
        ImGuizmo.SetImGuiContext(context);
    }

    /// <summary>The mouse moved, in UI pixels.</summary>
    /// <param name="x">Left to right.</param>
    /// <param name="y">Top to bottom.</param>
    public void MouseMove(float x, float y) => ImGui.GetIO().AddMousePosEvent(x, y);

    /// <summary>A mouse button went down or up: 0 left, 1 right, 2 middle.</summary>
    /// <param name="button">The button.</param>
    /// <param name="down">Down or up.</param>
    public void MouseButton(int button, bool down) => ImGui.GetIO().AddMouseButtonEvent(button, down);

    /// <summary>The wheel turned, in notches.</summary>
    /// <param name="x">Sideways.</param>
    /// <param name="y">Up is positive.</param>
    public void MouseWheel(float x, float y) => ImGui.GetIO().AddMouseWheelEvent(x, y);

    /// <summary>A key went down or up.</summary>
    /// <param name="key">The key.</param>
    /// <param name="down">Down or up.</param>
    public void Key(ImGuiKey key, bool down) => ImGui.GetIO().AddKeyEvent(key, down);

    /// <summary>A character was typed.</summary>
    /// <param name="c">The UTF-16 unit.</param>
    public void Char(char c) => ImGui.GetIO().AddInputCharacterUTF16(c);

    /// <summary>The window gained or lost focus.</summary>
    /// <param name="focused">Whether it has focus.</param>
    public void Focus(bool focused) => ImGui.GetIO().AddFocusEvent(focused);

    /// <summary>Lay out one frame and hand its draws to the renderer.</summary>
    /// <param name="width">UI pixels.</param>
    /// <param name="height">UI pixels.</param>
    /// <param name="dt">Seconds since the last frame.</param>
    /// <param name="build">Builds the UI.</param>
    public void Frame(float width, float height, float dt, Action build)
    {
        MakeCurrent();
        ImGuiIOPtr io = ImGui.GetIO();
        io.DisplaySize = new Vector2(width, height);
        io.DeltaTime = dt > 0 ? dt : 1f / 60f;
        ImGui.NewFrame();
        ImGuizmo.BeginFrame();
        build();
        ImGui.Render();
        if (Renderer is not null)
        {
            Submit(ImGui.GetDrawData());
        }
        else
        {
            Drop(ImGui.GetDrawData());
        }
    }

    private void Submit(ImDrawDataPtr data)
    {
        UiRenderer r = Renderer!;
        if (data.Handle->Textures != null)
        {
            ImVector<ImTextureDataPtr>* list = data.Handle->Textures;
            for (int i = 0; i < list->Size; i++)
            {
                Texture(r, list->Data[i]);
            }
        }

        r.Begin();
        for (int n = 0; n < data.CmdListsCount; n++)
        {
            ImDrawListPtr dl = data.CmdLists.Data[n];
            vtx.Clear();
            draws.Clear();
            for (int i = 0; i < dl.VtxBuffer.Size; i++)
            {
                ImDrawVert v = dl.VtxBuffer.Data[i];
                vtx.Add(new UiVertex(v.Pos, v.Uv, v.Col));
            }

            for (int i = 0; i < dl.CmdBuffer.Size; i++)
            {
                ImDrawCmd c = dl.CmdBuffer.Data[i];
                if (c.UserCallback != null)
                {
                    continue;
                }

                draws.Add(new UiDrawCmd(c.GetTexID().Handle, c.ClipRect, c.IdxOffset, c.ElemCount, c.VtxOffset));
            }

            r.Add(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vtx), new ReadOnlySpan<ushort>(dl.IdxBuffer.Data, dl.IdxBuffer.Size), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(draws));
        }
    }

    private static void Drop(ImDrawDataPtr data)
    {
        if (data.Handle->Textures == null)
        {
            return;
        }

        ImVector<ImTextureDataPtr>* list = data.Handle->Textures;
        for (int i = 0; i < list->Size; i++)
        {
            ImTextureDataPtr t = list->Data[i];
            switch (t.Status)
            {
                case ImTextureStatus.WantCreate or ImTextureStatus.WantUpdates:
                    t.SetTexID(new ImTextureID(1));
                    t.SetStatus(ImTextureStatus.Ok);
                    break;
                case ImTextureStatus.WantDestroy:
                    t.SetTexID(ImTextureID.Null);
                    t.SetStatus(ImTextureStatus.Destroyed);
                    break;
            }
        }
    }

    private static void Texture(UiRenderer r, ImTextureDataPtr t)
    {
        switch (t.Status)
        {
            case ImTextureStatus.WantCreate:
                {
                    ulong id = r.CreateTexture(t.Width, t.Height, []);
                    Upload(r, id, t, 0, 0, t.Width, t.Height);
                    t.SetTexID(id);
                    t.SetStatus(ImTextureStatus.Ok);
                    break;
                }

            case ImTextureStatus.WantUpdates:
                {
                    ImTextureRect u = t.UpdateRect;
                    Upload(r, t.TexID.Handle, t, u.X, u.Y, u.W, u.H);
                    t.SetStatus(ImTextureStatus.Ok);
                    break;
                }

            case ImTextureStatus.WantDestroy when t.UnusedFrames > 0:
                r.DestroyTexture(t.TexID.Handle);
                t.SetTexID(ImTextureID.Null);
                t.SetStatus(ImTextureStatus.Destroyed);
                break;
        }
    }

    private static void Upload(UiRenderer r, ulong id, ImTextureDataPtr t, int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0)
        {
            return;
        }

        if (t.Format == ImTextureFormat.Rgba32)
        {
            r.UpdateTexture(id, x, y, w, h, new ReadOnlySpan<byte>(t.GetPixelsAt(x, y), (t.GetPitch() * (h - 1)) + (w * 4)), t.GetPitch());
            return;
        }

        // Alpha8: white with the atlas's coverage as alpha
        var rgba = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
        {
            byte* src = (byte*)t.GetPixelsAt(x, y + row);
            for (int col = 0; col < w; col++)
            {
                int o = ((row * w) + col) * 4;
                rgba[o] = rgba[o + 1] = rgba[o + 2] = 255;
                rgba[o + 3] = src[col];
            }
        }

        r.UpdateTexture(id, x, y, w, h, rgba, w * 4);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // ImGuizmo's native library holds its own pointer to the context; clear it first, or its static cleanup at
        // process exit writes into the freed context (an access violation on Windows)
        ImGuizmo.SetImGuiContext(new ImGuiContextPtr((ImGuiContext*)null));
        ImGui.DestroyContext(context);
    }
}
