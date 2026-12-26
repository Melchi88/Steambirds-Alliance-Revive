using Lidgren.Network;

// What a crash costs a plane that comes back to the hangar (progression.json "permadeath": false), the way the last build of the game
// (201219) has it: its configuration says usePermadeath false and deathUpgradeReduction 0.5, and its texts name the crash levels of an item
// ("Scuffed (1 crash)" to "Wrecked (4 crashes)"). The client never lowers a condition itself, so the server does. Each part is the host's
// choice (progression.json: deathItemWear, deathWearCargo, deathUpgradeReduction, deathUpgradeRounding) and a file that lacks the keys keeps
// the old rule: the plane comes back with everything it had. docs/progression.md, "The death rule".
public static partial class InventoryHandler
{
    // The plane stayed in the hangar after a real death (InventoryHandler.PlaneDestroyed): wears its items and takes part of its upgrades.
    private static void CrashWear(NetServer server, NetConnection connection, string role, string characterId)
    {
        ProgressionSettings progression = ProgressionSettingsFile.Current;
        float share = Math.Clamp(progression.DeathUpgradeReduction, 0f, 1f);
        if (!progression.DeathItemWear && share <= 0f) return;

        int worn = 0;
        int upgradesLost = 0;
        string summary = InventoryStore.Change(d =>
        {
            InvAccess? plane = InventoryStore.Resolve(d, characterId);
            if (plane == null || plane.IsStorage) return "";

            if (progression.DeathItemWear)
            {
                // The items on the plane (the loadout in use and the alternative one); the cargo only when the host wants it.
                var items = new List<StoredItem>();
                items.AddRange(plane.Inv.Equipped.Values);
                items.AddRange(plane.Inv.Alternative.Values);
                if (progression.DeathWearCargo) items.AddRange(plane.Cargo.Where(i => i != null).Select(i => i!));
                foreach (StoredItem item in items)
                {
                    ItemDef? def = ItemCatalog.Get(item.DefId);
                    if (def == null || !ItemCatalog.CanBeDegraded(def)) continue;
                    int after = ItemCatalog.DegradedCondition(item.Condition);
                    bool wasSupercharged = item.Condition > 0;
                    if (after == item.Condition && !wasSupercharged) continue;   // already as worn as an item gets
                    if (wasSupercharged) item.Supercharged.Clear();
                    item.Condition = after;
                    worn++;
                }
            }

            if (share > 0f)
            {
                foreach (string key in plane.Inv.Accumulated.Keys.ToList())
                {
                    int count = plane.Inv.Accumulated[key];
                    int lost = UpgradesLost(count, share, progression.DeathUpgradeRounding);
                    if (lost <= 0) continue;
                    if (count - lost <= 0) plane.Inv.Accumulated.Remove(key);
                    else plane.Inv.Accumulated[key] = count - lost;
                    upgradesLost += lost;
                }
            }
            return worn + " item(s) wore down, " + upgradesLost + " upgrade(s) lost";
        });

        if (summary.Length == 0) return;
        log("INVENTORY", "[" + role + "] plane " + characterId + " crashed and stays in the hangar: " + summary);
        if (worn > 0 || upgradesLost > 0) SendInventory(server, connection, characterId);
    }

    // How many of "count" accumulated upgrades a crash takes: the share of them, rounded as the host chose ("down" keeps the half unit:
    // a plane with one upgrade keeps it at 0.5), never more than the plane has.
    public static int UpgradesLost(int count, float share, string rounding)
    {
        if (count <= 0 || share <= 0f) return 0;
        double exact = count * (double)share;
        double lost = (rounding ?? "down").Trim().ToLowerInvariant() switch
        {
            "up" => Math.Ceiling(exact - 1e-6),
            "nearest" => Math.Round(exact + 1e-6, MidpointRounding.AwayFromZero),
            _ => Math.Floor(exact + 1e-6)
        };
        return (int)Math.Clamp(lost, 0, count);
    }
}
