// Quests of the Pilot's Pub (quest giver "tavern"), read from the game's configBinary (Quests/quests_basic and Quests/quests_bosses;
// the list of files is in quests.json). See docs\quests.md.
//
// What is from the game: the quests, their tier, goals (kill N of a unit; collect N quest items that a unit drops) and
// requirements (plane level range, quests done before such as "tut_complete"), titles and texts. What only lived on the original
// server, and is rebuilt here: which quests the Pub offers each day and the rewards (quests.json).
public sealed class QuestGoalDef
{
    public string Type = "";                  // kill, collect, encounter, questcomplete
    public int Target = 1;
    public List<string> Units = new List<string>();
    public List<string> Items = new List<string>();
    public float DropChance = 1f;             // unitDropChance (collect): chance a goal unit drops one item
    public bool ConsumeItems = true;
    public string Dungeon = "";               // dungeon.id: the kill only counts in that dungeon terrain
    public int NearbyPlayers;                 // nearbyPlayersAboveOrEq: other players near the kill (squad bounties)
    // encounter / questComplete: done when this dungeon terrain is finished (the goal's dungeon, or "portal_<terrain>" of
    // fallbackGuidanceTargets: "Special Mission: The Dig" = finish DungeonRescue).
    public string FinishDungeon = "";
}

public sealed class QuestDef
{
    public string Id = "";
    public string File = "";                  // quests_basic, quests_bosses, quests_daily
    public string Kind = "basic";             // basic, boss (world boss), bounty (boss bounty), squad (squad bounty), daily (daily reward)
    public int Tier;
    public int PlaneLevelMin;
    public int PlaneLevelMax = 999;
    public List<string> RequiredQuests = new List<string>();
    public List<string> Events = new List<string>();   // requirements.events: offered only while one of them runs
    public bool AutoComplete;                 // done on accept (daily reward)
    public int DayOfWeek = -1;                // daily reward: the weekday of its name (0 = Sunday)
    public List<QuestGoalDef> Goals = new List<QuestGoalDef>();

    public bool IsBossQuest => Kind == "boss";
    public bool IsBounty => Kind == "bounty" || Kind == "squad";
}

public static class QuestCatalog
{
    public const string PubGiver = "tavern";
    public const string TutorialFile = "Quests/quests_tutorial";
    private const string InstancePrefix = "Q-";            // QuestManager.INSTANCE_PREFIX
    private const string InstanceSeparator = "-i-";

    private static readonly object gate = new object();
    private static Dictionary<string, QuestDef> quests = new Dictionary<string, QuestDef>(StringComparer.Ordinal);
    private static List<string> tutorialQuests = new List<string>();
    private static string builtFor = "";
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> log)
    {
        QuestCatalog.log = log;
        Rebuild(QuestSettingsFile.Current);
    }

    public static IReadOnlyDictionary<string, QuestDef> All
    {
        get
        {
            lock (gate)
            {
                QuestSettings settings = QuestSettingsFile.Current;
                if (string.Join("|", settings.PubQuestFiles) != builtFor) Rebuild(settings);
                return quests;
            }
        }
    }

    // Quests of the tutorial (tut_01, tut_complete...): counted as done once the account finished a tutorial.
    public static IReadOnlyList<string> TutorialQuests
    {
        get { lock (gate) return tutorialQuests; }
    }

    public static QuestDef? Get(string? configId)
    {
        if (string.IsNullOrEmpty(configId)) return null;
        return All.TryGetValue(configId, out QuestDef? q) ? q : null;
    }

    // QuestInstance.CalcInstanceQuestId: "Q-" + configId + "-i-" + seed.
    public static string InstanceId(string configId, int seed) => InstancePrefix + configId + InstanceSeparator + seed;

    // Config id and seed of an instance id (or of a bare config id: seed -1).
    public static (string ConfigId, int Seed) Parse(string questId)
    {
        if (questId.StartsWith(InstancePrefix, StringComparison.Ordinal))
        {
            int at = questId.LastIndexOf(InstanceSeparator, StringComparison.Ordinal);
            if (at > InstancePrefix.Length && int.TryParse(questId.Substring(at + InstanceSeparator.Length), out int seed))
                return (questId.Substring(InstancePrefix.Length, at - InstancePrefix.Length), seed);
        }
        return (questId, -1);
    }

    private static void Rebuild(QuestSettings settings)
    {
        lock (gate)
        {
            builtFor = string.Join("|", settings.PubQuestFiles);
            var result = new Dictionary<string, QuestDef>(StringComparer.Ordinal);
            int skipped = 0;
            foreach (string fileName in settings.PubQuestFiles)
            {
                string configName = fileName.Contains('/') ? fileName : "Quests/" + fileName;
                ConfigNode file = ConfigBinary.Get(configName);
                if (file.IsMissing)
                {
                    log("QUEST", "no '" + configName + "' in the configBinary (quests.json \"pubQuestFiles\")");
                    continue;
                }
                var byId = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
                foreach (ConfigNode n in file.Items)
                {
                    string nid = n["id"].AsString("");
                    if (nid.Length > 0) byId[nid] = n;
                }
                string shortName = configName.Substring(configName.LastIndexOf('/') + 1);
                foreach (ConfigNode n in file.Items)
                {
                    string id = n["id"].AsString("");
                    if (id.Length == 0 || n["template"].AsBool(false) || n["obsolete"].AsBool(false)) continue;
                    if (Field(n, byId, "type").AsString("normal").ToLowerInvariant() != "normal" ||
                        Field(n, byId, "source").AsString("giver").ToLowerInvariant() != "giver")
                    {
                        skipped++;
                        continue;
                    }
                    string kind = shortName.EndsWith("bosses", StringComparison.OrdinalIgnoreCase) ? "boss"
                        : id.StartsWith("bounty2_", StringComparison.Ordinal) ? "squad"
                        : id.StartsWith("bounty_", StringComparison.Ordinal) ? "bounty"
                        : id.StartsWith("dailyreward_", StringComparison.Ordinal) ? "daily"
                        : shortName.EndsWith("basic", StringComparison.OrdinalIgnoreCase) ? "basic" : "";
                    if (kind.Length == 0) { skipped++; continue; }
                    var q = new QuestDef
                    {
                        Id = id,
                        File = shortName,
                        Kind = kind,
                        Tier = Math.Max(1, Field(n, byId, "tier").AsInt(1)),
                        AutoComplete = Field(n, byId, "autoComplete").AsBool(false)
                    };
                    if (kind == "daily")
                    {
                        string dayName = id.Substring("dailyreward_".Length);
                        q.DayOfWeek = Enum.TryParse(dayName, true, out DayOfWeek dow) ? (int)dow : -1;
                    }
                    ConfigNode req = Field(n, byId, "requirements");
                    q.PlaneLevelMin = req["planeLevelMin"].AsInt(0);
                    q.PlaneLevelMax = req["planeLevelMax"].AsInt(999);
                    foreach (ConfigNode r in req["quests"].Items)
                    {
                        string rid = r["id"].AsString("");
                        if (rid.Length > 0) q.RequiredQuests.Add(rid);
                    }
                    q.Events.AddRange(req["events"].AsStringList());
                    bool ok = true;
                    foreach (ConfigNode g in Field(n, byId, "goals").Items)
                    {
                        var goal = new QuestGoalDef
                        {
                            Type = g["type"].AsString("").ToLowerInvariant(),
                            Target = Math.Max(1, g["target"].AsInt(1)),
                            DropChance = g["unitDropChance"].AsFloat(1f),
                            ConsumeItems = g["consumeItems"].AsBool(true),
                            Dungeon = g["dungeon"]["id"].AsString(""),
                            NearbyPlayers = Math.Max(0, g["nearbyPlayersAboveOrEq"].AsInt(0))
                        };
                        goal.FinishDungeon = goal.Dungeon;
                        foreach (string target in g["fallbackGuidanceTargets"].AsStringList())
                            if (goal.FinishDungeon.Length == 0 && target.StartsWith("portal_Dungeon", StringComparison.Ordinal))
                                goal.FinishDungeon = target.Substring("portal_".Length);
                        foreach (ConfigNode u in g["units"].Items)
                        {
                            string uid = u["id"].AsString("");
                            if (uid.Length > 0) goal.Units.Add(uid);
                        }
                        foreach (ConfigNode it in g["items"].Items)
                        {
                            string iid = it["id"].AsString("");
                            if (iid.Length > 0) goal.Items.Add(iid);
                        }
                        if (goal.Type == "kill" && goal.Units.Count == 0) ok = false;
                        else if (goal.Type == "collect" && (goal.Items.Count == 0 || goal.Units.Count == 0)) ok = false;
                        else if (goal.Type == "encounter" && goal.Units.Count == 0 && goal.FinishDungeon.Length == 0) ok = false;
                        else if (goal.Type == "questcomplete" && goal.FinishDungeon.Length == 0) ok = false;
                        else if (goal.Type != "kill" && goal.Type != "collect" && goal.Type != "encounter" && goal.Type != "questcomplete") ok = false;
                        q.Goals.Add(goal);
                    }
                    // The daily reward has no goal (autoComplete); every other quest needs one.
                    if (!ok || (q.Goals.Count == 0 && !q.AutoComplete)) { skipped++; continue; }
                    result[id] = q;
                }
            }
            quests = result;

            var tutorial = new List<string>();
            foreach (ConfigNode n in ConfigBinary.Get(TutorialFile).Items)
            {
                string id = n["id"].AsString("");
                if (id.Length > 0 && !n["template"].AsBool(false)) tutorial.Add(id);
            }
            tutorialQuests = tutorial;

            log("QUEST", result.Count + " Pub quest(s) from " + string.Join(", ", settings.PubQuestFiles) + " (" +
                string.Join(", ", result.Values.GroupBy(q => q.Kind).Select(g => g.Count() + " " + g.Key)) +
                (skipped > 0 ? "; " + skipped + " left out: missions, tests or a goal the Pub does not handle" : "") + "), " +
                tutorial.Count + " tutorial quest(s)");
            var unknownEvents = result.Values.SelectMany(q => q.Events).Distinct().Where(e => !QuestEvents.Exists(e)).ToList();
            if (unknownEvents.Count > 0) log("QUEST", "event(s) not in the game's calendar (those quests are never offered): " + string.Join(", ", unknownEvents));
        }
    }

    // A field of the quest, or of the templates it inherits from (DarkConfig "inherit": bounties keep their goals in a template).
    private static ConfigNode Field(ConfigNode n, Dictionary<string, ConfigNode> byId, string key, int depth = 0)
    {
        ConfigNode own = n[key];
        if (!own.IsMissing || depth > 5) return own;
        foreach (string parent in n["inherit"].AsStringList())
        {
            if (!byId.TryGetValue(parent, out ConfigNode? p)) continue;
            ConfigNode inherited = Field(p, byId, key, depth + 1);
            if (!inherited.IsMissing) return inherited;
        }
        return own;
    }
}
