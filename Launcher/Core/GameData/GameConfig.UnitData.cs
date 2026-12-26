using SteambirdsShared;

namespace SteambirdsLauncher.Core.GameData;

// The per-unit rules of the game's own unit files (spawn protection, regeneration, who may target the unit, when it keeps running...),
// kept in the shared table (UnitGameCatalog) the server and the simulator also use. The Enemy AI tab shows them for the unit being edited
// and the simulator applies the ones that change a fight.
public sealed partial class GameConfig
{
    private static void ReadUnitData(Dictionary<string, ConfigNode> files)
    {
        // tierConfig.healthTiers: [{ tier, value }, ...] by tier.
        var tiers = new SortedDictionary<int, float>();
        if (files.TryGetValue("tierConfig", out ConfigNode? tierConfig))
        {
            foreach (ConfigNode tier in tierConfig["healthTiers"].Items) tiers[tier["tier"].AsInt(0)] = tier["value"].AsFloat(1f);
        }
        var healthTiers = new List<float>(tiers.Values);

        var built = new Dictionary<string, UnitGameData>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ConfigNode> file in files)
        {
            if (!file.Key.StartsWith("Units/", StringComparison.Ordinal)) continue;
            IEnumerable<ConfigNode> unitNodes = file.Value.IsList ? file.Value.Items : new[] { file.Value };
            foreach (ConfigNode unit in unitNodes)
            {
                string name = unit["templateName"].AsString("");
                if (name.Length == 0) continue;
                int tier = Math.Max(0, unit["tier"].AsInt(0));
                built[name] = UnitGameData.Read(name, new NodeFields(unit), UnitGameCatalog.HealthMultiplierOf(healthTiers, tier));
            }
        }
        if (built.Count > 0) UnitGameCatalog.Replace(built);
    }

    // The unit file as the shared reader sees it.
    private readonly struct NodeFields : IUnitFields
    {
        private readonly ConfigNode node;

        public NodeFields(ConfigNode node) => this.node = node;

        public bool Has(string key) => node.Has(key);
        public string Text(string key, string fallback) => node[key].AsString(fallback);
        public float Number(string key, float fallback) => node[key].AsFloat(fallback);
        public bool Flag(string key, bool fallback) => node[key].AsBool(fallback);
        public List<string> List(string key) => node[key].AsStringList();
    }
}
