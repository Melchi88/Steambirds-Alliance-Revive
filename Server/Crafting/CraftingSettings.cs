using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings of the Workshop crafting (crafting.json, next to items.json). Created with the defaults on the first start and
// read again when it changes, also while the server runs.
public sealed class CraftingSettings
{
    // false: the Workshop shows no recipe (reforge and supercharge stay, they follow items.json "reforgeEnabled").
    public bool CraftingEnabled { get; set; } = true;

    // Recipe ids the Workshop leaves out (ids of Quests/quests_crafting, for example "NEW_fusion_laser_8").
    public List<string> DisabledRecipes { get; set; } = new List<string>();

    // What a recipe makes, for the recipes whose name does not say it, or to change one. Recipe id -> output.
    public Dictionary<string, CraftOutput> Outputs { get; set; } = new Dictionary<string, CraftOutput>(StringComparer.Ordinal);

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }
}

public static class CraftingSettingsFile
{
    public const string FileName = "crafting.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static CraftingSettings current = new CraftingSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };
    private static readonly object gate = new object();

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Time of the file that was read (changes when the host saves it).
    public static DateTime ReadAt
    {
        get { lock (gate) return readAt; }
    }

    public static CraftingSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged();
                }
                return current;
            }
        }
    }

    public static void Start(Action<string, string> log)
    {
        lock (gate)
        {
            CraftingSettingsFile.log = log;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("CRAFT", FilePath + " created with the default values (edit and save: the server reloads it by itself)");
                }
                catch (Exception e)
                {
                    log("CRAFT", "could not create " + FilePath + ": " + e.Message);
                }
            }
            ReloadIfChanged();
        }
    }

    private static void ReloadIfChanged()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            CraftingSettings? read = JsonSerializer.Deserialize<CraftingSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.DisabledRecipes ??= new List<string>();
            read.Outputs = new Dictionary<string, CraftOutput>(read.Outputs ?? new Dictionary<string, CraftOutput>(), StringComparer.Ordinal);
            current = read;
            log("CRAFT", FilePath + " read: crafting " + (read.CraftingEnabled ? "on" : "off") + ", " + read.DisabledRecipes.Count +
                " recipe(s) turned off, " + read.Outputs.Count + " output(s) listed");
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("CRAFT", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            log("CRAFT", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    private const string DefaultFileText =
@"// Crafting at the Workshop (Rebel City). Save the file and the server reloads it by itself.
// The recipes (what each one costs) are the game's own (Quests/quests_crafting in the configBinary). What each recipe MAKES
// only existed on the original server: the server takes it from the recipe name (""NEW_fusion_laser_8"" makes ""laser_8"",
// ""NEW_craft_trail_boss_avatar"" makes ""trail_boss_avatar""), and a recipe that takes an ingredient pickup item gives
// that ingredient. The list below covers the rest; it can also change any recipe. See docs\crafting.md.
{
  // false: the Workshop shows no recipe (reforge and supercharge stay: items.json ""reforgeEnabled"").
  ""craftingEnabled"": true,

  // Recipe ids the Workshop leaves out. Example: [""NEW_fusion_laser_8"", ""craft_summon_orbitroid""]
  ""disabledRecipes"": [],

  // What a recipe makes. ""type"": ""Item"" (an item id), ""Ingredient"" (an ingredient id) or ""Currency"" (a currency id).
  ""outputs"": {
    // Ingredient bundles: 10 ingredients into one item that can be traded and used to put them back.
    ""craft_catalyst_O_11LOW_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_11LOW_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_O_12LOW_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_12LOW_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_O_13LOW_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_13LOW_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_O_21MID_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_21MID_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_O_22MID_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_22MID_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_O_23MID_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_O_23MID_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_D_bomb_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_D_bomb_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_D_obstacle_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_D_obstacle_x10_trade"", ""amount"": 1 },
    ""craft_catalyst_D_arena1_x10"": { ""type"": ""Item"", ""id"": ""ingredient_catalyst_D_arena1_x10_trade"", ""amount"": 1 },
    // ""Craft: Wake Trail"" (Serene Gems of the Urchin's Sea).
    ""craft_trail_orbitroid_wake"": { ""type"": ""Item"", ""id"": ""trail_wake"", ""amount"": 1 },
    // ""Craft: Pain Idol"": the item that summons the Orbitroid at a T10 Boss Arena.
    ""craft_summon_orbitroid"": { ""type"": ""Item"", ""id"": ""summon_orbitroid"", ""amount"": 1 },
    // Special event ""Deposit Feathers Here!"": 10000 feathers for a Flock Founder Token.
    ""craft_token_of_note"": { ""type"": ""Item"", ""id"": ""create_flock_token"", ""amount"": 1 }
  }
}
";
}
