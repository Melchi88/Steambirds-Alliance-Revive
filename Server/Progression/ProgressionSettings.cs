using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings for progression: progression.json in the server folder (Server).
// Created with the default values the first time and read again when the file changes.
// These are the knobs the launcher "Server" tab will edit later.
public sealed class ProgressionSettings
{
    // Multiplies the XP of each kill (1 = original rebuilt formula).
    public float PlaneXpMultiplier { get; set; } = 1f;

    // Multiplies the pilot XP planes give (in real time and the death bonus). 1 = original.
    public float PilotXpMultiplier { get; set; } = 1f;

    // Original rule: one kill gives at most half of the current level, and at max level at most xpLimitForMaxLevel.
    public bool CapXpPerKill { get; set; } = true;

    // true = a destroyed plane leaves the account (the rule of the old builds; the pilot keeps the XP it already gave in real time).
    // false = the plane comes back to the hangar and keeps counting for the pilot (the rule of the last build, 201219: its configuration
    // has usePermadeath false). A file without the key keeps true; the default file of a new install says false (since 0.20.0).
    public bool Permadeath { get; set; } = true;

    // Pilot XP is earned in real time: realTimePlaneXPProportion of the value of every plane (0.9 in this build,
    // 65% in older ones). The rest comes from retiring the plane (hangar, "Retire plane": PlaneRetirement.cs).
    // This is the share of that rest the pilot also gets when the plane is destroyed: 0 = original, 1 = all of it.
    public float DeathPilotXpBonus { get; set; }

    // What a crash costs a plane that comes back to the hangar (Permadeath false), as build 201219 has it: its configuration has
    // deathUpgradeReduction 0.5 and the crash levels of the items ("Scuffed" to "Wrecked"). InventoryHandler.Crash.cs does it. A file from
    // before 0.20.0 has none of these keys and keeps the old rule (the plane comes back with everything); the default file of a new
    // install turns the game's rule on. The launcher shows them only while Permadeath is off.
    // DeathItemWear: each crash takes one level off the items on the plane (both loadouts); DeathWearCargo: the cargo wears too.
    public bool DeathItemWear { get; set; }
    public bool DeathWearCargo { get; set; }

    // The share (0..1) of the upgrades a plane had accumulated that a crash takes away; DeathUpgradeRounding is how a share that is not
    // a whole number counts: "down" (the plane keeps the half unit), "nearest" or "up".
    public float DeathUpgradeReduction { get; set; }
    public string DeathUpgradeRounding { get; set; } = "down";

    // Keys in progression.json that this version does not know (for example the old "deathPilotXpShare").
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }

    // Skill loadouts per pilot. 0 = the game's base value (baseSkillLoadoutSlots). The original sold more
    // in the store_skill_loadouts store.
    public int SkillLoadoutSlots { get; set; } = 3;

    // Planes per account (hangar). The original had 2 and sold more.
    public int HangarSlots { get; set; } = 3;

    // Rank of a new pilot.
    public int StartingPilotLevel { get; set; } = 1;

    // Extra unlock items for every account (for example "playerclass_medic").
    public List<string> StartingUnlocks { get; set; } = new List<string>();

    // Every class unlocked from the start.
    public bool UnlockAllClasses { get; set; }

    // Classes unlocked by plane level, following the game's "unlocks" rules.
    public bool UnlockClassesByLevel { get; set; } = true;

    // "You did X% of the damage" text after bosses (ClientPostFightDetails).
    public bool PostFightDetails { get; set; } = true;

    // OnKill pilot skills fire when the player kills an enemy (TriggerPlayerSkill).
    public bool KillSkillTrigger { get; set; } = true;

    // Sorts a random portrait for pilots without one (needs portraits_config.txt from plugin 1.20.0+).
    public bool RandomPortrait { get; set; } = true;

    // Pilot skills are checked on the server (points, group requirements, max level).
    public bool ValidateSkills { get; set; } = true;

    // Career rewards shown in the Pilot School timeline and delivered at the rank.
    public List<CareerRewardSetting> CareerRewards { get; set; } = new List<CareerRewardSetting>();

    // Scheduled events: announcements and the bonus XP of the weekday events (ScheduledEvents.cs).
    public EventSettings Events { get; set; } = new EventSettings();
}

public sealed class CareerRewardSetting
{
    // Text id of the reward (TextMachine.GetRewardTitle). The game's own ids are in career_rewards (see the log).
    public string Id { get; set; } = "";
    public int PilotLevel { get; set; }
    public List<CareerRewardItem> Rewards { get; set; } = new List<CareerRewardItem>();
}

public sealed class CareerRewardItem
{
    // QuestRewardType: Item, PlaneXp, PilotXp, Unlock, Quest, Currency, AccountItem, Ingredient.
    // The server delivers PilotXp, PlaneXp, Unlock and Item (id = item, amount = how many); the others are only shown.
    public string Type { get; set; } = "PilotXp";
    public string Id { get; set; } = "";
    public int Amount { get; set; }
}

public static class ProgressionSettingsFile
{
    public const string FileName = "progression.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static ProgressionSettings current = new ProgressionSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };
    private static readonly object gate = new object();

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Current settings. The file is checked again at most once per second.
    public static ProgressionSettings Current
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
            ProgressionSettingsFile.log = log;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("PROGRESSION", FilePath + " created with the default values (edit and save: the server reloads it by itself)");
                }
                catch (Exception e)
                {
                    log("PROGRESSION", "could not create " + FilePath + ": " + e.Message);
                }
            }
            SteambirdsShared.ProgressionFileKeys.Apply(FilePath, log);      // the keys an older progression.json lacks (Shared\Network\ProgressionFileKeys.cs)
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

            ProgressionSettings? read = JsonSerializer.Deserialize<ProgressionSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.StartingUnlocks ??= new List<string>();
            read.CareerRewards ??= new List<CareerRewardSetting>();
            read.CareerRewards.RemoveAll(r => r == null || string.IsNullOrWhiteSpace(r.Id));
            foreach (CareerRewardSetting reward in read.CareerRewards) reward.Rewards ??= new List<CareerRewardItem>();
            read.Events ??= new EventSettings();
            read.Events.Fix();
            read.DeathUpgradeReduction = Math.Clamp(read.DeathUpgradeReduction, 0f, 1f);
            read.DeathUpgradeRounding = (read.DeathUpgradeRounding ?? "down").Trim().ToLowerInvariant();
            if (read.DeathUpgradeRounding != "up" && read.DeathUpgradeRounding != "nearest") read.DeathUpgradeRounding = "down";
            current = read;
            log("PROGRESSION", FilePath + " read: XP x" + read.PlaneXpMultiplier + ", pilot XP x" + read.PilotXpMultiplier +
                ", permadeath " + (read.Permadeath ? "yes" : "no (items " + (read.DeathItemWear ? "wear" : "keep their condition") + ", " +
                    read.DeathUpgradeReduction + " of the upgrades lost)") + ", pilot bonus on fall " + read.DeathPilotXpBonus + ", " +
                read.SkillLoadoutSlots + " loadout(s), " + read.HangarSlots + " hangar slot(s), " + read.CareerRewards.Count +
                " career reward(s)");
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
            {
                log("PROGRESSION", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys) +
                    (read.UnknownKeys.Keys.Any(k => k.Equals("deathPilotXpShare", StringComparison.OrdinalIgnoreCase))
                        ? " (deathPilotXpShare became deathPilotXpBonus: pilot XP now comes in real time)" : ""));
            }
        }
        catch (Exception e)
        {
            // A broken file keeps the last good settings.
            log("PROGRESSION", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    // Default file, with comments (the reader skips them).
    private const string DefaultFileText =
@"// Server progression (pilot, planes and skills). Save the file and the server reloads it by itself.
{
  // XP of each kill (1 = reconstructed formula: base health x the tier's xpTiers x the unit's xpMultiplier).
  ""planeXpMultiplier"": 1.0,

  // Multiplies the pilot XP that planes give (1 = original).
  ""pilotXpMultiplier"": 1.0,

  // Original rule: a kill gives at most half of the current level; at the maximum level, at most xpLimitForMaxLevel.
  ""capXpPerKill"": true,

  // true = a destroyed plane leaves the account (the rule of the old builds; the pilot keeps the XP the plane already gave in real time).
  // false = the plane goes back to the hangar and keeps counting for the pilot: the rule of the last build of the game (201219).
  ""permadeath"": false,

  // Pilot XP comes in real time: a share of the value of each hangar plane (90% in this game version,
  // 65% in the old ones). The rest comes when the plane is retired (hangar, ""Retire plane"").
  // How much of that rest the pilot also gets when the plane falls: 0 = original, 1 = all of it.
  ""deathPilotXpBonus"": 0.0,

  // What a crash costs a plane that comes back to the hangar (permadeath false): the rule of the last build of the game. The
  // launcher shows these only while permadeath is off.
  // deathItemWear: each crash takes one level off the items on the plane (the loadout in use and the alternative one); a supercharged
  // item loses its extra stats first. The game has four levels, Scuffed (1 crash) to Wrecked (4 crashes); the Workshop repairs them.
  // deathWearCargo: the items in the cargo wear too.
  ""deathItemWear"": true,
  ""deathWearCargo"": false,

  // The share of the upgrades a plane had accumulated that a crash takes away (0 = none; the game's own number is 0.5, half).
  // deathUpgradeRounding: how a share that is not a whole number counts: ""down"" (a plane with one upgrade keeps it),
  // ""nearest"" or ""up"".
  ""deathUpgradeReduction"": 0.5,
  ""deathUpgradeRounding"": ""down"",

  // Skill loadouts per pilot (0 = the game's base value; the original sold more in the store).
  ""skillLoadoutSlots"": 3,

  // Planes per account (the original had 2 and sold more).
  ""hangarSlots"": 3,

  // Rank of a new pilot.
  ""startingPilotLevel"": 1,

  // Extra unlocks for all accounts, for example ""playerclass_medic"". The game's unfinished pre-release planes come only
  // from here or from an account's unlocks (the launcher's Edit account): ""playerclass_bigbird"" (Big Bird) and
  // ""playerclass_angler"" (Angler). While one is in use, every player needs Steambirds Quieter 1.43.0 or newer to join.
  ""startingUnlocks"": [],

  // All classes unlocked from the start (not the pre-release Big Bird and Angler).
  ""unlockAllClasses"": false,

  // Classes unlocked by plane level, using the game's ""unlocks"" rules.
  ""unlockClassesByLevel"": true,

  // ""you did X% of the damage"" text after the bosses.
  ""postFightDetails"": true,

  // ""On kill"" (OnKill) pilot skills fire when the player kills an enemy.
  ""killSkillTrigger"": true,

  // Picks a portrait for pilots without one (needs portraits_config.txt from plugin 1.20.0+).
  ""randomPortrait"": true,

  // Checks on the server the points, requirements and maximum level of the pilot skills.
  ""validateSkills"": true,

  // Career rewards (Pilot School timeline). Example:
  // { ""id"": ""career_reward_rank5"", ""pilotLevel"": 5, ""rewards"": [ { ""type"": ""PilotXp"", ""amount"": 10 } ] }
  // Types delivered today: PilotXp, PlaneXp and Unlock (id = unlock item).
  ""careerRewards"": [],

  // Scheduled events: the game's own calendar (weekday events and the bounty weeks), read in UTC.
  // announce: the start and the end of an event show near every plane, and a player who comes into the Nexus or the open world
  // during an event is told it is on. /events lists what runs and what comes next.
  // bonuses: what a running event gives. The game's texts promise double XP and superior salvage in a place each weekday: a zone of
  // the open world (""zones"": the name of the zone or of its region) or a type of dungeon (""dungeons""). Both empty = everywhere.
  // ""xpMultiplier"": 2 = double XP. Superior salvage (the numbers are the project's, the original server's are in no game file):
  // ""lootTierBonus"": the items of the loot rolled there are this many tiers higher (0 = no change; tier 10 is the top);
  // ""materialChanceMultiplier"": the chance of the catalysts that only drop in that zone or dungeon (1 = no change);
  // ""materialExtraAmount"": units added to every drop of those catalysts (0 = none).
  ""events"": {
    ""enabled"": true,
    ""announce"": true,
    ""bonuses"": [
      { ""event"": ""event_daily_sunday"", ""zones"": [ ""Robot Factory"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_monday"", ""dungeons"": [ ""DungeonIce"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_tuesday"", ""zones"": [ ""Hospital Area"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_wednesday"", ""dungeons"": [ ""DungeonFire"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_thursday"", ""zones"": [ ""Egyptian Dig"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_friday"", ""zones"": [ ""Noble Estates"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 },
      { ""event"": ""event_daily_saturday"", ""zones"": [ ""Imperial Palace"" ], ""xpMultiplier"": 2.0, ""lootTierBonus"": 1, ""materialChanceMultiplier"": 2.0, ""materialExtraAmount"": 1 }
    ]
  }
}
";
}
