using Koto.Net.Wire;

namespace Koto.Net.Transport;

/// <summary>
/// One peer's connection state, on top of bare datagrams: packet sequence numbers, acks (the latest sequence seen
/// plus 32 bits for the ones before it, sent in every packet), a round-trip estimate, and an ordered reliable
/// message stream that fragments big messages and resends each piece until a packet carrying it is acked.
/// Unreliable data (inputs, snapshots) rides in the same packets and is never resent: a lost snapshot is
/// replaced by the next one, so loss never stalls anything behind it.
/// </summary>
public sealed class Connection
{
    /// <summary>The largest piece of a reliable message in one record.</summary>
    public const int FragmentBytes = 900;

    /// <summary>The largest reliable message (after reassembly) a peer accepts: 4 MB.</summary>
    public const int MaxReliableMessage = 4 << 20;

    private const int Window = 1024;

    private readonly SentPacket[] _sent = new SentPacket[Window];
    private readonly List<Pending> _outbox = [];
    private readonly Dictionary<ushort, (bool More, byte[] Data)> _early = [];
    private readonly List<byte> _assembling = [];
    private readonly List<ushort> _acked = [];
    private readonly Queue<byte[]> _delivered = new();
    private ushort _nextSeq;
    private ushort _remoteLatest;
    private uint _remoteBits;
    private bool _anyReceived;
    private ushort _nextReliableId;
    private ushort _expectReliable;

    /// <summary>Smoothed round trip, seconds (0 until the first ack).</summary>
    public double RoundTrip { get; private set; }

    /// <summary>When the last packet from the peer arrived, in the caller's clock.</summary>
    public double LastHeard { get; private set; }

    /// <summary>Bytes of reliable data waiting to be sent or acked.</summary>
    public int ReliableBacklog { get; private set; }

    /// <summary>Packets sent so far.</summary>
    public long PacketsSent { get; private set; }

    /// <summary>Packets the peer confirmed.</summary>
    public long PacketsAcked { get; private set; }

    /// <summary>Count the peer as heard from now (when the connection is made, before any data).</summary>
    /// <param name="now">The caller's clock, seconds.</param>
    public void Touch(double now) => LastHeard = now;

    /// <summary>Queue a reliable message: delivered once, in order, however many packets are lost.</summary>
    /// <param name="message">The message (any size up to <see cref="MaxReliableMessage"/>).</param>
    public void QueueReliable(ReadOnlySpan<byte> message)
    {
        int off = 0;
        do
        {
            int n = System.Math.Min(FragmentBytes, message.Length - off);
            bool more = off + n < message.Length;
            _outbox.Add(new Pending(_nextReliableId++, more, message.Slice(off, n).ToArray()));
            ReliableBacklog += n;
            off += n;
        }
        while (off < message.Length);
    }

    /// <summary>Write one packet: header, acks, reliable pieces that are due, then the unreliable payload.</summary>
    /// <param name="w">Where to write; the caller has already written the packet's type header.</param>
    /// <param name="unreliable">This packet's unreliable payload, possibly empty.</param>
    /// <param name="now">The caller's clock, seconds.</param>
    /// <param name="maxReliableBytes">At most this many bytes of reliable data in this packet.</param>
    /// <returns>The packet's sequence number.</returns>
    public ushort WritePacket(ByteWriter w, ReadOnlySpan<byte> unreliable, double now, int maxReliableBytes)
    {
        ushort seq = _nextSeq++;
        w.U16(seq);
        w.U8(_anyReceived ? (byte)1 : (byte)0);
        w.U16(_remoteLatest);
        w.U32(_anyReceived ? _remoteBits : 0);

        double resend = System.Math.Max(0.05, RoundTrip * 1.5);
        var carried = new List<ushort>();
        int used = 0;
        foreach (var p in _outbox)
        {
            if (p.LastSent >= 0 && now - p.LastSent < resend)
            {
                continue;
            }

            if (used + p.Data.Length > maxReliableBytes && carried.Count > 0)
            {
                break;
            }

            if (p.Data.Length > maxReliableBytes)
            {
                break;
            }

            carried.Add(p.Id);
            used += p.Data.Length;
        }

        w.VarU((ulong)carried.Count);
        foreach (ushort id in carried)
        {
            var p = _outbox.Find(q => q.Id == id)!;
            p.LastSent = now;
            w.U16(p.Id);
            w.U8(p.More ? (byte)1 : (byte)0);
            w.Blob(p.Data);
        }

        w.Bytes(unreliable);
        _sent[seq % Window] = new SentPacket(seq, now, [.. carried], true);
        PacketsSent++;
        return seq;
    }

    /// <summary>Read a packet the peer sent (after its type header).</summary>
    /// <param name="r">The reader, positioned after the type header.</param>
    /// <param name="now">The caller's clock, seconds.</param>
    /// <param name="unreliable">The packet's unreliable payload.</param>
    /// <param name="seq">The packet's sequence number.</param>
    /// <returns>False for a duplicate or a packet too old to place.</returns>
    public bool ReadPacket(ref ByteReader r, double now, out ReadOnlySpan<byte> unreliable, out ushort seq)
    {
        seq = r.U16();
        bool hasAck = r.U8() != 0;
        ushort ack = r.U16();
        uint ackBits = r.U32();
        int count = r.VarCount(64);
        var records = new (ushort Id, bool More, byte[] Data)[count];
        for (int i = 0; i < count; i++)
        {
            ushort id = r.U16();
            byte flags = r.U8();
            records[i] = (id, (flags & 1) != 0, r.Blob(FragmentBytes).ToArray());
        }

        unreliable = r.Rest();

        if (!Record(seq))
        {
            unreliable = default;
            return false;
        }

        LastHeard = now;
        if (hasAck)
        {
            Acknowledge(ack, now);
            for (int b = 0; b < 32; b++)
            {
                if ((ackBits & (1u << b)) != 0)
                {
                    Acknowledge((ushort)(ack - 1 - b), now);
                }
            }
        }

        foreach (var rec in records)
        {
            Receive(rec.Id, rec.More, rec.Data);
        }

        return true;
    }

    /// <summary>Take the sequence numbers of our packets the peer has confirmed since the last call.</summary>
    /// <param name="into">Gets them, oldest first.</param>
    public void DrainAcked(List<ushort> into)
    {
        into.AddRange(_acked);
        _acked.Clear();
    }

    /// <summary>Take the next complete reliable message, in order.</summary>
    /// <param name="message">The message.</param>
    public bool TryTakeReliable(out byte[] message) => _delivered.TryDequeue(out message!);

    /// <summary>True if <paramref name="a"/> is newer than <paramref name="b"/>, allowing for wrap-around.</summary>
    /// <param name="a">One sequence number.</param>
    /// <param name="b">The other.</param>
    public static bool Newer(ushort a, ushort b) => a != b && (ushort)(a - b) < 32768;

    private bool Record(ushort seq)
    {
        if (!_anyReceived)
        {
            _anyReceived = true;
            _remoteLatest = seq;
            _remoteBits = 0;
            return true;
        }

        if (Newer(seq, _remoteLatest))
        {
            int shift = (ushort)(seq - _remoteLatest);
            _remoteBits = shift >= 33 ? 0 : shift == 32 ? 1u << 31 : (_remoteBits << shift) | (1u << (shift - 1));
            _remoteLatest = seq;
            return true;
        }

        int back = (ushort)(_remoteLatest - seq);
        if (back == 0 || back > 32)
        {
            return false;
        }

        uint bit = 1u << (back - 1);
        if ((_remoteBits & bit) != 0)
        {
            return false;
        }

        _remoteBits |= bit;
        return true;
    }

    private void Acknowledge(ushort seq, double now)
    {
        ref var p = ref _sent[seq % Window];
        if (!p.Live || p.Seq != seq)
        {
            return;
        }

        p.Live = false;
        PacketsAcked++;
        double sample = now - p.Time;
        RoundTrip = RoundTrip == 0 ? sample : (RoundTrip * 0.9) + (sample * 0.1);
        _acked.Add(seq);
        foreach (ushort id in p.Reliable)
        {
            int i = _outbox.FindIndex(q => q.Id == id);
            if (i >= 0)
            {
                ReliableBacklog -= _outbox[i].Data.Length;
                _outbox.RemoveAt(i);
            }
        }
    }

    private void Receive(ushort id, bool more, byte[] data)
    {
        if (id != _expectReliable)
        {
            // Already delivered (a resend), or early: keep it until the gap fills. Ids far ahead are refused.
            if (Newer(id, _expectReliable) && (ushort)(id - _expectReliable) < 4096)
            {
                _early.TryAdd(id, (more, data));
            }

            return;
        }

        Deliver(more, data);
        while (_early.Remove(_expectReliable, out var next))
        {
            Deliver(next.More, next.Data);
        }
    }

    private void Deliver(bool more, byte[] data)
    {
        _expectReliable++;
        if (_assembling.Count + data.Length > MaxReliableMessage)
        {
            throw new WireException("reliable message too large");
        }

        _assembling.AddRange(data);
        if (!more)
        {
            _delivered.Enqueue([.. _assembling]);
            _assembling.Clear();
        }
    }

    private struct SentPacket(ushort seq, double time, ushort[] reliable, bool live)
    {
        public ushort Seq = seq;
        public double Time = time;
        public ushort[] Reliable = reliable;
        public bool Live = live;
    }

    private sealed class Pending(ushort id, bool more, byte[] data)
    {
        public ushort Id { get; } = id;

        public bool More { get; } = more;

        public byte[] Data { get; } = data;

        public double LastSent { get; set; } = -1;
    }
}
