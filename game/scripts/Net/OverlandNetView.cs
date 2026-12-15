using System.Numerics;
using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Net.Session;
using Koto.NetPlay;
using Koto.Runtime.View;

namespace BeforeTheSky.Net;

/// <summary>
/// What one copy's player sees of a hosted Overland match: the single-player view of its own mission copy (its own
/// craft predicted, the world mirrored from the host), with every other rider's craft and name drawn in, and a line
/// saying who you are, how many ride and the round trip to the host.
/// </summary>
/// <param name="copy">The copy.</param>
public sealed class OverlandNetView(PlayCopy copy) : INetView
{
    private static readonly Vector4 NameColour = new(1, 1, 1, 0.9f);
    private readonly OverlandView view = new();
    private readonly Dictionary<uint, Craft> crafts = [];

    /// <inheritdoc/>
    public void Draw(ViewFrame frame, double alpha, NetMatch match)
    {
        if (copy.Game is not OverlandClient game)
        {
            return;
        }

        ClientSession session = copy.Session;
        if (session.Phase != ClientPhase.Ready)
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, session.Phase == ClientPhase.Denied ? $"The host refused: {session.Denied}" : "Joining the host...", 22, NameColour, HudAlign.Center);
            return;
        }

        frame.Alpha = alpha;
        game.Mirror(session);
        view.DrawSession(game.Session, frame, (f, vp) => Others(game, f, vp, match));
        int riding = game.Others.Count + 1;
        string me = match.NameOf(session.ClientId);
        frame.Hud.Text(frame.Width - 16, 16, $"{me} · {riding} riding · {session.RoundTrip * 1000:0} ms", 15, NameColour, HudAlign.Right);
    }

    private void Others(OverlandClient game, ViewFrame f, Matrix4x4 vp, NetMatch match)
    {
        foreach (OtherRider o in game.Others)
        {
            if (RiderState.Down(o.A))
            {
                continue;
            }

            string vehicle = RiderState.Vehicle(o.A);
            if (!crafts.TryGetValue(o.Id, out Craft? c) || c.Spec.Kind != vehicle)
            {
                c = Craft.Make(CraftSpec.Of(vehicle), o.P, 0);
                crafts[o.Id] = c;
            }

            c.P = o.P;
            c.Q = o.Q;
            c.V = o.V;
            c.Boost = RiderState.Boosting(o.A) ? 1 : 0;
            OverlandView.DrawCraft(c, RiderState.PilotOf(o.A), f, Vec3d.Zero, headlights: false);

            // the rider's name over the craft
            Vector4 clip = Vector4.Transform(new Vector4((float)o.P.X, (float)o.P.Y + 2.8f, (float)o.P.Z, 1), vp);
            if (clip.W > 0.1f)
            {
                float x = ((clip.X / clip.W * 0.5f) + 0.5f) * f.Width;
                float y = (1 - ((clip.Y / clip.W * 0.5f) + 0.5f)) * f.Height;
                f.Hud.Text(x, y, match.NameOf(o.Seat), 16, NameColour, HudAlign.Center);
            }
        }
    }
}
