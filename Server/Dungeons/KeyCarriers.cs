using Lidgren.Network;

// The drop ship of a dungeon key: a carrier that comes up in the Nexus under the player who used the key, waits with its doors
// open while its yellow countdown runs, and leaves. Every player of that Nexus sees it and can fly into it.
//
// The client has the whole show in its Portal entity (prefab 11), in two states that the spawn options choose:
//  - power off (flags 1): the "appear" animation over timeStart..timeFinish, no countdown and nobody can enter;
//  - power on (flags 1 | 2): the doors open, the countdown runs to timeFinish ("--" above 99 s) and at 0 the doors close and the
//    "disappear" animation plays by itself.
// Nothing changes the options of an entity that exists, so the carrier is two entities at the same place: when the first one
// finished its animation the second one takes over and the first one is removed.
//
// Reconstruction: the original server chose the place and the times. The animations' length is the client's; the 60 s are
// dungeons.json "keyCarrierSeconds".
public static class KeyCarriers
{
    private sealed class Carrier
    {
        public int Id;                  // the entity the clients have now (a new one when the doors open)
        public NetServer Server = null!;
        public DungeonCatalog.Entry Entry = null!;
        public float X, Y;
        public double StartsAt, OpensAt, EndsAt, RemoveAt;
        public bool Open;
        public readonly HashSet<NetConnection> Seen = new HashSet<NetConnection>();
    }

    private const double RiseSeconds = 15.5;     // Portal.START_ANIMATION_DURATION: the animation at its normal speed
    private const double LeaveSeconds = 17.0;    // Portal.FINISH_ANIMATION_DURATION is 15.5
    private const double SwapOverlap = 0.1;      // the old entity goes just after the new one came, so there is no gap
    private const double EnterGrace = 1.0;       // a plane that flew in at the last moment (the message takes a while)

    // Distance between the centers of two carriers that do not touch, in world units (1 tile = 12 u).
    private const float ClearOfCarriers = 12f;
    private const float ClearOfMissionTransport = 14f;
    // A plane that is over the carrier when its doors open goes to the dungeon, so it does not come up on another player, nor where
    // players appear or dock while it waits.
    private const float ClearOfOtherPlanes = 12f;
    private const float ClearOfSpawn = 10f;
    private const float ClearOfDocks = 8f;
    private const int MissionTransportPrefab = 30;   // MegaCarrierBuilding
    private const float FarthestFromPlane = 70f;

    private static readonly List<Carrier> carriers = new List<Carrier>();

    // Server clock and log of the last turn of a Nexus server, for the calls that come from a used item.
    private static double lastUpdate;
    private static Action<string, string> logger = (_, _) => { };

    // Is there already a drop ship to this dungeon that a pilot of this Nexus can still enter? One run per dungeon is shared
    // anyway, so a second key would be wasted.
    public static bool HasOne(NetServer server, string dungeonType)
    {
        lock (Game.Lock)
            return carriers.Any(c => c.Server == server && lastUpdate < c.EndsAt && c.Entry.Type.Equals(dungeonType, StringComparison.OrdinalIgnoreCase));
    }

    // The key was spent: the carrier starts to come up. Returns a short text for the log.
    public static string Summon(NetServer server, NetConnection connection, DungeonCatalog.Entry entry)
    {
        lock (Game.Lock)
        {
            double now = lastUpdate;
            FindPlace(server, connection, now, out float x, out float y);
            float stays = DungeonCatalog.KeyCarrierSeconds;
            var carrier = new Carrier
            {
                Id = WorldObjects.NewShortId(),
                Server = server,
                Entry = entry,
                X = x,
                Y = y,
                StartsAt = now,
                OpensAt = now + RiseSeconds,
                EndsAt = now + RiseSeconds + stays,
                RemoveAt = now + RiseSeconds + stays + LeaveSeconds
            };
            carriers.Add(carrier);

            string text = PlayerSessions.NameOf(connection) + " summoned a drop ship to " + entry.Label + ". Once its doors open it waits " +
                stays.ToString("0") + " seconds.";
            foreach (NetConnection member in server.Connections)
            {
                // A player who is still picking a plane gets it with the other carriers (SendTo).
                if (!Game.GetPlane(member.RemoteUniqueIdentifier, out _, out _, out _, out _)) continue;
                Send(carrier, member, now);
                WorldObjects.SendChat(server, member, text);
            }
            string place = "(" + Maps.Num(x) + ", " + Maps.Num(y) + ")";
            logger("DUNGEON", "[nexus] drop ship " + carrier.Id + " to " + entry.Label + " coming up at " + place + ", doors open for " + stays.ToString("0") + " s");
            return "drop ship to " + entry.Label + " at " + place;
        }
    }

    // The drop ships of this Nexus for a player whose first plane just entered it.
    public static void SendTo(NetServer server, NetConnection connection, double now)
    {
        lock (Game.Lock)
        {
            foreach (Carrier c in carriers)
                if (c.Server == server && !c.Seen.Contains(connection)) Send(c, connection, now);
        }
    }

    // ServerSendMeThroughPortal in the Nexus: the dungeon of this drop ship, null when the portal is not one or its doors are closed.
    public static DungeonCatalog.Entry? EntryOf(NetServer server, int shortId, double now)
    {
        lock (Game.Lock)
        {
            Carrier? c = carriers.FirstOrDefault(k => k.Id == shortId && k.Server == server);
            if (c == null || !c.Open || now > c.EndsAt + EnterGrace) return null;
            DungeonCatalog.Entry? entry = DungeonCatalog.Find(c.Entry.Type);
            return entry != null && entry.IsOpen(DateTime.Now, out _) ? entry : null;
        }
    }

    // Every turn of a Nexus server: opens the doors and takes away the carriers that left.
    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        lock (Game.Lock)
        {
            lastUpdate = now;
            logger = log;
            for (int i = carriers.Count - 1; i >= 0; i--)
            {
                Carrier c = carriers[i];
                if (c.Server != server) continue;
                c.Seen.RemoveWhere(member => member.Status != NetConnectionStatus.Connected);

                if (!c.Open && now >= c.OpensAt)
                {
                    int rising = c.Id;
                    c.Id = WorldObjects.NewShortId();
                    c.Open = true;
                    foreach (NetConnection member in c.Seen.ToList())
                    {
                        Send(c, member, now);
                        WorldObjects.SendRemoval(server, member, rising, c.X, c.Y, WorldObjects.ReasonFizzled, now + SwapOverlap);
                    }
                    log("DUNGEON", "[nexus] drop ship to " + c.Entry.Label + " opened its doors (" + rising + " -> " + c.Id + ")");
                }
                else if (now >= c.RemoveAt)
                {
                    foreach (NetConnection member in c.Seen)
                        WorldObjects.SendRemoval(server, member, c.Id, c.X, c.Y, WorldObjects.ReasonFizzled, now);
                    carriers.RemoveAt(i);
                    log("DUNGEON", "[nexus] drop ship to " + c.Entry.Label + " (" + c.Id + ") left");
                }
            }
        }
    }

    private static void Send(Carrier c, NetConnection connection, double now)
    {
        c.Seen.Add(connection);
        if (c.Open)
            WorldObjects.SendTimedDungeonPortal(c.Server, connection, c.Id, c.X, c.Y, 0f, DungeonCatalog.Endpoint, DungeonCatalog.HostId,
                c.Entry.Label, DungeonCatalog.GameVersion, c.Entry.Type, DungeonCatalog.MaxPlayers, now, c.EndsAt);
        else
            WorldObjects.SendRisingDungeonPortal(c.Server, connection, c.Id, c.X, c.Y, 0f, DungeonCatalog.Endpoint, DungeonCatalog.HostId,
                c.Entry.Label, DungeonCatalog.GameVersion, c.Entry.Type, DungeonCatalog.MaxPlayers, now, c.StartsAt, c.OpensAt);
    }

    // ------------------------------------------------------------------ the place

    // Right under the plane of the player who used the key, or the nearest place to it that touches no other carrier (a key's, a
    // dungeon's, the open world's, the Mission Transport) and is clear of the other players, the spawn point and the buildings' docks.
    private static void FindPlace(NetServer server, NetConnection connection, double now, out float x, out float y)
    {
        Maps.Map map = Nexus.Map;
        if (!Game.GetPlane(connection.RemoteUniqueIdentifier, out float px, out float py, out _, out _)) Nexus.SpawnPoint(out px, out py, out _);

        var busy = new List<(float X, float Y, float Clear)>();
        foreach (Maps.Building b in map.Buildings)
        {
            b.Point.World(out float bx, out float by);
            busy.Add((bx, by, b.Prefab == MissionTransportPrefab ? ClearOfMissionTransport : ClearOfDocks));
        }
        if (map.HasSpawn)
        {
            map.Spawn.World(out float sx, out float sy);
            busy.Add((sx, sy, ClearOfSpawn));
        }
        foreach (NetConnection member in server.Connections)
        {
            if (member != connection && Game.GetPlane(member.RemoteUniqueIdentifier, out float mx, out float my, out bool alive, out _) && alive)
                busy.Add((mx, my, ClearOfOtherPlanes));
        }
        foreach ((float ox, float oy) in DungeonCatalog.NexusPortalPlaces()) busy.Add((ox, oy, ClearOfCarriers));
        if (WorldServer.NexusPortalPlace(out float wx, out float wy)) busy.Add((wx, wy, ClearOfCarriers));
        foreach (Carrier c in carriers)
            if (c.Server == server && now < c.RemoveAt) busy.Add((c.X, c.Y, ClearOfCarriers));

        for (float distance = 0f; distance <= FarthestFromPlane; distance += 1f)
        {
            int steps = distance == 0f ? 1 : Math.Max(16, (int)(distance * 1.5f));
            for (int i = 0; i < steps; i++)
            {
                double angle = i * Math.PI * 2.0 / steps;
                float tx = px + (float)Math.Sin(angle) * distance;
                float ty = py + (float)Math.Cos(angle) * distance;
                if (busy.Any(o => (o.X - tx) * (o.X - tx) + (o.Y - ty) * (o.Y - ty) < o.Clear * o.Clear)) continue;
                x = tx;
                y = ty;
                return;
            }
        }
        x = px;
        y = py;
    }
}
