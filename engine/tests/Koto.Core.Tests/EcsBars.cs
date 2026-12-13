using Koto.Core;
using Koto.Core.Ecs;
using Koto.Math;

namespace Koto.Core.Tests;

/// <summary>Bars for the entity store: handles go stale, slots are reused lowest first, queries keep slot order.</summary>
public class EcsBars
{
    private readonly record struct Speed(double Value);

    [Fact]
    public void HandlesGoStaleWhenTheSlotIsReused()
    {
        var w = new World();
        Entity a = w.Create();
        Assert.True(w.Destroy(a));
        Entity b = w.Create();
        Assert.Equal(a.Index, b.Index);
        Assert.NotEqual(a.Generation, b.Generation);
        Assert.False(w.IsAlive(a));
        Assert.False(w.Destroy(a));
        Assert.Throws<InvalidOperationException>(() => w.Set(a, new Speed(1)));
        Assert.Equal(1, w.Count);
    }

    [Fact]
    public void ComponentsAddReplaceAndRemove()
    {
        var w = new World();
        Entity e = w.Create();
        w.Set(e, new Speed(2));
        w.Get<Speed>(e) = new Speed(3);
        Assert.Equal(3, w.Get<Speed>(e).Value);
        Assert.True(w.Has<Speed>(e));
        Assert.True(w.Remove<Speed>(e));
        Assert.False(w.Has<Speed>(e));
        w.Set(e, new Speed(4));
        w.Destroy(e);
        Assert.Equal(0, w.Store<Speed>().Count);
    }

    [Fact]
    public void QueriesVisitInSlotOrderWhateverTheAddOrder()
    {
        var w = new World();
        Entity[] es = [.. Enumerable.Range(0, 6).Select(_ => w.Create())];
        foreach (int i in (int[])[4, 1, 5, 0, 3])
        {
            w.Set(es[i], new Speed(i));
            w.Set(es[i], Transform.Identity);
        }

        w.Remove<Transform>(es[3]);
        var seen = new List<int>();
        w.Query((Entity e, ref Speed s, ref Transform t) =>
        {
            seen.Add(e.Index);
            t = t with { Position = new Vec3d(s.Value, 0, 0) };
        });
        Assert.Equal([0, 1, 4, 5], seen);
        Assert.Equal(5, w.Get<Transform>(es[5]).Position.X);
    }

    [Fact]
    public void SameOperationsSameState()
    {
        Assert.Equal(Run(), Run());

        static string Run()
        {
            var w = new World();
            uint s = 7;
            var live = new List<Entity>();
            for (int i = 0; i < 2000; i++)
            {
                double r = Koto.Sim.Mulberry32.Next(ref s);
                if (r < 0.6 || live.Count == 0)
                {
                    Entity e = w.Create();
                    live.Add(e);
                    w.Set(e, new Speed(r));
                }
                else
                {
                    int k = (int)(r * 1000) % live.Count;
                    w.Destroy(live[k]);
                    live.RemoveAt(k);
                }
            }

            var h = new Koto.Sim.StateHasher();
            w.Query((Entity e, ref Speed sp) =>
            {
                h.Add(e.Index);
                h.Add(e.Generation);
                h.Add(sp.Value);
            });
            return h.Hex;
        }
    }
}
