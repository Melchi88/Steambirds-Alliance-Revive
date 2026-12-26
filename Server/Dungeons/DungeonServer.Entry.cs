using Lidgren.Network;

// Entering and joining a run, and the carriers an item opens inside a dungeon (docs/dungeon-server.md, "Entering and joining a dungeon").
// The numbers are in dungeons.json (DungeonCatalog.Rules.cs): pilots per run, the join window and how long an item's carrier stays.
public static partial class DungeonServer
{
    // The carrier of an item leaves the map this long after it closes (the client closes its doors first: the animation lasts 15.5 s).
    private const double CarrierLeaveDelay = 17.0;

    // The run a pilot who enters this dungeon now would join: one of the same dungeon that is going (not finished, with pilots in it), has room
    // (maxPlayers of the dungeon) and, when the host set a join window, is not past it. The fullest one wins, so a group stays together.
    // null = a new run starts; `skipped` then says why a running one was passed over ("" when there was none).
    // server null = any dungeon server. Call with Game.Lock held.
    private static Session? JoinableRun(NetServer? server, DungeonCatalog.Entry entry, double now, out int players, out string skipped)
    {
        players = 0;
        skipped = "";
        int cap = DungeonCatalog.MaxPlayersOf(entry);
        float window = DungeonCatalog.JoinWindowOf(entry);
        Session? best = null;
        foreach (Session x in sessions.Values.Distinct())
        {
            if ((server != null && x.Server != server) || x.Map == null || x.Finished || x.Left ||
                !string.Equals(x.Entry.Type, entry.Type, StringComparison.OrdinalIgnoreCase)) continue;
            int inside = x.Members.Count(c => c.Status == NetConnectionStatus.Connected);
            if (inside == 0) continue;
            if (inside >= cap)
            {
                skipped = "the running " + entry.Label + " has " + inside + "/" + cap + " pilots";
                continue;
            }
            if (x.Started && !SteambirdsShared.DungeonEntryRules.WindowOpen(window, x.StartedAt, now))
            {
                skipped = "the running " + entry.Label + " started " + (now - x.StartedAt).ToString("0", Inv) + " s ago and its join window is " +
                    window.ToString("0", Inv) + " s";
                continue;
            }
            if (best == null || inside > players)
            {
                best = x;
                players = inside;
            }
        }
        if (best != null) skipped = "";
        return best;
    }

    // For the Nexus' mission list: the pilots in the run a newcomer would join and the seconds its join window has left (0 = no window or
    // no run). Takes the lock itself; the clock is the one of the last update of the dungeon loop.
    public static void JoinInfo(string type, out int players, out double windowLeft)
    {
        players = 0;
        windowLeft = 0;
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(type);
        if (entry == null) return;
        lock (Game.Lock)
        {
            Session? run = JoinableRun(null, entry, lastUpdate, out players, out _);
            if (run != null && run.Started)
                windowLeft = SteambirdsShared.DungeonEntryRules.WindowLeft(DungeonCatalog.JoinWindowOf(entry), run.StartedAt, lastUpdate);
        }
    }

    // ================================================================== carriers opened by an item

    // Carriers an item opened lately, by dungeon: where and when (portalDuplicateRadius / portalDuplicateSeconds of dungeons.json).
    private static readonly Dictionary<string, List<(string Type, float X, float Y, double At)>> madeCarriers =
        new Dictionary<string, List<(string, float, float, double)>>();

    // When each carrier of an item closes (server clock), by short id, so a late flight into it is refused as well.
    private static readonly Dictionary<int, double> carrierEnds = new Dictionary<int, double>();

    // Before the item is spent: null when the carrier can be opened here; otherwise the client's error text key (the use is refused and the
    // item stays; the player is told why). The game's own rule first (territories: isPossibleToSpawnPortals, portalSpawnException), then the
    // duplicate rule: no second carrier to the same dungeon near one made a moment ago.
    public static string? CheckCarrierHere(NetConnection connection, string template, DungeonCatalog.Entry target, out string why)
    {
        why = "";
        lock (Game.Lock)
        {
            if (!sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? s) || s.Map == null) return null;   // CheckNearUnit says why
            if (!DungeonTerritories.CanOpenPortal(s.Entry.Type, target.Type))
            {
                why = "no portal can be opened in " + s.Entry.Type + " (territories: isPossibleToSpawnPortals)";
                WorldObjects.SendChat(s.Server, connection, "A portal to " + target.Label + " cannot be opened in " + s.Entry.Label + ".");
                return "consumable_item_error_no_effect";
            }
            float radius = DungeonCatalog.PortalDuplicateRadius;
            float seconds = DungeonCatalog.PortalDuplicateSeconds;
            if (radius <= 0f || seconds <= 0f || !madeCarriers.TryGetValue(s.Id, out List<(string Type, float X, float Y, double At)>? made)) return null;
            made.RemoveAll(c => lastUpdate - c.At > seconds);
            if (made.Count == 0 || !Game.GetPlane(connection.RemoteUniqueIdentifier, out float px, out float py, out _, out _) ||
                Enemies.NearestOfTemplate(s.Connection, template, px, py, NearUnitRadius, out float ux, out float uy) == 0) return null;
            foreach ((string Type, float X, float Y, double At) c in made)
            {
                float dx = c.X - ux;
                float dy = c.Y - uy;
                if (!string.Equals(c.Type, target.Type, StringComparison.OrdinalIgnoreCase) || dx * dx + dy * dy > radius * radius) continue;
                why = "a carrier to " + target.Label + " opened " + (lastUpdate - c.At).ToString("0", Inv) + " s ago within " + radius.ToString("0", Inv) + " u";
                WorldObjects.SendChat(s.Server, connection, "A carrier to " + target.Label + " is already open here.");
                return "consumable_item_error_no_effect";
            }
            return null;
        }
    }

    // When the carrier made now closes: portalOpenSeconds of dungeons.json from now, never after the automatic exit; 0 = it does not close
    // (no limit set and no automatic exit).
    private static double CarrierEndsAt(Session s, double now)
    {
        float stay = DungeonCatalog.PortalOpenSeconds;
        double ends = stay > 0f ? now + stay : 0;
        if (s.AutoExitAt > now && (ends == 0 || s.AutoExitAt < ends)) ends = s.AutoExitAt;
        return ends;
    }

    private static void RememberCarrier(Session s, int id, string type, float x, float y, double now, double ends)
    {
        if (!madeCarriers.TryGetValue(s.Id, out List<(string Type, float X, float Y, double At)>? made))
            madeCarriers[s.Id] = made = new List<(string, float, float, double)>();
        made.Add((type, x, y, now));
        if (ends > 0)
        {
            carrierEnds[id] = ends;
            Schedule(s, ends + CarrierLeaveDelay, "carrier " + id + " leaves", t => RemoveUnitCarrier(s, id, x, y, t));
        }
    }

    // True while the carrier of an item has not closed.
    private static bool CarrierStillOpen(int id) =>
        !carrierEnds.TryGetValue(id, out double ends) || lastUpdate <= ends;

    private static void RemoveUnitCarrier(Session s, int id, float x, float y, double now)
    {
        foreach (NetConnection member in Connected(s))
            WorldObjects.SendRemoval(s.Server, member, id, x, y, WorldObjects.ReasonFizzled, now);
        s.UnitCarriers.Remove(id);
        s.Objects.RemoveAll(o => o.Id == id);
        carrierEnds.Remove(id);
        logger("DUNGEON", "[dungeon] carrier " + id + " of " + s.Entry.Label + " left");
    }
}
