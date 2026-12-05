using System.Text.Json;

// Host settings for the Combat Sim (combatsim.json). Created when missing, never replaced by an update
// (server\defaults\ via Build launcher release.ps1). The wave lists live here, not in C#.

static class CombatSimSettings
{
    public const string FileName = "combatsim.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly object gate = new object();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static FileBody current = new FileBody();
    private static Action<string, string> log = (_, _) => { };

    public sealed class UnitLine
    {
        public string Role { get; set; } = "";
        public string Template { get; set; } = "";
        public int Count { get; set; } = 1;
        public bool Boss { get; set; }
    }

    public sealed class WaveDef
    {
        public string Name { get; set; } = "";
        public string DamageBuff { get; set; } = "";
        public List<UnitLine> Units { get; set; } = new List<UnitLine>();
    }

    public sealed class VariantRule
    {
        public string Style { get; set; } = "waves";
        public string List { get; set; } = "standard";
    }

    public sealed class RewardRule
    {
        public int Gold { get; set; }
        public string Ingredient { get; set; } = "";
        public int IngredientAmount { get; set; }
        public int PeriodGold { get; set; }
        public int PeriodIngredient { get; set; }
        public string Trail { get; set; } = "";
    }

    private sealed class FileBody
    {
        public Dictionary<string, List<WaveDef>> Lists { get; set; } = new Dictionary<string, List<WaveDef>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, VariantRule> Variants { get; set; } = new Dictionary<string, VariantRule>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, RewardRule> Rewards { get; set; } = new Dictionary<string, RewardRule>(StringComparer.OrdinalIgnoreCase);
    }

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    public static void Start(Action<string, string> logTo)
    {
        log = logTo;
        if (!File.Exists(FilePath))
        {
            try
            {
                File.WriteAllText(FilePath, DefaultFileText);
                log("COMBATSIM", FilePath + " created with the default waves and rewards");
            }
            catch (Exception e)
            {
                log("COMBATSIM", "could not create " + FilePath + ": " + e.Message);
            }
        }
        Reload(true);
    }

    public static bool Climb(string variantId)
    {
        Touch();
        return Style(variantId) == "climb";
    }

    public static bool Survival(string variantId)
    {
        Touch();
        return Style(variantId) == "survival";
    }

    public static IReadOnlyList<WaveDef> Waves(string variantId)
    {
        Touch();
        lock (gate)
        {
            string list = "standard";
            if (current.Variants.TryGetValue(variantId, out VariantRule? rule) && rule.List.Length > 0)
                list = rule.List;
            if (current.Lists.TryGetValue(list, out List<WaveDef>? waves) && waves.Count > 0)
                return waves;
            if (current.Lists.TryGetValue("standard", out List<WaveDef>? fallback))
                return fallback;
            return Array.Empty<WaveDef>();
        }
    }

    public static RewardRule RewardsFor(bool flock)
    {
        Touch();
        lock (gate)
        {
            string key = flock ? "flock" : "solo";
            if (current.Rewards.TryGetValue(key, out RewardRule? rule)) return rule;
            return new RewardRule();
        }
    }

    private static string Style(string variantId)
    {
        lock (gate)
        {
            if (current.Variants.TryGetValue(variantId, out VariantRule? rule) && rule.Style.Length > 0)
                return rule.Style.Trim().ToLowerInvariant();
            return "waves";
        }
    }

    private static void Touch()
    {
        if (DateTime.UtcNow < nextCheck) return;
        nextCheck = DateTime.UtcNow.AddSeconds(1);
        Reload(false);
    }

    private static void Reload(bool atStart)
    {
        lock (gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                DateTime modified = File.GetLastWriteTimeUtc(FilePath);
                if (!atStart && modified == readAt) return;
                readAt = modified;
                FileBody? read = JsonSerializer.Deserialize<FileBody>(File.ReadAllText(FilePath), ReadOptions);
                if (read == null) return;
                read.Lists ??= new Dictionary<string, List<WaveDef>>(StringComparer.OrdinalIgnoreCase);
                read.Variants ??= new Dictionary<string, VariantRule>(StringComparer.OrdinalIgnoreCase);
                read.Rewards ??= new Dictionary<string, RewardRule>(StringComparer.OrdinalIgnoreCase);
                foreach (List<WaveDef> list in read.Lists.Values)
                {
                    foreach (WaveDef wave in list)
                    {
                        wave.Units ??= new List<UnitLine>();
                        wave.DamageBuff ??= "";
                        foreach (UnitLine unit in wave.Units)
                        {
                            if (unit.Count < 1) unit.Count = 1;
                            if (unit.Count > 20) unit.Count = 20;
                            unit.Template ??= "";
                            unit.Role ??= "";
                        }
                    }
                }
                current = read;
                if (atStart)
                {
                    int lists = read.Lists.Count;
                    int waves = read.Lists.Values.Sum(l => l.Count);
                    log("COMBATSIM", FileName + ": " + lists + " wave list(s), " + waves + " wave(s), " + read.Variants.Count + " variant(s)");
                }
            }
            catch (Exception e)
            {
                log("COMBATSIM", "error in " + FilePath + " (" + e.Message + "): keeping the previous waves");
            }
        }
    }

    // Same text as Server\combatsim.json. Written only when the file is missing.
    private const string DefaultFileText =
@"// Combat Sim waves and rewards. A reconstruction. See docs/combat-sim.md.
{
  ""note"": ""Reconstruction of the Combat Sim waves and rewards. Edit the lists; the next run uses the file."",
  ""rewards"": {
    ""solo"": { ""gold"": 250, ""ingredient"": ""ingredient_combatcubegem"", ""ingredientAmount"": 1, ""periodGold"": 750, ""periodIngredient"": 3, ""trail"": ""trail_combatcubes"" },
    ""flock"": { ""gold"": 250, ""ingredient"": ""ingredient_combatsquaregem"", ""ingredientAmount"": 1, ""periodGold"": 750, ""periodIngredient"": 3, ""trail"": ""trail_combatsquares"" }
  },
  ""lists"": {
    ""standard"": [
      { ""name"": ""Wave 1"", ""units"": [ { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Wave 2"", ""units"": [ { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 6 } ] },
      { ""name"": ""Wave 3"", ""units"": [ { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 }, { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 2 } ] },
      { ""name"": ""Wave 4"", ""damageBuff"": ""combatsim_gunDamage50"", ""units"": [ { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 4 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 3 } ] },
      { ""name"": ""Wave 5"", ""damageBuff"": ""combatsim_gunDamage50"", ""units"": [ { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 2 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Wave 6"", ""damageBuff"": ""combatsim_gunDamage100"", ""units"": [ { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 3 }, { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 2 } ] },
      { ""name"": ""Wave 7"", ""damageBuff"": ""combatsim_gunDamage100"", ""units"": [ { ""role"": ""leader"", ""template"": ""arenacloudleader"", ""count"": 1 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 5 } ] },
      { ""name"": ""Wave 8"", ""damageBuff"": ""combatsim_damageReceived25"", ""units"": [ { ""role"": ""leader"", ""template"": ""arenacloudleader"", ""count"": 2 }, { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 2 } ] },
      { ""name"": ""Wave 9"", ""damageBuff"": ""combatsim_gunDamage200"", ""units"": [ { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 1 }, { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 3 } ] },
      { ""name"": ""Wave 10"", ""damageBuff"": ""combatsim_gunDamage200"", ""units"": [ { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 2 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Wave 11"", ""damageBuff"": ""combatsim_damageReceived50"", ""units"": [ { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 4 }, { ""role"": ""leader"", ""template"": ""arenacloudleader"", ""count"": 1 } ] },
      { ""name"": ""Wave 12"", ""damageBuff"": ""combatsim_gunDamage300"", ""units"": [ { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 2 }, { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 2 } ] },
      { ""name"": ""Wave 13"", ""damageBuff"": ""combatsim_gunDamage300"", ""units"": [ { ""role"": ""miniboss"", ""template"": ""arenawhaleshark"", ""count"": 1 }, { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 4 } ] },
      { ""name"": ""Wave 14"", ""damageBuff"": ""combatsim_damageReceived100"", ""units"": [ { ""role"": ""leader"", ""template"": ""arenacloudleader"", ""count"": 2 }, { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 1 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Wave 15"", ""damageBuff"": ""combatsim_gunDamage400"", ""units"": [ { ""role"": ""boss"", ""template"": ""swarmboss"", ""count"": 1, ""boss"": true }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] }
    ],
    ""boss"": [
      { ""name"": ""Boss 1"", ""damageBuff"": ""combatsim_bossBuff_gunDamage50"", ""units"": [ { ""role"": ""boss"", ""template"": ""swarmboss"", ""count"": 1, ""boss"": true } ] },
      { ""name"": ""Boss 2"", ""damageBuff"": ""combatsim_bossBuff_gunDamage50"", ""units"": [ { ""role"": ""boss"", ""template"": ""swarmboss"", ""count"": 1, ""boss"": true }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Boss 3"", ""damageBuff"": ""combatsim_bossBuff_gunDamage100"", ""units"": [ { ""role"": ""boss"", ""template"": ""arenawhaleshark"", ""count"": 1, ""boss"": true }, { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 1 } ] },
      { ""name"": ""Boss 4"", ""damageBuff"": ""combatsim_bossBuff_gunDamage100"", ""units"": [ { ""role"": ""boss"", ""template"": ""swarmboss"", ""count"": 2, ""boss"": true } ] }
    ],
    ""survival"": [
      { ""name"": ""Loop 1"", ""units"": [ { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 5 } ] },
      { ""name"": ""Loop 2"", ""damageBuff"": ""combatsim_gunDamage50"", ""units"": [ { ""role"": ""harasser"", ""template"": ""arenasniper"", ""count"": 3 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 3 } ] },
      { ""name"": ""Loop 3"", ""damageBuff"": ""combatsim_damageReceived25"", ""units"": [ { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 3 } ] },
      { ""name"": ""Loop 4"", ""damageBuff"": ""combatsim_gunDamage100"", ""units"": [ { ""role"": ""leader"", ""template"": ""arenacloudleader"", ""count"": 1 }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] },
      { ""name"": ""Loop 5"", ""damageBuff"": ""combatsim_damageReceived50"", ""units"": [ { ""role"": ""miniboss"", ""template"": ""arenatetra"", ""count"": 1 }, { ""role"": ""heavy"", ""template"": ""arenatackler"", ""count"": 2 } ] },
      { ""name"": ""Loop 6"", ""damageBuff"": ""combatsim_damageReceived100"", ""units"": [ { ""role"": ""boss"", ""template"": ""swarmboss"", ""count"": 1, ""boss"": true }, { ""role"": ""minion"", ""template"": ""arenaswarm"", ""count"": 4 } ] }
    ]
  },
  ""variants"": {
    ""solo_basic"": { ""style"": ""climb"", ""list"": ""standard"" },
    ""solo_high_tier"": { ""style"": ""waves"", ""list"": ""standard"" },
    ""solo_boss_rush"": { ""style"": ""boss"", ""list"": ""boss"" },
    ""solo_survival"": { ""style"": ""survival"", ""list"": ""survival"" },
    ""guild_basic"": { ""style"": ""climb"", ""list"": ""standard"" },
    ""guild_high_tier"": { ""style"": ""waves"", ""list"": ""standard"" },
    ""guild_boss_rush"": { ""style"": ""boss"", ""list"": ""boss"" },
    ""guild_survival"": { ""style"": ""survival"", ""list"": ""survival"" },
    ""solo_survival_pacifist"": { ""style"": ""survival"", ""list"": ""survival"" },
    ""guild_survival_pacifist"": { ""style"": ""survival"", ""list"": ""survival"" },
    ""test"": { ""style"": ""waves"", ""list"": ""standard"" },
    ""daily_alt"": { ""style"": ""waves"", ""list"": ""standard"" }
  }
}
";
}
