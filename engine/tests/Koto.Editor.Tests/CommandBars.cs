using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Scenes;
using Koto.Editor.Model;
using Koto.Editor.Tools;

namespace Koto.Editor.Tests;

/// <summary>
/// Bars for the editor's commands: every edit lands in the scene file's own terms (scene entities, instance fields,
/// overrides), undo puts back the scene and every touched file byte for byte, redo puts the change back, a failed
/// edit changes nothing, and saving then reopening gives the same scene.
/// </summary>
public class CommandBars
{
    private const string Crate = "test-scenes/crate.kprefab";
    private const string CrateLid = "e2246e54-1933-4dd2-9e40-47a330d34269";

    private static JsonObject Json(ToolOutput o) => o.Json!.AsObject();

    private static Guid Id(ToolOutput o, string key = "id") => Guid.Parse((string)o.Json![key]!);

    private static int Files(TestProject p, string pattern) => Directory.GetFiles(p.Dir, pattern, SearchOption.AllDirectories).Length;

    [Fact]
    public void TheProjectOpensWithItsAssetsAndStartupScene()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        Assert.Equal("test-scenes/crates.kscene", ed.Scene.Path);
        Assert.Null(ed.Scene.LoadError);
        Assert.Equal(Files(p, "*.kprefab"), ed.Assets.All.Count(a => a.Kind == AssetKind.Prefab));
        Assert.Equal(Files(p, "*.kscene"), ed.Assets.All.Count(a => a.Kind == AssetKind.Scene));
        Assert.Contains(ed.Assets.All, a => a.Kind == AssetKind.Imported && a.Path.EndsWith("beacon.gltf", StringComparison.Ordinal));
        Assert.Contains(ed.Assets.All, a => a.Kind == AssetKind.Material);
        Assert.False(ed.Scene.Dirty);
        JsonObject info = Json(ed.Run("project.info"));
        Assert.Equal("Editor bars", (string?)info["name"]);
    }

    [Fact]
    public void EveryEditUndoesToTheSameTextAndRedoesToTheSameText()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string start = ed.Scene.Text;
        Guid ground = ed.Scene.Roots[0];
        string g = KotoFiles.Text(ground);

        Guid a = Id(ed.Run("entity.create", """{"name":"A","position":[1,2,3]}"""));
        ed.Run("entity.set", "{\"id\":\"" + a + "\",\"component\":\"RigidBody\",\"value\":{\"mass\":5}}");
        ed.Run("entity.set", $$"""{"id":"{{a}}","component":"RigidBody","field":"mass","value":7}""");
        ed.Run("entity.set", $$"""{"id":"{{a}}","name":"Alpha","active":false}""");
        ed.Run("entity.reparent", $$"""{"id":"{{a}}","parent":"{{g}}"}""");
        ed.Run("scene.set", """{"field":"seed","value":99}""");
        Guid b = Id(ed.Run("entity.create", $$"""{"name":"B","parent":"{{a}}"}"""));
        ed.Run("entity.delete", $$"""{"id":"{{a}}"}""");
        Assert.False(ed.Scene.Contains(b));

        var texts = new List<string>();
        for (int i = 0; i < 8; i++)
        {
            texts.Add(ed.Scene.Text);
            Assert.True(ed.Bus.Undo());
        }

        Assert.Equal(start, ed.Scene.Text);
        Assert.False(ed.Scene.Dirty);
        for (int i = 7; i >= 0; i--)
        {
            Assert.True(ed.Bus.Redo());
            Assert.Equal(texts[i], ed.Scene.Text);
        }

        ed.Bus.Undo();
        EntityDef alpha = ed.Scene.Doc.Entities.Single(e => e.Id == a);
        Assert.Equal("Alpha", alpha.Name);
        Assert.False(alpha.Active);
        Assert.Equal(ground, alpha.Parent);
        Assert.Equal(7, (int)alpha.Components["RigidBody"]!["mass"]!);
        Assert.Equal(99u, ed.Scene.Doc.Seed);
    }

    [Fact]
    public void TheJournalNamesWhoMadeEachChange()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        ed.Run("entity.create", """{"name":"Mine"}""");
        ed.Run("entity.create", """{"name":"Claude's"}""", "claude");
        ed.Bus.Undo();
        JsonArray j = Json(ed.Run("undo.journal")).AsObject()["entries"]!.AsArray();
        Assert.Equal(["user", "claude", "claude"], j.Select(e => (string)e!["author"]!));
        Assert.Equal(["do", "do", "undo"], j.Select(e => (string)e!["kind"]!));
    }

    [Fact]
    public void AFailedEditChangesNothing()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string start = ed.Scene.Text;
        Guid root = ed.Scene.Roots.Single(r => ed.Scene.Place(r).Origin == EntityOrigin.InstanceRoot);

        Assert.Throws<ToolException>(() => ed.Run("entity.set", $$"""{"id":"{{root}}","component":"Transform","field":"position.7","value":1}"""));
        Assert.Throws<ToolException>(() => ed.Run("entity.create", """{"nmae":"typo"}"""));
        Assert.Throws<ToolException>(() => ed.Run("entity.reparent", $$"""{"id":"{{ed.Scene.Roots[0]}}","parent":"{{Guid.NewGuid()}}"}"""));
        Assert.Throws<ToolException>(() => ed.Run("prefab.instantiate", """{"prefab":"test-scenes/grey.kmat"}"""));
        Assert.Throws<ToolException>(() => ed.Run("no.such"));
        Assert.Equal(start, ed.Scene.Text);
        Assert.Empty(ed.Bus.Journal);
    }

    [Fact]
    public void EditsToPrefabEntitiesBecomeOverridesAndRevert()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        ToolOutput placed = ed.Run("prefab.instantiate", $$"""{"prefab":"{{Crate}}","position":[4,0,0],"name":"Mine"}""");
        Guid inst = Id(placed, "instance"), root = Id(placed, "root");
        Guid lid = SceneLoader.Derive(inst, Guid.Parse(CrateLid));
        Assert.Equal(EntityOrigin.InstancePart, ed.Scene.Place(lid).Origin);
        Assert.Equal("Mine", ed.Scene.NameOf(root));

        ed.Run("entity.set", $$"""{"id":"{{lid}}","component":"Transform","field":"position.1","value":2}""");
        ed.Run("entity.set", $$"""{"id":"{{root}}","component":"RigidBody","field":"mass","value":33}""");
        ed.Run("entity.set", $$"""{"id":"{{root}}","component":"Transform","field":"position.2","value":-1}""");
        PrefabInstanceDef def = ed.Scene.Instance(inst);
        Assert.Equal(2, def.Overrides.Count);
        Assert.Equal("[4,0,-1]", def.Transform!["position"]!.ToJsonString());
        Assert.Equal(2.0, ed.Scene.World.Get<Transform>(ed.Scene.Entities[lid]).Position.Y);
        Assert.Equal(33, (int)ed.Scene.Components(root)["RigidBody"]!["mass"]!);

        ed.Run("prefab.revert", $$"""{"instance":"{{lid}}","entity":"{{lid}}"}""");
        Assert.Single(ed.Scene.Instance(inst).Overrides);
        Assert.Equal(0.5, ed.Scene.World.Get<Transform>(ed.Scene.Entities[lid]).Position.Y);
        Assert.Throws<ToolException>(() => ed.Run("entity.set", $$"""{"id":"{{lid}}","name":"Nope"}"""));
    }

    [Fact]
    public void ApplyWritesThePrefabAndUndoPutsTheFileBack()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string before = p.Read(Crate);
        string sceneBefore = ed.Scene.Text;
        Guid inst = Id(ed.Run("prefab.instantiate", $$"""{"prefab":"{{Crate}}"}"""), "instance");
        Guid lid = SceneLoader.Derive(inst, Guid.Parse(CrateLid));
        ed.Run("entity.set", $$"""{"id":"{{lid}}","component":"Transform","field":"position.1","value":0.75}""");
        ed.Run("entity.create", $$"""{"name":"Handle","parent":"{{lid}}"}""");
        ed.Run("prefab.apply", $$"""{"instance":"{{inst}}"}""");

        PrefabDoc after = KotoFiles.ReadPrefab(p.Read(Crate));
        Assert.Equal(0.75, (double)after.Entities.Single(e => e.Id == Guid.Parse(CrateLid)).Components["Transform"]!["position"]![1]!);
        Assert.Contains(after.Entities, e => e.Name == "Handle" && e.Parent == Guid.Parse(CrateLid));
        Assert.Empty(ed.Scene.Instance(inst).Overrides);
        Assert.Empty(ed.Scene.Instance(inst).AddedEntities);

        // the other crate in the scene now has a handle too
        Assert.Equal(2, ed.Scene.Roots.SelectMany(ed.Scene.Subtree).Count(id => ed.Scene.NameOf(id) == "Handle"));

        while (ed.Bus.Undo())
        {
        }

        Assert.Equal(before, p.Read(Crate));
        Assert.Equal(sceneBefore, ed.Scene.Text);
    }

    [Fact]
    public void CreatePrefabReplacesTheEntitiesWithAnInstance()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        Guid tower = Id(ed.Run("entity.create", """{"name":"Tower","position":[3,0,2],"components":{"RigidBody":{"mass":100}}}"""));
        Guid top = Id(ed.Run("entity.create", $$"""{"name":"Top","parent":"{{tower}}","position":[0,4,0]}"""));
        Guid crate = Id(ed.Run("prefab.instantiate", $$"""{"prefab":"{{Crate}}","parent":"{{top}}"}"""), "root");
        System.Numerics.Vector3 crateAt = Ui.SceneMath.WorldPosition(ed.Scene, crate, null);

        JsonObject made = Json(ed.Run("prefab.create", $$"""{"id":"{{tower}}","path":"prefabs/tower.kprefab"}"""));
        Assert.True(p.Exists("prefabs/tower.kprefab"));
        Assert.False(ed.Scene.Contains(tower));
        PrefabInstanceDef inst = ed.Scene.Instance(Guid.Parse((string)made["instance"]!));
        Guid newRoot = SceneLoader.Derive(inst.Id, tower);
        Assert.Equal("Tower", ed.Scene.NameOf(newRoot));
        Guid newCrate = ed.Scene.Subtree(newRoot).Single(id => ed.Scene.NameOf(id) == "Crate");
        Assert.Equal(crateAt, Ui.SceneMath.WorldPosition(ed.Scene, newCrate, null));
        Assert.NotNull(ed.Assets.Find("prefabs/tower.kprefab"));
        Assert.True((bool)Json(ed.Run("asset.validate", """{"asset":"prefabs/tower.kprefab"}"""))["ok"]!);

        ed.Bus.Undo();
        Assert.False(p.Exists("prefabs/tower.kprefab"));
        Assert.True(ed.Scene.Contains(tower));
    }

    [Fact]
    public void MovingAnAssetKeepsReferencesAndUpdatesHints()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string stacks = p.Read("test-scenes/stacks.kscene");
        JsonObject moved = Json(ed.Run("asset.move", $$"""{"from":"{{Crate}}","to":"prefabs/crate.kprefab"}"""));
        Assert.True((int)moved["hintsUpdated"]! >= 3);
        Assert.False(p.Exists(Crate));
        Assert.Contains("prefabs/crate.kprefab", p.Read("test-scenes/crate-heavy.kprefab"), StringComparison.Ordinal);
        Assert.Null(ed.Scene.LoadError);
        Assert.Equal("prefabs/crate.kprefab", ed.Scene.Doc.PrefabInstances[0].Prefab.Path);
        Assert.True((bool)Json(ed.Run("asset.validate"))["ok"]!, Json(ed.Run("asset.validate")).ToJsonString());

        ed.Bus.Undo();
        Assert.True(p.Exists(Crate));
        Assert.Equal(stacks, p.Read("test-scenes/stacks.kscene"));
    }

    [Fact]
    public void AssetParametersAndProjectSettingsAreCommands()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string mat = p.Read("test-scenes/grey.kmat");
        ed.Run("asset.set", """{"asset":"test-scenes/grey.kmat","field":"parameters.roughness","value":0.25}""");
        Assert.Equal(0.25, (double)JsonNode.Parse(p.Read("test-scenes/grey.kmat"))!["parameters"]!["roughness"]!);
        ed.Run("project.settings.set", """{"field":"sim.tickHz","value":60}""");
        Assert.Equal(60, (int)ed.Project.Doc["sim"]!["tickHz"]!);
        ed.Bus.Undo();
        ed.Bus.Undo();
        Assert.Equal(mat, p.Read("test-scenes/grey.kmat"));
        Assert.Null(ed.Project.Doc["sim"]);
        Assert.Throws<ToolException>(() => ed.Run("asset.set", """{"asset":"test-scenes/grey.kmat","field":"id","value":"x"}"""));
    }

    [Fact]
    public void ImportGivesAFileAGuidThroughItsMeta()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        string src = Path.Combine(p.Dir, "outside.png");
        File.WriteAllBytes(src, Png.Encode(new byte[64 * 4], 8, 8));
        JsonObject r = Json(ed.Run("asset.import", $$"""{"source":"{{src.Replace("\\", "/", StringComparison.Ordinal)}}","path":"test-scenes/dot.png"}"""));
        AssetEntry a = ed.Assets.Find("test-scenes/dot.png")!;
        Assert.Equal(AssetKind.Imported, a.Kind);
        Assert.Equal(Guid.Parse((string)r["id"]!), a.Id);
        Assert.True(p.Exists("test-scenes/dot.png.meta"));
        ed.Bus.Undo();
        Assert.False(p.Exists("test-scenes/dot.png.meta"));
        Assert.Null(ed.Assets.Find("test-scenes/dot.png"));
    }

    [Fact]
    public void SavingThenReopeningGivesTheSameScene()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        ed.Run("scene.open", """{"path":"test-scenes/stacks.kscene"}""");
        ed.Run("entity.create", """{"name":"Extra","position":[0,1,0]}""");
        Assert.True(ed.Scene.Dirty);
        Assert.Throws<ToolException>(() => ed.Run("scene.open", """{"path":"test-scenes/crates.kscene"}"""));
        ed.Run("scene.save", """{"path":"scenes/copy.kscene"}""");
        string hash = (string)Json(ed.Run("scene.hash"))["world"]!;
        string text = ed.Scene.Text;

        using EditorSession again = p.Open();
        again.Run("scene.open", """{"path":"scenes/copy.kscene"}""");
        Assert.Equal(hash, (string)Json(again.Run("scene.hash"))["world"]!);
        Assert.Equal(text, again.Scene.Text);
        Assert.Equal(text, p.Read("scenes/copy.kscene"));
        Assert.NotEqual(KotoFiles.ReadScene(p.Read("test-scenes/stacks.kscene")).Id, again.Scene.Doc.Id);
        Assert.True((bool)Json(again.Run("asset.validate", """{"asset":"scenes/copy.kscene"}"""))["ok"]!);
    }

    [Fact]
    public void QueriesDescribeTheScene()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        ed.Run("scene.open", """{"path":"test-scenes/stacks.kscene"}""");
        JsonObject q = Json(ed.Run("scene.query", """{"components":true}"""));
        Assert.Equal("test-scenes/stacks.kscene", (string?)q["path"]);
        JsonArray found = ed.Run("entity.find", """{"name":"crate"}""").Json!.AsArray();
        Assert.NotEmpty(found);
        JsonArray byPrefab = ed.Run("entity.find", """{"prefab":"test-scenes/crate-heavy.kprefab"}""").Json!.AsArray();
        Assert.Contains(byPrefab, e => (string?)e!["prefab"]!["role"] == "added");
        JsonArray refs = Json(ed.Run("asset.refs", $$"""{"asset":"{{Crate}}"}"""))["referencedBy"]!.AsArray();
        Assert.Contains(refs, r => (string?)r == "test-scenes/crates.kscene");
        Assert.True((bool)Json(ed.Run("asset.validate"))["ok"]!);
    }

    [Fact]
    public void EveryCommandIsATool()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        foreach (Koto.Commands.CommandInfo c in ed.Commands.All)
        {
            Assert.Equal(ToolKind.Command, ed.Tools.Find(c.Name)!.Kind);
        }

        Assert.True(ed.Tools.All.Count >= 30);
    }

    [Fact]
    public void EulerAnglesRoundTrip()
    {
        foreach (var deg in new System.Numerics.Vector3[] { new(0, 0, 0), new(30, 0, 0), new(0, 45, 0), new(0, 0, 60), new(10, -120, 35), new(-80, 170, -5) })
        {
            System.Numerics.Vector3 back = Ui.SceneMath.ToEuler(Ui.SceneMath.FromEuler(deg));
            Assert.True(System.Numerics.Vector3.Distance(back, deg) < 0.01f, $"{deg} came back as {back}");
        }
    }

    [Fact]
    public void PngRoundTrips()
    {
        var px = new byte[13 * 7 * 4];
        new Random(5).NextBytes(px);
        (byte[] back, int w, int h) = Png.Decode(Png.Encode(px, 13, 7));
        Assert.Equal((13, 7), (w, h));
        Assert.Equal(px, back);
    }
}
