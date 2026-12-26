using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings of the Pub quests (quests.json, next to items.json). Created with the defaults on the first start and read again
// when it changes. Everything here is a reconstruction: the original server chose the offers and the rewards (docs\quests.md).
public sealed class QuestSettings
{
    public bool QuestsEnabled { get; set; } = true;

    // The original opened the Pub's quests and the bounties only after the last tutorial mission (tut_05).
    // false (default here): they open after the first mission, and missions 2 to 5 are optional. The island mission does not
    // depend on it on this server.
    public bool CampaignLocksPub { get; set; }

    // Quest files of the configBinary the Pub offers from.
    public List<string> PubQuestFiles { get; set; } = new List<string> { "quests_basic", "quests_bosses", "quests_daily" };

    // How many quests the Pub offers a day (chosen for each player among the ones their plane level can take).
    public int OffersPerDay { get; set; } = 4;
    public int BossOffersPerDay { get; set; } = 1;

    // UTC hour when the Pub's offers change (the game's daily events start at 8:00).
    public int DayStartsAtUtcHour { get; set; } = 8;

    // Most quests a player can have taken at once.
    public int MaxActive { get; set; } = 6;

    // A quest taken ends with its offer (the Pub's day, or the bounty's event) plus this many hours; then it is dropped as failed.
    public float ExtraHoursToFinish { get; set; }

    // Multiplier of the item drop chance of the collect goals (the game's unitDropChance, 1 = always).
    public float CollectDropChanceMultiplier { get; set; } = 1f;

    public QuestRewardSettings Rewards { get; set; } = new QuestRewardSettings();

    // Squad bounties ("Team up with 2 other Steambirds"): a kill only counts with that many other players within this distance.
    // squadPlayersOverride >= 0 replaces the game's number (small servers: 0 = alone is fine).
    public float SquadNearbyRadius { get; set; } = 60f;
    public int SquadPlayersOverride { get; set; } = -1;

    // What each bounty pays on top of the XP and currency (quest id, or the id without "_week5"). The boss bounties' texts say it:
    // "Kill today's bounty and receive White Steel".
    public Dictionary<string, List<CraftOutput>> BountyRewards { get; set; } = new Dictionary<string, List<CraftOutput>>(StringComparer.Ordinal);

    // The daily reward of the Pub ("Daily Reward: Monday"...), claimed once a day.
    public DailyRewardSettings DailyReward { get; set; } = new DailyRewardSettings();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }
}

public sealed class QuestRewardSettings
{
    // Plane XP: what the quest's kills are worth (the kill XP of its units times the goal amount), times this.
    public float PlaneXpFactor { get; set; } = 3f;
    // Same for the world-boss quests (a boss is worth a lot of XP already: 1 = the quest pays the kill once more).
    public float BossPlaneXpFactor { get; set; } = 1f;
    public int MinimumPlaneXp { get; set; } = 25;
    // Pilot XP and currency for each tier of the quest.
    public int PilotXpPerTier { get; set; } = 40;
    public string CurrencyId { get; set; } = "newscrap";
    public int CurrencyPerTier { get; set; } = 30;
    // Loot tables (loot_tables folder) for the item reward, drawn at the quest tier. "" = no item.
    public string ItemTable { get; set; } = "quest_reward";
    public string BossItemTable { get; set; } = "quest_reward_boss";
    // The pilot XP and currency of a world-boss quest ("Bounty: Big Dog"...) are multiplied by this.
    public float BossMultiplier { get; set; } = 2f;
}

public sealed class DailyRewardSettings
{
    public int PilotXp { get; set; } = 100;
    public string CurrencyId { get; set; } = "newscrap";
    public int Currency { get; set; } = 150;
    // Loot table of the item (drawn at half the plane level, at least tier 1). "" = no item.
    public string ItemTable { get; set; } = "quest_reward";
}

public static class QuestSettingsFile
{
    public const string FileName = "quests.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static QuestSettings current = new QuestSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };
    private static readonly object gate = new object();

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    public static QuestSettings Current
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
            QuestSettingsFile.log = log;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("QUEST", FilePath + " created with the default values (edit and save: the server reloads it by itself)");
                }
                catch (Exception e)
                {
                    log("QUEST", "could not create " + FilePath + ": " + e.Message);
                }
            }
            SteambirdsShared.QuestFileKeys.Apply(FilePath, log);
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

            QuestSettings? read = JsonSerializer.Deserialize<QuestSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.PubQuestFiles ??= new List<string>();
            read.Rewards ??= new QuestRewardSettings();
            read.Rewards.CurrencyId ??= "";
            read.Rewards.ItemTable ??= "";
            read.Rewards.BossItemTable ??= "";
            read.BountyRewards = new Dictionary<string, List<CraftOutput>>(read.BountyRewards ?? new Dictionary<string, List<CraftOutput>>(), StringComparer.Ordinal);
            foreach (List<CraftOutput> list in read.BountyRewards.Values)
                foreach (CraftOutput o in list) o.Type = CraftingRecipes.NormalizeType(o.Type);
            read.DailyReward ??= new DailyRewardSettings();
            read.DailyReward.CurrencyId ??= "";
            read.DailyReward.ItemTable ??= "";
            read.OffersPerDay = Math.Clamp(read.OffersPerDay, 0, 50);
            read.BossOffersPerDay = Math.Clamp(read.BossOffersPerDay, 0, 20);
            read.MaxActive = Math.Clamp(read.MaxActive, 1, 50);
            read.ExtraHoursToFinish = Math.Clamp(read.ExtraHoursToFinish, 0f, 24f * 365f);
            read.DayStartsAtUtcHour = Math.Clamp(read.DayStartsAtUtcHour, 0, 23);
            current = read;
            log("QUEST", FilePath + " read: quests " + (read.QuestsEnabled ? "on" : "off") + ", " + read.OffersPerDay + "+" +
                read.BossOffersPerDay + " offer(s) a day, up to " + read.MaxActive + " taken");
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("QUEST", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            log("QUEST", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    private const string DefaultFileText =
@"// Quests of the Pilot's Pub (Rebel City). Save the file and the server reloads it by itself.
// The quests are the game's own (Quests/quests_basic: ""Hunt"" and ""Collect"" by region and tier; Quests/quests_bosses: one per
// world boss; Quests/quests_daily: the boss and squad bounties of the game's event calendar and the daily reward). Which quests
// the Pub offered and what they paid only existed on the original server: everything below is a reconstruction. See docs\quests.md.
{
  ""questsEnabled"": true,

  // The tutorial chain (missions tut_01 to tut_05, docs\tutorial-campaign.md). The original opened the Pub's quests and the
  // bounties only after the fifth mission. true = like the original; false = they open after the first one.
  ""campaignLocksPub"": false,

  // Quest files of the configBinary the Pub offers from.
  ""pubQuestFiles"": [""quests_basic"", ""quests_bosses"", ""quests_daily""],

  // Quests offered each day (for each player, among the ones the plane level of their plane can take) and world-boss quests.
  ""offersPerDay"": 4,
  ""bossOffersPerDay"": 1,

  // UTC hour when the offers change (the game's daily events start at 8:00).
  ""dayStartsAtUtcHour"": 8,

  // Most quests a player can have taken at once.
  ""maxActive"": 6,

  // A quest taken ends when its offer ends (the next day change, or the bounty's event end) plus these hours; then it is
  // dropped as failed. 0 = finish it the same day.
  ""extraHoursToFinish"": 0,

  // Multiplier of the chance that a unit of a collect goal drops the quest item (the game's value is 1 = always).
  ""collectDropChanceMultiplier"": 1,

  ""rewards"": {
    // Plane XP = the kill XP of the quest's units times the goal amount, times this (at least minimumPlaneXp).
    ""planeXpFactor"": 3,
    // Same for the world-boss quests and the bounties (their kills already give a lot of XP: 1 = the quest pays them once more).
    ""bossPlaneXpFactor"": 1,
    ""minimumPlaneXp"": 25,
    // Pilot XP and currency for each tier of the quest.
    ""pilotXpPerTier"": 40,
    ""currencyId"": ""newscrap"",
    ""currencyPerTier"": 30,
    // Loot tables (loot_tables folder) of the item reward, drawn at the quest tier. """" = no item.
    ""itemTable"": ""quest_reward"",
    ""bossItemTable"": ""quest_reward_boss"",
    // World-boss quests and bounties pay this many times more pilot XP and currency.
    ""bossMultiplier"": 2
  },

  // Squad bounties (""Team up with 2 other Steambirds""): a kill counts with that many other players this close. -1 = the game's
  // number (2); 0 = alone is fine (small servers).
  ""squadNearbyRadius"": 60,
  ""squadPlayersOverride"": -1,

  // What each bounty pays on top of XP and currency (quest id; the ""_week5"" copies use the same entry). The boss bounties' own
  // texts name their steel; the amounts and the squad bounties' steel are a reconstruction (Dark Steel came from the weekend ones).
  ""bountyRewards"": {
    ""bounty_iceboss"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 20 }],
    ""bounty_avatar"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 20 }],
    ""bounty_summonermaster"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 20 }],
    ""bounty_thunderboss"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 20 }],
    ""bounty_smokeboss"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 20 }],
    ""bounty_kaiju"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 20 }],
    ""bounty_spiderboss"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 20 }],
    ""bounty_dragonsnake01"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 20 }],
    ""bounty_raijin"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 20 }],
    ""bounty_phoenix5"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 20 }],
    ""bounty_meowza"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }],
    ""bounty_sneezy"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }],
    // ""Special Mission: The Dig / The Vaults ... receive Elemental Steels"": some of each.
    ""bounty_dungeon_rescue"": [
      { ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 5 }, { ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 5 },
      { ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 5 }, { ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 5 },
      { ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 5 } ],
    ""bounty_dungeon_thief"": [
      { ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 5 }, { ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 5 },
      { ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 5 }, { ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 5 },
      { ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 5 } ],
    ""bounty2_monday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 20 }],
    ""bounty2_monday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_redsteel"", ""amount"": 20 }],
    ""bounty2_tuesday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 20 }],
    ""bounty2_tuesday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_bluesteel"", ""amount"": 20 }],
    ""bounty2_wednesday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 20 }],
    ""bounty2_wednesday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_yellowsteel"", ""amount"": 20 }],
    ""bounty2_thursday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 20 }],
    ""bounty2_thursday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_whitesteel"", ""amount"": 20 }],
    ""bounty2_friday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 20 }],
    ""bounty2_friday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_purplesteel"", ""amount"": 20 }],
    ""bounty2_saturday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }],
    ""bounty2_saturday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }],
    ""bounty2_sunday1"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }],
    ""bounty2_sunday2"": [{ ""type"": ""Ingredient"", ""id"": ""ingredient_darksteel"", ""amount"": 20 }]
  },

  // The daily reward (""Daily Reward: Monday""...), claimed at the Pub once a day.
  ""dailyReward"": {
    ""pilotXp"": 100,
    ""currencyId"": ""newscrap"",
    ""currency"": 150,
    // Loot table of the item, drawn at half the plane level (at least tier 1). """" = no item.
    ""itemTable"": ""quest_reward""
  }
}
";
}

// Pub quests of one account (account.json "quests").
public sealed class QuestSave
{
    // Quests taken, by instance id ("Q-<configId>-i-<seed>").
    public Dictionary<string, ActiveQuest> Active { get; set; } = new Dictionary<string, ActiveQuest>(StringComparer.Ordinal);
    // Quests handed in: instance id -> UTC ticks. Kept 30 days (an instance is only offered on its day).
    public Dictionary<string, long> Done { get; set; } = new Dictionary<string, long>(StringComparer.Ordinal);
    public int Completed { get; set; }
    // Quests that ran out of time and were dropped, not told to the client yet (it shows them as failed once).
    public List<string> Expired { get; set; } = new List<string>();
    // The quest the player tracks (the quest box's [-], PlayerData.activeQuestId): the instance id of a quest taken, an island quest
    // id ("Q-island-...") or "" for none. Null = the player never chose one (the open world then starts on its island mission).
    public string? ActiveQuestId { get; set; }
    // The game's first mission (Quests\FirstMission.cs): "" never started (an account that finished the walker before it
    // existed stays here), "active" in the open world, "done" after the three convoys.
    public string FirstMission { get; set; } = "";
    // tut_01_start has already been played for this attempt.
    public bool FirstMissionBriefed { get; set; }
    // The tutorial chain (Quests\TutorialCampaign.cs): number of the last mission finished (1 = tut_01 ... 5 = tut_05, the end).
    public int Campaign { get; set; }
    // The quest whose start talk was already played, and whether the campaign talk after the training was.
    public string CampaignTalk { get; set; } = "";
    public bool CampaignBriefed { get; set; }

    // Drops the quests whose time is over (they go to Expired). Returns how many.
    public int DropExpired(long nowTicks)
    {
        var gone = Active.Where(p => p.Value.EndTicks > 0 && p.Value.EndTicks <= nowTicks).Select(p => p.Key).ToList();
        foreach (string key in gone)
        {
            Active.Remove(key);
            if (!Expired.Contains(key)) Expired.Add(key);
        }
        return gone.Count;
    }

    public void Normalize()
    {
        Active ??= new Dictionary<string, ActiveQuest>(StringComparer.Ordinal);
        Done ??= new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (ActiveQuest a in Active.Values)
        {
            a.Progress ??= new List<float>();
            // Quests taken before quests had an end: one day from when they were taken.
            if (a.EndTicks <= 0) a.EndTicks = (a.AcceptedTicks > 0 ? new DateTime(a.AcceptedTicks, DateTimeKind.Utc) : DateTime.UtcNow).AddDays(1).Ticks;
        }
        Expired ??= new List<string>();
        CampaignTalk ??= "";
        // Accounts that finished the first mission before the rest of the chain existed go on from there.
        if (FirstMission == "done" && Campaign < 1) Campaign = 1;
        long old = DateTime.UtcNow.AddDays(-30).Ticks;
        foreach (string key in Done.Where(p => p.Value < old).Select(p => p.Key).ToList()) Done.Remove(key);
    }
}

public sealed class ActiveQuest
{
    public string ConfigId { get; set; } = "";
    public int Seed { get; set; }
    public long AcceptedTicks { get; set; }
    // UTC ticks when the quest ends (its offer's end + extraHoursToFinish): after that it is dropped as failed.
    public long EndTicks { get; set; }
    // Kills per goal (collect goals are counted from the cargo, like the client does).
    public List<float> Progress { get; set; } = new List<float>();
}
