using Lidgren.Network;

// The game's rewardItemsBackIfDungeonSpawningFailed (true in its config), applied directly: an item that was spent to open a dungeon and
// whose dungeon did not open comes back. Today that is a dungeon item used next to a unit that another pilot's item had just taken away
// (DungeonServer.OpenUnitCarrier asks for the refund with ItemRefund.Ask); a key that cannot work is refused before it is spent, as before.
public static class ItemRefund
{
    private static readonly HashSet<long> asked = new HashSet<long>();

    // The effect of the item this connection is using did not happen: Consume gives the item back when it finishes the use.
    public static void Ask(NetConnection connection)
    {
        lock (asked) asked.Add(connection.RemoteUniqueIdentifier);
    }

    public static bool Take(NetConnection connection)
    {
        lock (asked) return asked.Remove(connection.RemoteUniqueIdentifier);
    }
}

public static partial class InventoryHandler
{
    // Puts the item that was just spent (as it was before: `item`) back where it came from, or in the first free cargo slot, or adds
    // back the use it lost. Says so in the chat. Nothing happens (and the log says why) when there is no room.
    private static void GiveBack(NetServer server, NetConnection connection, string role, string characterId, InvPos pos, StoredItem item)
    {
        bool placedBack = false;
        InvPos placed = InvPos.Invalid;
        int audit = InventoryStore.Change(d =>
        {
            InvAccess? a = InventoryStore.Resolve(d, characterId);
            if (a == null) return Refused;
            StoredItem? current = InventoryStore.Get(a, pos);
            if (current != null && current.Id == item.Id)
            {
                current.Uses = item.Uses;           // the item has several uses: the one it lost comes back
                placed = pos;
                return InventoryStore.NextAudit(d);
            }
            InvPos target = current == null ? pos : InventoryStore.FirstFreeCargo(a);
            if (!target.Valid) return Refused;
            InventoryStore.Set(a, target, item.Clone());
            placed = target;
            placedBack = true;
            return InventoryStore.NextAudit(d);
        });
        string tag = "[" + role + "]";
        if (audit == Refused)
        {
            log("INVENTORY", tag + " " + item.DefId + " could not be given back (no room in the cargo)");
            return;
        }
        if (placedBack)
        {
            Game.GetPlane(connection.RemoteUniqueIdentifier, out float x, out float y, out _, out _);
            Send(server, connection, m => InventoryWire.WriteClientInvAdd(m, characterId, item, placed, x, y, audit));
        }
        else
        {
            StoredItem? now = InventoryStore.Read(d => InventoryStore.Resolve(d, characterId) is InvAccess a ? InventoryStore.Get(a, placed)?.Clone() : null);
            if (now != null) Send(server, connection, m => InventoryWire.WriteClientUpdateInventoryItem(m, characterId, now));
        }
        WorldObjects.SendChat(server, connection, "The dungeon did not open: the item is back in your cargo.");
        log("INVENTORY", tag + " " + item.DefId + " given back: the dungeon did not open");
    }
}
