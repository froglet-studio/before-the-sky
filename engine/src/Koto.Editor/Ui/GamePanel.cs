using System.Numerics;
using Hexa.NET.ImGui;

namespace Koto.Editor.Ui;

/// <summary>The Game panel: the running game as the player sees it, and the keyboard handed to it while it has focus.</summary>
public sealed unsafe partial class EditorUi
{
    private static readonly (ImGuiKey Key, string Name)[] GameKeys = MakeGameKeys();
    private bool gameFocused, wasPlaying;
    private int sceneToFront;

    /// <summary>Whether the Game panel has the keyboard (playing or hosting, and the panel focused).</summary>
    public bool GameHasKeys => gameFocused && (ed.Play.Active || ed.Net.Active);

    private void GamePanel(float dt)
    {
        bool open = Open[GameWindow];
        bool playing = ed.Play.Active || ed.Net.Active;
        if (playing && !wasPlaying)
        {
            // Play brings the game to the front, with the keyboard
            ImGui.SetWindowFocus(GameWindow);
        }

        else if (!playing && wasPlaying)
        {
            sceneToFront = 1; // Stop hands the tab back to the scene
        }

        wasPlaying = playing;
        bool focused = false;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin(GameWindow, ref open))
        {
            Vector2 size = ImGui.GetContentRegionAvail();
            ulong? tex = playing ? GameFrame?.Invoke((int)size.X, (int)size.Y, dt) : null;
            if (tex is ulong id)
            {
                ImGui.Image(new ImTextureRef(null, new ImTextureID(id)), size);
            }
            else
            {
                ImGui.SetCursorPos(new Vector2(16, 16));
                Colored(Theme.Muted, ed.Net.Active && !ed.Play.Active
                    ? $"Hosting {ed.Net.Game}: it draws no player's view here (the Network panel shows its map), or the view failed (see the Log)."
                    : playing
                    ? "The game draws nothing here: its module has no view, or the view failed (see the Log)."
                    : "Press Play (Ctrl+P) to play the open scene here, or Together to play it with AI riders and a copy over the netcode. Or ask Claude. Click the panel to give the game the keyboard; a pad works whenever it is plugged in.");
            }

            focused = playing && ImGui.IsWindowFocused();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        Open[GameWindow] = open;

        // hand the keyboard to the game while the panel has focus; let go of every key once when it loses it
        if (focused)
        {
            foreach ((ImGuiKey key, string name) in GameKeys)
            {
                ed.Play.Raw.Key(name, ImGui.IsKeyDown(key));
            }
        }
        else if (gameFocused)
        {
            foreach ((_, string name) in GameKeys)
            {
                ed.Play.Raw.Key(name, false);
            }
        }

        gameFocused = focused;
    }

    private static (ImGuiKey, string)[] MakeGameKeys()
    {
        var keys = new List<(ImGuiKey, string)>();
        for (int i = 0; i < 26; i++)
        {
            keys.Add((ImGuiKey.A + i, ((char)('a' + i)).ToString()));
        }

        for (int i = 0; i < 10; i++)
        {
            keys.Add((ImGuiKey.Key0 + i, ((char)('0' + i)).ToString()));
        }

        keys.AddRange([
            (ImGuiKey.Space, "space"), (ImGuiKey.LeftShift, "left_shift"), (ImGuiKey.RightShift, "right_shift"),
            (ImGuiKey.LeftCtrl, "left_ctrl"), (ImGuiKey.RightCtrl, "right_ctrl"), (ImGuiKey.LeftAlt, "left_alt"), (ImGuiKey.RightAlt, "right_alt"),
            (ImGuiKey.Enter, "enter"), (ImGuiKey.Escape, "escape"), (ImGuiKey.Tab, "tab"), (ImGuiKey.Backspace, "backspace"),
            (ImGuiKey.UpArrow, "up"), (ImGuiKey.DownArrow, "down"), (ImGuiKey.LeftArrow, "left"), (ImGuiKey.RightArrow, "right"),
        ]);
        return [.. keys];
    }
}
