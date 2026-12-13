using System.Text.Json;
using Json.Schema;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;

namespace Koto.Core.Tests;

/// <summary>
/// Bars for scenes and prefabs: every test scene loads, saving is a fixed point that still passes its schema, the
/// same file always loads to the same world, and prefab overrides, nesting, variants, removals and additions land.
/// </summary>
public class SceneBars
{
    private static readonly string Root = FindRoot();
    private static readonly string Scenes = Path.Combine(Root, "game", "test-scenes");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }

    public static TheoryData<string> SceneFiles => new(Directory.GetFiles(Scenes, "*.kscene").Select(Path.GetFileName).Order()!);

    public static TheoryData<string> PrefabFiles => new(Directory.GetFiles(Scenes, "*.kprefab").Select(Path.GetFileName).Order()!);

    /// <summary>Prefabs by GUID from the test-scenes folder; the path is only a hint.</summary>
    private static readonly Lazy<Dictionary<Guid, PrefabDoc>> Prefabs = new(() =>
        Directory.GetFiles(Scenes, "*.kprefab").Select(f => KotoFiles.ReadPrefab(File.ReadAllText(f))).ToDictionary(p => p.Id));

    private static PrefabDoc Find(AssetRef r) => Prefabs.Value[r.Guid];

    private static (World, Dictionary<Guid, Entity>) Load(string text)
    {
        var w = new World();
        return (w, SceneLoader.Load(KotoFiles.ReadScene(text), Find, w));
    }

    private static JsonSchema Schema(string name)
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        string dir = Path.Combine(Root, "engine", "schemas");
        JsonSchema.FromFile(Path.Combine(dir, "common.schema.json"), options);
        return JsonSchema.FromFile(Path.Combine(dir, name), options);
    }

    private static void Valid(string schema, string text)
    {
        using var doc = JsonDocument.Parse(text);
        Assert.True(Schema(schema).Evaluate(doc.RootElement).IsValid, $"saved file fails {schema}:\n{text}");
    }

    [Theory]
    [MemberData(nameof(SceneFiles))]
    public void SceneSavesToAFixedPointThatLoadsTheSameWorld(string file)
    {
        string text = File.ReadAllText(Path.Combine(Scenes, file));
        string once = KotoFiles.Write(KotoFiles.ReadScene(text));
        string twice = KotoFiles.Write(KotoFiles.ReadScene(once));
        Assert.Equal(once, twice);
        Valid("kscene.schema.json", once);
        Assert.Equal(WorldHash.Of(Load(text).Item1), WorldHash.Of(Load(once).Item1));
    }

    [Theory]
    [MemberData(nameof(PrefabFiles))]
    public void PrefabSavesToAFixedPoint(string file)
    {
        string text = File.ReadAllText(Path.Combine(Scenes, file));
        string once = KotoFiles.Write(KotoFiles.ReadPrefab(text));
        Assert.Equal(once, KotoFiles.Write(KotoFiles.ReadPrefab(once)));
        Valid("kprefab.schema.json", once);
    }

    [Theory]
    [MemberData(nameof(SceneFiles))]
    public void SameFileSameWorld(string file)
    {
        string text = File.ReadAllText(Path.Combine(Scenes, file));
        Assert.Equal(WorldHash.Of(Load(text).Item1), WorldHash.Of(Load(text).Item1));
    }

    private static Entity Named(World w, string name)
    {
        Entity found = Entity.None;
        w.Query((Entity e, ref EntityInfo i) =>
        {
            if (i.Name == name)
            {
                Assert.True(found.IsNone, $"two entities named {name}");
                found = e;
            }
        });
        Assert.False(found.IsNone, $"no entity named {name}");
        return found;
    }

    private static double Mass(World w, Entity e) => (double)w.Get<DataComponents>(e).Values["RigidBody"]["mass"]!;

    [Fact]
    public void AnInstanceOverrideChangesOnlyThatInstance()
    {
        (World w, _) = Load(File.ReadAllText(Path.Combine(Scenes, "crates.kscene")));
        Assert.Equal(3, w.Count);
        Entity crate = Named(w, "Crate (heavy)");
        Assert.Equal(80, Mass(w, crate));
        Assert.Equal(new Koto.Math.Vec3d(2, 1, 0), w.Get<Transform>(crate).Position);
        Assert.Equal(crate, w.Get<Parent>(Named(w, "Lid")).Value);
        Assert.Equal(20, (double)Prefabs.Value[Guid.Parse("4f7c5204-b98b-430a-8d26-ac9196db4797")].Entities[0].Components["RigidBody"]!["mass"]!);
    }

    [Fact]
    public void NestedPrefabsVariantsRemovalsAndAdditions()
    {
        (World w, Dictionary<Guid, Entity> ids) = Load(File.ReadAllText(Path.Combine(Scenes, "stacks.kscene")));

        // Ground; the stack: Stack, Bottom (+ Lid), Top (its Lid removed); the heavy crate: Heavy crate, Lid, Strap, Tag
        Assert.Equal(9, w.Count);
        Entity ground = Named(w, "Ground");
        Entity stack = Named(w, "Stack");
        Assert.Equal(ground, w.Get<Parent>(stack).Value);
        Assert.Equal(new Koto.Math.Vec3d(-3, 0, 4), w.Get<Transform>(stack).Position);
        Assert.Equal(stack, w.Get<Parent>(Named(w, "Bottom")).Value);
        Assert.Equal(1, w.Get<Transform>(Named(w, "Top")).Position.Y);

        Entity heavy = Named(w, "Heavy crate");
        Assert.Equal(200, Mass(w, heavy));
        Assert.Equal(2, w.Get<Transform>(heavy).Scale.Y);
        Assert.Equal(heavy, w.Get<Parent>(Named(w, "Strap")).Value);
        Assert.Equal(heavy, w.Get<Parent>(Named(w, "Tag")).Value);

        // two lids: Bottom's and the heavy crate's (Top's was removed); the heavy one lifted by the instance override
        var lids = new List<Entity>();
        w.Query((Entity e, ref EntityInfo i) =>
        {
            if (i.Name == "Lid")
            {
                lids.Add(e);
            }
        });
        Assert.Equal(2, lids.Count);
        Entity lid = lids.Single(e => w.Get<Parent>(e).Value == heavy);
        Assert.Equal(1, w.Get<Transform>(lid).Position.Y);
        Assert.Equal(0.5, w.Get<Transform>(lids.Single(e => e != lid)).Position.Y);

        // ids are derived from the instance and the prefab entity, so they are the same on every load
        Guid derived = SceneLoader.Derive(Guid.Parse("56998a07-505d-4d02-a3ff-719aa1ab2afe"), Guid.Parse("41aa53d5-d554-4079-839d-b16519be571a"));
        Assert.Equal(heavy, ids[derived]);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-8[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", KotoFiles.Text(derived));
    }

    [Fact]
    public void APrefabThatContainsItselfIsRefused()
    {
        var id = Guid.Parse("00000000-0000-4000-8000-000000000001");
        var root = Guid.Parse("00000000-0000-4000-8000-000000000002");
        var self = new PrefabDoc { Id = id, Root = root, Entities = [new EntityDef { Id = root, Name = "Loop" }] };
        self.PrefabInstances.Add(new PrefabInstanceDef { Id = Guid.Parse("00000000-0000-4000-8000-000000000003"), Prefab = new AssetRef(id, null), Parent = root });
        Assert.Throws<FormatException>(() => SceneLoader.Flatten(self, _ => self));
    }

    [Fact]
    public void AWrongFormatIsRefused() =>
        Assert.Throws<FormatException>(() => KotoFiles.ReadScene("{\"format\":\"koto.prefab/0\",\"id\":\"00000000-0000-4000-8000-000000000001\",\"entities\":[]}"));
}
