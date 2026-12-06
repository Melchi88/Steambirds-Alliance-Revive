// The mission quest of a dungeon: what the game's own config says about the mission a player runs when they go into a dungeon
// (the "missions" file lists each mission with its questId; the quest itself is a `type: mission` entry of Quests/*).
//
// What is from the game: the quest id of each dungeon mission, the units of its goals ("kill the Bomb Boss", "encounter Meowza"),
// whether the pointer is on for it (guidanceEnabled, true unless the goal says false) and the Sergeant's lines of the quest
// (Texts/<language>/quests: dialogueOnStart, dialogueOnComplete...). A dungeon has no quest instance on this server (the mission is
// not a quest taken at a giver), so these three things are all that is used: the briefing, the pointer and the closing line.
// See docs/quests.md.
public sealed class MissionBrief
{
    public string QuestId = "";
    // Units of the kill and encounter goals: what the quest pointer shows, nearest first.
    public List<string> GoalUnits = new List<string>();
    // False when a goal says guidanceEnabled: false (the pointer would give the boss away on purpose).
    public bool Guidance = true;
}

public static class MissionQuests
{
    private static readonly object gate = new object();
    private static readonly Dictionary<string, MissionBrief?> cache = new Dictionary<string, MissionBrief?>(StringComparer.OrdinalIgnoreCase);

    // The mission of a dungeon terrain ("DungeonBomb"), or null when the game has none for it.
    public static MissionBrief? ForDungeon(string terrain)
    {
        if (string.IsNullOrEmpty(terrain) || !ConfigBinary.Loaded) return null;
        lock (gate)
        {
            if (cache.TryGetValue(terrain, out MissionBrief? known)) return known;
            MissionBrief? brief = Build(terrain);
            cache[terrain] = brief;
            return brief;
        }
    }

    private static MissionBrief? Build(string terrain)
    {
        string questId = "";
        foreach (ConfigNode mission in ConfigBinary.Get("missions")["missions"].Items)
        {
            if (!string.Equals(mission["serverRole"].AsString(""), "Dungeon", StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(mission["scenario"].AsString(""), terrain, StringComparison.OrdinalIgnoreCase)) continue;
            questId = mission["questId"].AsString(mission["id"].AsString(""));
            if (questId.Length > 0) break;
        }
        if (questId.Length == 0) return null;

        var brief = new MissionBrief { QuestId = questId };
        foreach (KeyValuePair<string, ConfigNode> file in ConfigBinary.WithPrefix("Quests/"))
        {
            ConfigNode? quest = null;
            var byId = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
            foreach (ConfigNode n in file.Value.Items)
            {
                string id = n["id"].AsString("");
                if (id.Length == 0) continue;
                byId[id] = n;
                if (id == questId) quest = n;
            }
            if (quest == null) continue;
            foreach (ConfigNode goal in Goals(quest, byId, 0).Items)
            {
                string type = goal["type"].AsString("").ToLowerInvariant();
                if (type != "kill" && type != "encounter") continue;
                if (!goal["guidanceEnabled"].AsBool(true)) brief.Guidance = false;
                foreach (ConfigNode unit in goal["units"].Items)
                {
                    string unitId = unit["id"].AsString("");
                    if (unitId.Length > 0 && !brief.GoalUnits.Contains(unitId)) brief.GoalUnits.Add(unitId);
                }
                // fallbackGuidanceTargets: what the pointer shows when the goal's own unit is not there to be found (Meowza's goal is her
                // wreck, "meowzaDEATH"; the pointer goes to "meowza"). "portal_*" entries point at a carrier, not a unit.
                foreach (string target in goal["fallbackGuidanceTargets"].AsStringList())
                {
                    if (target.Length > 0 && !target.StartsWith("portal_", StringComparison.Ordinal) && !brief.GoalUnits.Contains(target))
                        brief.GoalUnits.Add(target);
                }
            }
            break;
        }
        return brief;
    }

    // The goals of the quest, or of the template it inherits them from (DarkConfig "inherit").
    private static ConfigNode Goals(ConfigNode quest, Dictionary<string, ConfigNode> byId, int depth)
    {
        ConfigNode own = quest["goals"];
        if (!own.IsMissing || depth > 5) return own;
        foreach (string parent in quest["inherit"].AsStringList())
        {
            if (!byId.TryGetValue(parent, out ConfigNode? p)) continue;
            ConfigNode inherited = Goals(p, byId, depth + 1);
            if (!inherited.IsMissing) return inherited;
        }
        return own;
    }
}
