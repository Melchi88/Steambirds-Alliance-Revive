using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsShared;

namespace SteambirdsLauncher.Core;

// The entering and joining rules of server\dungeons.json (read by Dungeons\DungeonCatalog.Rules.cs; limits and the game's own numbers in
// Shared\Maps\DungeonEntryRules.cs): whether the dungeons are open, the pilots per run and the join window of every dungeon and of one
// that has its own, and how the carriers items open behave. Saving writes only these keys; everything else in the file is kept.
public static class DungeonRulesFile
{
    public sealed class Row
    {
        public string Type = "";
        public string Label = "";
        public int? MaxPlayers;            // the entry's own "maxPlayers" (null = the number of all the dungeons)
        public double? JoinWindow;         // the entry's own "joinWindowSeconds" (null = the number of all the dungeons)
        public int? FriendJoinExtra;       // the entry's own "friendJoinExtra" (null = the number of all the dungeons)
    }

    public sealed class Rules
    {
        public bool DungeonsOpen = true;                                           // "dungeonsOpen"
        public int MaxPlayers = DungeonEntryRules.PlayersDefault;                  // "maxPlayers"
        public double JoinWindow = DungeonEntryRules.JoinWindowDefault;            // "joinWindowSeconds"
        public int FriendJoinExtra = DungeonEntryRules.FriendJoinExtraDefault;     // "friendJoinExtra"
        public double PortalOpen = DungeonEntryRules.PortalOpenDefault;            // "portalOpenSeconds"
        public double DuplicateRadius = DungeonEntryRules.DuplicateRadiusDefault;  // "portalDuplicateRadius"
        public double DuplicateSeconds = DungeonEntryRules.DuplicateSecondsDefault;// "portalDuplicateSeconds"
        public List<Row> Rows { get; } = new List<Row>();
    }

    private static readonly JsonNodeOptions NodeOptions = new JsonNodeOptions { PropertyNameCaseInsensitive = true };

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string FilePath => DungeonCatalogFile.FilePath;

    public static bool Exists => DungeonCatalogFile.Exists;

    public static Rules Load()
    {
        JsonObject root = ReadRoot(out _);
        var rules = new Rules
        {
            DungeonsOpen = GetBool(root, "dungeonsOpen", true),
            MaxPlayers = DungeonEntryRules.ClampPlayers((int)GetNumber(root, "maxPlayers", DungeonEntryRules.PlayersDefault)),
            JoinWindow = DungeonEntryRules.ClampJoinWindow((float)GetNumber(root, "joinWindowSeconds", DungeonEntryRules.JoinWindowDefault)),
            FriendJoinExtra = DungeonEntryRules.ClampFriendJoinExtra((int)GetNumber(root, "friendJoinExtra", DungeonEntryRules.FriendJoinExtraDefault)),
            PortalOpen = DungeonEntryRules.ClampPortalOpen((float)GetNumber(root, "portalOpenSeconds", DungeonEntryRules.PortalOpenDefault)),
            DuplicateRadius = DungeonEntryRules.ClampDuplicateRadius((float)GetNumber(root, "portalDuplicateRadius", DungeonEntryRules.DuplicateRadiusDefault)),
            DuplicateSeconds = DungeonEntryRules.ClampDuplicateSeconds((float)GetNumber(root, "portalDuplicateSeconds", DungeonEntryRules.DuplicateSecondsDefault))
        };
        if (root["dungeons"] is JsonArray list)
        {
            foreach (JsonNode? node in list)
            {
                if (node is not JsonObject entry) continue;
                string type = GetString(entry, "type", "");
                if (type.Length == 0) continue;
                string name = GetString(entry, "name", "");
                rules.Rows.Add(new Row
                {
                    Type = type,
                    Label = name.Length > 0 ? name : type,
                    MaxPlayers = entry["maxPlayers"] != null ? DungeonEntryRules.ClampPlayers((int)GetNumber(entry, "maxPlayers", 0)) : null,
                    JoinWindow = entry["joinWindowSeconds"] != null ? DungeonEntryRules.ClampJoinWindow((float)GetNumber(entry, "joinWindowSeconds", 0)) : null,
                    FriendJoinExtra = entry["friendJoinExtra"] != null ? DungeonEntryRules.ClampFriendJoinExtra((int)GetNumber(entry, "friendJoinExtra", 0)) : null
                });
            }
        }
        return rules;
    }

    // Writes these keys into the current file (read again now, so changes made meanwhile by hand to other keys are kept).
    public static void Save(Rules rules)
    {
        JsonObject root = ReadRoot(out bool hasBom);
        root["dungeonsOpen"] = rules.DungeonsOpen;
        root["maxPlayers"] = rules.MaxPlayers;
        root["joinWindowSeconds"] = Math.Round(rules.JoinWindow, 2);
        root["friendJoinExtra"] = rules.FriendJoinExtra;
        root["portalOpenSeconds"] = Math.Round(rules.PortalOpen, 2);
        root["portalDuplicateRadius"] = Math.Round(rules.DuplicateRadius, 2);
        root["portalDuplicateSeconds"] = Math.Round(rules.DuplicateSeconds, 2);
        if (root["dungeons"] is JsonArray list)
        {
            foreach (Row row in rules.Rows)
            {
                JsonObject? entry = list.OfType<JsonObject>()
                    .FirstOrDefault(o => string.Equals(GetString(o, "type", ""), row.Type, StringComparison.OrdinalIgnoreCase));
                if (entry == null) continue;
                // An empty cell means "the same as all the dungeons": the key goes away instead of repeating that number.
                if (row.MaxPlayers.HasValue) entry["maxPlayers"] = row.MaxPlayers.Value;
                else entry.Remove("maxPlayers");
                if (row.JoinWindow.HasValue) entry["joinWindowSeconds"] = Math.Round(row.JoinWindow.Value, 2);
                else entry.Remove("joinWindowSeconds");
                if (row.FriendJoinExtra.HasValue) entry["friendJoinExtra"] = row.FriendJoinExtra.Value;
                else entry.Remove("friendJoinExtra");
            }
        }
        TextFiles.WriteAtomic(FilePath, root.ToJsonString(WriteOptions), hasBom);
    }

    private static JsonObject ReadRoot(out bool hasBom)
    {
        string text = TextFiles.ReadKeepingBom(FilePath, out hasBom);
        JsonNode? node = JsonNode.Parse(text, NodeOptions, JsoncFile.ParseOptions);
        return node as JsonObject ?? throw new FormatException(L.F("{0} is not a JSON object", DungeonCatalogFile.FileName));
    }

    private static string GetString(JsonObject obj, string key, string fallback)
    {
        if (obj[key] is JsonValue value && value.TryGetValue(out string? text) && text != null) return text;
        return fallback;
    }

    private static bool GetBool(JsonObject obj, string key, bool fallback)
    {
        if (obj[key] is JsonValue value && value.TryGetValue(out bool flag)) return flag;
        return fallback;
    }

    private static double GetNumber(JsonObject obj, string key, double fallback)
    {
        if (obj[key] is JsonValue value)
        {
            if (value.TryGetValue(out double number)) return number;
            if (value.TryGetValue(out string? text) &&
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)) return parsed;
        }
        return fallback;
    }
}
