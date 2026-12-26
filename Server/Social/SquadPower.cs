using System.Globalization;

// The power of a pilot for the squads (ClientSquadSetPowerLevel, Squads.Power.cs): damage and armor from 0 to 100, from the tier of the main
// gun (the armor item for the armor), the level of the plane and the upgrades the plane carries (SquadPowerCurve.cs reads the game's curves).
// The game's own text only says which three things count, not which item: the main gun for the damage and the armor item for the armor
// are the choice of this project (docs/social.md, "Squads").
public static class SquadPower
{
    // Call inside the player's account scope. False when the game's curves are not loaded or the plane has no inventory.
    public static bool Of(string characterId, int planeLevel, out float damage, out float armor)
    {
        damage = 0f;
        armor = 0f;
        SquadPowerCurve damageCurve = SquadPowerCurve.Damage;
        SquadPowerCurve armorCurve = SquadPowerCurve.Armor;
        if (!damageCurve.Loaded || !armorCurve.Loaded) return false;

        int gunTier = 0, armorTier = 0, damageUpgrades = 0, armorUpgrades = 0;
        bool found = InventoryStore.Read(d =>
        {
            InvAccess? plane = InventoryStore.Resolve(d, characterId);
            if (plane == null) return false;
            gunTier = TierIn(plane.Inv.Equipped, ItemCatalog.SlotMainGun);
            armorTier = TierIn(plane.Inv.Equipped, ItemCatalog.SlotArmor);
            plane.Inv.Accumulated.TryGetValue(damageCurve.UpgradeId, out damageUpgrades);
            plane.Inv.Accumulated.TryGetValue(armorCurve.UpgradeId, out armorUpgrades);
            return true;
        });
        if (!found) return false;
        damage = damageCurve.Power(gunTier, planeLevel, damageUpgrades);
        armor = armorCurve.Power(armorTier, planeLevel, armorUpgrades);
        return true;
    }

    // The tier of the item in a slot of the plane (0 when the slot is empty).
    private static int TierIn(Dictionary<string, StoredItem> equipped, int slot)
    {
        if (!equipped.TryGetValue(ItemCatalog.SlotName(slot), out StoredItem? item)) return 0;
        return Math.Max(0, ItemCatalog.Get(item.DefId)?.Tier ?? 0);
    }

    public static string Num(float value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
