// The status effect that the gun of a unit puts on what it hits, from the game's own unit files: the "effect" (an EffectType name, or the
// "effectId" of a namedEffects preset), "effectAmount", "effectTime" and "effectDamage" of the gun type that the first mount of the unit
// names (its "gunTemplateName"). The gun types of the game are one list by name that the unit files share (the engineer's mines name
// allymine1Gun ... allymine10Gun, which stand in the file of allymine_explode), so every file's gun types are collected first.
//
// Used by the blast of the mines of the engineer and the raptor (Enemies.Allies.cs): "allymine3_explode" slows by 0.56 for 2.8 seconds,
// "allymine10_explode" by 0.70 for 3.5 seconds, and so on, so the level of the mine on the ground (the number in its template name)
// decides how strong the slow is.
public static class GunEffects
{
    public readonly struct Hit
    {
        public readonly int Effect;
        public readonly float Amount;
        public readonly float Seconds;
        public readonly float Damage;

        public Hit(int effect, float amount, float seconds, float damage)
        {
            Effect = effect;
            Amount = amount;
            Seconds = seconds;
            Damage = damage;
        }
    }

    private static readonly object gate = new object();
    private static string loadedFrom = "";
    private static Dictionary<string, Hit> byUnit = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);

    // The effect of the first gun of this unit; false when the game data is not loaded, the unit is unknown or its gun puts no effect.
    public static bool TryOfUnit(string? unit, out Hit hit)
    {
        hit = default;
        if (string.IsNullOrWhiteSpace(unit)) return false;
        Ensure();
        lock (gate)
        {
            return byUnit.TryGetValue(unit.Trim(), out hit);
        }
    }

    // How many units have a gun with an effect (for the log and the tests).
    public static int Count
    {
        get
        {
            Ensure();
            lock (gate) return byUnit.Count;
        }
    }

    private static void Ensure()
    {
        if (!ConfigBinary.Loaded) return;
        lock (gate)
        {
            if (loadedFrom == ConfigBinary.LoadedPath) return;
            loadedFrom = ConfigBinary.LoadedPath;
            byUnit = Build();
        }
    }

    private static Dictionary<string, Hit> Build()
    {
        var gunTypes = new Dictionary<string, ConfigNode>(StringComparer.OrdinalIgnoreCase);
        var firstGun = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ConfigNode> file in ConfigBinary.WithPrefix("Units/"))
        {
            IEnumerable<ConfigNode> unitNodes = file.Value.IsList ? file.Value.Items : new[] { file.Value };
            foreach (ConfigNode unit in unitNodes)
            {
                string name = unit["templateName"].AsString("");
                if (name.Length == 0) continue;
                foreach (ConfigNode gun in unit["gunTypes"].Items)
                {
                    string gunName = gun["name"].AsString("");
                    if (gunName.Length > 0 && !gunTypes.ContainsKey(gunName)) gunTypes[gunName] = gun;
                }
                string mounted = unit["gunMounts"][0]["gunTemplateName"].AsString("");
                if (mounted.Length > 0) firstGun[name] = mounted;
            }
        }

        var built = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in firstGun)
        {
            if (!gunTypes.TryGetValue(pair.Value, out ConfigNode? gun)) continue;
            int effect = NamedEffects.NumberOf(gun["effect"].AsString(""));
            float amount = gun["effectAmount"].AsFloat(0f);
            float seconds = gun["effectTime"].AsFloat(0f);
            float damage = gun["effectDamage"].AsFloat(0f);
            if (effect == 0)
            {
                string preset = gun["effectId"].AsString("");
                if (preset.Length == 0 || !NamedEffects.TryGet(preset, out NamedEffects.Preset named)) continue;
                effect = named.Effect;
                amount = named.Amount;
                seconds = named.Seconds;
                damage = named.Damage;
            }
            if (effect != 0) built[pair.Key] = new Hit(effect, amount, seconds, damage);
        }
        return built;
    }
}
