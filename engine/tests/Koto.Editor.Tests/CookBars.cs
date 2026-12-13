using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Editor.Build;
using Koto.Editor.Model;
using Koto.Editor.Tools;
using Koto.Runtime;

namespace Koto.Editor.Tests;

/// <summary>
/// Bars for the cook: everything goes in the pack and loads from it as from files, identical bytes are stored once,
/// only what changed re-cooks, and the cache key covers the source, its import settings and the cooker's version.
/// </summary>
public class CookBars
{
    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    [Fact]
    public void ThePackHoldsEveryAssetAndTheStartupSceneLoadsFromItAsFromFiles()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        JsonObject r = J(ed.Run("build.cook"));
        using PackReader pack = PackReader.Open((string)r["pack"]!);
        Assert.Equal(ed.Assets.All.Count + 1, pack.Entries.Count); // and the project file
        Assert.Equal("test-scenes/crates.kscene", pack.StartupScene);
        Assert.NotNull(pack.Find("Test.kotoproj"));
        var world = new World();
        SceneLoader.Load(pack.Scene(pack.StartupScene!), pack.Prefab, world);
        Assert.Equal(WorldHash.Of(ed.Scene.World), WorldHash.Of(world));
        Assert.DoesNotContain("$schema", System.Text.Encoding.UTF8.GetString(pack.Read(pack.Find("test-scenes/crates.kscene")!)), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyWhatChangedReCooks()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        JsonObject first = J(ed.Run("build.cook"));
        int all = (int)first["entries"]!;
        Assert.Equal(all, (int)first["cooked"]!);
        JsonObject again = J(ed.Run("build.cook"));
        Assert.Equal(0, (int)again["cooked"]!);
        Assert.Equal(all, (int)again["reused"]!);

        ed.Run("asset.set", """{"asset":"test-scenes/grey.kmat","field":"parameters.roughness","value":0.25}""");
        JsonObject one = J(ed.Run("build.cook"));
        Assert.Equal(1, (int)one["cooked"]!);

        // a new cooker version re-cooks everything
        CookResult v2 = new Cooker(ed.Project, ed.Assets) { Version = "koto-cook/test" }.Cook(ed.Project.Full("Library/v2.kpak"));
        Assert.Equal(all, v2.Cooked);
    }

    [Fact]
    public void IdenticalFilesAreStoredOnceAndImportSettingsAreInTheKey()
    {
        using var p = new TestProject();
        string src = Path.Combine(p.Dir, "source.bin");
        File.WriteAllBytes(src, [.. Enumerable.Range(0, 4096).Select(static i => (byte)(i * 7))]);
        using EditorSession ed = p.Open();
        ed.Run("asset.import", $$"""{"source":"{{src.Replace("\\", "/", StringComparison.Ordinal)}}","path":"test-scenes/a.bin"}""");
        ed.Run("asset.import", $$"""{"source":"{{src.Replace("\\", "/", StringComparison.Ordinal)}}","path":"test-scenes/b.bin"}""");
        JsonObject r = J(ed.Run("build.cook"));
        Assert.Equal((int)r["entries"]! - 1, (int)r["blobs"]!);

        // changing only the .meta (the import settings) re-cooks that asset
        string meta = Path.Combine(p.Dir, "test-scenes", "a.bin.meta");
        JsonObject m = JsonNode.Parse(File.ReadAllText(meta))!.AsObject();
        m["settings"] = new JsonObject { ["compress"] = true };
        File.WriteAllText(meta, m.ToJsonString());
        Assert.Equal(1, (int)J(ed.Run("build.cook"))["cooked"]!);
    }

    [Fact]
    public void ABrokenSceneStopsTheCookAndNamesTheFile()
    {
        using var p = new TestProject();
        using EditorSession ed = p.Open();
        File.WriteAllText(Path.Combine(p.Dir, "scenes", "broken.kscene"), """{ "format": "koto.scene/0", "id": "9d0e7f9a-1b2c-4d3e-8f40-516273849500", "entities": [ { "name": "no id" } ] }""");
        ed.AfterFilesChanged(["scenes/broken.kscene"]);
        ToolException e = Assert.Throws<ToolException>(() => ed.Run("build.cook"));
        Assert.Contains("scenes/broken.kscene", e.Message, StringComparison.Ordinal);
    }
}
