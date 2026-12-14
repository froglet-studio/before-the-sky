namespace Koto.Core.Ecs;

/// <summary>Storage for one component type, kept out of the generic type so a world can hold every store in one list.</summary>
public abstract class ComponentStore
{
    /// <summary>How many entities have this component.</summary>
    public abstract int Count { get; }

    /// <summary>The component's type.</summary>
    public abstract Type Type { get; }

    /// <summary>Whether the entity slot has one.</summary>
    /// <param name="index">The entity slot.</param>
    public abstract bool Has(int index);

    /// <summary>Drop the entity slot's component, if it has one.</summary>
    /// <param name="index">The entity slot.</param>
    public abstract bool Remove(int index);

    /// <summary>The component of an entity slot, boxed (for tools and saving; the sim uses the typed store).</summary>
    /// <param name="index">The entity slot.</param>
    public abstract object? GetBoxed(int index);

    /// <summary>Set the component of an entity slot from a boxed value.</summary>
    /// <param name="index">The entity slot.</param>
    /// <param name="value">The value; must be of <see cref="Type"/>.</param>
    public abstract void SetBoxed(int index, object value);
}

/// <summary>
/// A sparse set: components packed in a dense array, found through a sparse slot-to-dense map. Iteration goes in
/// ascending entity slot order, so the same operations always visit entities in the same order (rule 1).
/// </summary>
/// <typeparam name="T">The component type.</typeparam>
public sealed class ComponentStore<T> : ComponentStore
{
    private int[] sparse = [];
    private int[] slots = new int[8];
    private T[] dense = new T[8];
    private int count;
    private bool sorted = true;

    /// <inheritdoc/>
    public override int Count => count;

    /// <inheritdoc/>
    public override Type Type => typeof(T);

    /// <inheritdoc/>
    public override bool Has(int index) => index < sparse.Length && sparse[index] > 0;

    /// <summary>Add or replace the component of an entity slot.</summary>
    /// <param name="index">The entity slot.</param>
    /// <param name="value">The component.</param>
    public void Set(int index, T value)
    {
        if (Has(index))
        {
            dense[sparse[index] - 1] = value;
            return;
        }

        if (index >= sparse.Length)
        {
            Array.Resize(ref sparse, System.Math.Max(index + 1, sparse.Length * 2));
        }

        if (count == dense.Length)
        {
            Array.Resize(ref dense, count * 2);
            Array.Resize(ref slots, count * 2);
        }

        if (count > 0 && slots[count - 1] > index)
        {
            sorted = false;
        }

        dense[count] = value;
        slots[count] = index;
        sparse[index] = ++count;
    }

    /// <summary>The component of an entity slot, by reference so systems can change it in place.</summary>
    /// <param name="index">The entity slot; it must have the component.</param>
    public ref T Get(int index)
    {
        if (!Has(index))
        {
            throw new KeyNotFoundException($"slot {index} has no {typeof(T).Name}");
        }

        return ref dense[sparse[index] - 1];
    }

    /// <inheritdoc/>
    public override bool Remove(int index)
    {
        if (!Has(index))
        {
            return false;
        }

        // keep slot order: shift the tail down one (stores are small next to the cost of an unordered sim)
        int at = sparse[index] - 1;
        for (int i = at + 1; i < count; i++)
        {
            dense[i - 1] = dense[i];
            slots[i - 1] = slots[i];
            sparse[slots[i - 1]] = i;
        }

        count--;
        dense[count] = default!;
        sparse[index] = 0;
        return true;
    }

    /// <summary>The entity slots that have the component, ascending.</summary>
    public ReadOnlySpan<int> Slots
    {
        get
        {
            Sort();
            return slots.AsSpan(0, count);
        }
    }

    /// <summary>The components, in the order of <see cref="Slots"/>.</summary>
    public Span<T> Values
    {
        get
        {
            Sort();
            return dense.AsSpan(0, count);
        }
    }

    /// <inheritdoc/>
    public override object? GetBoxed(int index) => Has(index) ? Get(index) : null;

    /// <inheritdoc/>
    public override void SetBoxed(int index, object value) => Set(index, (T)value);

    private void Sort()
    {
        if (sorted)
        {
            return;
        }

        Array.Sort(slots, dense, 0, count);
        for (int i = 0; i < count; i++)
        {
            sparse[slots[i]] = i + 1;
        }

        sorted = true;
    }
}
