using Lidgren.Network;

// /maxstats: every stat upgrade of the plane the player is flying goes to the cap of its class, and the plane is refilled.
//
// The stats of a plane that can be raised are its accumulated upgrades (upgrade_armor is the maximum health, upgrade_firedefense the
// fire resistance...). Their caps are the game's own (playerclasses: upgradeCaps and defaultUpgradeCap), so no number is made up here.
// The plane level and the worn items are not touched: the level also counts for the pilot's rank, which belongs to the whole account.
public static partial class InventoryHandler
{
    // More than any plane holds: the client stops at the plane's own maximum (UnitScript.healDamage and rechargeEnergy).
    private const float FullRefill = 10000f;

    private static void MaxStats(NetServer server, NetConnection connection, string tag, Action<string, string> logTo)
    {
        string? characterId = Game.GetPlaneCharacterId(connection);
        int shortId = Game.GetPlaneShortId(connection);
        if (characterId == null || shortId == 0) { Chat(server, connection, "You need a live plane."); return; }

        // A Combat Sim plane is not in the account: its build is fixed by the mode.
        Accounts.SavedPlane? plane = Accounts.GetPlane(characterId);
        if (plane == null) { Chat(server, connection, "This plane's stats cannot be changed."); return; }

        // Without upgrade_god, the game's debug upgrade (x100).
        Dictionary<string, int> caps = MapTestLoadout.UpgradeCounts(plane.Class, godItems: false, maxUpgrades: true, chosen: null);
        if (caps.Count == 0) { Chat(server, connection, "The plane upgrades of the game data were not found (see the log)."); return; }

        EnsureKnownPlane(characterId);
        bool done = InventoryStore.Change(d =>
        {
            InvAccess? a = InventoryStore.Resolve(d, characterId);
            if (a == null || a.IsStorage) return false;
            foreach (KeyValuePair<string, int> cap in caps)
            {
                a.Inv.Accumulated.TryGetValue(cap.Key, out int have);
                a.Inv.Accumulated[cap.Key] = Math.Max(have, cap.Value);
            }
            return true;
        });
        if (!done) { Chat(server, connection, "This plane's stats cannot be changed."); return; }

        // The client recalculates the stats of the live plane when its inventory is replaced. The refill goes after it, on the same
        // ordered channel, so it fills up to the new maximum.
        SendInventory(server, connection, characterId);
        Send(server, connection, m => ProgressionMessages.WriteIncrementPlayerStats(
            m, connection.RemoteUniqueIdentifier, shortId, FullRefill, FullRefill, 0f, 0f, false));
        Chat(server, connection, "Your current plane's stats have been maxed out.");
        logTo("INVENTORY", tag + " /maxstats: " + plane.Class + " " + characterId + " (" + string.Join(", ", caps.Select(c => c.Key + " x" + c.Value)) + ")");
    }
}
