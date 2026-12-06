using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsAi;

namespace SteambirdsLauncher.Core;

// The enemy lists of the open world, as the server reads them (Server\World\WorldEnemyLists.cs):
//   world-enemy-defaults.json  written by the server: for each region of the map its zone, the game's own groups and the boss choices
//   world-enemies.json         written here: what the host changed. A region that is not in it keeps the game's lists.
// And the requests of the world map (Server\World\WorldServer.Requests.cs): one small file per request in world-requests\, answered in
// world-request-result.json.
public sealed class WorldEnemyGroup
{
    public string Name { get; set; } = "";
    // Solo: one enemy of the list alone (the "members"). Otherwise a leader and its followers.
    public bool Solo { get; set; }
    public List<string> Leaders { get; set; } = new List<string>();
    public List<string> Members { get; set; } = new List<string>();
    // How many of each unit (by name) the group creates each time. Null = a random group (a leader and a few units of the members, the
    // size comes from world.json). With it the group is exact: one leader (picked at random) and every member, each as many times as
    // its entry says (a unit without an entry counts as 1).
    public Dictionary<string, int>? Counts { get; set; }

    public const int MaxCount = 30;

    // How many of a unit the group creates (1 when the group says nothing about it).
    public int CountOf(string unit)
    {
        if (Counts == null) return 1;
        foreach (KeyValuePair<string, int> pair in Counts)
        {
            if (pair.Key.Equals(unit, StringComparison.OrdinalIgnoreCase)) return Math.Clamp(pair.Value, 0, MaxCount);
        }
        return 1;
    }

    public WorldEnemyGroup Copy() => new WorldEnemyGroup
    {
        Name = Name,
        Solo = Solo,
        Leaders = Leaders.ToList(),
        Members = Members.ToList(),
        Counts = Counts == null ? null : new Dictionary<string, int>(Counts, StringComparer.OrdinalIgnoreCase)
    };
}

// A boss of a biome: the unit that is the boss and the parts and minions that come with it.
public sealed class WorldBossGroup
{
    public string Name { get; set; } = "";
    public List<string> Parts { get; set; } = new List<string>();
}

public sealed class WorldEnemyRegion
{
    // The tile name of the region (beach, lowlands, lowlands2...). Not in the file: it is the key.
    [JsonIgnore] public string Key { get; set; } = "";
    public string Zone { get; set; } = "";
    public int Tier { get; set; }
    public string Boss { get; set; } = "";
    public List<string> BossChoices { get; set; } = new List<string>();
    // The bosses of the biome with their parts (the server writes it in world-enemy-defaults.json).
    public List<WorldBossGroup> Bosses { get; set; } = new List<WorldBossGroup>();
    public List<WorldEnemyGroup>? Groups { get; set; }
    // The AI file each unit of the biome runs (unit name -> AI id). A unit that is not in it runs the default AI of the open world.
    public Dictionary<string, string>? Ai { get; set; }
    // The formation born with each unit when it leads a group or spawns alone (unit name -> formation id).
    public Dictionary<string, string>? Formations { get; set; }
    // How many of each unit the biome keeps alive while a player is nearby. Missing unit = the built-in count
    // (WorldBiomeMinimum). 0 turns a built-in minimum off.
    public Dictionary<string, int>? Minimum { get; set; }
    // Seconds after a kept unit dies before another is spawned. Missing = 120 for a boss, 0 for the Five Star and the train.
    public Dictionary<string, int>? Wait { get; set; }
}

public sealed class WorldEnemyFiles
{
    public const string EditsFileName = "world-enemies.json";
    public const string DefaultsFileName = "world-enemy-defaults.json";

    private sealed class RegionsFile
    {
        public string Note { get; set; } = "";
        public Dictionary<string, WorldEnemyRegion> Regions { get; set; } = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string EditsPath => LauncherPaths.ServerFile(EditsFileName);
    public static string DefaultsPath => LauncherPaths.ServerFile(DefaultsFileName);

    // The game's own lists, in the order of the map (null and the reason when the server has not written them yet).
    public static List<WorldEnemyRegion>? LoadDefaults(out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(DefaultsPath))
            {
                error = L.T("The server has not written the game's enemy lists yet. Start the server once (it builds the open world and writes them).");
                return null;
            }
            RegionsFile? file = JsonSerializer.Deserialize<RegionsFile>(TextFiles.ReadShared(DefaultsPath), Options);
            if (file == null || file.Regions.Count == 0)
            {
                error = L.T("world-enemy-defaults.json is empty.");
                return null;
            }
            var list = new List<WorldEnemyRegion>();
            foreach (KeyValuePair<string, WorldEnemyRegion> pair in file.Regions)
            {
                pair.Value.Key = pair.Key;
                pair.Value.Groups ??= new List<WorldEnemyGroup>();
                list.Add(pair.Value);
            }
            return list;
        }
        catch (Exception e)
        {
            error = e.Message;
            return null;
        }
    }

    // What the file keeps of a region the host changed.
    private sealed class EditRegion
    {
        public string Boss { get; set; } = "";
        public List<WorldEnemyGroup>? Groups { get; set; }
        public Dictionary<string, string>? Ai { get; set; }
        public Dictionary<string, string>? Formations { get; set; }
        public Dictionary<string, int>? Minimum { get; set; }
        public Dictionary<string, int>? Wait { get; set; }
    }

    // The AI every open-world unit runs unless one is picked for it (Server\World\WorldEnemyLists.DefaultAi).
    public const string DefaultAi = "generic_chase";

    // The AI a unit of the open world runs when the host picked none. The same rule as the server (WorldServer.Sites EnsureType): the leader
    // AI of the formation bound to the unit (the train, the Sergeant Pup), else the one AI of ai\brains\world made for it (the Ambassador,
    // the Inquisitor), else the default AI of the open world.
    public static string DefaultAiOf(string unit) => DefaultAiResolver()(unit);

    // The same rule for many units at once (a list of every unit of a biome): the AI files are looked at once, not once per unit.
    public static Func<string, string> DefaultAiResolver()
    {
        AiLibrary brains;
        FormationLibrary formations;
        try
        {
            (brains, formations) = DefaultSources();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Text.Json.JsonException)
        {
            // Files being written right now: the default AI until the next read.
            return _ => DefaultAi;
        }
        return unit =>
        {
            string ai = formations.ForUnit(unit)?.LeaderAi ?? "";
            if (ai.Trim().Length > 0) return ai.Trim();
            return brains.WorldAiMadeFor(unit) ?? DefaultAi;
        };
    }

    // The AI files and the formations, read again when one is added, removed or saved (AiLibrary.Signature covers both folders).
    private static AiLibrary? defaultBrains;
    private static FormationLibrary? defaultFormations;
    private static string defaultSignature = "";

    private static (AiLibrary Brains, FormationLibrary Formations) DefaultSources()
    {
        string folder = LauncherPaths.AiFolder;
        string signature = AiLibrary.Signature(folder);
        if (defaultBrains == null || defaultFormations == null || signature != defaultSignature)
        {
            FormationLibrary formations = FormationLibrary.Load(folder);
            // A formations.json next to the server (written by an old version) is still read, like the server does.
            string legacy = LauncherPaths.ServerFile("formations.json");
            if (File.Exists(legacy))
            {
                try { formations.ImportLegacy(TextFiles.ReadShared(legacy)); }
                catch (Exception e) when (e is IOException || e is System.Text.Json.JsonException) { }
            }
            defaultBrains = AiLibrary.Load(folder);
            defaultFormations = formations;
            defaultSignature = signature;
        }
        return (defaultBrains, defaultFormations);
    }

    private sealed class EditsFile
    {
        public string Note { get; set; } = "";
        public Dictionary<string, EditRegion> Regions { get; set; } = new Dictionary<string, EditRegion>(StringComparer.OrdinalIgnoreCase);
    }

    // What the host changed (empty when the file does not exist). Throws when the file cannot be read.
    public static Dictionary<string, WorldEnemyRegion> LoadEdits()
    {
        var result = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(EditsPath)) return result;
        EditsFile? file = JsonSerializer.Deserialize<EditsFile>(TextFiles.ReadShared(EditsPath), Options);
        if (file == null) return result;
        foreach (KeyValuePair<string, EditRegion> pair in file.Regions)
        {
            if (pair.Value == null) continue;
            Dictionary<string, string>? formations = null;
            if (pair.Value.Formations != null)
            {
                formations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> formation in pair.Value.Formations)
                {
                    if (!string.IsNullOrWhiteSpace(formation.Key) && !string.IsNullOrWhiteSpace(formation.Value))
                        formations[formation.Key.Trim()] = formation.Value.Trim();
                }
            }
            Dictionary<string, int>? minimum = null;
            if (pair.Value.Minimum != null)
            {
                minimum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, int> count in pair.Value.Minimum)
                {
                    if (!string.IsNullOrWhiteSpace(count.Key))
                        minimum[count.Key.Trim()] = Math.Clamp(count.Value, 0, SteambirdsShared.WorldBiomeMinimum.Max);
                }
            }
            Dictionary<string, int>? wait = null;
            if (pair.Value.Wait != null)
            {
                wait = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, int> seconds in pair.Value.Wait)
                {
                    if (!string.IsNullOrWhiteSpace(seconds.Key))
                        wait[seconds.Key.Trim()] = Math.Clamp(seconds.Value, 0, SteambirdsShared.WorldBiomeMinimum.MaxWait);
                }
                if (wait.Count == 0) wait = null;
            }
            result[pair.Key] = new WorldEnemyRegion
            {
                Key = pair.Key,
                Boss = pair.Value.Boss ?? "",
                Groups = pair.Value.Groups,
                Ai = pair.Value.Ai,
                Formations = formations,
                Minimum = minimum != null && minimum.Count > 0 ? minimum : null,
                Wait = wait
            };
        }
        return result;
    }

    // The Enemy AI tab set an AI on a unit of a biome (the file is already written when the call happens).
    public static event Action<string, string, string>? BiomeAiChanged;

    // The AI a unit of one biome runs, with the same rule as Server > Open world > Enemies of each biome:
    // the open world's own default is not stored, and a stored AI turns a stored formation off.
    // A region that only gains an "ai" entry keeps the game's groups (Groups stays null).
    // Returns true when "edits" changed.
    public static bool ApplyUnitAi(Dictionary<string, WorldEnemyRegion> edits, string regionKey, string unit, string ai)
    {
        if (regionKey.Length == 0 || unit.Length == 0 || ai.Length == 0) return false;
        bool present = edits.TryGetValue(regionKey, out WorldEnemyRegion? edit);
        bool isDefault = ai.Equals(DefaultAiOf(unit), StringComparison.OrdinalIgnoreCase);
        if (!present)
        {
            if (isDefault) return false;
            edit = new WorldEnemyRegion { Key = regionKey };
            edits[regionKey] = edit;
        }
        edit!.Ai ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool changed = isDefault ? Drop(edit.Ai, unit) : Put(edit.Ai, unit, ai);
        if (!isDefault && Drop(edit.Formations, unit)) changed = true;
        if (edit.Ai.Count == 0) edit.Ai = null;
        if (edit.Formations != null && edit.Formations.Count == 0) edit.Formations = null;
        if (!HasContent(edit))
        {
            if (edits.Remove(regionKey)) changed = true;
        }
        return changed;
    }

    // Writes that AI into world-enemies.json and tells the world page, so a later save there keeps it.
    public static void SetBiomeAi(string regionKey, string unit, string ai)
    {
        regionKey = (regionKey ?? "").Trim();
        unit = (unit ?? "").Trim();
        ai = (ai ?? "").Trim();
        if (regionKey.Length == 0 || unit.Length == 0 || ai.Length == 0) return;
        Dictionary<string, WorldEnemyRegion> edits = LoadEdits();
        if (ApplyUnitAi(edits, regionKey, unit, ai)) SaveEdits(edits);
        BiomeAiChanged?.Invoke(regionKey, unit, ai);
    }

    private static bool Put(Dictionary<string, string> map, string key, string value)
    {
        string? found = null;
        foreach (string existing in map.Keys)
        {
            if (!existing.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            found = existing;
            break;
        }
        if (found != null && found == key && string.Equals(map[found], value, StringComparison.Ordinal)) return false;
        if (found != null) map.Remove(found);
        map[key] = value;
        return true;
    }

    private static bool Drop(Dictionary<string, string>? map, string key)
    {
        if (map == null) return false;
        string? found = null;
        foreach (string existing in map.Keys)
        {
            if (!existing.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            found = existing;
            break;
        }
        return found != null && map.Remove(found);
    }

    private static bool HasContent(WorldEnemyRegion region) =>
        region.Groups != null ||
        !string.IsNullOrWhiteSpace(region.Boss) ||
        (region.Ai != null && region.Ai.Count > 0) ||
        (region.Formations != null && region.Formations.Count > 0) ||
        (region.Minimum != null && region.Minimum.Count > 0) ||
        (region.Wait != null && region.Wait.Count > 0);

    // Writes the file (a region that is back to the game's lists is simply not in "edits").
    public static void SaveEdits(Dictionary<string, WorldEnemyRegion> edits)
    {
        var file = new EditsFile
        {
            Note = "Written by the launcher (Server > Open world > Enemies). A region listed here replaces the game's own enemy lists " +
                   "of that region; a region that is not listed keeps them. See docs/open-world.md."
        };
        foreach (KeyValuePair<string, WorldEnemyRegion> pair in edits)
            file.Regions[pair.Key] = new EditRegion
            {
                Boss = pair.Value.Boss,
                Groups = pair.Value.Groups,
                Ai = pair.Value.Ai != null && pair.Value.Ai.Count > 0 ? pair.Value.Ai : null,
                Formations = pair.Value.Formations != null && pair.Value.Formations.Count > 0 ? pair.Value.Formations : null,
                Minimum = pair.Value.Minimum != null && pair.Value.Minimum.Count > 0 ? pair.Value.Minimum : null,
                Wait = pair.Value.Wait != null && pair.Value.Wait.Count > 0 ? pair.Value.Wait : null
            };
        TextFiles.WriteAtomic(EditsPath, JsonSerializer.Serialize(file, Options), false);
    }
}

// A request to the world server (right click on the map, "Spawn dungeon"), and its answer.
public static class WorldRequests
{
    public const string FolderName = "world-requests";
    public const string ResultFileName = "world-request-result.json";

    public sealed class Result
    {
        public string Id { get; set; } = "";
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
    }

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Folder => LauncherPaths.ServerFile(FolderName);

    // "boss" at a point ("boss": that boss of the biome; null: the biome's boss), or "carrier" of a dungeon type (at a point, or at a
    // random place when x and y are null). Returns the id.
    public static string Send(string action, float? x, float? y, string? dungeon, string? boss = null)
    {
        string id = DateTime.Now.ToString("yyyyMMddHHmmssfff") + "-" + Random.Shared.Next(1000, 9999);
        Directory.CreateDirectory(Folder);
        string text = JsonSerializer.Serialize(new { id, action, x, y, dungeon, boss }, Options);
        TextFiles.WriteAtomic(Path.Combine(Folder, id + ".json"), text, false);
        return id;
    }

    // The answer to a request, or null while the server has not given it.
    public static Result? ReadResult(string id)
    {
        try
        {
            string path = LauncherPaths.ServerFile(ResultFileName);
            if (!File.Exists(path)) return null;
            Result? result = JsonSerializer.Deserialize<Result>(TextFiles.ReadShared(path), Options);
            return result != null && result.Id == id ? result : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Takes back a request the server never picked up (it is not running): so it does not fire when the server starts later.
    public static void Withdraw(string id)
    {
        try
        {
            string path = Path.Combine(Folder, id + ".json");
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception)
        {
            // The server took it at the same moment: fine.
        }
    }
}
