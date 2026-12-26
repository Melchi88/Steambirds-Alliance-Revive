using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsShared;

// World settings: the sections of world.json that are classes of their own (event bosses, enemies, carriers).
public sealed partial class WorldSettings
{
    // One boss of the event list. The game has the units (the "54 - ... Event" folders of the configBinary, with the level each one
    // is meant for in islandQuestEnemies) and the types of the spawn tables (EventBossSpawnConfig, PopupSetpieceConfig), but the
    // island config that lists them is empty in every build, so which boss appears where is rebuilt.
    public sealed class EventBossEntry
    {
        // Unit name of the boss ("kraken", "spiderboss").
        public string Boss { get; set; } = "";
        // Chance of this boss against the others of the list (the game's spawnWeight).
        public float Weight { get; set; } = 1f;
        // Zones where it may appear: the zone's name ("Imperial Palace"), the name of its region ("highmountains2") or its base
        // ("highmountains"). Empty = every zone whose tier is at least MinRegionTier (2 lowlands, 3 midlands, 4 to 5 highlands, 6
        // mountains, 8 highmountains).
        public List<string> Zones { get; set; } = new List<string>();
        public int MinRegionTier { get; set; } = 3;
        // Events of the game's calendar that must be running ("event_daily_sunday"): with one, the boss is a popup set piece of that
        // event. Empty = at any time.
        public List<string> RequiredEvents { get; set; } = new List<string>();
        // Chat lines, with {boss} and {zone}. Empty = the default line.
        public string AnnounceOnSpawn { get; set; } = "";
        public string AnnounceOnDeath { get; set; } = "";
        // The arena painted under the boss where it appears, kept after it dies or leaves: a name of the game's territoryTiles
        // ("egyptianboss", "dungeoneye"...). "" = no arena. ArenaSize: side in units, 0 = 1.25 times bossArenaSize (to the nearest whole cell).
        public string ArenaTile { get; set; } = "";
        public float ArenaSize { get; set; }

        // Kai, Jinn and Rei (kaiju, raijin, thunderboss) fought on their own ground in the original game (videos of the Kai bounty:
        // teal fog, paved floor, palace cliffs and towers). The tile is not in the game data; egyptianboss is the one that matches
        // (every tile of the game painted in the world and compared with the videos, 09/12/2026). Reconstruction.
        public const string ThreeBrothersArena = "egyptianboss";

        public static List<EventBossEntry> Defaults()
        {
            return new List<EventBossEntry>
            {
                new EventBossEntry { Boss = "raceboss", MinRegionTier = 3 },
                new EventBossEntry { Boss = "treasureship", MinRegionTier = 3 },
                new EventBossEntry { Boss = "kraken", MinRegionTier = 4 },
                new EventBossEntry { Boss = "spiderboss", MinRegionTier = 6 },
                new EventBossEntry { Boss = "kaiju", MinRegionTier = 6, ArenaTile = ThreeBrothersArena },
                new EventBossEntry { Boss = "raijin", MinRegionTier = 6, ArenaTile = ThreeBrothersArena },
                new EventBossEntry { Boss = "thunderboss", MinRegionTier = 6, ArenaTile = ThreeBrothersArena }
            };
        }
    }

    public sealed partial class EnemySettings
    {
        // false: an empty world (just the map).
        public bool Enabled { get; set; } = true;
        // Enemies exist only near the players: spawn sites closer than SpawnRadius get their enemies, enemies farther than
        // DespawnRadius from every player are taken away (units).
        public float SpawnRadius { get; set; } = 150f;
        public float DespawnRadius { get; set; } = 260f;
        // A player's client is only told about the enemies within this distance of their plane (units), so the radar does not
        // fill the screen with arrows for enemies far away. An enemy leaves the client a little beyond it. 0 = tell everybody
        // about every enemy. Keep it above wakeRadius, or enemies wake up before they show.
        public float ViewRadius { get; set; } = 90f;
        // Distance between spawn sites, in tiles (12 units), before Enemy density. Smaller = more enemies.
        public float SiteSpacingTiles { get; set; } = 4f;
        // How full the world is around each player (WorldEnemyDensity). 2 places twice the sites and lets each player keep
        // twice MaxAlive enemies nearby. 1 keeps the spacing and gives each player MaxAlive, instead of one shared cap.
        public float Density { get; set; } = WorldEnemyDensity.Default;
        // Enemies one player keeps alive before density multiplies it. Each player has their own count, except players close together
        // (within SpawnRadius of each other): they share one.
        public int MaxAlive { get; set; } = 100;
        // Most enemies from spawn sites one map region (a biome zone) keeps alive at once, whoever is in it. 0 = no limit.
        public int MaxAlivePerRegion { get; set; } = WorldEnemyDensity.RegionDefault;
        // Most enemies in a group (a leader and its followers).
        public int GroupSizeMax { get; set; } = 4;
        // A sleeping enemy wakes up when a player comes this close (units).
        public float WakeRadius { get; set; } = 75f;
        // Multiplies the time a spawn site waits after its enemies died (the base is the region's
        // secondsPerStandardEnemyIn10x10 of the game's config times the enemies in the group).
        public float RespawnScale { get; set; } = 1f;
        public float HealthMultiplier { get; set; } = 1f;
        // Level of the enemies by region: added to the tier of the region (negative = easier).
        public int TierOffset { get; set; }
        // Names of enemy templates the world never spawns (for example a unit that does not work well yet).
        public List<string> Skip { get; set; } = new List<string>();
        // true: only finished units spawn (WorldServer.Ready.cs): a unit with an AI or a formation of its own that is marked ready
        // (AiCredits). Units that only have a generic AI, or an unfinished one, stay out.
        public bool ReadyOnly { get; set; }
        // The home leash of the units the game gives a maxHomeDistance (90 units, 45 or 60 units out): pulled farther than that from the place
        // they were born they go back (show "!", fly home at speed 10 without shooting, get half their health back, go on). This multiplies
        // the game's distance: 1 = the game's own, 2 = twice as far, 0 = no leash. The open world only.
        public float HomeLeash { get; set; } = HomeLeashRules.Default;
    }

    public sealed class CarrierSettings
    {
        // Dungeon carriers (portals) that appear in the world from time to time, one of an open dungeon of dungeons.json.
        public bool Enabled { get; set; } = true;
        public int MaxAtOnce { get; set; } = 2;
        public float EverySeconds { get; set; } = 180f;
        // How long a carrier stays before it leaves (the client shows the countdown).
        public float LifetimeSeconds { get; set; } = 600f;
        // Distance from the spawn point where carriers may appear (units).
        public float MinDistance { get; set; } = 120f;
        public float MaxDistance { get; set; } = 900f;
        // "timer" (the carriers above, at random places), "kills" (only CarrierDrops) or "both".
        public string Mode { get; set; } = CarrierDropRules.ModeTimer;
    }

    public sealed class CarrierDropSettings
    {
        // Percentages for each enemy (and each boss) shot down.
        public float Chance { get; set; } = CarrierDropRules.DefaultChance;
        public float BossChance { get; set; } = CarrierDropRules.DefaultBossChance;
        // A dungeon whose tier is at most this far from the tier of the biome can drop.
        public int TierRange { get; set; } = CarrierDropRules.DefaultTierRange;
        // Multiplies the chances for the tutorial mission dungeons a pilot has not finished (0 = they never drop).
        public float TutorialBoost { get; set; } = CarrierDropRules.DefaultTutorialBoost;
        // Flying into the carrier of the next tutorial mission takes the mission, as the Mission Transport would.
        public bool TakeTutorialMission { get; set; } = true;
        public int MaxAtOnce { get; set; } = CarrierDropRules.DefaultMaxAtOnce;
        // No other drop for this long after one.
        public float CooldownSeconds { get; set; } = CarrierDropRules.DefaultCooldownSeconds;
        public float LifetimeSeconds { get; set; } = CarrierDropRules.DefaultLifetimeSeconds;
        // The carrier appears about Distance units from the enemy; false: at a random place (carriers.minDistance / maxDistance).
        public bool NearEnemy { get; set; } = true;
        public float Distance { get; set; } = CarrierDropRules.DefaultDistance;
        // Units another unit summoned also roll (off: a boss that keeps calling units cannot be farmed).
        public bool CountSummoned { get; set; }
        public bool Announce { get; set; } = true;
        // What differs per dungeon type.
        public Dictionary<string, DungeonDrop> Dungeons { get; set; } = new Dictionary<string, DungeonDrop>(StringComparer.OrdinalIgnoreCase);
    }
}
