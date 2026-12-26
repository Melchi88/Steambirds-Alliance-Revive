// The game's power curve of the squads (the "squad" config: damagePowerCurve and armorPowerCurve, PowerCurveConfig of the client): how
// strong a pilot is, from 0 to 100, from the tier of the item, the level of the plane and the upgrades it carries. The client only
// declares the numbers (the original server did the sums), so the sums are read from PowerCurveConfig: the three factors are added
// (mode "Add") or multiplied, and "totalTierRange0Based" is the power a plane of each tier is meant to have.
public sealed class SquadPowerCurve
{
    private float[] itemTier = Array.Empty<float>();
    private readonly List<(int Tier, float Factor)> itemTierExtra = new List<(int, float)>();
    private float[] planeLevel = Array.Empty<float>();
    private float[] totalTier = Array.Empty<float>();
    private float upgradeMin = 1f;
    private float upgradeMax = 1f;
    private int upgradeMaxCount = 1;
    private bool multiply;

    // The id of the upgrade item whose count raises the power ("upgrade_damage", "upgrade_armor").
    public string UpgradeId { get; private set; } = "";

    private static SquadPowerCurve? damage;
    private static SquadPowerCurve? armor;

    // Read once the game's data is there (a curve read before that is empty and is not kept).
    public static SquadPowerCurve Damage => damage ?? Keep(ref damage, Read("damagePowerCurve", "upgrade_damage"));
    public static SquadPowerCurve Armor => armor ?? Keep(ref armor, Read("armorPowerCurve", "upgrade_armor"));

    private static SquadPowerCurve Keep(ref SquadPowerCurve? slot, SquadPowerCurve curve)
    {
        if (curve.Loaded) slot = curve;
        return curve;
    }

    private static SquadPowerCurve Read(string key, string upgradeFallback)
    {
        ConfigNode node = ConfigBinary.Get("squad")[key];
        var curve = new SquadPowerCurve
        {
            itemTier = node["itemTierRange0Based"].Items.Select(n => n.AsFloat(0f)).ToArray(),
            planeLevel = node["planeLevelMultiplier"].Items.Select(n => n.AsFloat(0f)).ToArray(),
            totalTier = node["totalTierRange0Based"].Items.Select(n => n.AsFloat(0f)).ToArray(),
            upgradeMin = node["itemUpgrades"]["minFactor"].AsFloat(0f),
            upgradeMax = node["itemUpgrades"]["maxFactor"].AsFloat(0f),
            upgradeMaxCount = Math.Max(1, node["itemUpgrades"]["maxUpgrades"].AsInt(1)),
            multiply = string.Equals(node["mode"].AsString("Add"), "Multiply", StringComparison.OrdinalIgnoreCase),
            UpgradeId = node["itemUpgradeDefId"].AsString(upgradeFallback)
        };
        foreach (ConfigNode extra in node["itemTierExtra"].Items)
            curve.itemTierExtra.Add((extra["tier"].AsInt(-1), extra["factor"].AsFloat(1f)));
        return curve;
    }

    // True when the game's data has the curve (without it no power is worked out).
    public bool Loaded => itemTier.Length > 0 && planeLevel.Length > 0 && totalTier.Length > 0;

    // The power of a pilot: PowerCurveConfig.CombineFactors of the factors of the item's tier, the plane's level and the upgrades.
    public float Power(int tierOfItem, int levelOfPlane, int upgrades)
    {
        float tier = ItemTierFactor(tierOfItem);
        float level = planeLevel.Length == 0 ? 0f : planeLevel[Math.Clamp(levelOfPlane, 0, planeLevel.Length - 1)];
        float upgrade = upgradeMin + (upgradeMax - upgradeMin) * Math.Clamp(upgrades / (float)upgradeMaxCount, 0f, 1f);
        float total = multiply ? tier * level * upgrade : tier + level + upgrade;
        return Math.Clamp(total, 0f, 100f);
    }

    // PowerCurveConfig.GetItemTierFactor: the number of the tier (0 to 11), else the "extra" of that tier (the elemental 50 and the crafted
    // 100 items), else 1.
    private float ItemTierFactor(int tier)
    {
        if (tier >= 0 && tier < itemTier.Length) return itemTier[tier];
        foreach ((int t, float factor) in itemTierExtra)
        {
            if (t == tier) return factor;
        }
        return 1f;
    }

    // The power a plane of this tier is meant to have (GetTotalTierFactor: "totalTierRange0Based"); a tier past the table is the last one.
    public float TierPower(int tier)
    {
        if (totalTier.Length == 0) return 100f;
        return totalTier[Math.Clamp(tier, 0, totalTier.Length - 1)];
    }
}
