using Koto.Math;
using Koto.Net.Wire;

namespace Koto.Net.Replication;

/// <summary>
/// One replicated thing, already quantized: what the server holds as the truth and what goes on the wire. Positions
/// are whole millimetres, velocity millimetres a second, rotation smallest-three bits. <see cref="A"/> and
/// <see cref="B"/> are two small game fields (health, flags, an ability's state) the game gives meaning to.
/// Predicted entities keep their authoritative state in this form, so a client replaying inputs from it gets
/// exactly the server's numbers.
/// </summary>
/// <param name="Id">Network id, unique while the entity lives.</param>
/// <param name="Kind">What it is, for the game (vessel, body, projectile...).</param>
/// <param name="X">Position x, mm.</param>
/// <param name="Y">Position y, mm.</param>
/// <param name="Z">Position z, mm.</param>
/// <param name="Rot">Rotation, packed by <see cref="Quantize.PackRotation"/>.</param>
/// <param name="Vx">Velocity x, mm/s.</param>
/// <param name="Vy">Velocity y, mm/s.</param>
/// <param name="Vz">Velocity z, mm/s.</param>
/// <param name="A">Game field A.</param>
/// <param name="B">Game field B.</param>
public readonly record struct EntityState(
    uint Id, ushort Kind, int X, int Y, int Z, ulong Rot, int Vx, int Vy, int Vz, int A, int B)
{
    /// <summary>Position in metres.</summary>
    public Vec3d Position => new(Quantize.Metres(X), Quantize.Metres(Y), Quantize.Metres(Z));

    /// <summary>Velocity in metres a second.</summary>
    public Vec3d Velocity => new(Quantize.Metres(Vx), Quantize.Metres(Vy), Quantize.Metres(Vz));

    /// <summary>Rotation.</summary>
    public Quatd Rotation => Quantize.UnpackRotation(Rot);

    /// <summary>Build a state from metres and a rotation, quantizing each part.</summary>
    /// <param name="id">Network id.</param>
    /// <param name="kind">Kind.</param>
    /// <param name="position">Position, metres.</param>
    /// <param name="rotation">Rotation.</param>
    /// <param name="velocity">Velocity, metres a second.</param>
    /// <param name="a">Game field A.</param>
    /// <param name="b">Game field B.</param>
    public static EntityState From(uint id, ushort kind, Vec3d position, Quatd rotation, Vec3d velocity, int a = 0, int b = 0) =>
        new(id, kind, Quantize.Mm(position.X), Quantize.Mm(position.Y), Quantize.Mm(position.Z), Quantize.PackRotation(rotation),
            Quantize.Mm(velocity.X), Quantize.Mm(velocity.Y), Quantize.Mm(velocity.Z), a, b);
}
