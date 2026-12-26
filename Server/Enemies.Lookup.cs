using Lidgren.Network;
using SteambirdsAi;

// Enemy AI files: finding the unit types and brains that other files refer to.
public static partial class Enemies
{
    // orbit arc: where the other live units of the same summon unit as this one, made by its summoner, are (not the ones gone down).
    private static List<(float X, float Y, int Order)> SiblingPlaces(Instance inst, Enemy enemy)
    {
        var places = new List<(float X, float Y, int Order)>();
        if (enemy.Summoner == null) return places;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (ReferenceEquals(other, enemy) || !ReferenceEquals(other.Summoner, enemy.Summoner) || other.Downed || other.DiesAt >= 0) continue;
            if (!other.SummonUnit.Equals(enemy.SummonUnit, StringComparison.OrdinalIgnoreCase)) continue;
            places.Add((other.X, other.Y, other.ShortId - enemy.ShortId));
        }
        return places;
    }

    // The one AI in ai\brains\world whose units list names this template (the Ambassador for ufo, the Inquisitor for
    // highmountainhunter). Null when none do, or when more than one does: the host picks among those in the launcher.
    // finishedOnly: AIs that are not finished are passed over (world.json enemies.readyOnly).
    public static string? WorldAiMadeFor(string template, bool finishedOnly = false) => aiLibrary.WorldAiMadeFor(template, finishedOnly);

    // Whether a unit that runs this AI and is born with one of these formations counts as finished.
    public static bool IsFinishedUnit(string? aiId, IEnumerable<FormationFile> formations) => aiLibrary.IsFinishedUnit(aiId, formations);

    // The AI summons its own escorts, so the open world places the unit without the rest of its group ("comesAlone").
    public static bool AiComesAlone(string? aiId) => aiLibrary.Get(aiId)?.ComesAlone ?? false;

    // Game units an AI summons by itself. A boss that runs this AI does not also spawn those as parts.
    public static HashSet<string> TemplatesSummonedBy(string? aiId)
    {
        var templates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AiBrain? brain = aiLibrary.Get(aiId);
        if (brain == null) return templates;
        foreach (AiCompiledState state in brain.States)
        {
            foreach (AiSummonEntry line in state.Summons)
            {
                if (line.Unit.Length == 0) continue;
                EnemyType? type = GetEnemyType(line.Unit);
                string name = type != null && !string.IsNullOrWhiteSpace(type.Template) ? type.Template.Trim() : line.Unit;
                if (name.Length > 0) templates.Add(name);
            }
        }
        return templates;
    }

    // The type a summon names. A dungeon map keeps its types under "<map>/<name>": the summoner's own map is tried first.
    private static EnemyType? FindSummonType(Enemy enemy, string name, out string key) => FindSummonType(enemy.TypeKey, name, out key);

    // ownerKey: the type key of the unit that names the other one (a summon, or a unit that becomes another unit).
    private static EnemyType? FindSummonType(string ownerKey, string name, out string key)
    {
        int slash = ownerKey.LastIndexOf('/');
        if (slash >= 0)
        {
            key = ownerKey.Substring(0, slash + 1) + name;
            EnemyType? local = GetEnemyType(key);
            if (local != null) return local;
        }
        key = name;
        EnemyType? named = GetEnemyType(name);
        if (named != null) return named;
        EnemyType? fromAi = TypeFromAi(name, out key);
        if (fromAi != null) return fromAi;
        UnitSummary? plain = FindUnit(name);
        if (plain == null || plain.Wall || plain.Player)
        {
            key = name;
            return null;
        }
        key = "summon/" + plain.Name;
        if (GetEnemyType(key) == null)
        {
            RegisterDefaultType(key, new EnemyType
            {
                Name = plain.Name,
                Template = plain.Name,
                Ai = SteambirdsShared.DefaultUnitAi.For(plain.Name),
                FreeRoam = true
            });
        }
        return GetEnemyType(key);
    }

    // /enemy and a summon can name an AI file instead of a type in enemies.json. The unit is the first one in that
    // AI's "units" list (so ambassador_cat_outer must list ufosaucermini first). "ai_inquisitor" also finds
    // inquisitor_chase. The type is remembered for the rest of the run; a type of the same key in enemies.json still wins.
    internal static EnemyType? TypeFromAi(string reference, out string key)
    {
        key = "";
        AiBrain? brain = BrainForCommand(reference);
        if (brain == null || !aiLibrary.BrainFiles.TryGetValue(brain.Id, out AiBrainFile? file)) return null;
        string template = file.Units?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.Trim() ?? "";
        if (template.Length == 0) return null;
        UnitSummary? unit = FindUnit(template);
        var type = new EnemyType
        {
            // The name of an AI is its file name (its id).
            Name = brain.Id,
            Template = template,
            Ai = brain.Id,
            Boss = unit?.Boss ?? false,
            DeathUnit = FindUnit(template + "DEATH") != null ? template + "DEATH" : ""
        };
        key = brain.Id;
        RegisterDefaultType(key, type);
        if (!key.StartsWith("ai_", StringComparison.OrdinalIgnoreCase)) RegisterDefaultType("ai_" + key, type);
        return type;
    }

    // /enemy can also name a game unit (clockboss): it runs the AI made for it, chosen as in the open world (the leader AI
    // of the formation bound to the unit, else the one AI in brains\world that lists it), else the default AI of Settings > Units.
    // Null when the unit is not in the catalog. When the unit is that AI's first unit, the type is the AI's own (same as /enemy <ai id>).
    internal static EnemyType? TypeFromUnit(string unitName, out string key)
    {
        key = "";
        UnitSummary? unit = FindUnit(unitName.Trim());
        if (unit == null || unit.Wall || unit.Player) return null;
        string? aiId = Formations.DefaultAi(unit.Name) ?? WorldAiMadeFor(unit.Name);
        if (string.IsNullOrWhiteSpace(aiId) || !aiLibrary.BrainFiles.ContainsKey(aiId))
            aiId = SteambirdsShared.DefaultUnitAi.For(unit.Name);
        if (!aiLibrary.BrainFiles.TryGetValue(aiId, out AiBrainFile? file)) return null;
        string first = file.Units?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.Trim() ?? "";
        if (first.Equals(unit.Name, StringComparison.OrdinalIgnoreCase)) return TypeFromAi(aiId, out key);

        key = "unit:" + unit.Name;
        EnemyType? known = GetEnemyType(key);
        if (known != null) return known;
        RegisterDefaultType(key, new EnemyType
        {
            Name = unit.Name,
            Template = unit.Name,
            Ai = aiId,
            Boss = unit.Boss,
            DeathUnit = FindUnit(unit.Name + "DEATH") != null ? unit.Name + "DEATH" : ""
        });
        return GetEnemyType(key);
    }

    private static AiBrain? BrainForCommand(string reference)
    {
        string id = AiCatalog.IdOfReference(reference);
        if (id.Length == 0) return null;
        if (aiLibrary.Brains.TryGetValue(id, out AiBrain? exact)) return exact;
        string stem = id.StartsWith("ai_", StringComparison.OrdinalIgnoreCase) ? id.Substring(3) : id;
        if (stem.Length > 0 && !stem.Equals(id, StringComparison.OrdinalIgnoreCase) &&
            aiLibrary.Brains.TryGetValue(stem, out AiBrain? stripped)) return stripped;
        AiBrain? prefixed = null;
        foreach (KeyValuePair<string, AiBrain> pair in aiLibrary.Brains)
        {
            if (!pair.Key.Equals(stem, StringComparison.OrdinalIgnoreCase) &&
                !pair.Key.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)) continue;
            if (prefixed != null) return null;
            prefixed = pair.Value;
        }
        return prefixed;
    }
}
