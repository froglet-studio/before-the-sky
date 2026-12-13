using System.Numerics;
using Hexa.NET.ImGui;

namespace Koto.Editor.Ui;

/// <summary>The editor's look: dark, flat, with Claude's changes in orange and prefab instances in blue.</summary>
public static class Theme
{
    /// <summary>Prefab instances in the hierarchy, and overridden fields.</summary>
    public static readonly Vector4 Prefab = new(0.45f, 0.70f, 1.00f, 1f);

    /// <summary>Claude's changes and Claude's panel.</summary>
    public static readonly Vector4 Claude = new(0.85f, 0.47f, 0.34f, 1f);

    /// <summary>Muted text.</summary>
    public static readonly Vector4 Muted = new(0.55f, 0.56f, 0.60f, 1f);

    /// <summary>Warnings.</summary>
    public static readonly Vector4 Warning = new(0.95f, 0.78f, 0.30f, 1f);

    /// <summary>Errors.</summary>
    public static readonly Vector4 Error = new(0.95f, 0.38f, 0.36f, 1f);

    /// <summary>Play mode: the Stop button and the running game's state.</summary>
    public static readonly Vector4 Accent = new(0.40f, 0.85f, 0.55f, 1f);

    /// <summary>Set ImGui's colours and spacing.</summary>
    public static void Apply()
    {
        ImGui.StyleColorsDark();
        ImGuiStylePtr s = ImGui.GetStyle();
        s.WindowRounding = 3;
        s.FrameRounding = 3;
        s.TabRounding = 3;
        s.GrabRounding = 3;
        s.WindowBorderSize = 1;
        s.FramePadding = new Vector2(6, 4);
        s.ItemSpacing = new Vector2(8, 5);
        s.IndentSpacing = 14;
        s.ScrollbarSize = 12;
        var c = s.Colors;
        Vector4 bg = new(0.13f, 0.13f, 0.15f, 1f), panel = new(0.16f, 0.16f, 0.18f, 1f), frame = new(0.21f, 0.21f, 0.24f, 1f), accent = new(0.28f, 0.42f, 0.66f, 1f);
        c[(int)ImGuiCol.WindowBg] = bg;
        c[(int)ImGuiCol.ChildBg] = bg;
        c[(int)ImGuiCol.PopupBg] = panel;
        c[(int)ImGuiCol.TitleBg] = panel;
        c[(int)ImGuiCol.TitleBgActive] = panel;
        c[(int)ImGuiCol.MenuBarBg] = panel;
        c[(int)ImGuiCol.FrameBg] = frame;
        c[(int)ImGuiCol.FrameBgHovered] = frame * 1.25f;
        c[(int)ImGuiCol.FrameBgActive] = frame * 1.4f;
        c[(int)ImGuiCol.Header] = accent * 0.8f;
        c[(int)ImGuiCol.HeaderHovered] = accent;
        c[(int)ImGuiCol.HeaderActive] = accent * 1.1f;
        c[(int)ImGuiCol.Button] = frame;
        c[(int)ImGuiCol.ButtonHovered] = accent;
        c[(int)ImGuiCol.ButtonActive] = accent * 1.1f;
        c[(int)ImGuiCol.Tab] = panel;
        c[(int)ImGuiCol.TabHovered] = accent;
        c[(int)ImGuiCol.TabSelected] = frame;
        c[(int)ImGuiCol.TabDimmed] = panel;
        c[(int)ImGuiCol.TabDimmedSelected] = frame;
        c[(int)ImGuiCol.DockingPreview] = accent;
        c[(int)ImGuiCol.CheckMark] = Prefab;
        c[(int)ImGuiCol.SliderGrab] = Prefab;
        c[(int)ImGuiCol.Separator] = frame;
        for (int i = 0; i < c.Length; i++)
        {
            c[i].W = i == (int)ImGuiCol.ModalWindowDimBg || i == (int)ImGuiCol.NavWindowingDimBg ? c[i].W : System.Math.Min(c[i].W, 1f);
        }
    }

    /// <summary>A colour as ImGui packs it.</summary>
    /// <param name="v">RGBA.</param>
    public static uint U32(Vector4 v) => ImGui.GetColorU32(v);
}
