using Lidgren.Network;

// Dungeon keys: consumables with the "dungeon" action (key_sneezy, key_bomb... "Mission Plans: Iron Lair").
// The game's text says "Activate to summon a drop ship": using the key takes the player to that dungeon.
//
// Here the key is checked before the item is spent (Check: it only works in the Nexus, for a dungeon this server offers
// and that is open in dungeons.json) and then Use sends the player to the dungeon server with the plane, like a carrier does.
// A key the server cannot use (closed dungeon, wrong server) is refused and stays in the inventory.
// An item that also has "nearunit" (the Pain Idol) is not a key: it works inside a dungeon, next to that unit, and opens a carrier
// there (CheckTarget, UseAtUnit; DungeonServer.UnitCarriers.cs).
public static class DungeonKeys
{
    // null = the key can be used now; otherwise the client's error text key (shown when the use is refused).
    public static string? Check(string role, string dungeonType, out string why)
    {
        why = "";
        if (!string.Equals(role, "nexus", StringComparison.OrdinalIgnoreCase))
        {
            why = "keys only summon the drop ship in the Nexus";
            return "consumable_item_error_not_supported";
        }
        return CheckTarget(dungeonType, out why);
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
        return null;
    }

    // The key was spent: the drop ship takes the player to the dungeon.
    public static string Use(NetServer server, NetConnection connection, string role, string dungeonType)
    {
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        if (entry == null || DungeonServer.SwitchToDungeon == null) return "dungeon " + dungeonType + " not available";
        WorldObjects.SendChat(server, connection, "Drop ship summoned: going to " + entry.Label + "...");
        DungeonServer.SwitchToDungeon(server, connection, entry.Type, "[" + role + "] dungeon key of " + entry.Label);
        return "drop ship to " + entry.Label;
    }

    // The item was spent next to the unit: the unit opens and a carrier to the dungeon comes at its place.
    public static string UseAtUnit(NetConnection connection, string dungeonType, string unitTemplate, string itemName)
    {
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(dungeonType);
        if (entry == null) return "dungeon " + dungeonType + " not available";
        return DungeonServer.OpenUnitCarrier(connection, unitTemplate, entry, itemName);
    }
}
