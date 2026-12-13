using Koto.Math;

namespace Koto.World.Precision;

/// <summary>A 32-bit vector, as the GPU sees a position.</summary>
public readonly record struct Vec3f(float X, float Y, float Z)
{
    /// <summary>Back to doubles, exactly.</summary>
    public Vec3d ToDouble() => new(X, Y, Z);
}

/// <summary>
/// Camera-relative rendering. The sim keeps positions in doubles (M1's <see cref="Vec3d"/>), which hold sub-micrometre
/// precision far past planet scale. The GPU works in 32-bit floats, which step by about 8 mm at 100 km. So the CPU
/// subtracts the camera's position in doubles and the GPU only ever sees small offsets near zero.
/// </summary>
/// <remarks>
/// Everything that goes to the GPU with a position must go through here: meshes' model matrices, lights, shadow
/// cascade centres, particles, decals, fog volumes. One system left in world floats is the one that jitters 100 km
/// out. The view matrix then has no translation, only rotation.
/// </remarks>
public static class CameraRelative
{
    /// <summary>A world position as the GPU should get it: relative to the camera, subtracted in doubles.</summary>
    public static Vec3f ToGpu(Vec3d world, Vec3d camera) =>
        new((float)(world.X - camera.X), (float)(world.Y - camera.Y), (float)(world.Z - camera.Z));

    /// <summary>The broken way, for bars and the lesson: world position and camera each cast to float, then subtracted.</summary>
    public static Vec3f WorldFloat(Vec3d world, Vec3d camera) =>
        new((float)world.X - (float)camera.X, (float)world.Y - (float)camera.Y, (float)world.Z - (float)camera.Z);

    /// <summary>The gap between adjacent 32-bit floats at a distance from the origin, in metres (one ULP).</summary>
    public static double FloatStep(double distance)
    {
        var d = System.Math.Abs(distance);
        return d < float.Epsilon ? float.Epsilon : BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits((float)d) + 1) - (float)d;
    }
}
