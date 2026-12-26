using System.Globalization;

// The names of the status effects and the "namedEffects" presets of the configBinary.
//
// A gun type of the game can name a preset with "effectId" instead of writing the four numbers (UnitScript / GunMountInfo.effectSpec):
// burnWeak, burnStrong, slowWeak, slowStrong, lightningWeak ... poisonStrong (ten of them, 1 second each: weak 0.3 or 3, strong 0.6 or 6).
// The client resolves a preset before it reports a hit, so the server only meets a preset by name: the chat command /effect and
// the blast of a mine take theirs from here. A preset is the same four values a hit carries: the effect, how strong, for how long and the
// elemental damage.
public static class NamedEffects
{
    public readonly struct Preset
    {
        public readonly string Name;
        public readonly int Effect;
        public readonly float Amount;
        public readonly float Seconds;
        public readonly float Damage;

        public Preset(string name, int effect, float amount, float seconds, float damage)
        {
            Name = name;
            Effect = effect;
            Amount = amount;
            Seconds = seconds;
            Damage = damage;
        }
    }

    // The game's EffectType names with their numbers (the numbers are not consecutive).
    private static readonly (string Name, int Number)[] Names =
    {
        ("slow", 1), ("jam", 2), ("burn", 3), ("silence", 4), ("weaken", 5), ("sicken", 6), ("confuse", 7), ("blind", 8),
        ("shielded", 9), ("scaled", 12), ("lightning", 13), ("water", 14), ("poison", 15), ("bash", 16), ("teleporting", 20),
        // What a player would type.
        ("stun", 7), ("freeze", 1), ("ice", 1), ("fire", 3), ("shield", 9), ("shock", 13)
    };

    // The effect number of a name ("Burn", "burn", "stun", "7"), 0 when there is no such effect.
    public static int NumberOf(string? name)
    {
        string text = (name ?? "").Trim();
        if (text.Length == 0) return 0;
        foreach ((string known, int number) in Names)
        {
            if (string.Equals(known, text, StringComparison.OrdinalIgnoreCase)) return number;
        }
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && EnemyStatus.IsEffect(value) ? value : 0;
    }

    private static readonly object gate = new object();
    private static string loadedFrom = "";
    private static Dictionary<string, Preset> presets = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase);

    public static bool TryGet(string name, out Preset preset)
    {
        Ensure();
        lock (gate)
        {
            return presets.TryGetValue((name ?? "").Trim(), out preset);
        }
    }

    // The names of the presets, in the order of the file (for the help of /effect).
    public static List<string> PresetNames()
    {
        Ensure();
        lock (gate)
        {
            return presets.Values.Select(p => p.Name).ToList();
        }
    }

    private static void Ensure()
    {
        if (!ConfigBinary.Loaded) return;
        lock (gate)
        {
            if (loadedFrom == ConfigBinary.LoadedPath) return;
            loadedFrom = ConfigBinary.LoadedPath;

            var built = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, ConfigNode> pair in ConfigBinary.Get("namedEffects").Pairs)
            {
                int effect = NumberOf(pair.Value["effect"].AsString(""));
                if (effect == 0) continue;
                built[pair.Key] = new Preset(pair.Key, effect, pair.Value["effectAmount"].AsFloat(0f), pair.Value["effectTime"].AsFloat(0f),
                    pair.Value["effectDamage"].AsFloat(0f));
            }
            presets = built;
        }
    }
}
