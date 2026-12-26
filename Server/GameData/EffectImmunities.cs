// Which units are immune to which status effects, from the configBinary.
//
// A unit file ("Units/<folder>/<file>") can list "effectImmunities" (211 units do, and the list is always Confuse: the tank, the bosses,
// the trains...). The client gives such a unit a permanent immunity of 1 to the effect (UnitScript, ActiveEffectsList.SetPermanentImmunity):
// the effect is never on for it, so it is not stopped, paints no icon and does not block another effect. The server keeps the health and
// the position of its enemies, so it needs the same list (EnemyStatus.Immunities).
//
// "stunImmunityDamageMultiplier" of the global config (4) belongs here too: UnitScript.GetElementSusceptibility returns it for the Confuse
// damage of a unit that is immune to Confuse, so a stun weapon (the Stunner and its kind) does four times the elemental damage to the units
// it cannot stun.
public static class EffectImmunities
{
    private static readonly object gate = new object();
    private static string loadedFrom = "";
    private static float stunMultiplier = 4f;

    // Unit template name (the unit's "templateName") -> bit n set when the unit is immune to the effect with number n.
    private static Dictionary<string, uint> units = new Dictionary<string, uint>(StringComparer.Ordinal);

    // How many units have at least one immunity (for the log and the notes).
    public static int UnitsWithImmunities { get; private set; }

    // The immunity bits of this unit (0 = none, or the game data is not loaded, or the unit is not in it: a test unit of the server).
    public static uint MaskOf(string templateName)
    {
        Ensure();
        lock (gate)
        {
            return units.TryGetValue(templateName, out uint mask) ? mask : 0u;
        }
    }

    public static bool Has(string templateName, int effect)
    {
        return (uint)effect < 32 && (MaskOf(templateName) & (1u << effect)) != 0;
    }

    // global.stunImmunityDamageMultiplier: the multiplier of the Confuse damage that a unit immune to Confuse takes.
    public static float StunImmunityMultiplier
    {
        get
        {
            Ensure();
            lock (gate) return stunMultiplier;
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
        stunMultiplier = ConfigBinary.Get("global")["stunImmunityDamageMultiplier"].AsFloat(4f);

        var built = new Dictionary<string, uint>(StringComparer.Ordinal);
        int withImmunities = 0;
        foreach (KeyValuePair<string, ConfigNode> file in ConfigBinary.WithPrefix("Units/"))
        {
            IEnumerable<ConfigNode> unitNodes = file.Value.IsList ? file.Value.Items : new[] { file.Value };
            foreach (ConfigNode unit in unitNodes)
            {
                string name = unit["templateName"].AsString("");
                if (name.Length == 0) continue;

                uint mask = 0;
                foreach (string effectName in unit["effectImmunities"].AsStringList())
                {
                    int effect = NamedEffects.NumberOf(effectName);
                    if (effect > 0 && effect < 32) mask |= 1u << effect;
                }
                if (mask == 0) continue;
                built[name] = mask;
                withImmunities++;
            }
        }

        units = built;
        UnitsWithImmunities = withImmunities;
    }
}
