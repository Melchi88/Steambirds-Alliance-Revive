using SteambirdsShared;

// The per-unit rules of the game's own unit files (Shared\Units\UnitGameData.cs), read from the configBinary once per game file: spawn
// protection, regeneration, who may target the unit, when it keeps running, whether it counts. Same pattern as ElementSusceptibility:
// the client reads these from its own copy, the server needs them because the server keeps the health and the targets of its enemies.
public static class UnitData
{
    private static readonly object gate = new object();
    private static string loadedFrom = "";

    // global.questEncounterDistanceMin (22 in build 201219): the quest encounter distance of a unit with no value of its own.
    public static float QuestEncounterMinimum { get; private set; } = 22f;

    // How many units of the game carry data (for the log).
    public static int Count => UnitGameCatalog.Count;

    // The data of the unit with this template name; null when the game data is not loaded or the unit is a test unit of the server.
    public static UnitGameData? Of(string? templateName)
    {
        Ensure();
        return UnitGameCatalog.Find(templateName);
    }

    // How close a pilot has to come for a quest encounter goal on this unit (see UnitGameCatalog.QuestEncounterDistanceOf).
    public static float QuestEncounterDistance(string? templateName, float fallback)
    {
        Ensure();
        return UnitGameCatalog.QuestEncounterDistanceOf(templateName, QuestEncounterMinimum, fallback);
    }

    private static void Ensure()
    {
        if (!ConfigBinary.Loaded) return;
        lock (gate)
        {
            if (loadedFrom == ConfigBinary.LoadedPath) return;
            loadedFrom = ConfigBinary.LoadedPath;
            Build();
        }
    }

    private static void Build()
    {
        QuestEncounterMinimum = ConfigBinary.Get("global")["questEncounterDistanceMin"].AsFloat(22f);

        // tierConfig.healthTiers: [{ tier, value }, ...] by tier.
        var tiers = new SortedDictionary<int, float>();
        foreach (ConfigNode tier in ConfigBinary.Get("tierConfig")["healthTiers"].Items)
            tiers[tier["tier"].AsInt(0)] = tier["value"].AsFloat(1f);
        var healthTiers = new List<float>(tiers.Values);

        var built = new Dictionary<string, UnitGameData>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ConfigNode> file in ConfigBinary.WithPrefix("Units/"))
        {
            IEnumerable<ConfigNode> unitNodes = file.Value.IsList ? file.Value.Items : new[] { file.Value };
            foreach (ConfigNode unit in unitNodes)
            {
                string name = unit["templateName"].AsString("");
                if (name.Length == 0) continue;
                int tier = Math.Max(0, unit["tier"].AsInt(0));
                built[name] = UnitGameData.Read(name, new NodeFields(unit), UnitGameCatalog.HealthMultiplierOf(healthTiers, tier));
            }
        }
        UnitGameCatalog.Replace(built);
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
