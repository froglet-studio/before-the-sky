using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Math;

namespace Koto.Core;

/// <summary>Who an entity is: its GUID, name, and where it came from. Every entity loaded from a file has one.</summary>
/// <param name="Id">The entity's GUID (for a prefab's entity in a scene, derived from the instance's and its own).</param>
/// <param name="Name">The name people see.</param>
/// <param name="Active">Whether it takes part.</param>
/// <param name="Instance">The prefab instance it came from, or <see cref="Guid.Empty"/>.</param>
public readonly record struct EntityInfo(Guid Id, string Name, bool Active = true, Guid Instance = default);

/// <summary>Position, rotation and scale, relative to the parent.</summary>
/// <param name="Position">Metres.</param>
/// <param name="Rotation">A unit quaternion.</param>
/// <param name="Scale">Per axis.</param>
public readonly record struct Transform(Vec3d Position, Quatd Rotation, Vec3d Scale)
{
    /// <summary>No move, no turn, scale 1.</summary>
    public static readonly Transform Identity = new(Vec3d.Zero, Quatd.Identity, new Vec3d(1, 1, 1));
}

/// <summary>The entity's parent in the tree.</summary>
/// <param name="Value">The parent.</param>
public readonly record struct Parent(Entity Value);

/// <summary>
/// The components a file names that no C# type claims yet, kept as their JSON so loading and saving lose nothing.
/// Each component's own C# type takes over as the systems that read it arrive (RigidBody in M4, and so on).
/// </summary>
/// <param name="Values">Component name to its fields.</param>
public sealed record DataComponents(SortedDictionary<string, JsonObject> Values);
