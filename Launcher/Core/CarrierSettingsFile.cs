using System.Globalization;
using System.Text;
using System.Text.Json;
using SteambirdsShared;

namespace SteambirdsLauncher.Core;

// The dungeon carriers of the open world: world.json "carriers" (the timer) and "carrierDrops" (dropped by enemies), read by the
// server (World\WorldSettings.Sections.cs). Saving only replaces the values the launcher edits; the comments of the file stay.
public sealed class CarrierSettingsFile
{
    // What differs for one dungeon ("carrierDrops.dungeons").
    public sealed class Dungeon
    {
        public bool Enabled { get; set; } = true;
        public int? Tier { get; set; }             // null = the game's own tier
        public bool IsDefault => Enabled && !Tier.HasValue;
    }

    // carriers
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = CarrierDropRules.ModeTimer;
    public double EverySeconds { get; set; } = 180;
    public int MaxAtOnce { get; set; } = 2;
    public double LifetimeSeconds { get; set; } = 600;
    public double MinDistance { get; set; } = 120;
    public double MaxDistance { get; set; } = 900;

    // carrierDrops
    public double Chance { get; set; } = CarrierDropRules.DefaultChance;
    public double BossChance { get; set; } = CarrierDropRules.DefaultBossChance;
    public int TierRange { get; set; } = CarrierDropRules.DefaultTierRange;
    public double TutorialBoost { get; set; } = CarrierDropRules.DefaultTutorialBoost;
    public bool TakeTutorialMission { get; set; } = true;
    public int DropMaxAtOnce { get; set; } = CarrierDropRules.DefaultMaxAtOnce;
    public double CooldownSeconds { get; set; } = CarrierDropRules.DefaultCooldownSeconds;
    public double DropLifetimeSeconds { get; set; } = CarrierDropRules.DefaultLifetimeSeconds;
    public bool NearEnemy { get; set; } = true;
    public double Distance { get; set; } = CarrierDropRules.DefaultDistance;
    public bool CountSummoned { get; set; }
    public bool Announce { get; set; } = true;
    public Dictionary<string, Dungeon> Dungeons { get; } = new Dictionary<string, Dungeon>(StringComparer.OrdinalIgnoreCase);

    public static string FilePath => LauncherPaths.ServerFile("world.json");
    public static bool Exists => File.Exists(FilePath);
    public static DateTime Stamp() => Exists ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;

    public static CarrierSettingsFile Load()
    {
        var result = new CarrierSettingsFile();
        // An older world.json gets the carrierDrops block, so it can be saved.
        WorldFileEnsure.Apply(FilePath, null);
        using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(FilePath), JsoncFile.ParseOptions);
        JsonElement root = document.RootElement;

        if (Child(root, "carriers") is JsonElement c)
        {
            result.Enabled = Flag(c, "enabled", result.Enabled);
            result.Mode = CarrierDropRules.Mode(Text(c, "mode"));
            result.EverySeconds = Number(c, "everySeconds", result.EverySeconds);
            result.MaxAtOnce = (int)Number(c, "maxAtOnce", result.MaxAtOnce);
            result.LifetimeSeconds = Number(c, "lifetimeSeconds", result.LifetimeSeconds);
            result.MinDistance = Number(c, "minDistance", result.MinDistance);
            result.MaxDistance = Number(c, "maxDistance", result.MaxDistance);
        }

        if (Child(root, "carrierDrops") is JsonElement d)
        {
            result.Chance = Number(d, "chance", result.Chance);
            result.BossChance = Number(d, "bossChance", result.BossChance);
            result.TierRange = (int)Number(d, "tierRange", result.TierRange);
            result.TutorialBoost = Number(d, "tutorialBoost", result.TutorialBoost);
            result.TakeTutorialMission = Flag(d, "takeTutorialMission", result.TakeTutorialMission);
            result.DropMaxAtOnce = (int)Number(d, "maxAtOnce", result.DropMaxAtOnce);
            result.CooldownSeconds = Number(d, "cooldownSeconds", result.CooldownSeconds);
            result.DropLifetimeSeconds = Number(d, "lifetimeSeconds", result.DropLifetimeSeconds);
            result.NearEnemy = Flag(d, "nearEnemy", result.NearEnemy);
            result.Distance = Number(d, "distance", result.Distance);
            result.CountSummoned = Flag(d, "countSummoned", result.CountSummoned);
            result.Announce = Flag(d, "announce", result.Announce);
            if (Child(d, "dungeons") is JsonElement dungeons)
            {
                foreach (JsonProperty entry in dungeons.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                    var own = new Dungeon { Enabled = Flag(entry.Value, "enabled", true) };
                    if (entry.Value.TryGetProperty("tier", out JsonElement tier) && tier.ValueKind == JsonValueKind.Number && tier.TryGetInt32(out int number))
                        own.Tier = number;
                    result.Dungeons[entry.Name] = own;
                }
            }
        }
        return result;
    }

    public void Save()
    {
        WorldFileEnsure.Apply(FilePath, null);
        string text = TextFiles.ReadKeepingBom(FilePath, out bool hasBom);

        text = Apply(text, "carriers", new Dictionary<string, string>
        {
            ["enabled"] = JsoncFile.FormatBool(Enabled),
            ["mode"] = JsoncFile.FormatString(CarrierDropRules.Mode(Mode)),
            ["everySeconds"] = Num(EverySeconds),
            ["maxAtOnce"] = Num(MaxAtOnce),
            ["lifetimeSeconds"] = Num(LifetimeSeconds),
            ["minDistance"] = Num(MinDistance),
            ["maxDistance"] = Num(MaxDistance)
        });
        text = Apply(text, "carrierDrops", new Dictionary<string, string>
        {
            ["chance"] = Num(Chance),
            ["bossChance"] = Num(BossChance),
            ["tierRange"] = Num(TierRange),
            ["tutorialBoost"] = Num(TutorialBoost),
            ["takeTutorialMission"] = JsoncFile.FormatBool(TakeTutorialMission),
            ["maxAtOnce"] = Num(DropMaxAtOnce),
            ["cooldownSeconds"] = Num(CooldownSeconds),
            ["lifetimeSeconds"] = Num(DropLifetimeSeconds),
            ["nearEnemy"] = JsoncFile.FormatBool(NearEnemy),
            ["distance"] = Num(Distance),
            ["countSummoned"] = JsoncFile.FormatBool(CountSummoned),
            ["announce"] = JsoncFile.FormatBool(Announce),
            ["dungeons"] = DungeonsText()
        });

        TextFiles.WriteAtomic(FilePath, text, hasBom);
    }

    private static string Apply(string text, string objectKey, Dictionary<string, string> values)
    {
        string result = JsoncFile.ApplyChangesIn(text, objectKey, values, out List<string> missing);
        if (missing.Count > 0) throw new FormatException(L.F("world.json has no \"{0}\" object.", objectKey));
        return result;
    }

    // Only the dungeons that differ from the defaults, one per line.
    private string DungeonsText()
    {
        var lines = new List<string>();
        foreach (KeyValuePair<string, Dungeon> pair in Dungeons.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (pair.Value.IsDefault) continue;
            var parts = new List<string>();
            if (!pair.Value.Enabled) parts.Add("\"enabled\": false");
            if (pair.Value.Tier.HasValue) parts.Add("\"tier\": " + pair.Value.Tier.Value.ToString(CultureInfo.InvariantCulture));
            lines.Add("      " + JsoncFile.FormatString(pair.Key) + ": { " + string.Join(", ", parts) + " }");
        }
        if (lines.Count == 0) return "{}";
        var builder = new StringBuilder("{\n");
        builder.Append(string.Join(",\n", lines)).Append("\n    }");
        return builder.ToString();
    }

    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static JsonElement? Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value : null;

    private static double Number(JsonElement parent, string name, double fallback) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) ? number : fallback;

    private static bool Flag(JsonElement parent, string name, bool fallback) =>
        parent.TryGetProperty(name, out JsonElement value) && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
            ? value.GetBoolean() : fallback;

    private static string Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
