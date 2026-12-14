using System.Numerics;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Hexa.NET.ImGuizmo;
using Koto.Core;
using Koto.Editor.Model;

namespace Koto.Editor.Ui;

public sealed unsafe partial class EditorUi
{
    private static readonly Vector3[] Corners =
    [
        new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, 0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f),
        new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(0.5f, 0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f),
    ];

    private static readonly (int A, int B)[] Edges = [(0, 1), (1, 2), (2, 3), (3, 0), (4, 5), (5, 6), (6, 7), (7, 4), (0, 4), (1, 5), (2, 6), (3, 7)];

    private ImGuizmoOperation gizmoOp = ImGuizmoOperation.Translate;
    private ImGuizmoMode gizmoMode = ImGuizmoMode.Local;
    private bool gizmoWasUsing;
    private bool gizmoOver;
    private Guid gizmoEntity;

    /// <summary>The scene view's last screen rectangle (top left, size), for the bars.</summary>
    public (Vector2 Min, Vector2 Size) SceneRect { get; private set; }

    /// <summary>Where an entity's origin is drawn in the scene view, or null when it is behind the camera.</summary>
    /// <param name="id">The entity.</param>
    public Vector2? ScreenOf(Guid id)
    {
        (Vector2 min, Vector2 size) = SceneRect;
        Matrix4x4 vp = ed.Camera.View * ed.Camera.Projection(size.X / System.Math.Max(1, size.Y));
        return Project(SceneMath.WorldPosition(ed.Scene, id, ed.ViewTransforms), vp, min, size);
    }

    private void SceneView()
    {
        bool open = Open[SceneWindow];
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(4, 4));
        if (sceneToFront > 0)
        {
            sceneToFront--;
            ImGui.SetNextWindowFocus();
        }

        if (ImGui.Begin(SceneWindow, ref open))
        {
            Toolbar();
            Vector2 min = ImGui.GetCursorScreenPos();
            Vector2 size = Vector2.Max(ImGui.GetContentRegionAvail(), new Vector2(32, 32));
            SceneRect = (min, size);
            if (gizmoOver)
            {
                // ImGuizmo starts a drag only while no ImGui item is hovered, so the canvas stands down over the gizmo
                ImGui.Dummy(size);
            }
            else
            {
                ImGui.InvisibleButton("##canvas", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
            }

            bool hovered = ImGui.IsItemHovered();
            SceneDrop(min, size);
            ImDrawListPtr dl = ImGui.GetWindowDrawList();
            dl.PushClipRect(min, min + size, true);
            dl.AddRectFilled(min, min + size, Theme.U32(new Vector4(0.10f, 0.11f, 0.13f, 1)));
            Matrix4x4 view = ed.Camera.View, proj = ed.Camera.Projection(size.X / size.Y), vp = view * proj;
            Grid(dl, vp, min, size);
            Guid? hover = null;
            float best = 14;
            Vector2 mouse = ImGui.GetMousePos();
            foreach (Guid id in ed.Scene.Roots.SelectMany(ed.Scene.Subtree))
            {
                Matrix4x4 world = SceneMath.World(ed.Scene, id, ed.ViewTransforms);
                EntityPlace place = ed.Scene.Place(id);
                bool sel = ed.Selected == id;
                Vector4 c = sel ? new Vector4(1f, 0.82f, 0.45f, 1) : place.Origin == EntityOrigin.Scene ? new Vector4(0.70f, 0.72f, 0.76f, 0.9f) : Theme.Prefab with { W = 0.9f };
                if (!ed.Scene.ActiveOf(id))
                {
                    c.W = 0.35f;
                }

                Box(dl, world * vp, min, size, Theme.U32(c), sel ? 2f : 1f);
                if (Project(world.Translation, vp, min, size) is Vector2 at)
                {
                    dl.AddCircleFilled(at, sel ? 4 : 3, Theme.U32(c));
                    float d = Vector2.Distance(at, mouse);
                    if (hovered && d < best)
                    {
                        best = d;
                        hover = id;
                    }

                    if (sel)
                    {
                        dl.AddText(at + new Vector2(8, -18), Theme.U32(c), ed.Scene.NameOf(id));
                    }
                }
            }

            if (hover is Guid h && ed.Selected != h && Project(SceneMath.WorldPosition(ed.Scene, h, ed.ViewTransforms), vp, min, size) is Vector2 hp)
            {
                dl.AddText(hp + new Vector2(8, -18), Theme.U32(new Vector4(0.9f, 0.9f, 0.9f, 0.8f)), ed.Scene.NameOf(h));
            }

            bool usingGizmo = Gizmo(view, proj, min, size);
            Camera(hovered, usingGizmo);
            if (hovered && !usingGizmo && !gizmoOver && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                ed.Selected = hover;
                ed.SelectedAsset = null;
            }

            if (ed.Scene.World.Count == 0)
            {
                dl.AddText(min + new Vector2(12, 12), Theme.U32(Theme.Muted), "Empty scene: drag a prefab here from Project, or ask Claude to build one.");
            }

            dl.AddText(min + new Vector2(8, size.Y - 20), Theme.U32(Theme.Muted), "Right drag: orbit   Middle drag: pan   Wheel: zoom   W E R: move rotate scale   F: frame");
            dl.PopClipRect();
            if (hovered && !ImGui.GetIO().WantTextInput)
            {
                SceneKeys();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
        Open[SceneWindow] = open;
    }

    private void Toolbar()
    {
        if (ImGui.RadioButton("Move", gizmoOp == ImGuizmoOperation.Translate))
        {
            gizmoOp = ImGuizmoOperation.Translate;
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Rotate", gizmoOp == ImGuizmoOperation.Rotate))
        {
            gizmoOp = ImGuizmoOperation.Rotate;
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Scale", gizmoOp == ImGuizmoOperation.Scale))
        {
            gizmoOp = ImGuizmoOperation.Scale;
        }

        ImGui.SameLine();
        ImGui.TextUnformatted("|");
        ImGui.SameLine();
        if (ImGui.RadioButton("Local", gizmoMode == ImGuizmoMode.Local))
        {
            gizmoMode = ImGuizmoMode.Local;
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("World", gizmoMode == ImGuizmoMode.World))
        {
            gizmoMode = ImGuizmoMode.World;
        }

        ImGui.SameLine();
        Colored(Theme.Muted, "   Wireframe preview; the renderer arrives in M3.");
    }

    private void SceneKeys()
    {
        if (ImGui.IsKeyPressed(ImGuiKey.W))
        {
            gizmoOp = ImGuizmoOperation.Translate;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.E))
        {
            gizmoOp = ImGuizmoOperation.Rotate;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.R))
        {
            gizmoOp = ImGuizmoOperation.Scale;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.F) && ed.Selected is Guid f)
        {
            Do("view.camera.set", new JsonObject { ["frame"] = Text(f) });
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete) && ed.Selected is Guid d)
        {
            Do("entity.delete", new JsonObject { ["id"] = Text(d) });
        }
    }

    private void Camera(bool hovered, bool usingGizmo)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        SceneCamera cam = ed.Camera;
        if (hovered && io.MouseWheel != 0)
        {
            cam.Distance = System.Math.Clamp(cam.Distance * MathF.Pow(0.88f, io.MouseWheel), 0.3f, 1500f);
        }

        if (usingGizmo)
        {
            return;
        }

        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Right))
        {
            cam.Yaw -= io.MouseDelta.X * 0.008f;
            cam.Pitch = System.Math.Clamp(cam.Pitch + (io.MouseDelta.Y * 0.008f), -1.5f, 1.5f);
        }

        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Middle))
        {
            Matrix4x4.Invert(cam.View, out Matrix4x4 inv);
            Vector3 right = Vector3.Normalize(new Vector3(inv.M11, inv.M12, inv.M13)), up = Vector3.Normalize(new Vector3(inv.M21, inv.M22, inv.M23));
            float k = cam.Distance * 0.0015f;
            cam.Target += (-io.MouseDelta.X * k * right) + (io.MouseDelta.Y * k * up);
        }
    }

    private bool Gizmo(Matrix4x4 view, Matrix4x4 proj, Vector2 min, Vector2 size)
    {
        if (ed.Selected is not Guid id || !ed.Scene.Contains(id) || ed.Play.Active)
        {
            gizmoWasUsing = false;
            gizmoOver = false;
            return false;
        }

        EntityPlace place = ed.Scene.Place(id);
        ImGuizmo.SetDrawlist();
        ImGuizmo.SetRect(min.X, min.Y, size.X, size.Y);
        ImGuizmo.SetOrthographic(false);
        Matrix4x4 world = SceneMath.World(ed.Scene, id, ed.Preview);
        bool changed = ImGuizmo.Manipulate(ref view, ref proj, gizmoOp, gizmoMode, ref world);
        bool usingNow = ImGuizmo.IsUsing();
        if (usingNow && changed)
        {
            ed.Preview[id] = SceneMath.ToLocal(world, SceneMath.ParentWorld(ed.Scene, id, ed.Preview));
            gizmoEntity = id;
        }

        if (gizmoWasUsing && !usingNow && ed.Preview.Remove(gizmoEntity, out Transform t))
        {
            // one command for the whole drag, so one undo puts it back
            Do("entity.set", new JsonObject
            {
                ["id"] = Text(gizmoEntity),
                ["component"] = "Transform",
                ["value"] = new JsonObject
                {
                    ["position"] = new JsonArray(t.Position.X, t.Position.Y, t.Position.Z),
                    ["rotation"] = new JsonArray(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
                    ["scale"] = new JsonArray(t.Scale.X, t.Scale.Y, t.Scale.Z),
                },
            });
            if (place.Origin == EntityOrigin.InstancePart)
            {
                ed.Log.Info("editor", "moved a prefab's part: stored as an override on its instance");
            }
        }

        gizmoWasUsing = usingNow;
        gizmoOver = usingNow || ImGuizmo.IsOver();
        return usingNow;
    }

    private void SceneDrop(Vector2 min, Vector2 size)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (!ImGui.AcceptDragDropPayload(AssetPayload).IsNull && dragAsset is string a && ed.Assets.Find(a)?.Kind == AssetKind.Prefab)
        {
            Vector3 at = Ground(ImGui.GetMousePos(), min, size) ?? ed.Camera.Target;
            Do("prefab.instantiate", new JsonObject { ["prefab"] = a, ["position"] = new JsonArray(SceneMath.Round(at.X), 0, SceneMath.Round(at.Z)) });
            dragAsset = null;
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>Where a screen point's ray meets the ground (y = 0), or null.</summary>
    private Vector3? Ground(Vector2 screen, Vector2 min, Vector2 size)
    {
        Matrix4x4 vp = ed.Camera.View * ed.Camera.Projection(size.X / size.Y);
        if (!Matrix4x4.Invert(vp, out Matrix4x4 inv))
        {
            return null;
        }

        float nx = ((screen.X - min.X) / size.X * 2) - 1, ny = 1 - ((screen.Y - min.Y) / size.Y * 2);
        Vector4 a = Vector4.Transform(new Vector4(nx, ny, 0, 1), inv), b = Vector4.Transform(new Vector4(nx, ny, 1, 1), inv);
        Vector3 p0 = new Vector3(a.X, a.Y, a.Z) / a.W, p1 = new Vector3(b.X, b.Y, b.Z) / b.W, dir = p1 - p0;
        if (System.Math.Abs(dir.Y) < 1e-6f)
        {
            return null;
        }

        float t = -p0.Y / dir.Y;
        return t > 0 ? p0 + (t * dir) : null;
    }

    private static Vector2? Project(Vector3 p, Matrix4x4 vp, Vector2 min, Vector2 size)
    {
        Vector4 c = Vector4.Transform(new Vector4(p, 1), vp);
        if (c.W < 0.05f)
        {
            return null;
        }

        return new Vector2(min.X + ((c.X / c.W) + 1) * 0.5f * size.X, min.Y + (1 - (c.Y / c.W)) * 0.5f * size.Y);
    }

    private static void Line(ImDrawListPtr dl, Vector3 a, Vector3 b, Matrix4x4 m, Vector2 min, Vector2 size, uint color, float thick)
    {
        if (Project(a, m, min, size) is Vector2 pa && Project(b, m, min, size) is Vector2 pb)
        {
            dl.AddLine(pa, pb, color, thick);
        }
    }

    private static void Box(ImDrawListPtr dl, Matrix4x4 m, Vector2 min, Vector2 size, uint color, float thick)
    {
        foreach ((int a, int b) in Edges)
        {
            Line(dl, Corners[a], Corners[b], m, min, size, color, thick);
        }
    }

    private void Grid(ImDrawListPtr dl, Matrix4x4 vp, Vector2 min, Vector2 size)
    {
        float step = ed.Camera.Distance > 60 ? 10 : 1;
        int n = 20;
        Vector3 c = new(MathF.Round(ed.Camera.Target.X / step) * step, 0, MathF.Round(ed.Camera.Target.Z / step) * step);
        uint col = Theme.U32(new Vector4(1, 1, 1, 0.07f));
        for (int i = -n; i <= n; i++)
        {
            Line(dl, c + new Vector3(i * step, 0, -n * step), c + new Vector3(i * step, 0, n * step), vp, min, size, col, 1);
            Line(dl, c + new Vector3(-n * step, 0, i * step), c + new Vector3(n * step, 0, i * step), vp, min, size, col, 1);
        }

        Line(dl, Vector3.Zero, Vector3.UnitX * 2, vp, min, size, Theme.U32(new Vector4(0.9f, 0.3f, 0.3f, 0.8f)), 2);
        Line(dl, Vector3.Zero, Vector3.UnitY * 2, vp, min, size, Theme.U32(new Vector4(0.4f, 0.85f, 0.4f, 0.8f)), 2);
        Line(dl, Vector3.Zero, Vector3.UnitZ * 2, vp, min, size, Theme.U32(new Vector4(0.35f, 0.5f, 0.95f, 0.8f)), 2);
    }
}
