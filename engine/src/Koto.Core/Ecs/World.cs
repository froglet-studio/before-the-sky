namespace Koto.Core.Ecs;

/// <summary>
/// The entities and their components. Deterministic: slots are reused lowest first, queries visit entities in
/// ascending slot order, and nothing depends on hashing or time. It holds no window, GPU, editor or I/O.
/// </summary>
public sealed class World
{
    private readonly List<int> generations = [];
    private readonly SortedSet<int> free = [];
    private readonly Dictionary<Type, ComponentStore> stores = [];
    private readonly List<ComponentStore> storeList = [];
    private int alive;

    /// <summary>How many entities are alive.</summary>
    public int Count => alive;

    /// <summary>Every component store, in the order their types were first used.</summary>
    public IReadOnlyList<ComponentStore> Stores => storeList;

    /// <summary>Make an entity: the lowest free slot, or a new one.</summary>
    public Entity Create()
    {
        int index;
        if (free.Count > 0)
        {
            index = free.Min;
            free.Remove(index);
        }
        else
        {
            index = generations.Count;
            generations.Add(0);
        }

        int gen = -generations[index] + 1; // a dead slot holds minus its last generation
        generations[index] = gen;
        alive++;
        return new Entity(index, gen);
    }

    /// <summary>Whether the handle names a live entity.</summary>
    /// <param name="e">The handle.</param>
    public bool IsAlive(Entity e) => e.Generation > 0 && e.Index < generations.Count && generations[e.Index] == e.Generation;

    /// <summary>Destroy an entity and drop its components. A stale handle does nothing.</summary>
    /// <param name="e">The entity.</param>
    public bool Destroy(Entity e)
    {
        if (!IsAlive(e))
        {
            return false;
        }

        foreach (ComponentStore s in storeList)
        {
            s.Remove(e.Index);
        }

        generations[e.Index] = -e.Generation;
        free.Add(e.Index);
        alive--;
        return true;
    }

    /// <summary>The live entity in a slot, or <see cref="Entity.None"/>.</summary>
    /// <param name="index">The slot.</param>
    public Entity At(int index) => index < generations.Count && generations[index] > 0 ? new Entity(index, generations[index]) : Entity.None;

    /// <summary>Every live entity, ascending by slot.</summary>
    public IEnumerable<Entity> Entities()
    {
        for (int i = 0; i < generations.Count; i++)
        {
            if (generations[i] > 0)
            {
                yield return new Entity(i, generations[i]);
            }
        }
    }

    /// <summary>The store for a component type, made on first use.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    public ComponentStore<T> Store<T>()
    {
        if (stores.TryGetValue(typeof(T), out ComponentStore? s))
        {
            return (ComponentStore<T>)s;
        }

        var made = new ComponentStore<T>();
        stores[typeof(T)] = made;
        storeList.Add(made);
        return made;
    }

    /// <summary>The store for a component type given at run time (for loading and tools), made on first use.</summary>
    /// <param name="type">The component type.</param>
    public ComponentStore Store(Type type)
    {
        if (stores.TryGetValue(type, out ComponentStore? s))
        {
            return s;
        }

        var made = (ComponentStore)Activator.CreateInstance(typeof(ComponentStore<>).MakeGenericType(type))!;
        stores[type] = made;
        storeList.Add(made);
        return made;
    }

    /// <summary>Add or replace a component.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="e">A live entity.</param>
    /// <param name="value">The component.</param>
    public void Set<T>(Entity e, T value)
    {
        Check(e);
        Store<T>().Set(e.Index, value);
    }

    /// <summary>A component, by reference.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="e">A live entity that has one.</param>
    public ref T Get<T>(Entity e)
    {
        Check(e);
        return ref Store<T>().Get(e.Index);
    }

    /// <summary>Whether a live entity has a component.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="e">The entity.</param>
    public bool Has<T>(Entity e) => IsAlive(e) && Store<T>().Has(e.Index);

    /// <summary>Drop a component.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="e">The entity.</param>
    public bool Remove<T>(Entity e) => IsAlive(e) && Store<T>().Remove(e.Index);

    /// <summary>Visit every entity with a component, ascending by slot.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="visit">Called with the entity and its component by reference.</param>
    public void Query<T>(QueryAction<T> visit)
    {
        ComponentStore<T> s = Store<T>();
        ReadOnlySpan<int> slots = s.Slots;
        Span<T> values = s.Values;
        for (int i = 0; i < slots.Length; i++)
        {
            visit(At(slots[i]), ref values[i]);
        }
    }

    /// <summary>Visit every entity with both components, ascending by slot.</summary>
    /// <typeparam name="T1">The first component type.</typeparam>
    /// <typeparam name="T2">The second component type.</typeparam>
    /// <param name="visit">Called with the entity and both components by reference.</param>
    public void Query<T1, T2>(QueryAction<T1, T2> visit)
    {
        ComponentStore<T1> a = Store<T1>();
        ComponentStore<T2> b = Store<T2>();
        ReadOnlySpan<int> slots = a.Slots;
        Span<T1> values = a.Values;
        for (int i = 0; i < slots.Length; i++)
        {
            if (b.Has(slots[i]))
            {
                visit(At(slots[i]), ref values[i], ref b.Get(slots[i]));
            }
        }
    }

    /// <summary>
    /// Drop a component type's store and every value in it. The hot reload uses this to let go of component types
    /// defined in game scripts, so their assembly can unload.
    /// </summary>
    /// <param name="type">The component type.</param>
    /// <returns>Whether there was a store.</returns>
    public bool DropStore(Type type)
    {
        if (!stores.Remove(type, out ComponentStore? s))
        {
            return false;
        }

        storeList.Remove(s);
        return true;
    }

    private void Check(Entity e)
    {
        if (!IsAlive(e))
        {
            throw new InvalidOperationException($"entity {e} is not alive");
        }
    }
}

/// <summary>A query's visitor for one component.</summary>
/// <typeparam name="T">The component type.</typeparam>
/// <param name="e">The entity.</param>
/// <param name="c">Its component.</param>
public delegate void QueryAction<T>(Entity e, ref T c);

/// <summary>A query's visitor for two components.</summary>
/// <typeparam name="T1">The first component type.</typeparam>
/// <typeparam name="T2">The second component type.</typeparam>
/// <param name="e">The entity.</param>
/// <param name="a">Its first component.</param>
/// <param name="b">Its second component.</param>
public delegate void QueryAction<T1, T2>(Entity e, ref T1 a, ref T2 b);
