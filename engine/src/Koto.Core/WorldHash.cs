using Koto.Core.Ecs;
using Koto.Sim;

namespace Koto.Core;

/// <summary>A hash of a world's loaded state (ids, names, tree, transforms, data components), for the bars.</summary>
public static class WorldHash
{
    /// <summary>Hash every entity that has an <see cref="EntityInfo"/>, in slot order.</summary>
    /// <param name="w">The world.</param>
    public static string Of(World w)
    {
        var h = new StateHasher();
        foreach (Entity e in w.Entities())
        {
            if (!w.Has<EntityInfo>(e))
            {
                continue;
            }

            EntityInfo info = w.Get<EntityInfo>(e);
            Text(ref h, info.Id.ToString("D"));
            Text(ref h, info.Name);
            h.Add(info.Active);
            Text(ref h, info.Instance.ToString("D"));
            Text(ref h, w.Has<Parent>(e) ? w.Get<EntityInfo>(w.Get<Parent>(e).Value).Id.ToString("D") : "");
            Transform t = w.Has<Transform>(e) ? w.Get<Transform>(e) : Transform.Identity;
            foreach (double v in (double[])[t.Position.X, t.Position.Y, t.Position.Z, t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W, t.Scale.X, t.Scale.Y, t.Scale.Z])
            {
                h.Add(v);
            }

            if (w.Has<DataComponents>(e))
            {
                foreach ((string k, System.Text.Json.Nodes.JsonObject v) in w.Get<DataComponents>(e).Values)
                {
                    Text(ref h, k);
                    Text(ref h, v.ToJsonString());
                }
            }
        }

        return h.Hex;
    }

    private static void Text(ref StateHasher h, string s)
    {
        h.Add(s.Length);
        foreach (char c in s)
        {
            h.Add((long)c);
        }
    }
}
