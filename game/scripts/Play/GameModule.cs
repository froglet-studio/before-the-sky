using Koto.Runtime;

[assembly: KotoGameModule(typeof(BeforeTheSky.Play.GameModule))]

namespace BeforeTheSky.Play;

/// <summary>
/// Before the Sky's game module: the systems that run in play mode and in Game.exe, in order, and the component
/// types they own, and the view that draws it. <see cref="Overland"/> plays the prototype's sim (<c>Sim/</c>) with the
/// player's input; <see cref="Yard"/> is the contraptions yard on the engine's physics; <see cref="Toybox"/> is where
/// contraptions are built, driven and dared; Spin and Drift are the test
/// movers the engine's play bars use.
/// </summary>
public sealed class GameModule : IGameModule
{
    /// <inheritdoc/>
    public string Name => "Before the Sky";

    /// <inheritdoc/>
    public void Register(GameRegistry game)
    {
        game.Component("Overland", Overland.Read, Overland.Write);
        game.Component("Yard", Yard.Read, Yard.Write);
        game.Component("Toybox", Toybox.Read, Toybox.Write);
        game.Component("Vessels", Vessels.Read, Vessels.Write);
        game.Component("Ground", Ground.Read, Ground.Write);
        game.Component("Spin", Spin.Read, Spin.Write);
        game.Component("Drift", Drift.Read, Drift.Write);
        game.System("drift", new DriftSystem());
        game.System("spin", new SpinSystem());
        game.System("overland", new OverlandSystem());
        game.System("yard", new YardSystem());
        game.System("toybox", new ToyboxSystem());
        game.System("vessels", new VesselsSystem());
        game.System("ground", new GroundSystem());
        game.View(new PlayView());
    }
}
