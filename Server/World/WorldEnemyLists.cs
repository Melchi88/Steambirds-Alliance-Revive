using System.Text.Json;
using System.Text.Json.Serialization;

// The lists of enemies of each region of the open world that the host edits (the launcher: Server > World map > Enemies).
//
// The game's own lists (WorldEnemyPools.Build, from the units filed by region in the configBinary) are the default. world-enemies.json
// holds what the host changed; a region that is not in the file keeps the game's lists. For a region in the file:
//   "groups": the groups of enemies a spawn site of the region picks from. Each group has "leaders" and "members" (a group of one
//             leader and followers) or "solo": true (one enemy of "members" alone). When "groups" is missing the game's groups stay.
//             "counts" ({unit: how many}) makes the group exact: how many of each unit it creates each time.
//   "ai":     {unit: AI id}: the AI file (Server\ai\brains) each unit of the region runs; a unit that is not in it runs generic_chase.
//             Not kept for a unit that also has "formations": the formation overrides it.
//   "formations": {unit: formation id}: the formation born with that unit when it leads a group or spawns alone.
//             When set, the leader runs that formation's leader AI, ahead of "ai".
//   "boss":   the unit that "spawn boss here" (the launcher's map menu) creates in the region. Empty = the default boss of the region.
//   "minimum": {unit: count}: how many of that unit the biome keeps alive while a player is nearby. A unit that is not in it uses
//             the built-in count (Shared\Maps\WorldBiomeMinimum.cs: City Ruins keeps 2 Five Star leaders and 2 trains; every
//             other boss of a biome stays at 1). 0 = none.
//   "wait":   {unit: seconds}: after one of those dies, how long before the next. A boss waits 120. fivestarleader and
//             trainA01 wait 0. The host's number replaces that. 0 = the next one appears at once.
// The server also writes world-enemy-defaults.json (the game's lists, the boss choices and the zone names) so the launcher can show
// what is default, add to it and go back to it. The key of a region is the tile name of the map: beach, lowlands, lowlands2...
//
// The file is read again when it changes (checked about once per second), like world.json.
public static class WorldEnemyLists
{
    public const string FileName = "world-enemies.json";
    public const string DefaultsFileName = "world-enemy-defaults.json";

    public sealed class GroupEntry
    {
        public string Name { get; set; } = "";
        public bool Solo { get; set; }
        public List<string> Leaders { get; set; } = new List<string>();
        public List<string> Members { get; set; } = new List<string>();
        // How many of each unit the group creates each time (by unit name). Missing = the group is random: a leader and 2 up to
        // groupSizeMax units picked from "members". With it the group is exact: one leader of "leaders" (picked at random) and every
        // unit of "members", each as many times as it says here (a unit that is not in it counts as 1; 0 = none).
        public Dictionary<string, int>? Counts { get; set; }
    }

    public sealed class RegionEntry
    {
        public string Boss { get; set; } = "";
        public List<GroupEntry>? Groups { get; set; }
        // The AI of each unit of the region (by the game's unit name). Missing = the default AI of the open world.
        public Dictionary<string, string>? Ai { get; set; }
        // The formation born with each unit when that unit leads a group or spawns alone. When set, it overrides Ai
        // for that unit: the leader runs the formation's leader AI. Missing = the AI's formation, or the one bound
        // to the unit when the AI is generic.
        public Dictionary<string, string>? Formations { get; set; }
        // How many of each unit the biome keeps alive while a player is nearby. A unit that is not in it uses the built-in
        // count (WorldBiomeMinimum). 0 = the host turned that built-in off.
        public Dictionary<string, int>? Minimum { get; set; }
        // Seconds after a kept unit dies before another is spawned. Missing = the built-in wait (120 for a boss, 0 for the
        // Five Star and the train). 0 = at once.
        public Dictionary<string, int>? Wait { get; set; }
    }

    // Seconds to wait after this kept unit dies. The host's number wins over the built-in wait.
    public static int WaitSeconds(string regionName, string unit)
    {
        bool boss = false;
        WorldData.Region? region = WorldData.Regions.FirstOrDefault(r => r.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase));
        if (region != null && WorldEnemyPools.BossChoicesFor(region).Any(b => b.Name.Equals(unit, StringComparison.OrdinalIgnoreCase)))
            boss = true;
        string chosen = Of(regionName)?.Boss ?? "";
        if (chosen.Length > 0 && chosen.Equals(unit, StringComparison.OrdinalIgnoreCase)) boss = true;
        return SteambirdsShared.WorldBiomeMinimum.ResolveWait(unit, Of(regionName)?.Wait, boss);
    }

    // How many of each unit this biome keeps alive. Built-in counts win over the default of 1 for each boss of the biome.
    // The host's number, 0 included, replaces both.
    public static List<(string Unit, int Count)> Minimums(string regionName)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach ((string unit, int count) in SteambirdsShared.WorldBiomeMinimum.BuiltInOf(regionName))
            map[unit] = count;
        WorldData.Region? region = WorldData.Regions.FirstOrDefault(r => r.Name.Equals(regionName, StringComparison.OrdinalIgnoreCase));
        if (region != null)
        {
            foreach (WorldEnemyPools.BossGroup boss in WorldEnemyPools.BossChoicesFor(region))
            {
                if (boss.Name.Length > 0 && !map.ContainsKey(boss.Name))
                    map[boss.Name] = SteambirdsShared.WorldBiomeMinimum.BossDefault;
            }
        }
        Dictionary<string, int>? host = Of(regionName)?.Minimum;
        if (host != null)
        {
            foreach (KeyValuePair<string, int> pair in host)
                map[pair.Key] = Math.Clamp(pair.Value, 0, SteambirdsShared.WorldBiomeMinimum.Max);
        }
        return map.Where(p => p.Value > 0).Select(p => (p.Key, p.Value)).ToList();
    }

    // The most units of one kind a group creates each time.
    public const int MaxCount = 30;

    // The AI every open-world unit runs unless the host picked another one.
    public const string DefaultAi = "generic_chase";

    public sealed class FileContent
    {
        public string Note { get; set; } = "";
        public Dictionary<string, RegionEntry> Regions { get; set; } = new Dictionary<string, RegionEntry>(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly object gate = new object();
    private static FileContent current = new FileContent();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static bool existed;

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);
    public static string DefaultsPath => Path.Combine(Directory.GetCurrentDirectory(), DefaultsFileName);

    // What the host changed, read again when the file changes.
    public static FileContent Current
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

    // The entry of a region (by its tile name), or null when the host did not change it.
    public static RegionEntry? Of(string regionName)
    {
        return Current.Regions.TryGetValue(regionName, out RegionEntry? entry) ? entry : null;
    }

    // The AI the host picked for a unit in a region (null = none picked).
    public static string? HostAi(string regionName, string unit)
    {
        Dictionary<string, string>? choices = Of(regionName)?.Ai;
        return choices != null && choices.TryGetValue(unit, out string? id) && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;
    }

    // The AI a unit of a region runs: the one the host picked for it in that region, or the default.
    public static string AiFor(string regionName, string unit)
    {
        Dictionary<string, string>? choices = Of(regionName)?.Ai;
        if (choices != null && choices.TryGetValue(unit, out string? id) && !string.IsNullOrWhiteSpace(id)) return id.Trim();
        return DefaultAi;
    }

    // The formation the host picked for a unit in a region (null = none picked; the AI or the unit binding decides).
    public static string? HostFormation(string regionName, string unit)
    {
        Dictionary<string, string>? choices = Of(regionName)?.Formations;
        return choices != null && choices.TryGetValue(unit, out string? id) && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;
    }

    private static void ReloadIfChanged()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                if (existed) current = new FileContent();
                existed = false;
                readAt = DateTime.MinValue;
                return;
            }
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;
            existed = true;
            FileContent? read = JsonSerializer.Deserialize<FileContent>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.Regions = new Dictionary<string, RegionEntry>(read.Regions ?? new Dictionary<string, RegionEntry>(), StringComparer.OrdinalIgnoreCase);
            foreach (RegionEntry entry in read.Regions.Values.Where(e => e != null))
            {
                entry.Boss = (entry.Boss ?? "").Trim();
                if (entry.Ai != null)
                    entry.Ai = new Dictionary<string, string>(entry.Ai.Where(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value))
                        .ToDictionary(p => p.Key.Trim(), p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
                if (entry.Formations != null)
                    entry.Formations = new Dictionary<string, string>(entry.Formations.Where(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value))
                        .ToDictionary(p => p.Key.Trim(), p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
                if (entry.Minimum != null)
                    entry.Minimum = entry.Minimum.Where(p => !string.IsNullOrWhiteSpace(p.Key))
                        .ToDictionary(p => p.Key.Trim(), p => Math.Clamp(p.Value, 0, SteambirdsShared.WorldBiomeMinimum.Max), StringComparer.OrdinalIgnoreCase);
                if (entry.Wait != null)
                    entry.Wait = entry.Wait.Where(p => !string.IsNullOrWhiteSpace(p.Key))
                        .ToDictionary(p => p.Key.Trim(), p => Math.Clamp(p.Value, 0, SteambirdsShared.WorldBiomeMinimum.MaxWait), StringComparer.OrdinalIgnoreCase);
                if (entry.Groups == null) continue;
                entry.Groups.RemoveAll(g => g == null);
                foreach (GroupEntry group in entry.Groups)
                {
                    group.Name ??= "";
                    group.Leaders = (group.Leaders ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
                    group.Members = (group.Members ?? new List<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
                    if (group.Counts != null)
                        group.Counts = group.Counts.Where(p => !string.IsNullOrWhiteSpace(p.Key))
                            .ToDictionary(p => p.Key.Trim(), p => Math.Clamp(p.Value, 0, MaxCount), StringComparer.OrdinalIgnoreCase);
                }
            }
            read.Regions = read.Regions.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            current = read;
            WorldEnemyPools.Log("[world] " + FileName + " read: " + read.Regions.Count + " region(s) changed by the host" +
                (read.Regions.Count == 0 ? "" : " (" + string.Join(", ", read.Regions.Keys) + ")"));
        }
        catch (Exception e)
        {
            WorldEnemyPools.Log("[world] error in " + FileName + " (" + e.Message + "): keeping the previous lists");
        }
    }

    // Writes world-enemy-defaults.json: for each region of the map its zone, tier, the game's groups and the boss choices.
    public static void WriteDefaults(IEnumerable<WorldData.Region> regions, Action<string, string> log)
    {
        try
        {
            var file = new Dictionary<string, object>();
            foreach (WorldData.Region region in regions.OrderBy(r => r.SortOrder))
            {
                List<WorldEnemyPools.Family> groups = WorldEnemyPools.DefaultsFor(region);
                file[region.Name] = new
                {
                    zone = region.ZoneName,
                    tier = region.Tier,
                    boss = WorldEnemyPools.DefaultBossFor(region) ?? "",
                    bossChoices = WorldEnemyPools.BossChoicesFor(region).Select(b => b.Name).ToList(),
                    bosses = WorldEnemyPools.BossChoicesFor(region).Select(b => new { name = b.Name, parts = b.Parts }).ToList(),
                    groups = groups.Select(g => new GroupEntry
                    {
                        Name = g.Name,
                        Solo = g.Solo,
                        Leaders = g.Leaders.ToList(),
                        Members = g.Members.ToList()
                    }).ToList()
                };
            }
            string text = JsonSerializer.Serialize(new { note = "Written by the server: the game's own enemy lists of each region. Edit world-enemies.json, not this file.", regions = file }, WriteOptions);
            string temporary = DefaultsPath + ".tmp";
            File.WriteAllText(temporary, text);
            File.Move(temporary, DefaultsPath, overwrite: true);
        }
        catch (Exception e)
        {
            log("WORLD", "could not write " + DefaultsFileName + ": " + e.Message);
        }
    }
}
