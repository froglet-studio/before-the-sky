using Koto.Net;
using Koto.Net.Land;
using Koto.Net.Session;

namespace Koto.NetPlay.Sandbox;

/// <summary>The sandbox as a hostable game: vessels on diggable land, hitscan, gusts off.</summary>
/// <param name="chunks">Land chunks per side (32 m each).</param>
/// <param name="landSeed">The land's seed (every copy must use the same).</param>
public sealed class SandboxKit(int chunks = 8, uint landSeed = 7) : INetGameKit
{
    /// <inheritdoc/>
    public NetConfig Config { get; init; } = new();

    /// <inheritdoc/>
    public IBotControls Controls => SandboxControls.Instance;

    /// <inheritdoc/>
    public (IServerGame Game, IChunkWorld? Land) CreateServer()
    {
        var land = new SandboxLand(chunks, landSeed);
        return (new SandboxServer(land), land);
    }

    /// <inheritdoc/>
    public (IClientGame Game, IChunkWorld? Land) CreateClient(uint seed)
    {
        var land = new SandboxLand(chunks, landSeed);
        return (new Bot(land, seed), land);
    }

    /// <inheritdoc/>
    public void OnShots(IServerGame server, Action<int, uint, uint?> judged) => ((SandboxServer)server).ShotJudged = judged;
}
