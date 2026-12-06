using Lidgren.Network;

// GunFire (62326) and GunFireBatch (62327): the shots the server tells the clients about.
//
// The original server did not send a shot the moment it happened. EntityHandler queued the GunFireSpec of every unit for each
// player who could see it (QueueGunFireSpec) and SendAllBatchedGunFires sent one GunFireBatch per player at the end of the tick.
// The client reads a batch as a list of GunFire calls (EntityHandler.GunFireBatch), so a batch and the same shots one by one do the
// same thing on screen; the batch is only cheaper on the wire when many enemies fire together.
//
// Here the shots of the enemies (Enemies.Messages.cs SendShot) and the relay of the other players' shots (PlayerRelay.PlaneShot)
// are queued per receiving connection and the server loop (Program.Udp.cs) sends them once per turn, a few milliseconds later:
//  - one shot in the queue goes out as a plain GunFire, as before;
//  - two or more go out as one GunFireBatch (at most MaxPerMessage per message), in the order they were queued.
// Anything that tells the client a bullet is dead (ClientKillBullet) must not overtake the shot that made it: FlushFor sends what
// is waiting for that connection first.
//
// The list in the message is a ListDeltaCopperSerializer<GunFireSpec>: count + 1, the first spec in full (GunFireSpecSerializer.Write)
// and every other one as the difference to the one before it (WriteDelta). The writer keeps the values the client will have
// decoded (rounded to the scale of each field), so the differences do not drift over a long batch.
public static class GunFireBatcher
{
    private const ushort MsgGunFire = 62326;
    private const ushort MsgGunFireBatch = 62327;

    // Specs in one message. A batch of enemies firing together is far below this.
    public const int MaxPerMessage = 64;

    // One shot, in the fields of the client's GunFireSpec.
    public struct Spec
    {
        public byte Seed;              // jitterSeed, 0..31
        public bool IsPlayer;          // a player's gun: MountId; any other unit: MountIndex
        public int OwnerId;            // shortId of the unit that fires, as the receiver knows it
        public float Time;             // when the shot happened, on the receiver's server clock
        public float X;
        public float Y;
        public float Rotation;         // of the unit
        public uint MountId;
        public byte MountIndex;
        public float MountRotation;
        public int Counter;            // idCounter: first bullet id of the shot
        public byte Multiple;
        public int Target;             // homing target, 0 = none
    }

    private static readonly object gate = new object();
    private static readonly Dictionary<NetConnection, List<Spec>> queued = new Dictionary<NetConnection, List<Spec>>();

    // Puts a shot in the queue of this connection.
    public static void Queue(NetConnection target, in Spec spec)
    {
        lock (gate)
        {
            if (!queued.TryGetValue(target, out List<Spec>? list))
            {
                list = new List<Spec>(8);
                queued[target] = list;
            }
            list.Add(spec);
        }
    }

    // Sends the queues of the connections of this server. Called once per turn of the server loop.
    public static void Flush(NetServer server)
    {
        List<(NetConnection Connection, List<Spec> Specs)>? due = null;
        lock (gate)
        {
            if (queued.Count == 0) return;
            foreach (KeyValuePair<NetConnection, List<Spec>> pair in queued)
            {
                if (!ReferenceEquals(pair.Key.Peer, server)) continue;
                due ??= new List<(NetConnection, List<Spec>)>();
                due.Add((pair.Key, pair.Value));
            }
            if (due == null) return;
            foreach ((NetConnection connection, _) in due) queued.Remove(connection);
        }
        foreach ((NetConnection connection, List<Spec> specs) in due) Send(connection, specs);
    }

    // Sends what is waiting for this connection now (before a message that must come after those shots).
    public static void FlushFor(NetConnection connection)
    {
        List<Spec>? specs;
        lock (gate)
        {
            if (!queued.Remove(connection, out specs)) return;
        }
        Send(connection, specs);
    }

    // A connection that closed: its waiting shots are dropped.
    public static void Forget(NetConnection connection)
    {
        lock (gate) queued.Remove(connection);
    }

    private static void Send(NetConnection connection, List<Spec> specs)
    {
        if (specs.Count == 0 || connection.Status != NetConnectionStatus.Connected) return;
        for (int start = 0; start < specs.Count; start += MaxPerMessage)
        {
            int count = Math.Min(MaxPerMessage, specs.Count - start);
            NetOutgoingMessage m = connection.Peer.CreateMessage();
            if (count == 1)
            {
                m.Write(MsgGunFire);
                Spec only = specs[start];
                WriteFull(m, in only);
            }
            else
            {
                m.Write(MsgGunFireBatch);
                WriteBatch(m, specs, start, count);
            }
            connection.SendMessage(m, NetDeliveryMethod.ReliableOrdered, 0);
        }
    }

    // ------------------------------------------------------------------ the list of the message

    // What the client has decoded of the spec before: the next one is written as the difference to this.
    private struct Seen
    {
        public int OwnerId;
        public float Time;
        public float X;
        public float Y;
        public float Rotation;
        public float MountRotation;
        public int Counter;
    }

    // ListDeltaCopperSerializer.Write: count + 1 (0 would be a null list), the first spec in full, the others as differences.
    // Public so a test can read the bytes back with the client's own reading order.
    public static void WriteBatch(NetBuffer m, IReadOnlyList<Spec> specs, int start, int count)
    {
        m.WriteVariableInt32(count + 1);
        Seen prev = default;
        for (int i = 0; i < count; i++)
        {
            Spec s = specs[start + i];
            if (i == 0)
            {
                WriteFull(m, in s);
                prev = new Seen
                {
                    OwnerId = s.OwnerId,
                    Time = s.Time,
                    X = Round(s.X, 64f),
                    Y = Round(s.Y, 64f),
                    Rotation = Round(s.Rotation, 256f),
                    MountRotation = Round(s.MountRotation, 256f),
                    Counter = s.Counter
                };
            }
            else
            {
                prev = WriteDelta(m, in prev, in s);
            }
        }
    }

    // GunFireSpecSerializer.Write: the whole spec.
    private static void WriteFull(NetBuffer m, in Spec s)
    {
        m.Write(Flags(in s));
        m.WriteVariableInt32(s.OwnerId);
        m.Write(s.Time);
        WriteScaled(m, s.X, 64f);
        WriteScaled(m, s.Y, 64f);
        WriteScaled(m, s.Rotation, 256f);
        if (s.IsPlayer) m.WriteVariableUInt32(s.MountId);
        else m.Write(s.MountIndex);
        WriteScaled(m, s.MountRotation, 256f);
        m.WriteVariableInt32(s.Counter);
        m.Write(s.Multiple);
        if (s.Target != 0) m.WriteVariableInt32(s.Target);
    }

    // GunFireSpecSerializer.WriteDelta: the spec as the difference to the one the client decoded before it. Returns what the
    // client decodes now.
    private static Seen WriteDelta(NetBuffer m, in Seen prev, in Spec s)
    {
        m.Write(Flags(in s));
        m.WriteVariableInt32(s.OwnerId - prev.OwnerId);
        float time = DeltaScaled(m, s.Time, prev.Time, 2048f);
        float x = DeltaScaled(m, s.X, prev.X, 128f);
        float y = DeltaScaled(m, s.Y, prev.Y, 128f);
        float rotation = DeltaScaled(m, s.Rotation, prev.Rotation, 512f);
        if (s.IsPlayer) m.WriteVariableUInt32(s.MountId);
        else m.Write(s.MountIndex);
        float mountRotation = DeltaScaled(m, s.MountRotation, prev.MountRotation, 512f);
        m.WriteVariableInt32(s.Counter - prev.Counter);
        m.Write(s.Multiple);
        if (s.Target != 0) m.WriteVariableInt32(s.Target);
        return new Seen
        {
            OwnerId = s.OwnerId,
            Time = time,
            X = x,
            Y = y,
            Rotation = rotation,
            MountRotation = mountRotation,
            Counter = s.Counter
        };
    }

    // Bit 0x20 is "has a fire state" (never sent here), 0x40 a target, 0x80 a player's gun.
    private static byte Flags(in Spec s)
    {
        return (byte)((s.Seed & 0x1F) | (s.Target != 0 ? 64 : 0) | (s.IsPlayer ? 128 : 0));
    }

    // Writes floor((value - previous) * scale) and returns the value the reader rebuilds: previous + that / scale.
    private static float DeltaScaled(NetBuffer m, float value, float previous, float scale)
    {
        int steps = (int)Math.Floor((double)(value - previous) * scale);
        m.WriteVariableInt32(steps);
        return (float)steps / scale + previous;
    }

    // The client's ScaledHelper.WriteScaled: the integer is floor(value * scale).
    private static void WriteScaled(NetBuffer m, float value, float scale)
    {
        m.WriteVariableInt32((int)Math.Floor((double)value * scale));
    }

    // The value the reader gets back from WriteScaled (ReadScaled: the integer divided by the scale).
    private static float Round(float value, float scale)
    {
        return (float)(int)Math.Floor((double)value * scale) / scale;
    }
}
