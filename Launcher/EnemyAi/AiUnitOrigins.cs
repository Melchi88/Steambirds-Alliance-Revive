using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// A folder of the unit picker: "Dungeons", then one per dungeon; "World", then one per biome; and so on.
internal sealed class AiUnitGroup
{
    public AiUnitGroup(string title)
    {
        Title = title;
    }

    public string Title { get; }
    public List<AiUnitGroup> Children { get; } = new List<AiUnitGroup>();
    public List<AiUnitChoice> Units { get; } = new List<AiUnitChoice>();

    public IEnumerable<AiUnitChoice> AllUnits() => Units.Concat(Children.SelectMany(c => c.AllUnits()));
}

// Where the units of the Enemy AI tab come from, the same folders the AI files are sorted in (server\ai\brains):
//   Dungeons > <dungeon>   the unit types of each dungeon map (and the tutorial, which is a dungeon)
//   World > <biome>        the enemies of each biome of the open world, with the AI the host picked for each one
//   Generic                the unit types of enemies.json that are not part of a dungeon (tests and commands)
//   All game units         every unit of the game, once (plain: no AI of its own), so none is ever missing from a list
// A unit that lives in several places is listed in each of them, and each entry runs the AI that place gives it.
//
// server\unit-origins.json (Settings > Units, UnitOriginsFile) says which units belong to each dungeon, each biome and "Generic": the
// folders then list exactly those units (a unit that a map type or a world list already uses keeps the AI it runs there; the others are
// plain units). Without the file the folders list what the maps and the lists of the world use, as before. It only governs what can be
// picked: the maps and the world lists are never read through it. Two more folders come from its options: "Unassigned" (units with no
// origin, so none is out of sight) and "All game units".
internal static class AiUnitOrigins
{
    // "dungeonId" / "biomeKey": a picker that works for one dungeon (the units table of its settings form) or one biome (adding enemies to
    // it) lists only that origin, and only when the file exists. "firstDungeon": the dungeon open in the map editor, listed first.
    public static List<AiUnitGroup> Build(string serverFolder, bool armedOnly, AiUnitChoice? mapChoice, string? dungeonId = null, string? biomeKey = null, string? firstDungeon = null)
    {
        var groups = new List<AiUnitGroup>();
        UnitOriginsFile? origins = UnitOriginsFile.TryLoad();
        bool dungeonOnly = origins != null && !string.IsNullOrEmpty(dungeonId);
        bool biomeOnly = origins != null && !string.IsNullOrEmpty(biomeKey);
        bool contextual = dungeonOnly || biomeOnly;

        if (mapChoice != null)
        {
            // The unit the map editor or the open world's enemy list sent here, on top.
            var open = new AiUnitGroup(mapChoice.Label.StartsWith(L.T("world enemy") + ":", StringComparison.Ordinal) ? L.T("Enemy of the open world") : L.T("Map being edited"));
            open.Units.Add(mapChoice);
            groups.Add(open);
        }

        List<AiUnitChoice> enemyTypes = AiUnits.EnemyTypes(Path.Combine(serverFolder, "enemies.json")).ToList();

        if (!biomeOnly)
        {
            var dungeons = new AiUnitGroup(L.T("Dungeons"));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AiUnitGroup tutorial = new AiUnitGroup(UnitOriginsFile.TutorialId);
            foreach (AiUnitChoice type in enemyTypes.Where(t => t.TypeId.StartsWith("tutorial_", StringComparison.OrdinalIgnoreCase)))
                tutorial.Units.Add(type);
            foreach (AiUnitChoice type in tutorial.Units) type.AiFolder = "dungeons/tutorial";
            seen.Add(UnitOriginsFile.TutorialId);
            if (!dungeonOnly || UnitOriginsFile.TutorialId.Equals(dungeonId, StringComparison.OrdinalIgnoreCase))
            {
                if (origins != null) Restrict(tutorial, origins, UnitOriginsFile.TutorialId, armedOnly);
                if (tutorial.Units.Count > 0) dungeons.Children.Add(tutorial);
            }
            foreach (string path in Directory.Exists(Path.Combine(serverFolder, "maps"))
                         ? Directory.EnumerateFiles(Path.Combine(serverFolder, "maps"), "dungeon_*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                         : Enumerable.Empty<string>())
            {
                string name = Path.GetFileNameWithoutExtension(path).Substring("dungeon_".Length);
                seen.Add(name);
                if (dungeonOnly && !name.Equals(dungeonId, StringComparison.OrdinalIgnoreCase)) continue;
                var group = new AiUnitGroup(name);
                foreach (AiUnitChoice type in ReadMapTypes(path, L.T("dungeon") + " " + name, armedOnly)) group.Units.Add(type);
                foreach (AiUnitChoice type in group.Units) type.AiFolder = "dungeons/" + SteambirdsAi.AiCatalog.CleanId(name);
                if (origins != null) Restrict(group, origins, name, armedOnly);
                if (group.Units.Count > 0) dungeons.Children.Add(group);
            }
            if (origins != null)
            {
                // A dungeon of the file that has no map here (yet): its units, as plain units.
                foreach (string id in origins.DungeonIds().Where(id => !seen.Contains(id)).OrderBy(id => id, StringComparer.OrdinalIgnoreCase))
                {
                    if (dungeonOnly && !id.Equals(dungeonId, StringComparison.OrdinalIgnoreCase)) continue;
                    var group = new AiUnitGroup(id);
                    Restrict(group, origins, id, armedOnly);
                    if (group.Units.Count > 0) dungeons.Children.Add(group);
                }
            }
            if (!string.IsNullOrEmpty(firstDungeon))
            {
                AiUnitGroup? first = dungeons.Children.FirstOrDefault(g => g.Title.Equals(firstDungeon, StringComparison.OrdinalIgnoreCase));
                if (first != null)
                {
                    dungeons.Children.Remove(first);
                    dungeons.Children.Insert(0, first);
                }
            }
            if (dungeons.Children.Count > 0) groups.Add(dungeons);
        }

        if (!dungeonOnly)
        {
            AiUnitGroup? world = BuildWorld(armedOnly, origins, biomeOnly ? biomeKey : null);
            if (world != null) groups.Add(world);
        }

        if (!contextual && (origins == null || origins.ShowGeneric))
        {
            var generic = new AiUnitGroup(L.T("Generic"));
            foreach (AiUnitChoice type in enemyTypes.Where(t => !t.TypeId.StartsWith("tutorial_", StringComparison.OrdinalIgnoreCase)))
                generic.Units.Add(type);
            if (origins != null) Restrict(generic, origins, "", armedOnly, genericFolder: true);
            if (generic.Units.Count > 0) groups.Add(generic);
        }

        // Every game unit, once, whether a type uses it or not: a unit is always findable by its own name in the one place the
        // lists of the launcher agree on (the types above are the same units with the AI a place gives them).
        var all = new AiUnitGroup(L.T("All game units"));
        IEnumerable<GameUnit> units = EditorAssets.Current.ListedUnits;
        if (armedOnly) units = units.Where(u => u.Armed);
        List<GameUnit> listed = units.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (GameUnit unit in listed)
            all.Units.Add(new AiUnitChoice { Label = unit.Name, UnitName = unit.Name });

        if (origins != null && origins.ShowUnassigned && !contextual)
        {
            var unassigned = new AiUnitGroup(L.T("Unassigned"));
            foreach (GameUnit unit in listed.Where(u => !origins.IsAssigned(u.Name)))
                unassigned.Units.Add(new AiUnitChoice { Label = unit.Name, UnitName = unit.Name });
            if (unassigned.Units.Count > 0) groups.Add(unassigned);
        }

        bool showAll = origins == null || origins.ShowAllGameUnits || groups.SelectMany(g => g.AllUnits()).All(c => c.UnitName.Length == 0);
        if (groups.SelectMany(g => g.AllUnits()).Count(c => c.UnitName.Length > 0) == 0 && all.Units.Count == 0)
            all.Units.Add(new AiUnitChoice { Label = L.T("(test plane)") });
        if (showAll && all.Units.Count > 0) groups.Add(all);
        return groups;
    }

    // Keeps the types of a folder whose unit is assigned to it, and adds the assigned units no type covers as plain units.
    // "id" is the dungeon of the folder; the Generic folder asks for the units flagged generic.
    private static void Restrict(AiUnitGroup group, UnitOriginsFile origins, string id, bool armedOnly, bool genericFolder = false)
    {
        bool Assigned(string unit) => genericFolder ? origins.IsGeneric(unit) : origins.IsInDungeon(unit, id);

        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<AiUnitChoice>();
        foreach (AiUnitChoice type in group.Units)
        {
            List<string> names = NamesOf(type).ToList();
            if (!names.Any(Assigned)) continue;
            kept.Add(type);
            foreach (string n in names) covered.Add(n);
        }
        group.Units.Clear();
        group.Units.AddRange(kept);

        string folder = genericFolder ? "" : (id == UnitOriginsFile.TutorialId ? "dungeons/tutorial" : "dungeons/" + SteambirdsAi.AiCatalog.CleanId(id));
        foreach (string unit in genericFolder ? origins.GenericUnits() : origins.UnitsOfDungeon(id))
        {
            if (covered.Contains(unit)) continue;
            if (armedOnly && EditorAssets.Current.Units.TryGetValue(unit, out GameUnit? known) && !known.Armed) continue;
            group.Units.Add(new AiUnitChoice { Label = unit, UnitName = unit, AiFolder = folder });
        }
    }

    // The game unit(s) a type stands for: the one its template resolves to here, and the names its template lists.
    private static IEnumerable<string> NamesOf(AiUnitChoice type)
    {
        if (type.UnitName.Length > 0) yield return type.UnitName;
        foreach (string name in UnitOriginsFile.TemplateNames(type.Template)) yield return name;
    }

    // The "types" of one map file.
    private static IEnumerable<AiUnitChoice> ReadMapTypes(string path, string kind, bool armedOnly)
    {
        var found = new List<AiUnitChoice>();
        try
        {
            JsonNode? root = JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions);
            if (root is not JsonObject top || top["types"] is not JsonObject types) return found;
            foreach (KeyValuePair<string, JsonNode?> entry in types)
            {
                if (entry.Value is not JsonObject type) continue;
                if (armedOnly)
                {
                    // Walls, chests and wrecks have nothing to fly or shoot with.
                    GameUnit? unit = AiUnits.Resolve(Json.Str(type, "template"));
                    if (unit != null && !unit.Armed) continue;
                    if (EnemyAiEditors.FlightOf(type) == "idle") continue;
                }
                found.Add(AiUnits.FromType(entry.Key, type, kind));
            }
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            // A map that cannot be read now simply has no units here.
        }
        return found.OrderBy(c => c.OwnAi.StartsWith("generic_", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy(c => c.TypeId, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // One enemy of a biome as the simulator runs it: the AI the host picked for it there, or the default of the open world.
    private static AiUnitChoice WorldChoice(string unit, WorldEnemyRegion region, WorldEnemyRegion? edit, Func<string, string> defaultAi)
    {
        string ai = defaultAi(unit);
        if (edit?.Ai != null)
        {
            foreach (KeyValuePair<string, string> pair in edit.Ai)
            {
                if (pair.Key.Equals(unit, StringComparison.OrdinalIgnoreCase) && pair.Value.Length > 0) ai = pair.Value;
            }
        }
        var type = new JsonObject { ["name"] = unit, ["template"] = unit, [EnemyAiEditors.AiField] = ai };
        AiUnitChoice choice = AiUnits.FromType(unit, type, L.T("world") + " " + region.Key);
        choice.AiFolder = SteambirdsAi.AiCatalog.WorldFolder;
        choice.WorldBiome = region.Key;
        return choice;
    }

    // The leader of the first group of the biome where the unit is a follower ("" when it is nobody's follower).
    private static string LeaderOf(List<WorldEnemyGroup> groups, string unit)
    {
        foreach (WorldEnemyGroup g in groups)
        {
            if (g.Solo || g.Leaders.Count == 0) continue;
            if (g.Leaders.Contains(unit, StringComparer.OrdinalIgnoreCase)) continue;
            if (g.Members.Contains(unit, StringComparer.OrdinalIgnoreCase)) return g.Leaders[0];
        }
        return "";
    }

    // The enemies of each biome: the lists of world-enemies.json, or the game's own (world-enemy-defaults.json).
    // With unit-origins.json, the units of a biome are the ones assigned to it (the enemies of its lists keep their group leader and the
    // AI the host picked; an assigned unit that is in no list runs the default AI of the open world). "onlyBiome": one biome only.
    private static AiUnitGroup? BuildWorld(bool armedOnly, UnitOriginsFile? origins, string? onlyBiome)
    {
        List<WorldEnemyRegion>? defaults = WorldEnemyFiles.LoadDefaults(out _);
        if (defaults == null || defaults.Count == 0) return null;
        Dictionary<string, WorldEnemyRegion> edits;
        try
        {
            edits = WorldEnemyFiles.LoadEdits();
        }
        catch (Exception)
        {
            edits = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
        }

        var world = new AiUnitGroup(L.T("World"));
        Func<string, string> defaultAi = WorldEnemyFiles.DefaultAiResolver();
        foreach (WorldEnemyRegion region in defaults)
        {
            if (onlyBiome != null && !region.Key.Equals(onlyBiome, StringComparison.OrdinalIgnoreCase)) continue;
            edits.TryGetValue(region.Key, out WorldEnemyRegion? edit);
            List<WorldEnemyGroup> lists = edit?.Groups ?? region.Groups ?? new List<WorldEnemyGroup>();
            var names = new List<string>();
            if (origins != null)
            {
                names.AddRange(origins.UnitsOfBiome(region.Key));
            }
            else
            {
                foreach (WorldEnemyGroup g in lists) names.AddRange(g.Leaders.Concat(g.Members));
                foreach (WorldBossGroup boss in region.Bosses) names.AddRange(new[] { boss.Name }.Concat(boss.Parts));
            }
            var group = new AiUnitGroup((region.Zone.Length > 0 ? region.Zone : region.Key) + " (" + region.Key + ")");
            foreach (string unit in names.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                if (armedOnly && EditorAssets.Current.Units.TryGetValue(unit, out GameUnit? known) && !known.Armed) continue;
                AiUnitChoice choice = WorldChoice(unit, region, edit, defaultAi);
                string leader = LeaderOf(lists, unit);
                if (leader.Length > 0) choice.LeaderChoice = WorldChoice(leader, region, edit, defaultAi);
                group.Units.Add(choice);
            }
            if (group.Units.Count > 0) world.Children.Add(group);
        }
        return world.Children.Count > 0 ? world : null;
    }
}
