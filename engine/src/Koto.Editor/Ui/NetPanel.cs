using System.Numerics;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Koto.Math;
using Koto.Net.Prediction;
using Koto.Net.Session;
using Koto.NetPlay;

namespace Koto.Editor.Ui;

/// <summary>
/// The Network panel: the host page (people and AI seats, a relay to host through, extra local copies), then, while
/// hosting, the room code, the players, and one small map per local copy. The focused copy's map redraws at 60 fps
/// and the others at the background rate, the way their game windows would; Focus hands the person's pad over.
/// While this panel has keyboard focus, W/S drive, A/D steer and Space fires.
/// </summary>
public sealed unsafe partial class EditorUi
{
    /// <summary>The Network panel's title and dock id.</summary>
    public const string NetWindow = "Network";

    private readonly Dictionary<int, List<(Vector2 At, bool Self)>> netMaps = [];
    private int netPeople = 2, netAi = 2, netCopies, netBackground = 30;
    private string netRelay = "";
    private bool netLogs;
    private bool netKeys;

    private void NetPanel()
    {
        bool open = Open.GetValueOrDefault(NetWindow, true);
        if (ImGui.Begin(NetWindow, ref open))
        {
            netKeys = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
            ed.Net.Pad ??= Keyboard;
            if (ed.Net.Match is { } m)
            {
                NetRunning(m);
            }
            else
            {
                NetHostPage();
            }
        }

        ImGui.End();
        Open[NetWindow] = open;
    }

    private void NetHostPage()
    {
        Colored(Theme.Muted, "Host a match from this editor. AI players run inside it; people join through the relay with the room code.");
        ImGui.SetNextItemWidth(120);
        ImGui.InputInt("People (you included)", ref netPeople);
        ImGui.SetNextItemWidth(120);
        ImGui.InputInt("AI players", ref netAi);
        ImGui.SetNextItemWidth(120);
        ImGui.SliderInt("Local copies", ref netCopies, 0, NetMatch.MaxExtraCopies);
        ImGui.SetNextItemWidth(120);
        ImGui.SliderInt("Background fps", ref netBackground, 0, 60);
        ImGui.SetNextItemWidth(240);
        ImGui.InputTextWithHint("Relay", "host:port (empty: this PC only)", ref netRelay, 128);
        ImGui.Checkbox("Write M7 logs", ref netLogs);
        netPeople = System.Math.Clamp(netPeople, 1, 64);
        netAi = System.Math.Clamp(netAi, 0, 64);
        if (ImGui.Button("Host"))
        {
            var args = new JsonObject
            {
                ["people"] = System.Math.Max(netPeople, netCopies + 1),
                ["ai"] = netAi,
                ["copies"] = netCopies,
                ["background_fps"] = netBackground,
                ["logs"] = netLogs,
            };
            if (netRelay.Trim().Length > 0)
            {
                args["relay"] = netRelay.Trim();
            }

            Do("net.session_start", args);
        }
    }

    private void NetRunning(NetMatch m)
    {
        var s = m.Host.Server;
        Colored(Theme.Accent, $"Hosting: tick {s.Tick}, {s.ClientIds.Count} of {s.PersonSeats} people, {s.AiIds.Count} AI");
        if (ed.Net.RoomCode is string code)
        {
            Colored(Theme.Accent, $"Room code {code}");
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy"))
            {
                ImGui.SetClipboardText(code);
            }
        }
        else if (ed.Net.RelayLink is { } relay)
        {
            Colored(Theme.Warning, $"Relay: {relay}");
        }

        if (ImGui.Button("Stop"))
        {
            Do("net.session_stop");
            netMaps.Clear();
            return;
        }

        ImGui.SameLine();
        if (ImGui.Button("Restart host"))
        {
            Do("net.server_restart");
        }

        ImGui.SameLine();
        if (ImGui.Button("Add AI"))
        {
            Do("net.ai_add");
        }

        ImGui.SameLine();
        if (ImGui.Button("Add copy") && m.Copies.Count <= NetMatch.MaxExtraCopies)
        {
            m.AddCopy();
        }

        int bg = (int)m.Pacer.BackgroundFps;
        ImGui.SetNextItemWidth(120);
        if (ImGui.SliderInt("Background fps", ref bg, 0, 60))
        {
            m.Pacer.BackgroundFps = bg;
        }

        ImGui.Separator();
        foreach (int id in s.PlayerIds.ToList())
        {
            bool ai = id < 0;
            bool held = s.HeldSeats.Contains(id);
            Colored(ai || held ? Theme.Prefab : new Vector4(0.86f, 0.87f, 0.90f, 1f), $"{m.NameOf(id)}  {(ai ? "AI" : held ? "AI holding the seat" : "person")}", wrap: false);
            if (ai)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"Remove##{id}"))
                {
                    Do("net.ai_remove", new JsonObject { ["id"] = id });
                }
            }
        }

        ImGui.Separator();
        float size = 150;
        foreach (var c in m.Copies)
        {
            ImGui.BeginGroup();
            bool focused = c.Index == m.Focus;
            Colored(focused ? Theme.Accent : Theme.Muted, $"{c.Name}: {c.Session.Phase}, {(focused ? "you" : "bot")}, {m.Pacer.FpsOf(c.Index):0} fps, {c.Session.RoundTrip * 1000:0} ms", wrap: false);
            Map(m, c, size);
            if (!focused && ImGui.SmallButton($"Focus##{c.Index}"))
            {
                Do("net.focus", new JsonObject { ["copy"] = c.Index });
            }

            ImGui.EndGroup();
            ImGui.SameLine();
        }

        ImGui.NewLine();
    }

    /// <summary>A copy's view from above: itself and everything it knows about, redrawn at that copy's frame rate.</summary>
    private void Map(NetMatch m, PlayCopy c, float size)
    {
        if (m.Pacer.ShouldDraw(c.Index, time) || !netMaps.ContainsKey(c.Index))
        {
            var dots = netMaps.TryGetValue(c.Index, out var list) ? list : netMaps[c.Index] = [];
            dots.Clear();
            double world = m.ServerLand is { } land ? System.Math.Sqrt(land.Chunks.Count) * 32 : 256;
            foreach (var (id, _) in c.Session.Remote)
            {
                if (c.Session.DrawPosition(id) is Vec3d p)
                {
                    dots.Add((new Vector2((float)(p.X / world), (float)(p.Z / world)), false));
                }
            }

            if (c.Session.Predictor.Started)
            {
                var p = c.Session.Predictor.DrawPosition;
                dots.Add((new Vector2((float)(p.X / world), (float)(p.Z / world)), true));
            }

            c.Log?.Frame(1000.0 / System.Math.Max(1, m.Pacer.FpsOf(c.Index)));
        }

        Vector2 min = ImGui.GetCursorScreenPos();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(min, min + new Vector2(size, size), Theme.U32(new Vector4(0.10f, 0.11f, 0.13f, 1)));
        foreach (var (at, self) in netMaps[c.Index])
        {
            dl.AddCircleFilled(min + (at * size), self ? 4 : 2.5f, Theme.U32(self ? Theme.Accent : Theme.Muted));
        }

        ImGui.Dummy(new Vector2(size, size));
    }

    /// <summary>The person's pad while this panel has keyboard focus.</summary>
    private PlayerInput Keyboard(uint tick, ClientSession client)
    {
        long view = (long)System.Math.Round(client.ViewTick * 256);
        if (!netKeys)
        {
            return new PlayerInput(tick, 0, 0, 0, 0, 0, view);
        }

        short steer = (short)((ImGui.IsKeyDown(ImGuiKey.D) ? 20000 : 0) - (ImGui.IsKeyDown(ImGuiKey.A) ? 20000 : 0));
        short throttle = (short)((ImGui.IsKeyDown(ImGuiKey.W) ? 32767 : 0) - (ImGui.IsKeyDown(ImGuiKey.S) ? 16000 : 0));
        ushort buttons = ImGui.IsKeyDown(ImGuiKey.Space) ? (ushort)1 : (ushort)0;
        ushort yaw = (ushort)client.Predictor.Current.A;
        return new PlayerInput(tick, steer, throttle, buttons, yaw, 0, view);
    }

}
