using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Physics;

namespace Koto.Core.Physics;

/// <summary>
/// A scene's physics: a <see cref="PhysicsWorld"/> built from the entities that have a <c>RigidBody</c> component,
/// and the map back to them. Play mode (M5) builds one when it starts, steps it each tick and writes the bodies'
/// poses back with <see cref="WriteBack"/>.
/// </summary>
/// <remarks>
/// A <c>RigidBody</c> component's fields (all optional): <c>mass</c> (kg; from the material's density when left
/// out), <c>static</c>, <c>shape</c> (<c>box</c> or <c>sphere</c>), <c>halfExtents</c> (box; half the transform's
/// scale when left out), <c>radius</c> (sphere), <c>material</c> (a <c>.kphys</c> reference), <c>clockRate</c>,
/// <c>sizeScale</c>, <c>dragArea</c>.
/// </remarks>
public sealed class PhysicsScene
{
    private readonly World _ecs;
    private readonly List<(Entity Entity, Body Body)> _pairs = [];

    private PhysicsScene(World ecs, PhysicsWorld physics)
    {
        _ecs = ecs;
        Physics = physics;
    }

    /// <summary>The physics world.</summary>
    public PhysicsWorld Physics { get; }

    /// <summary>Each physical entity and its body, in entity order.</summary>
    public IReadOnlyList<(Entity Entity, Body Body)> Bodies => _pairs;

    /// <summary>Build the physics for a loaded scene.</summary>
    /// <param name="ecs">The scene's entities.</param>
    /// <param name="materials">Finds a material by reference; null or unresolved means the default.</param>
    /// <param name="settings">Physics settings.</param>
    public static PhysicsScene Build(World ecs, Func<AssetRef, PhysMaterial?>? materials = null, PhysicsSettings? settings = null)
    {
        var scene = new PhysicsScene(ecs, new PhysicsWorld(settings));
        foreach (var e in ecs.Entities())
        {
            if (!ecs.Has<DataComponents>(e) || !ecs.Get<DataComponents>(e).Values.TryGetValue("RigidBody", out var rb))
            {
                continue;
            }

            var (pos, rot, scale) = WorldPose(ecs, e);
            var material = rb["material"] is JsonObject m && materials is not null
                ? materials(new AssetRef(Guid.Parse((string)m["guid"]!), (string?)m["path"])) ?? PhysMaterial.Default
                : PhysMaterial.Default;
            var shape = ((string?)rb["shape"] ?? "box") == "sphere"
                ? Shape.Sphere(rb["radius"] is JsonNode r ? (double)r : 0.5 * scale.X)
                : Shape.Box(rb["halfExtents"] is JsonArray h ? new Vec3d((double)h[0]!, (double)h[1]!, (double)h[2]!) : scale * 0.5);
            double? mass = ((bool?)rb["static"] ?? false) ? 0 : rb["mass"] is JsonNode mm ? (double)mm : null;
            var body = scene.Physics.AddBody(shape, pos, material, mass, rot);
            body.ClockRate = (double?)rb["clockRate"] ?? 1;
            body.DragArea = (double?)rb["dragArea"] ?? 0;
            if (rb["sizeScale"] is JsonNode ss)
            {
                scene.Physics.SetSize(body, (double)ss);
            }

            scene._pairs.Add((e, body));
        }

        return scene;
    }

    /// <summary>Put each body's pose back into its entity's <c>Transform</c> (relative to its parent).</summary>
    public void WriteBack()
    {
        foreach (var (e, b) in _pairs)
        {
            ref var t = ref _ecs.Get<Transform>(e);
            if (_ecs.Has<Parent>(e) && _ecs.IsAlive(_ecs.Get<Parent>(e).Value))
            {
                var (pp, pr, _) = WorldPose(_ecs, _ecs.Get<Parent>(e).Value);
                var inv = QMath.Conj(pr);
                t = t with { Position = inv.Rotate(b.Position - pp), Rotation = QMath.Mul(inv, b.Rotation) };
            }
            else
            {
                t = t with { Position = b.Position, Rotation = b.Rotation };
            }
        }
    }

    /// <summary>An entity's position, rotation and scale in the world, through its parents (scale per axis, unrotated).</summary>
    /// <param name="ecs">The entities.</param>
    /// <param name="e">The entity.</param>
    public static (Vec3d Position, Quatd Rotation, Vec3d Scale) WorldPose(World ecs, Entity e)
    {
        var t = ecs.Has<Transform>(e) ? ecs.Get<Transform>(e) : Transform.Identity;
        var pos = t.Position;
        var rot = t.Rotation;
        var scale = t.Scale;
        int depth = 0;
        while (ecs.Has<Parent>(e) && depth++ < 64)
        {
            e = ecs.Get<Parent>(e).Value;
            if (!ecs.IsAlive(e))
            {
                break;
            }

            var p = ecs.Has<Transform>(e) ? ecs.Get<Transform>(e) : Transform.Identity;
            pos = p.Position + p.Rotation.Rotate(new Vec3d(pos.X * p.Scale.X, pos.Y * p.Scale.Y, pos.Z * p.Scale.Z));
            rot = QMath.Mul(p.Rotation, rot);
            scale = new Vec3d(scale.X * p.Scale.X, scale.Y * p.Scale.Y, scale.Z * p.Scale.Z);
        }

        return (pos, rot, scale);
    }
}
