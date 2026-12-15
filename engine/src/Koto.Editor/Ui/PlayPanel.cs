using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Koto.Editor.Build;
using Koto.Runtime;

namespace Koto.Editor.Ui;

/// <summary>Play mode and builds in the UI: the Play, Pause, Step and Stop buttons, and the Play panel.</summary>
public sealed unsafe partial class EditorUi
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The menu bar's play controls and the Build menu.</summary>
    private void PlayControls()
    {
        if (ImGui.BeginMenu("Build"))
        {
            if (ImGui.MenuItem("Reload Scripts", "", false, ed.Scripts.Project is not null))
            {
                Do("scripts.reload");
            }

            if (ImGui.MenuItem("Cook Data Pack"))
            {
                Do("build.cook");
            }

            bool running = ed.Builds.Last is { Status: "running" };
            if (ImGui.MenuItem("Build Game", "", false, !running && !ed.Play.Active))
            {
                Do("build.run");
            }

            ImGui.EndMenu();
        }

        ImGui.Spacing();
        bool playing = ed.Play.Active;
        if (playing)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, Theme.Accent * new Vector4(1, 1, 1, 0.55f));
        }

        if (ImGui.SmallButton(playing ? "Stop" : "Play"))
        {
            Do(playing ? "play.stop" : "play.start");
        }

        if (playing)
        {
            ImGui.PopStyleColor();
            ImGui.SameLine();
            if (ImGui.SmallButton(ed.Play.Paused ? "Resume" : "Pause"))
            {
                Do("play.pause", new JsonObject { ["paused"] = !ed.Play.Paused });
            }

            ImGui.SameLine();
            if (ImGui.SmallButton("Step"))
            {
                Do("play.step");
            }

            ImGui.SameLine();
            Colored(ed.Play.Error is null ? Theme.Muted : Theme.Error, $"tick {ed.Play.Runtime!.Tick}{(ed.Play.Paused ? " (paused)" : "")}", wrap: false);
            return;
        }

        // Together: the open scene's game over the netcode, with AI riders and a copy, all on this PC
        ImGui.SameLine();
        bool hosting = ed.Net.Active;
        if (hosting)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, Theme.Accent * new Vector4(1, 1, 1, 0.55f));
        }

        if (ImGui.SmallButton(hosting ? "End Together" : "Together"))
        {
            Do(hosting ? "net.session_stop" : "play.clients", hosting ? null : new JsonObject { ["copies"] = 1, ["ai"] = 2 });
        }

        if (!hosting)
        {
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Play the open scene together over the netcode: you, two AI riders and a copy its autopilot drives.\nClick a copy's name to drive it instead.");
            }

            return;
        }

        ImGui.PopStyleColor();
        if (ed.Net.Match is { } m)
        {
            foreach (Koto.NetPlay.PlayCopy c in m.Copies)
            {
                ImGui.SameLine();
                bool mine = c.Index == m.Focus;
                if (ImGui.SmallButton(mine ? $"[{c.Name}]" : c.Name) && !mine)
                {
                    Do("net.focus", new JsonObject { ["copy"] = c.Index });
                }
            }
        }
    }

    /// <summary>The Play panel: the running game's state, the selected entity's live components with Keep, and the last build.</summary>
    private void PlayPanel()
    {
        bool open = Open[PlayWindow];
        if (ImGui.Begin(PlayWindow, ref open))
        {
            if (ed.Play.Runtime is GameRuntime rt)
            {
                Colored(Theme.Accent, $"Playing {ed.Scene.Name}: tick {rt.Tick} ({rt.Time:0.00} s){(ed.Play.Paused ? ", paused" : "")}");
                Colored(Theme.Muted, $"state {rt.Hash()}  |  systems: {string.Join(", ", rt.Systems)}  |  scripts generation {ed.Play.Generation}");
                if (ed.Play.Error is string err)
                {
                    Colored(Theme.Error, err);
                }

                Colored(Theme.Muted, "Changes here are lost on Stop unless kept. Edit the scene after stopping.");
                ImGui.Separator();
                if (ed.Selected is Guid id && ed.Scene.Contains(id))
                {
                    ImGui.TextUnformatted(ed.Scene.NameOf(id) + " (running copy)");
                    try
                    {
                        foreach ((string name, JsonObject value) in rt.ComponentsOf(ed.Play.EntityOf(id)))
                        {
                            bool kept = ed.Play.Keeps.Any(k => k.Entity == id && k.Component == name);
                            if (ImGui.SmallButton((kept ? "Kept###keep" : "Keep###keep") + name) && !kept)
                            {
                                Do("play.keep", new JsonObject { ["id"] = Text(id), ["component"] = name });
                            }

                            ImGui.SameLine();
                            ImGui.TextUnformatted(name);
                            Colored(Theme.Muted, value.ToJsonString(Indented));
                        }
                    }
                    catch (KeyNotFoundException e)
                    {
                        Colored(Theme.Muted, e.Message);
                    }
                }
                else
                {
                    Colored(Theme.Muted, "Select an entity to see it in the running copy.");
                }
            }
            else
            {
                Colored(Theme.Muted, "Not playing. Play (Ctrl+P) runs the scene on a copy of its world; Stop puts everything back.");
                if (ed.Scripts.Last is Scripts.ScriptBuild b)
                {
                    Colored(b.Ok ? Theme.Muted : Theme.Error, b.Ok
                        ? $"Scripts: generation {ed.Scripts.Generation}, {b.Files} files, {b.Took.TotalMilliseconds:0} ms{(ed.Scripts.Stale ? " (changed since)" : "")}"
                        : $"Scripts do not compile: {b.Errors.First()}");
                }
            }

            if (ed.Builds.Last is BuildJob job)
            {
                ImGui.Separator();
                Colored(job.Status == "failed" ? Theme.Error : Theme.Muted, $"Build {job.Id} ({job.Target}, {job.Rid}): {job.Status}{(job.Status == "running" ? $", {job.Step}" : "")}, {job.Clock.Elapsed.TotalSeconds:0} s{(job.Error is string e2 ? $": {e2}" : job.Exe is string x ? $": {x}" : "")}");
            }
        }

        ImGui.End();
        Open[PlayWindow] = open;
    }
}
