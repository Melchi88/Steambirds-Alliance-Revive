using Lidgren.Network;

// Carriers that come out of a unit inside a dungeon. An item whose actions are "nearunit" (the unit) and "dungeon" (where to)
// is used next to that unit: the unit goes away and a carrier to that dungeon stands where it was. The one item of the game data
// with "nearunit" is the Pain Idol (summon_orbitroid), used at the Mysterious Spiky Box (orbitroid_entrance), which appears at
// the end of The Three Brothers when Golden Rei dies (maps\dungeon_3brothers.json); its carrier goes to The Urchin's Sea
// (DungeonOrbitroid).
//
// Rebuilt: the client's NearUnitAction does nothing and checks nothing, so how close the plane must be, what happens to the unit
// and how long the carrier stays were decided by the original server. Here: within NearUnitRadius of the unit, the unit explodes,
// the carrier comes PortalDelay later at its place and stays until the dungeon's automatic exit (always, when there is none). Every
// player of the instance can enter it (ServerSendMeThroughPortal: Program.Messages.cs).
public static partial class DungeonServer
{
    // How close the plane must be to the unit, in world units (1 tile = 12 u). Rebuilt: the box's collider is 0.6 u, about the
    // size of a plane, so this is "right next to it" with some room to spare.
    public const float NearUnitRadius = 8f;

    // ItemActions.Check: null when the item can be used here (inside a dungeon, next to a living unit of that template);
    // otherwise the client's error text key, and the player is told in the chat what is missing. why = the reason for the log.
    public static string? CheckNearUnit(NetConnection connection, string template, string itemName, out string why)
    {
        why = "";
        lock (Game.Lock)
        {
            if (!sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? s) || s.Map == null)
            {
                why = "used outside a dungeon (it works next to " + template + ")";
                return "consumable_item_error_no_effect";
            }
            string unit = UnitLabel(s, template);
            if (!Game.GetPlane(connection.RemoteUniqueIdentifier, out float x, out float y, out bool alive, out _) || !alive)
            {
                why = "no live plane";
                return "consumable_item_error_invalid_data";
            }
            if (Enemies.NearestOfTemplate(s.Connection, template, x, y, NearUnitRadius, out _, out _) == 0)
            {
                why = "no " + template + " within " + NearUnitRadius.ToString("0", Inv) + " u of the plane";
                WorldObjects.SendChat(s.Server, connection, "Use the " + itemName + " next to the " + unit + ".");
                return "consumable_item_error_no_effect";
            }
            return null;
        }
    }

    // The item was spent: the nearest unit of that template explodes and a carrier to "target" comes at its place.
    // Returns a short text for the log.
    public static string OpenUnitCarrier(NetConnection connection, string template, DungeonCatalog.Entry target, string itemName)
    {
        lock (Game.Lock)
        {
            // The item is already spent here: when no carrier comes out of it, it goes back (rewardItemsBackIfDungeonSpawningFailed).
            if (!sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? s) || s.Map == null) { ItemRefund.Ask(connection); return "not in a dungeon"; }
            if (!Game.GetPlane(connection.RemoteUniqueIdentifier, out float px, out float py, out _, out _)) { ItemRefund.Ask(connection); return "no plane"; }
            int unit = Enemies.NearestOfTemplate(s.Connection, template, px, py, NearUnitRadius, out float x, out float y);
            if (unit == 0) { ItemRefund.Ask(connection); return template + " was already gone"; }

            string label = UnitLabel(s, template);
            double now = lastUpdate;
            if (s.Units.TryGetValue(unit, out Tracked? tracked)) tracked.Removed = true;   // taken by the item, not a kill
            Enemies.RemoveUnit(s.Connection, unit, true, now);
            float stay = DungeonCatalog.PortalOpenSeconds;
            Chat(s, PlayerSessions.NameOf(connection) + " used the " + itemName + ": the " + label + " opens, a carrier to " + target.Label + " is coming" +
                (stay > 0f ? " and stays open for " + stay.ToString("0", Inv) + " seconds." : "."));
            Schedule(s, now + PortalDelay, "carrier to " + target.Label, time => SendUnitCarrier(s, x, y, target, time));
            logger("DUNGEON", "[dungeon] " + itemName + " used at " + template + " " + unit + " (" + Maps.Num(x) + ", " + Maps.Num(y) + ") in " +
                s.Entry.Label + ": carrier to " + target.Label + " in " + PortalDelay.ToString("0.#", Inv) + " s");
            return template + " opened, carrier to " + target.Label;
        }
    }

    // ServerSendMeThroughPortal on the dungeon server: the dungeon a carrier out of a unit leads to, null when the portal is not one.
    public static DungeonCatalog.Entry? UnitCarrierEntry(NetConnection connection, int shortId)
    {
        string type;
        lock (Game.Lock)
        {
            if (shortId == 0 || !sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? s) ||
                !s.UnitCarriers.TryGetValue(shortId, out string? found)) return null;
            type = found;
        }
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(type);
        return entry != null && CarrierStillOpen(shortId) && entry.IsOpen(DateTime.Now, out _) ? entry : null;
    }

    private static void SendUnitCarrier(Session s, float x, float y, DungeonCatalog.Entry target, double now)
    {
        if (s.Left) return;
        int id = WorldObjects.NewShortId();
        // The carrier stays portalOpenSeconds of dungeons.json (the game's dungeonPortalStayOpenForSeconds), and no longer than the dungeon's
        // automatic exit (the countdown shows it); with neither it stays.
        double ends = CarrierEndsAt(s, now);
        bool timed = ends > now;
        int capacity = DungeonCatalog.MaxPlayersOf(target);
        foreach (NetConnection member in Connected(s))
        {
            if (timed)
                WorldObjects.SendTimedDungeonPortal(s.Server, member, id, x, y, 0f, DungeonCatalog.Endpoint, DungeonCatalog.HostId,
                    target.Label, gameVersion, target.Type, capacity, now, ends);
            else
                WorldObjects.SendDungeonPortal(s.Server, member, id, x, y, 0f, DungeonCatalog.Endpoint, DungeonCatalog.HostId,
                    target.Label, gameVersion, target.Type, capacity, now);
            PortalCounts.Track(s.Server, member, id, false, target.Type, timed ? ends : 0);
        }
        s.UnitCarriers[id] = target.Type;
        s.Objects.Add((id, x, y));
        RememberCarrier(s, id, target.Type, x, y, now, timed ? ends : 0);
        logger("DUNGEON", "[dungeon] carrier " + id + " to " + target.Label + " at (" + Maps.Num(x) + ", " + Maps.Num(y) + ")" +
            (timed ? ", leaves in " + (ends - now).ToString("0", Inv) + " s" : ""));
    }

    // The name of the unit in this map ("Mysterious Spiky Box"), else its template.
    private static string UnitLabel(Session s, string template)
    {
        if (s.Data != null)
        {
            foreach (Enemies.EnemyType type in s.Data.Types.Values)
            {
                if (string.Equals(type.Template, template, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(type.Name))
                    return type.Name;
            }
        }
        return template;
    }
}
