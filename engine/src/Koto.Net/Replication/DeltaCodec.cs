using Koto.Net.Wire;

namespace Koto.Net.Replication;

/// <summary>
/// Writes one entity's state against a baseline: a bit mask of the fields that changed, then each changed field as
/// a zigzag varint of its difference. Against an empty baseline every field is written in full. An entity at rest
/// costs its id and one byte.
/// </summary>
public static class DeltaCodec
{
    private const int Fields = 10;

    /// <summary>Write <paramref name="s"/> against <paramref name="baseline"/> (or in full when it is null).</summary>
    /// <param name="w">Where to write.</param>
    /// <param name="s">The state.</param>
    /// <param name="baseline">What the reader already has.</param>
    public static void Write(ByteWriter w, in EntityState s, in EntityState? baseline)
    {
        var b = baseline ?? default;
        Span<long> now = [s.Kind, s.X, s.Y, s.Z, (long)s.Rot, s.Vx, s.Vy, s.Vz, s.A, s.B];
        Span<long> was = [b.Kind, b.X, b.Y, b.Z, (long)b.Rot, b.Vx, b.Vy, b.Vz, b.A, b.B];
        int mask = 0;
        for (int i = 0; i < Fields; i++)
        {
            if (now[i] != was[i] || (baseline is null && i == 0))
            {
                mask |= 1 << i;
            }
        }

        w.VarU((ulong)mask);
        for (int i = 0; i < Fields; i++)
        {
            if ((mask & (1 << i)) == 0)
            {
                continue;
            }

            if (i == 4)
            {
                // Rotation bits don't subtract meaningfully; send them whole (47 bits, at most 7 bytes as a varint).
                w.VarU((ulong)now[i]);
            }
            else
            {
                w.VarS(now[i] - was[i]);
            }
        }
    }

    /// <summary>Read what <see cref="Write"/> wrote.</summary>
    /// <param name="r">The reader.</param>
    /// <param name="id">The entity's id (written by the caller).</param>
    /// <param name="baseline">The baseline the writer used.</param>
    public static EntityState Read(ref ByteReader r, uint id, in EntityState? baseline)
    {
        var b = baseline ?? default;
        int mask = r.VarCount((1 << Fields) - 1);
        Span<long> v = [b.Kind, b.X, b.Y, b.Z, (long)b.Rot, b.Vx, b.Vy, b.Vz, b.A, b.B];
        for (int i = 0; i < Fields; i++)
        {
            if ((mask & (1 << i)) == 0)
            {
                continue;
            }

            v[i] = i == 4 ? (long)r.VarU() : unchecked(v[i] + r.VarS());
        }

        return new EntityState(id, unchecked((ushort)v[0]), unchecked((int)v[1]), unchecked((int)v[2]), unchecked((int)v[3]),
            unchecked((ulong)v[4]), unchecked((int)v[5]), unchecked((int)v[6]), unchecked((int)v[7]), unchecked((int)v[8]), unchecked((int)v[9]));
    }
}
