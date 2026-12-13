using Koto.Runtime;

[assembly: KotoGameModule(typeof(BeforeTheSky.Play.GameModule))]

namespace BeforeTheSky.Play;

/// <summary>
/// Before the Sky's game module: the systems that run in play mode and in Game.exe, in order, and the component
/// types they own. The prototype's sim (<c>Sim/</c>) is not on the ECS yet; these are the first systems that are.
/// </summary>
public sealed class GameModule : IGameModule
{
    /// <inheritdoc/>
    public string Name => "Before the Sky";

    /// <inheritdoc/>
    public void Register(GameRegistry game)
    {
        game.Component("Spin", Spin.Read, Spin.Write);
        game.Component("Drift", Drift.Read, Drift.Write);
        game.System("drift", new DriftSystem());
        game.System("spin", new SpinSystem());
    }
}
