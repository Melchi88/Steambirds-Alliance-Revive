using Lidgren.Network;

// Dungeon keys: consumables with the "dungeon" action (key_sneezy, key_bomb... "Mission Plans: Iron Lair").
// The game's text says "Activate to summon a drop ship": using the key brings a carrier to that dungeon (KeyCarriers.cs).
//
// Here the key is checked before the item is spent (Check: it only works in the Nexus, for a dungeon this server offers,
// that is open in dungeons.json and has no drop ship waiting yet) and then Use summons the carrier under the player.
// A key the server cannot use (closed dungeon, wrong server) is refused and stays in the inventory.
// An item that also has "nearunit" (the Pain Idol) is not a key: it works inside a dungeon, next to that unit, and opens a carrier
// there (CheckTarget, UseAtUnit; DungeonServer.UnitCarriers.cs).
public static class DungeonKeys
{
    // null = the key can be used now; otherwise the client's error text key (shown when the use is refused).
    public static string? Check(NetConnection connection, string role, string dungeonType, out string why)
    {
        why = "";
        if (!string.Equals(role, "nexus", StringComparison.OrdinalIgnoreCase))
        {
            why = "keys only summon the drop ship in the Nexus";
            return "consumable_item_error_not_supported";
        }
        string? error = CheckTarget(dungeonType, out why);
        if (error != null) return error;
        if (connection.Peer is NetServer server && KeyCarriers.HasOne(server, dungeonType))
        {
            string label = DungeonCatalog.Find(dungeonType)!.Label;
            why = "a drop ship to " + label + " is already here";
            WorldObjects.SendChat(server, connection, "A drop ship to " + label + " is already here: fly into it. Your key was not used.");
            return "consumable_item_error_no_effect";
        }
        return null;
    }

    // null = this server offers the dungeon and it is open now (in the Nexus or not).
    public static string? CheckTarget(string dungeonType, out string why)
    {
        why = "";
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        if (entry == null || !entry.Type.Equals(dungeonType, StringComparison.OrdinalIgnoreCase))
        {
            why = "this server does not offer " + dungeonType + " (dungeons.json)";
            return "consumable_item_error_no_effect";
        }
        if (!entry.IsOpen(DateTime.Now, out string reason))
        {
            why = entry.Label + " is closed: " + reason;
            return "consumable_item_error_no_effect";
        }
        if (DungeonServer.SwitchToDungeon == null)
        {
            why = "no link to the dungeon server";
            return "consumable_item_error_no_effect";
        }
        // The dungeon must be able to start: a map file that is not there would make it fail after the key is spent
        // (the game's rewardItemsBackIfDungeonSpawningFailed: a key is never spent for a dungeon that cannot open).
        if (!entry.Procedural && !File.Exists(Maps.FilePath(entry.Map)))
        {
            why = entry.Label + " has no map file (" + Maps.FilePath(entry.Map) + ")";
            return "consumable_item_error_no_effect";
        }
        return null;
    }

    // CheckTarget for an item used next to a unit (the Pain Idol): also the game's rule on where a portal may open and the duplicate rule
    // (DungeonServer.CheckCarrierHere).
    public static string? CheckCarrier(NetConnection connection, string template, string dungeonType, out string why)
    {
        string? error = CheckTarget(dungeonType, out why);
        if (error != null) return error;
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        return entry == null ? null : DungeonServer.CheckCarrierHere(connection, template, entry, out why);
    }

    // The key was spent: the drop ship comes up under the player.
    public static string Use(NetServer server, NetConnection connection, string dungeonType)
    {
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        if (entry == null) return "dungeon " + dungeonType + " not available";
        return KeyCarriers.Summon(server, connection, entry);
    }

    // The item was spent next to the unit: the unit opens and a carrier to the dungeon comes at its place.
    public static string UseAtUnit(NetConnection connection, string dungeonType, string unitTemplate, string itemName)
    {
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        if (entry == null) return "dungeon " + dungeonType + " not available";
        return DungeonServer.OpenUnitCarrier(connection, unitTemplate, entry, itemName);
    }
}
