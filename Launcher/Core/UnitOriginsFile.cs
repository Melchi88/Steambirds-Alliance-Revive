using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteambirdsLauncher.Core;

// Where one unit of the game belongs: the dungeons and the biomes of the open world that use it, and whether it is a "generic" unit
// (a test or command unit that is part of no dungeon).
internal sealed class UnitOrigin
{
    public HashSet<string> Dungeons { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> World { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public bool Generic { get; set; }
    // Folder of a unit that is in no dungeon and no biome (UnitLeftoverCategories). Empty = classify from the name.
    public string Category { get; set; } = "";
    // Default AI of this unit when a dungeon type or another place with no AI of its own does not name one. Empty = the page default.
    public string Ai { get; set; } = "";
    // The crowd resistance the host set for this unit (SteambirdsShared.UnitResistance): "none", "original" or a formula of x, the pilots
    // near it. Empty = not set: the ladder of its AI file, else the default of its role.
    public string Resistance { get; set; } = "";
    // How far a pilot counts for it, in game units (0 = every pilot of the room). Null = the default of the file (30).
    public float? ResistanceRadius { get; set; }

    // Keys of the entry this version does not know: kept when the file is saved.
    public JsonObject? Extra { get; set; }

    public bool Any => Generic || Dungeons.Count > 0 || World.Count > 0;
}

// A place a unit can come from: a dungeon (id = the map file without "dungeon_", "tutorial" for the tutorial) or a biome (the region key).
internal sealed record UnitPlace(string Id, string Label);

// server\unit-origins.json: where each unit of the game comes from. It governs what the unit pickers of the launcher list under
// "Dungeons > <dungeon>", "World > <biome>" and "Generic" (EnemyAi\AiUnitOrigins.Build); the units a map or a world list already uses
// keep working whatever this file says. The server reads two things from it: the default AI (options.defaultAi, and a unit's "ai") and the
// crowd resistance of each unit ("resistance", "resistanceRadius"; options.resistanceRadius is the default radius). docs/enemy-ai.md and
// docs/enemies.md describe it.
//
//   {
//     "format": "steambirds-unit-origins", "version": 1,
//     "options": { "showAllGameUnits": true, "showGeneric": true, "showUnassigned": true, "defaultAi": "generic_chase", "resistanceRadius": 30 },
//     "units": { "<unit name>": { "dungeons": ["bomb"], "world": ["lowlands"], "generic": false, "category": "wrecks", "ai": "generic_circle",
//                                 "resistance": "lower(110-(x*10),10)", "resistanceRadius": 30 } }
//   }
//
// Saving keeps every key this version does not know (top level, "options" and each unit).
internal sealed class UnitOriginsFile
{
    public const string FileName = "unit-origins.json";
    public const string FormatName = "steambirds-unit-origins";
    public const int FormatVersion = 1;
    public const string TutorialId = "tutorial";
    // Not a biome of the map: the "world" entry of the targets of the tutorial missions played in the open world (tut_02, tut_04).
    public const string TutorialMissionsBiome = "tutorial";
    // Not a biome of the map: the event bosses of world.json, which appear anywhere in the open world.
    public const string EventBossesBiome = "events";

    public static string FilePath => LauncherPaths.ServerFile(FileName);

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private JsonObject root = new JsonObject();
    private bool hasBom;

    // The unit pickers show the "All game units" folder (every unit once, with no AI of its own).
    public bool ShowAllGameUnits { get; set; } = true;
    // ... the "Generic" folder.
    public bool ShowGeneric { get; set; } = true;
    // ... folders of the units that have no dungeon and no biome, grouped by category (so no unit is ever out of sight).
    public bool ShowUnassigned { get; set; } = true;
    // The AI a unit runs when a dungeon type, a summon or another place with no AI of its own does not name one.
    public string DefaultAi { get; set; } = SteambirdsShared.DefaultUnitAi.BuiltIn;
    // How far a pilot counts for the crowd resistance of a unit that gives no radius of its own (read only: edit it in the file).
    public float ResistanceRadius { get; private set; } = SteambirdsShared.UnitResistance.DefaultRadius;

    public Dictionary<string, UnitOrigin> Units { get; } = new Dictionary<string, UnitOrigin>(StringComparer.OrdinalIgnoreCase);

    // The file, or null when it does not exist or cannot be read (the pickers then list what they always listed). "error" says why when
    // the file exists but is not usable.
    public static UnitOriginsFile? TryLoad(out string error)
    {
        error = "";
        if (!File.Exists(FilePath)) return null;
        try
        {
            return Parse(TextFiles.ReadKeepingBom(FilePath, out bool bom), bom);
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException || e is FormatException)
        {
            error = e.Message;
            return null;
        }
    }

    public static UnitOriginsFile? TryLoad() => TryLoad(out _);

    public static UnitOriginsFile Parse(string text, bool bom = false)
    {
        JsonNode? node = JsonNode.Parse(text, null, JsoncFile.ParseOptions);
        if (node is not JsonObject top) throw new FormatException(L.F("{0} is not a JSON object", FileName));
        var file = new UnitOriginsFile { root = top, hasBom = bom };
        if (top["options"] is JsonObject options)
        {
            file.ShowAllGameUnits = Flag(options, "showAllGameUnits", true);
            file.ShowGeneric = Flag(options, "showGeneric", true);
            file.ShowUnassigned = Flag(options, "showUnassigned", true);
            if (options["defaultAi"] is JsonValue aiValue && aiValue.TryGetValue(out string? ai) && !string.IsNullOrWhiteSpace(ai))
                file.DefaultAi = ai.Trim();
            if (options["resistanceRadius"] is JsonValue radiusValue && radiusValue.TryGetValue(out float radius) && radius >= 0f && radius <= SteambirdsShared.UnitResistance.MaxRadius)
                file.ResistanceRadius = radius;
        }
        if (top["units"] is JsonObject units)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in units)
            {
                if (pair.Value is not JsonObject entry || pair.Key.Length == 0) continue;
                // Names are not case-sensitive: an entry spelled twice is one unit.
                if (!file.Units.TryGetValue(pair.Key, out UnitOrigin? origin)) origin = new UnitOrigin();
                if (Flag(entry, "generic", false)) origin.Generic = true;
                foreach (string id in Strings(entry["dungeons"])) origin.Dungeons.Add(id);
                foreach (string id in Strings(entry["world"])) origin.World.Add(id);
                if (entry["category"] is JsonValue categoryValue && categoryValue.TryGetValue(out string? category) && !string.IsNullOrWhiteSpace(category))
                    origin.Category = category.Trim();
                if (entry["ai"] is JsonValue aiValue && aiValue.TryGetValue(out string? unitAi) && !string.IsNullOrWhiteSpace(unitAi))
                    origin.Ai = unitAi.Trim();
                if (entry["resistance"] is JsonValue resistanceValue && resistanceValue.TryGetValue(out string? resistance) && !string.IsNullOrWhiteSpace(resistance))
                    origin.Resistance = resistance.Trim();
                if (entry["resistanceRadius"] is JsonValue unitRadius && unitRadius.TryGetValue(out float own) && own >= 0f && own <= SteambirdsShared.UnitResistance.MaxRadius)
                    origin.ResistanceRadius = own;
                JsonObject extra = origin.Extra ?? new JsonObject();
                foreach (KeyValuePair<string, JsonNode?> field in entry)
                {
                    if (field.Key is "dungeons" or "world" or "generic" or "category" or "ai" or "resistance" or "resistanceRadius") continue;
                    extra[field.Key] = field.Value?.DeepClone();
                }
                origin.Extra = extra.Count > 0 ? extra : null;
                file.Units[pair.Key] = origin;
            }
        }
        return file;
    }

    private static bool Flag(JsonObject obj, string key, bool fallback) =>
        obj[key] is JsonValue value && value.TryGetValue(out bool b) ? b : fallback;

    private static IEnumerable<string> Strings(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                if (item is JsonValue v && v.TryGetValue(out string? s) && !string.IsNullOrWhiteSpace(s)) yield return s.Trim();
            }
        }
    }

    // ------------------------------------------------------------------ questions

    public bool IsInDungeon(string unit, string dungeon) => Units.TryGetValue(unit, out UnitOrigin? o) && o.Dungeons.Contains(dungeon);
    public bool IsInBiome(string unit, string biome) => Units.TryGetValue(unit, out UnitOrigin? o) && o.World.Contains(biome);
    public bool IsGeneric(string unit) => Units.TryGetValue(unit, out UnitOrigin? o) && o.Generic;
    public bool IsAssigned(string unit) => Units.TryGetValue(unit, out UnitOrigin? o) && o.Any;

    public List<string> UnitsOfDungeon(string dungeon) => Select(o => o.Dungeons.Contains(dungeon));
    public List<string> UnitsOfBiome(string biome) => Select(o => o.World.Contains(biome));
    public List<string> GenericUnits() => Select(o => o.Generic);

    // The leftover category of a unit: the one stored on it, else the one its name and flags give.
    public string CategoryOf(string unit, bool wall, bool player, bool boss, bool armed)
    {
        string stored = Units.TryGetValue(unit, out UnitOrigin? origin) ? origin.Category : "";
        return SteambirdsShared.UnitLeftoverCategories.Of(unit, wall, player, boss, armed, stored);
    }

    private List<string> Select(Func<UnitOrigin, bool> test) =>
        Units.Where(p => test(p.Value)).Select(p => p.Key).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    // Every dungeon id the file mentions.
    public IEnumerable<string> DungeonIds() => Units.Values.SelectMany(o => o.Dungeons).Distinct(StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ changes

    public UnitOrigin Origin(string unit)
    {
        if (!Units.TryGetValue(unit, out UnitOrigin? origin))
        {
            origin = new UnitOrigin();
            Units[unit] = origin;
        }
        return origin;
    }

    // A unit the host just put in a dungeon (or a biome) by hand belongs there from now on, so its picker keeps listing it. Does nothing
    // when the file does not exist (the pickers list everything then) and never throws.
    public static void Assign(IEnumerable<string> unitNames, string? dungeon, string? biome)
    {
        try
        {
            UnitOriginsFile? file = TryLoad();
            if (file == null) return;
            bool changed = false;
            foreach (string unit in unitNames.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                UnitOrigin origin = file.Origin(unit.Trim());
                if (dungeon != null && origin.Dungeons.Add(dungeon)) changed = true;
                if (biome != null && origin.World.Add(biome)) changed = true;
            }
            if (changed) file.Save();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // The picker just keeps listing what the file says.
        }
    }

    // ------------------------------------------------------------------ the places a unit can come from

    // The dungeons of the host: every map file "dungeon_<id>.json" (the same list as the picker folders), the tutorial, and the dungeons of
    // dungeons.json that name another map. The label is the dungeon's own name when dungeons.json gives one.
    public static List<UnitPlace> DungeonPlaces()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (DungeonCatalogFile.Dungeon d in DungeonCatalogFile.Load().Dungeons)
            {
                if (d.Map.Length > 0 && d.Name.Length > 0) names[DungeonIdOfMap(d.Map)] = d.Name;
            }
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            // Without dungeons.json the ids are shown as they are.
        }

        var ids = new List<string> { TutorialId };
        if (Directory.Exists(LauncherPaths.MapsFolder))
        {
            foreach (string path in Directory.EnumerateFiles(LauncherPaths.MapsFolder, "dungeon_*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                ids.Add(DungeonIdOfMap(Path.GetFileNameWithoutExtension(path)));
        }
        foreach (string id in names.Keys)
        {
            if (!ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id);
        }
        names.TryAdd(TutorialId, L.T("Tutorial"));
        return ids.Select(id => new UnitPlace(id, names.TryGetValue(id, out string? name) ? name + " (" + id + ")" : id)).ToList();
    }

    // The biomes of the open world, in the order of the map (none until the server has written world-enemy-defaults.json), and the
    // targets of the tutorial missions.
    public static List<UnitPlace> BiomePlaces()
    {
        List<WorldEnemyRegion> regions = WorldEnemyFiles.LoadDefaults(out _) ?? new List<WorldEnemyRegion>();
        List<UnitPlace> places = regions.Select(r => new UnitPlace(r.Key, (r.Zone.Length > 0 ? r.Zone : r.Key) + " (" + r.Key + ")")).ToList();
        places.Add(new UnitPlace(TutorialMissionsBiome, L.T("Tutorial missions")));
        places.Add(new UnitPlace(EventBossesBiome, L.T("Event bosses")));
        return places;
    }

    // "dungeon_bomb" -> "bomb"; "dungeon_rescue_by_ulisesvolador" -> "rescue" (a community version is the same dungeon); a map with
    // another name keeps its name.
    public static string DungeonIdOfMap(string map)
    {
        const string prefix = "dungeon_";
        if (!map.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || map.Length <= prefix.Length) return map;
        string id = map.Substring(prefix.Length);
        int by = id.IndexOf("_by_", StringComparison.OrdinalIgnoreCase);
        return by > 0 ? id.Substring(0, by) : id;
    }

    // The game units a "template" of a map type names: "a|auto:weak|b" is a and b (an auto: choice is picked while the game runs).
    public static IEnumerable<string> TemplateNames(string template)
    {
        foreach (string raw in template.Split('|'))
        {
            string option = raw.Trim();
            if (option.Length > 0 && !option.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) yield return option;
        }
    }

    // ------------------------------------------------------------------ fill from the project

    // Adds what the project already says, and never removes anything: the units of the types of each dungeon map (and of the tutorial),
    // the controllers those maps name, the types of enemies.json that belong to no dungeon (generic), the enemies of each biome of the
    // open world (the lists the host changed, else the game's own), the event bosses, and a category for every leftover unit.
    // Returns how many origins were added; running it again adds 0.
    public int FillFromProject()
    {
        int added = 0;
        void Dungeon(string unit, string id)
        {
            if (unit.Length > 0 && Origin(unit).Dungeons.Add(id)) added++;
        }

        if (Directory.Exists(LauncherPaths.MapsFolder))
        {
            foreach (string path in Directory.EnumerateFiles(LauncherPaths.MapsFolder, "dungeon_*.json"))
            {
                string id = DungeonIdOfMap(Path.GetFileNameWithoutExtension(path));
                foreach (string template in TypeTemplates(path))
                {
                    foreach (string unit in TemplateNames(template)) Dungeon(unit, id);
                }
                foreach (string unit in MapControllers(path)) Dungeon(unit, id);
            }
        }

        foreach (KeyValuePair<string, string> type in EnemyTypeTemplates())
        {
            bool tutorial = type.Key.StartsWith("tutorial_", StringComparison.OrdinalIgnoreCase);
            foreach (string unit in TemplateNames(type.Value))
            {
                if (unit.Length == 0) continue;
                if (tutorial) Dungeon(unit, TutorialId);
                else
                {
                    UnitOrigin origin = Origin(unit);
                    if (!origin.Generic)
                    {
                        origin.Generic = true;
                        added++;
                    }
                }
            }
        }

        List<WorldEnemyRegion>? regions = WorldEnemyFiles.LoadDefaults(out _);
        if (regions != null)
        {
            Dictionary<string, WorldEnemyRegion> edits;
            try
            {
                edits = WorldEnemyFiles.LoadEdits();
            }
            catch (Exception)
            {
                edits = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
            }
            foreach (WorldEnemyRegion region in regions)
            {
                edits.TryGetValue(region.Key, out WorldEnemyRegion? edit);
                var names = new List<string>();
                foreach (WorldEnemyGroup g in edit?.Groups ?? region.Groups ?? new List<WorldEnemyGroup>()) names.AddRange(g.Leaders.Concat(g.Members));
                foreach (WorldBossGroup boss in region.Bosses) names.AddRange(new[] { boss.Name }.Concat(boss.Parts));
                foreach (string unit in names.Where(n => n.Length > 0))
                {
                    if (Origin(unit).World.Add(region.Key)) added++;
                }
            }
        }

        foreach (string unit in EventBossNames())
        {
            if (Origin(unit).World.Add(EventBossesBiome)) added++;
        }

        added += CategorizeLeftovers();
        DropEmpty();
        return added;
    }

    // Gives a category to every game unit that is in no dungeon, no biome and not generic. A category already stored stays.
    private int CategorizeLeftovers()
    {
        int added = 0;
        Dictionary<string, UnitFlags> flags = ReadUnitFlags();
        foreach (KeyValuePair<string, UnitFlags> pair in flags)
        {
            UnitOrigin origin = Origin(pair.Key);
            if (origin.Any) continue;
            if (origin.Category.Length > 0) continue;
            origin.Category = SteambirdsShared.UnitLeftoverCategories.Classify(pair.Key, pair.Value.Wall, pair.Value.Player, pair.Value.Boss, pair.Value.Armed);
            added++;
        }
        return added;
    }

    private readonly record struct UnitFlags(bool Wall, bool Player, bool Boss, bool Armed);

    private static Dictionary<string, UnitFlags> ReadUnitFlags()
    {
        var flags = new Dictionary<string, UnitFlags>(StringComparer.OrdinalIgnoreCase);
        var armed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string path = LauncherPaths.ServerFile(Path.Combine("data", "units_config.txt"));
        if (!File.Exists(path)) return flags;
        try
        {
            foreach (string line in File.ReadLines(path))
            {
                string[] f = line.Split('\t');
                if (f.Length >= 16 && f[0] == "unit")
                    flags[f[1]] = new UnitFlags(f[13] == "1", f[14] == "1", f[15] == "1", false);
                else if (f.Length > 11 && f[0] == "gun" && float.TryParse(f[11], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float damage) && damage > 0)
                    armed.Add(f[1]);
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return flags;
        }
        foreach (string name in armed)
        {
            if (flags.TryGetValue(name, out UnitFlags known)) flags[name] = known with { Armed = true };
        }
        return flags;
    }

    // Controllers named by a dungeon map ("controllers" of a room). A range such as "arenawave_harassers_1..3" is expanded.
    private static IEnumerable<string> MapControllers(string path)
    {
        var found = new List<string>();
        try
        {
            if (JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is not JsonObject top) return found;
            if (top["encounters"] is not JsonArray encounters) return found;
            foreach (JsonNode? encounter in encounters)
            {
                if (encounter is not JsonObject room || room["controllers"] is not JsonArray controllers) continue;
                foreach (JsonNode? item in controllers)
                {
                    if (item is JsonValue v && v.TryGetValue(out string? name) && !string.IsNullOrWhiteSpace(name))
                        found.AddRange(ExpandRange(name.Trim()));
                }
            }
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
        {
        }
        return found;
    }

    private static IEnumerable<string> ExpandRange(string name)
    {
        int dots = name.IndexOf("..", StringComparison.Ordinal);
        if (dots <= 0) { yield return name; yield break; }
        int startDigits = dots;
        while (startDigits > 0 && char.IsDigit(name[startDigits - 1])) startDigits--;
        if (startDigits == dots || !int.TryParse(name.AsSpan(startDigits, dots - startDigits), out int from))
        {
            yield return name;
            yield break;
        }
        if (!int.TryParse(name.AsSpan(dots + 2), out int to) || to < from || to - from > 40)
        {
            yield return name;
            yield break;
        }
        string prefix = name.Substring(0, startDigits);
        for (int n = from; n <= to; n++) yield return prefix + n;
    }

    private static IEnumerable<string> EventBossNames()
    {
        var found = new List<string>();
        string path = LauncherPaths.ServerFile("world.json");
        try
        {
            if (!File.Exists(path) || JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is not JsonObject top)
                return found;
            if (top["eventBossList"] is not JsonArray list) return found;
            foreach (JsonNode? item in list)
            {
                string name = item is JsonObject entry && entry["boss"] is JsonValue v && v.TryGetValue(out string? boss) ? boss ?? ""
                    : item is JsonValue plain && plain.TryGetValue(out string? text) ? text ?? "" : "";
                if (name.Trim().Length > 0) found.Add(name.Trim());
            }
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
        {
        }
        return found;
    }

    // The "template" of every type of a map file.
    private static IEnumerable<string> TypeTemplates(string path)
    {
        var found = new List<string>();
        try
        {
            if (JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is JsonObject top && top["types"] is JsonObject types)
            {
                foreach (KeyValuePair<string, JsonNode?> entry in types)
                {
                    if (entry.Value is JsonObject type && type["template"] is JsonValue v && v.TryGetValue(out string? template) && !string.IsNullOrWhiteSpace(template))
                        found.Add(template);
                }
            }
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            // A map that cannot be read adds nothing.
        }
        return found;
    }

    // type id -> template, for the types of enemies.json.
    private static IEnumerable<KeyValuePair<string, string>> EnemyTypeTemplates()
    {
        var found = new List<KeyValuePair<string, string>>();
        string path = LauncherPaths.ServerFile("enemies.json");
        try
        {
            if (File.Exists(path) && JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is JsonObject top && top["types"] is JsonObject types)
            {
                foreach (KeyValuePair<string, JsonNode?> entry in types)
                {
                    if (entry.Value is JsonObject type && type["template"] is JsonValue v && v.TryGetValue(out string? template) && !string.IsNullOrWhiteSpace(template))
                        found.Add(new KeyValuePair<string, string>(entry.Key, template));
                }
            }
        }
        catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            // enemies.json is not readable now: nothing is added from it.
        }
        return found;
    }

    private void DropEmpty()
    {
        foreach (string name in Units.Where(p => !p.Value.Any && p.Value.Category.Length == 0 && p.Value.Ai.Length == 0 && p.Value.Resistance.Length == 0 && p.Value.Extra == null).Select(p => p.Key).ToList()) Units.Remove(name);
    }

    // ------------------------------------------------------------------ save

    public void Save()
    {
        DropEmpty();
        root["format"] = FormatName;
        root["version"] = FormatVersion;
        root["options"] = Merge(root["options"] as JsonObject, new JsonObject
        {
            ["showAllGameUnits"] = ShowAllGameUnits,
            ["showGeneric"] = ShowGeneric,
            ["showUnassigned"] = ShowUnassigned,
            ["defaultAi"] = string.IsNullOrWhiteSpace(DefaultAi) ? SteambirdsShared.DefaultUnitAi.BuiltIn : DefaultAi.Trim()
        });
        var units = new JsonObject();
        foreach (KeyValuePair<string, UnitOrigin> pair in Units.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var entry = new JsonObject();
            if (pair.Value.Dungeons.Count > 0) entry["dungeons"] = new JsonArray(pair.Value.Dungeons.OrderBy(d => d, StringComparer.OrdinalIgnoreCase).Select(d => (JsonNode?)JsonValue.Create(d)).ToArray());
            if (pair.Value.World.Count > 0) entry["world"] = new JsonArray(pair.Value.World.OrderBy(w => w, StringComparer.OrdinalIgnoreCase).Select(w => (JsonNode?)JsonValue.Create(w)).ToArray());
            if (pair.Value.Generic) entry["generic"] = true;
            if (pair.Value.Category.Length > 0) entry["category"] = pair.Value.Category;
            if (pair.Value.Ai.Length > 0) entry["ai"] = pair.Value.Ai;
            if (pair.Value.Resistance.Length > 0)
            {
                entry["resistance"] = pair.Value.Resistance;
                if (pair.Value.ResistanceRadius.HasValue) entry["resistanceRadius"] = pair.Value.ResistanceRadius.Value;
            }
            if (pair.Value.Extra != null)
            {
                foreach (KeyValuePair<string, JsonNode?> field in pair.Value.Extra) entry[field.Key] = field.Value?.DeepClone();
            }
            units[pair.Key] = entry;
        }
        root["units"] = units;
        TextFiles.WriteAtomic(FilePath, root.ToJsonString(WriteOptions) + Environment.NewLine, hasBom);
    }

    // The values of "update" on top of the keys of "old" (the keys this version does not know stay).
    private static JsonObject Merge(JsonObject? old, JsonObject update)
    {
        var result = new JsonObject();
        if (old != null)
        {
            foreach (KeyValuePair<string, JsonNode?> field in old) result[field.Key] = field.Value?.DeepClone();
        }
        foreach (KeyValuePair<string, JsonNode?> field in update) result[field.Key] = field.Value?.DeepClone();
        return result;
    }
}
