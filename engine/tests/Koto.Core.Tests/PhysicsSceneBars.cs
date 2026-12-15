using Koto.Core.Ecs;
using Koto.Core.Physics;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Physics;

namespace Koto.Core.Tests;

/// <summary>
/// Bars for the scene side of physics (M4): the physics formats read into the solver's objects, and a scene's
/// RigidBody entities become bodies that fall onto the scene's land and write their poses back.
/// </summary>
public class PhysicsSceneBars
{
    private static readonly string Game = Path.Combine(FindRoot(), "game");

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

    private static AssetRef Ref(System.Text.Json.Nodes.JsonNode n) => new(Guid.Parse((string)n["guid"]!), (string?)n["path"]);

    private static string Read(AssetRef r) => File.ReadAllText(Path.Combine(Game, r.Path!));

    [Fact]
    public void A_kphys_file_reads_into_its_material()
    {
        var m = PhysicsFiles.ReadMaterial(File.ReadAllText(Path.Combine(Game, "test-scenes", "rock.kphys")));
        Assert.Equal(2600, m.Density);
        Assert.Equal(0.7, m.StaticFriction);
        Assert.Equal(1e8 / 5e10, m.YieldStrain, 15);
    }

    [Fact]
    public void A_kphys_file_carries_what_the_energy_field_layer_needs_give_take_and_hold()
    {
        var m = PhysicsFiles.ReadMaterial(File.ReadAllText(Path.Combine(Game, "test-scenes", "felt.kphys")));
        Assert.Equal(1, m.FieldResponse);
        Assert.Equal(5000, m.Give);
        Assert.Equal(0.3, m.Take(Channel.Charge));
        Assert.Equal(0.3, m.Take(Channel.Mass));
        Assert.Equal(1, m.Take(Channel.Space));
        Assert.Equal(0.6, m.Take(Channel.Time));
        Assert.Equal(2, m.Hold);

        // and a file that says nothing takes every channel in full and holds as the layer leaks
        var rock = PhysicsFiles.ReadMaterial(File.ReadAllText(Path.Combine(Game, "test-scenes", "rock.kphys")));
        Assert.Equal(0, rock.Give);
        Assert.Equal(1, rock.Take(Channel.Time));
        Assert.Equal(1, rock.Hold);
    }

    [Fact]
    public void A_kphys_file_says_whether_a_material_yields_and_how_far_it_stretches_before_it_breaks()
    {
        var steel = PhysicsFiles.ReadMaterial(File.ReadAllText(Path.Combine(Game, "test-scenes", "steel.kphys")));
        Assert.Equal(0.2, steel.Stretch);
        Assert.True(steel.Yields);
        Assert.Equal(0.2, steel.PlasticStrain);

        // a file with no stretch breaks at break / stiffness, as before
        var rock = PhysicsFiles.ReadMaterial(File.ReadAllText(Path.Combine(Game, "test-scenes", "rock.kphys")));
        Assert.Equal(0, rock.Stretch);
        Assert.Equal(0.003, rock.BreakStrain, 12);
    }

    [Fact]
    public void Gfield_files_read_into_fields()
    {
        var earth = PhysicsFiles.ReadField(File.ReadAllText(Path.Combine(Game, "test-scenes", "earth.gfield")));
        Assert.Equal(new Vec3d(0, -9.81, 0), earth.Gravity(new Vec3d(5, 5, 5)));
        var slope = PhysicsFiles.ReadField(File.ReadAllText(Path.Combine(Game, "test-scenes", "slope.gfield")));
        Assert.Equal(-98.1, slope.Gravity(new Vec3d(0, 0, -600)).Y, 9);
        Assert.Equal(-0.981, slope.Gravity(new Vec3d(0, 0, 600)).Y, 9);
    }

    [Fact]
    public void A_kland_file_replays_its_edits_and_writes_back_to_the_same_land()
    {
        string text = File.ReadAllText(Path.Combine(Game, "test-scenes", "yard.kland"));
        var land = PhysicsFiles.ReadLand(text);
        Assert.Equal(-1.5, land.Surface(10, 0), 9);
        Assert.True(land.Surface(-10, 0) > 1.5, "the raise should make a mound");

        land.Apply(new LandEdit(LandOp.Dig, LandForm.Ellipsoid, new Vec3d(0, -3, 0), new Vec3d(3, 1, 3)));
        string saved = PhysicsFiles.WriteLand(land, Guid.Parse("6e80c395-10c7-45c1-9d79-3b4538b2a009"), [(18, 0), (2, 1)]);
        Assert.Equal(land.Hash(), PhysicsFiles.ReadLand(saved).Hash());
    }

    [Fact]
    public void A_scenes_rigid_bodies_fall_onto_its_land_and_write_back_their_poses()
    {
        var prefabs = Directory.GetFiles(Path.Combine(Game, "test-scenes"), "*.kprefab")
            .Select(f => KotoFiles.ReadPrefab(File.ReadAllText(f))).ToDictionary(p => p.Id);
        var doc = KotoFiles.ReadScene(File.ReadAllText(Path.Combine(Game, "test-scenes", "drop.kscene")));
        var ecs = new World();
        var ids = SceneLoader.Load(doc, r => prefabs[r.Guid], ecs);

        var scene = PhysicsScene.Build(ecs, r => PhysicsFiles.ReadMaterial(Read(r)), new PhysicsSettings
        {
            Field = PhysicsFiles.ReadField(Read(Ref(doc.Settings!["gravityField"]!))),
        });
        scene.Physics.SetLand(PhysicsFiles.ReadLand(Read(Ref(doc.Settings!["land"]!))));
        Assert.Equal(2, scene.Bodies.Count);

        for (int i = 0; i < 360; i++)
        {
            scene.Physics.Step();
        }

        scene.WriteBack();
        var ball = ids[Guid.Parse("b5cd4f8c-cf61-4b93-8f4b-779004168f4f")];
        Assert.InRange(ecs.Get<Transform>(ball).Position.Y, 0.39, 0.41);
        var crate = scene.Bodies.Single(b => b.Entity != ball);
        Assert.Equal(20, crate.Body.Mass, 9);
        Assert.InRange(ecs.Get<Transform>(crate.Entity).Position.Y, 0.49, 0.51);
    }
}
