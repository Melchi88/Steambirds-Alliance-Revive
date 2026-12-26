using Lidgren.Network;

// Live player counts on the portals the server makes (ClientReceivePortalUpdate 35053).
//
// A portal entity carries the host it leads to (RegisteredHost: name, players, capacity) and the client writes "(players/capacity)" under
// its name; WorldObjects.SendPortal writes it with 0 players when the portal is made. The original server sent ClientReceivePortalUpdate
// when the number changed: the client sets the count on the portal (a null host keeps the host it has) and, when the count reaches the
// capacity, closes the doors of the carrier (a full portal cannot be entered), so the numbers matter.
//
// What counts: a dungeon portal shows the players in the running instance of that dungeon type (there is one instance per type, with the
// capacity `maxPlayers` of dungeons.json) and the portal of the open world the players in the world. Each role of the server runs its
// own loop on its own thread, so the counts are published by the loop that owns them (PublishDungeons, PublishWorld) and read by the loop
// that owns the portal (Update): nothing here locks a game structure.
public static class PortalCounts
{
    public const ushort MsgClientReceivePortalUpdate = 35053;

    private sealed class Entry
    {
        public NetServer Server = null!;
        public NetConnection Connection = null!;
        public int ShortId;
        public bool World;
        public string Type = "";
        public int Last;
        public double Expires;
    }

    private static readonly object gate = new object();
    private static readonly List<Entry> entries = new List<Entry>();
    private static volatile Dictionary<string, int> dungeonCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private static volatile int worldCount;

    // A portal was sent to `connection`: its count follows from now on (the portal starts at 0 players). `expires` is the server time a
    // timed portal leaves (0 = it stays), so the entry goes with it.
    public static void Track(NetServer server, NetConnection connection, int shortId, bool world, string dungeonType, double expires = 0)
    {
        lock (gate)
        {
            entries.RemoveAll(e => e.ShortId == shortId && ReferenceEquals(e.Connection, connection));
            entries.Add(new Entry { Server = server, Connection = connection, ShortId = shortId, World = world, Type = dungeonType, Expires = expires });
        }
    }

    // The short id of the carrier of this dungeon type that was sent to this connection (0 = none): the quest pointer of the Rebel City
    // aims at it (Quests\NexusQuestPointer.cs). The newest one counts if the city sent the carriers twice.
    public static int DungeonPortalOf(NetConnection connection, string dungeonType)
    {
        lock (gate)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                if (!e.World && ReferenceEquals(e.Connection, connection) && string.Equals(e.Type, dungeonType, StringComparison.OrdinalIgnoreCase)) return e.ShortId;
            }
        }
        return 0;
    }

    public static void PublishDungeons(Dictionary<string, int> counts) => dungeonCounts = counts;

    public static void PublishWorld(int players) => worldCount = players;

    // Sends the portals of this server the count they do not have yet. Called in every turn of the role's loop: it only reads what was
    // published and sends when a number changed.
    public static void Update(NetServer server, double now)
    {
        List<(NetConnection Connection, int ShortId, int Count)>? send = null;
        lock (gate)
        {
            if (entries.Count == 0) return;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                bool gone = e.Connection.Status == NetConnectionStatus.Disconnected || e.Connection.Status == NetConnectionStatus.Disconnecting;
                if (gone || (e.Expires > 0 && now > e.Expires + 5))
                {
                    entries.RemoveAt(i);
                    continue;
                }
                if (!ReferenceEquals(e.Server, server)) continue;
                int count = e.World ? worldCount : dungeonCounts.TryGetValue(e.Type, out int n) ? n : 0;
                if (count == e.Last) continue;
                e.Last = count;
                (send ??= new List<(NetConnection, int, int)>()).Add((e.Connection, e.ShortId, count));
            }
        }
        if (send == null) return;
        foreach ((NetConnection connection, int shortId, int count) in send)
        {
            if (connection.Status != NetConnectionStatus.Connected) continue;
            NetOutgoingMessage m = server.CreateMessage();
            m.Write(MsgClientReceivePortalUpdate);
            m.Write(shortId);
            m.Write(count);
            m.Write((byte)0);                    // host: none, the portal keeps the one it was made with
            server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        }
    }
}
