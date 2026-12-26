using Lidgren.Network;

// Scheduled events: the game's calendar (the "events" config of the configBinary: the weekday events and the bounty weeks) made live.
//
// What is from the game:
//   - The calendar (QuestEvents reads it in UTC) and its texts (Texts/en-US/events: title, description, starting_server_message,
//     ending_server_message). The client reads the same config by itself: its "Upcoming events" list (UGUIUpcomingEventsList, in the
//     options menu and shown once at the Nexus) is built from the config and the clock of the player's PC, so it needs nothing from the server.
//   - ClientReceiveText with the type EventStarted / EventEnded and the event id as the text: the client shows the event's start or
//     end text as lore text near the plane (GameClient.ClientReceiveText -> LoreText.SetupEventStart / SetupEventEnd), for the events
//     whose IsVisibleToClient is not false.
//   - The weekday events promise "double XP" and "superior salvage" in a place each day (Texts/en-US/events).
// What is rebuilt: the server side the original server had. It tells every connected plane when an event starts and ends (and a player
// who comes into the Nexus or the open world while one is on), and a running event multiplies the XP of the kills in its place
// (progression.json "events"; the places are not in any game file, see EventSettings). "Superior salvage" is not rebuilt.
public static class ScheduledEvents
{
    private const double CheckInterval = 5.0;
    // A player who just came in is told about the running events this long after, once the plane is in the air.
    private const double GreetDelay = 12.0;

    public const byte TextEventStarted = 2;   // GameClient.ClientTextType
    public const byte TextEventEnded = 3;

    private sealed class RoleState
    {
        public double NextCheck;
        public bool Started;
        public HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<long, double> FirstSeen = new Dictionary<long, double>();
        public readonly HashSet<long> Greeted = new HashSet<long>();
    }

    private static readonly object gate = new object();
    private static readonly Dictionary<string, RoleState> roles = new Dictionary<string, RoleState>(StringComparer.OrdinalIgnoreCase);
    private static DateTime snapshotAt = DateTime.MinValue;
    private static Dictionary<string, (DateTime Start, DateTime End)> snapshot =
        new Dictionary<string, (DateTime Start, DateTime End)>(StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ the calendar

    // The events running now (UTC) with the window that contains now. Cached for two seconds: every server asks.
    public static Dictionary<string, (DateTime Start, DateTime End)> Running()
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - snapshotAt).TotalSeconds < 2.0) return snapshot;
            var built = new Dictionary<string, (DateTime Start, DateTime End)>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in QuestEvents.Ids())
            {
                (DateTime Start, DateTime End)? window = QuestEvents.ActiveAt(id, now);
                if (window.HasValue) built[id] = window.Value;
            }
            snapshot = built;
            snapshotAt = now;
            return snapshot;
        }
    }

    // The client shows an event only when its config does not say IsVisibleToClient: false (the game's test_event does).
    public static bool IsVisible(string eventId) => ConfigBinary.Get("events")[eventId]["IsVisibleToClient"].AsBool(true);

    public static string Title(string eventId) => ConfigBinary.Get("Texts/en-US/events")[eventId]["title"].AsString("");

    // The text the client shows when the event starts or ends. Empty (the bounty weeks have none): nothing is announced.
    private static string Announcement(string eventId, bool start) =>
        ConfigBinary.Get("Texts/en-US/events")[eventId][start ? "starting_server_message" : "ending_server_message"].AsString("");

    private static bool Announced(string eventId, bool start) => IsVisible(eventId) && Announcement(eventId, start).Length > 0;

    // ------------------------------------------------------------------ announcements

    // Called by the loop of each UDP server (Program.Udp.cs): tells the planes of that server when an event starts or ends.
    public static void Update(NetServer server, string role, double now, Action<string, string> log)
    {
        EventSettings settings = ProgressionSettingsFile.Current.Events;
        if (!settings.Enabled || !settings.Announce || !ConfigBinary.Loaded) return;
        lock (gate)
        {
            if (!roles.TryGetValue(role, out RoleState? state))
            {
                state = new RoleState();
                roles[role] = state;
            }
            if (now < state.NextCheck) return;
            state.NextCheck = now + CheckInterval;

            Dictionary<string, (DateTime Start, DateTime End)> running = Running();
            List<NetConnection> connected = server.Connections.Where(c => c.Status == NetConnectionStatus.Connected).ToList();

            // The first look only records what is already on: players are told about those when they come in.
            // Every server (role) has its own loop, so only the Nexus one writes the log.
            bool logs = role.Equals("nexus", StringComparison.OrdinalIgnoreCase);
            if (state.Started)
            {
                foreach (string id in running.Keys)
                {
                    if (state.Seen.Contains(id)) continue;
                    if (logs) log("EVENTS", id + " started (until " + running[id].End.ToString("yyyy-MM-dd HH:mm") + " UTC)");
                    if (Announced(id, true)) SendText(server, connected, id, TextEventStarted);
                }
                foreach (string id in state.Seen)
                {
                    if (running.ContainsKey(id)) continue;
                    if (logs) log("EVENTS", id + " ended");
                    if (Announced(id, false)) SendText(server, connected, id, TextEventEnded);
                }
            }
            else if (logs)
            {
                log("EVENTS", "running now (UTC): " + (running.Count == 0 ? "none" : string.Join(", ", running.Keys.OrderBy(k => k, StringComparer.Ordinal))));
            }
            state.Started = true;
            state.Seen = new HashSet<string>(running.Keys, StringComparer.OrdinalIgnoreCase);

            // A player who comes into the Nexus or the open world during an event is told it is on (once per connection).
            bool greets = role.Equals("nexus", StringComparison.OrdinalIgnoreCase) || role.Equals(WorldServer.Role, StringComparison.OrdinalIgnoreCase);
            var present = new HashSet<long>(connected.Select(c => c.RemoteUniqueIdentifier));
            foreach (long gone in state.FirstSeen.Keys.Where(k => !present.Contains(k)).ToList())
            {
                state.FirstSeen.Remove(gone);
                state.Greeted.Remove(gone);
            }
            if (!greets) return;
            foreach (NetConnection connection in connected)
            {
                long peer = connection.RemoteUniqueIdentifier;
                if (state.Greeted.Contains(peer)) continue;
                if (!state.FirstSeen.TryGetValue(peer, out double since))
                {
                    state.FirstSeen[peer] = now;
                    continue;
                }
                if (now - since < GreetDelay) continue;
                state.Greeted.Add(peer);
                foreach (string id in running.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    if (Announced(id, true)) SendText(server, new List<NetConnection> { connection }, id, TextEventStarted);
            }
        }
    }

    // ClientReceiveText(text = the event id, type): the client looks the id up in its own calendar and texts.
    private static void SendText(NetServer server, List<NetConnection> connections, string eventId, byte type)
    {
        foreach (NetConnection connection in connections)
        {
            NetOutgoingMessage m = server.CreateMessage();
            m.Write(WorldObjects.MsgClientReceiveText);
            m.Write(eventId);
            m.Write(type);
            server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        }
    }

    // ------------------------------------------------------------------ the bonus

    // XP multiplier of a kill at this place (1 = no running event gives one). "role" is the server the player is on; x and y are where
    // the enemy died (the open world looks the zone up there, a dungeon uses its type).
    public static float XpMultiplier(string role, NetConnection connection, float x, float y)
    {
        float multiplier = 1f;
        foreach (EventBonus bonus in BonusesAt(role, connection, x, y)) multiplier *= bonus.XpMultiplier;
        return multiplier;
    }

    // The "superior salvage" of the running events at this place: the item tier added to the loot rolled there, the multiplier of the chance
    // of the place's catalysts and the units added to each of their drops (LootTables). None = tier 0, x1, 0 units.
    public static (int TierBonus, float MaterialChance, int MaterialExtra) LootBonusAt(string role, NetConnection connection, float x, float y)
    {
        int tier = 0;
        float chance = 1f;
        int extra = 0;
        foreach (EventBonus bonus in BonusesAt(role, connection, x, y))
        {
            tier += bonus.LootTierBonus;
            chance *= bonus.MaterialChanceMultiplier;
            extra += bonus.MaterialExtraAmount;
        }
        return (Math.Min(tier, 5), Math.Clamp(chance, 0f, 100f), Math.Min(extra, 20));
    }

    // The bonuses of the events that run now and cover this place: the zone of the open world under (x, y), or the type of the dungeon.
    private static List<EventBonus> BonusesAt(string role, NetConnection connection, float x, float y)
    {
        var found = new List<EventBonus>();
        EventSettings settings = ProgressionSettingsFile.Current.Events;
        if (!settings.Enabled || settings.Bonuses.Count == 0) return found;
        Dictionary<string, (DateTime Start, DateTime End)> running = Running();
        if (running.Count == 0) return found;

        string? dungeonType = role.Equals(DungeonServer.Role, StringComparison.OrdinalIgnoreCase) ? DungeonServer.TypeOf(connection) : null;
        WorldData.Region? region = role.Equals(WorldServer.Role, StringComparison.OrdinalIgnoreCase) ? WorldServer.RegionAt(connection, x, y) : null;

        foreach (EventBonus bonus in settings.Bonuses)
        {
            if (!running.ContainsKey(bonus.Event)) continue;
            bool everywhere = bonus.Zones.Count == 0 && bonus.Dungeons.Count == 0;
            bool inZone = region != null && bonus.Zones.Any(z =>
                z.Equals(region.ZoneName, StringComparison.OrdinalIgnoreCase) || z.Equals(region.Name, StringComparison.OrdinalIgnoreCase) ||
                z.Equals(region.Base, StringComparison.OrdinalIgnoreCase));
            bool inDungeon = dungeonType != null && bonus.Dungeons.Any(d => d.Equals(dungeonType, StringComparison.OrdinalIgnoreCase));
            if (everywhere || inZone || inDungeon) found.Add(bonus);
        }
        return found;
    }

    // ------------------------------------------------------------------ /events

    // /events: what runs now and what comes next (the game's own list is in the options menu).
    public static bool Command(NetServer server, NetConnection? connection, List<string> pieces, Action<string, string> log)
    {
        if (connection == null || pieces.Count == 0 || !pieces[0].Trim().Equals("/events", StringComparison.OrdinalIgnoreCase)) return false;
        if (!ConfigBinary.Loaded)
        {
            WorldObjects.SendChat(server, connection, "The game's event calendar is not loaded (configBinary not found).");
            return true;
        }
        DateTime now = DateTime.UtcNow;
        Dictionary<string, (DateTime Start, DateTime End)> running = Running();
        var lines = new List<string>();
        foreach (KeyValuePair<string, (DateTime Start, DateTime End)> pair in running.OrderBy(p => p.Value.End))
        {
            string title = Title(pair.Key);
            if (title.Length == 0 || !IsVisible(pair.Key)) continue;
            lines.Add("Now: " + title + ", until " + pair.Value.End.ToString("ddd HH:mm") + " UTC.");
        }
        var next = new List<(DateTime Start, string Title)>();
        foreach (string id in QuestEvents.Ids())
        {
            if (running.ContainsKey(id) || !IsVisible(id)) continue;
            string title = Title(id);
            DateTime? start = QuestEvents.NextStart(id, now);
            if (title.Length > 0 && start.HasValue) next.Add((start.Value, title));
        }
        foreach ((DateTime start, string title) in next.OrderBy(n => n.Start).Take(4))
            lines.Add("Next: " + title + ", " + start.ToString("ddd dd MMM HH:mm") + " UTC.");
        if (lines.Count == 0) lines.Add("No scheduled events.");
        foreach (string line in lines) WorldObjects.SendChat(server, connection, line);
        log("COMMAND", "/events");
        return true;
    }
}
