namespace Koto.World;

/// <summary>
/// M9's open-world layer, at spike stage: <see cref="Streaming.StreamScheduler"/> (rings, priority, per-frame
/// budget), <see cref="Precision.CameraRelative"/> (doubles on the CPU, small floats on the GPU) and
/// <see cref="Regions.RegionCluster"/> (server regions, ghosts, ownership handoff at an agreed tick).
/// </summary>
/// <remarks>
/// Design notes and what is still open are in docs/koto/M9.md. Like the sim, this assembly references only the base
/// library and Koto.Math; real I/O, GPU uploads and network transport plug in from above through interfaces.
/// </remarks>
public static class WorldLayer
{
    /// <summary>The layer name, used by the architecture bars.</summary>
    public const string Layer = "Koto.World";
}
