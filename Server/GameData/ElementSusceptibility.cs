// Elemental weakness and resistance of the game's units, read from the configBinary.
//
// A unit file ("Units/<folder>/<file>") can list "elementSusceptibilityIds" (for example waterWeakness, burnResist). Each id is a table
// of the "namedSusceptibilities" file that maps an element to the multiplier of the elemental damage the unit takes:
//   ...Weakness 2, ...Weak 1.5, ...Resist 0.5, ...ResistMore 0.25, ...Armor 0 (so a flamer takes double from water and half from fire).
// The elements are the game's EffectType names: Burn (fire), Slow (ice), Lightning (shock), Water and Poison. An element the unit does
// not list takes global.defaultElementSusceptibility (0.99). When a unit lists several ids, the first one that names an element wins
// (UnitConfig.PostDeserialize). The client does the same on its own copy of the unit (UnitScript.GetElementSusceptibility); the server
// needs it too because the server keeps the health of its enemies.
//
// Not read here: the "...Secondary" tables (a unit that is burning takes more water damage...) and the susceptibility stat mods of
// buffs and items, which only matter for a unit that carries those effects.
public static class ElementSusceptibility
{
    private static readonly object gate = new object();
    private static string loadedFrom = "";
    private static float defaultValue = 1f;

    // Unit template name (the unit's "templateName") -> element name -> multiplier. A unit with no listed element has an empty table.
    private static Dictionary<string, Dictionary<string, float>> units =
        new Dictionary<string, Dictionary<string, float>>(StringComparer.Ordinal);

    // How many units name at least one element (for the log and the notes).
    public static int UnitsWithTables { get; private set; }

    // The multiplier that the elemental damage of this effect (the game's EffectType number) gets against the unit with this
    // template name. 1 when the game data is not loaded or the unit is not in it (a test unit made by the server).
    public static float Of(string templateName, int effect)
    {
        Ensure();
        lock (gate)
        {
            if (!units.TryGetValue(templateName, out Dictionary<string, float>? table)) return 1f;
            return table.TryGetValue(CopperReader.EffectName(effect), out float value) ? value : defaultValue;
        }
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
        defaultValue = ConfigBinary.Get("global")["defaultElementSusceptibility"].AsFloat(1f);

        var named = new Dictionary<string, Dictionary<string, float>>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ConfigNode> table in ConfigBinary.Get("namedSusceptibilities").Pairs)
        {
            var elements = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, ConfigNode> element in table.Value.Pairs)
                elements[element.Key] = element.Value.AsFloat(defaultValue);
            named[table.Key] = elements;
        }

        var built = new Dictionary<string, Dictionary<string, float>>(StringComparer.Ordinal);
        int withTables = 0;
        foreach (KeyValuePair<string, ConfigNode> file in ConfigBinary.WithPrefix("Units/"))
        {
            IEnumerable<ConfigNode> unitNodes = file.Value.IsList ? file.Value.Items : new[] { file.Value };
            foreach (ConfigNode unit in unitNodes)
            {
                string name = unit["templateName"].AsString("");
                if (name.Length == 0) continue;

                var merged = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
                foreach (string id in unit["elementSusceptibilityIds"].AsStringList())
                {
                    if (!named.TryGetValue(id, out Dictionary<string, float>? elements)) continue;
                    foreach (KeyValuePair<string, float> element in elements) merged.TryAdd(element.Key, element.Value);
                }
                if (merged.Count > 0) withTables++;
                built[name] = merged;
            }
        }

        units = built;
        UnitsWithTables = withTables;
    }
}
