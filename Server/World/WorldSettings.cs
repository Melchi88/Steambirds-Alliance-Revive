using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings of the open world (world.json, next to dungeons.json and enemies.json).
// The file is created with the defaults the first time the server starts and read again when it changes:
// most values apply at once, the map ones (seed, radius, land fraction) apply the next time the world is built
// (the world is built when the first player arrives and discarded when the last one leaves).
public sealed class WorldSettings
{
    public string Note { get; set; } = "";

    // false: no portal to the open world in the Nexus and /world refuses.
    public bool Enabled { get; set; } = true;

    // Name of the world on the portal of the Nexus and in the island mission (procName of the welcome).
    public string Name { get; set; } = "Open World";

    // Players in the world at the same time (shown as (n/max) on the Nexus portal).
    public int MaxPlayers { get; set; } = 16;

    // Seed of the map. The same seed always gives the same world. 0 = a new random world every time it is built.
    public int Seed { get; set; } = 201219;

    // Size of the world: 1 = the client's default radius (650 units), 1.3333 = a third wider (the default here). The regions grow with it.
    public float SizeScale { get; set; } = 1.3333f;

    // Size of each island and biome (1 = the disk sizes of the game's config, 24.5 to 61 units). Bigger = fewer, larger regions with room for enemies.
    public float BiomeScale { get; set; } = 2.5f;

    // "rings": concentric rings by the game's elevation bands, the tier going up outwards (Ruined City in the center, then the
    // lowlands, midlands, highlands, Noble Estates and Imperial Palace around the whole map; the variant of each ring comes from its
    // direction on the Sergeant's map). "original": the twelve zones placed like the Sergeant's map (highlands in the corners).
    // "random": islands made of random disks (BiomeScale and LandFraction apply to this one only).
    public string Layout { get; set; } = "rings";

    // Build the world when the server starts (and again when the settings of the map change), before any player comes in, so the
    // launcher shows it and the first player does not wait. false: it is built when the first player arrives.
    public bool Pregenerate { get; set; } = true;

    // What happens to a plane that flies out of the world (WorldServer.Edge.cs), one of EdgeModes:
    //   "wall"  an invisible wall: a plane closer than EdgeMargin units to the border is stopped and put back inside (default).
    //   "nexus" no wall: a plane that goes EdgeNexusDistance units past the border is sent back to Rebel City, like the original
    //           server did when a player flew out of the map.
    //   "none"  no limit: the plane flies on past the border for as long as it likes.
    // "" (a world.json from before this key) is "wall", or "none" when its old switch edgeWall was false (WorldSettingsFile.Fix).
    public string EdgeMode { get; set; } = "";
    public float EdgeMargin { get; set; } = 24f;
    public float EdgeNexusDistance { get; set; } = 20f;

    public static class EdgeModes
    {
        public const string Wall = "wall";
        public const string Nexus = "nexus";
        public const string None = "none";
    }

    // Fraction (0 to 1) of the world's circle that is land; the rest is water.
    public float LandFraction { get; set; } = 0.6f;

    // Boss arenas: each world boss (Ambassador, Ra Generator, Noble Politician, Lobbyist...) lives in its own region of the game
    // (ufoboss, solarisboss...), a square of BossArenaSize units (rounded to whole 12-unit cells of the floor grid, its sides along
    // the grid) stamped inside its zone, with its own floor, cliffs and colors.
    // The arenas are at least BossArenaMinDistance units apart. BossArenaBosses changes one boss: size, tile (another
    // region of the game's territoryTiles, "none" = no arena) and layout (a wall drawing, WorldArenas.PlaceLayouts).
    public bool BossArenas { get; set; } = true;
    public float BossArenaSize { get; set; } = 36f;
    public float BossArenaMinDistance { get; set; } = 150f;
    public Dictionary<string, ArenaSettings> BossArenaBosses { get; set; } = new Dictionary<string, ArenaSettings>(StringComparer.OrdinalIgnoreCase);

    // Island mission ("Kill N remaining bosses guarding Meowza"): every boss the zones keep whose unit tier is at least
    // MeowzaGuardMinTier guards Meowza. When the last one dies, MeowzaTransport sends every player of the world to
    // The Great Leader's Command Center (DungeonFinalBoss). WorldServer.Meowza.cs.
    public int MeowzaGuardMinTier { get; set; } = 7;
    public bool MeowzaTransport { get; set; } = true;
    // The quest pointer at the nearest guard while the island mission is the active quest (WorldServer.Guidance.cs).
    public bool MeowzaGuidance { get; set; } = true;
    // The same pointer at the nearest unit of the active Pub quest (its kill and collect goals not done yet).
    public bool QuestGuidance { get; set; } = true;

    // Event bosses (WorldServer.EventBosses.cs): every EventBossCheckSeconds the server rolls EventBossChance (the game's
    // EventBossesConfig.spawnChance, 0.1) and an event boss of EventBossList appears in a zone near the players. At most
    // EventBossMaxAlive are alive; one that nobody kills leaves after EventBossLifetimeSeconds (0 = stays).
    public bool EventBosses { get; set; } = true;
    public float EventBossChance { get; set; } = 0.1f;
    public float EventBossCheckSeconds { get; set; } = 300f;
    public int EventBossMaxAlive { get; set; } = 1;
    public float EventBossLifetimeSeconds { get; set; } = 1800f;
    // An event boss is known to every player at any distance (its arrow on the radar), past enemies.viewRadius.
    public bool EventBossAlwaysVisible { get; set; } = true;
    // While an event boss is alive, the quest pointer of every player in the world shows the nearest one, before the active quest.
    public bool EventBossGuidance { get; set; } = true;
    public List<EventBossEntry> EventBossList { get; set; } = EventBossEntry.Defaults();

    // Where players are born and the radius around it where no enemy spawns (units).
    public SpawnSettings Spawn { get; set; } = new SpawnSettings();

    // Where the portal to the world stands in the Nexus (u, v of the Nexus map).
    public NexusPortalSettings NexusPortal { get; set; } = new NexusPortalSettings();

    public EnemySettings Enemies { get; set; } = new EnemySettings();

    public CarrierSettings Carriers { get; set; } = new CarrierSettings();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }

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

    public sealed class ArenaSettings
    {
        // Side of the square in units; 0 = BossArenaSize.
        public float Size { get; set; }
        // "" = the game's region for this boss, "none" = no arena, else a name of territoryTiles.
        public string Tile { get; set; } = "";
        public List<string> Layout { get; set; } = new List<string>();
    }

    public sealed class SpawnSettings
    {
        public float X { get; set; }
        public float Y { get; set; } = 8.5f;
        public float Rotation { get; set; }
        public float SafeZoneRadius { get; set; } = 30f;
    }

    public sealed class NexusPortalSettings
    {
        public bool Enabled { get; set; } = true;
        public float U { get; set; } = 58f;
        public float V { get; set; } = 9f;
        public float Rot { get; set; }
    }

    public sealed class EnemySettings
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
        // Distance between spawn sites, in tiles (12 units). Smaller = more enemies.
        public float SiteSpacingTiles { get; set; } = 4f;
        // Most enemies alive in the world at once (the server limit is 140 per instance).
        public int MaxAlive { get; set; } = 100;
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
    }
}

public static class WorldSettingsFile
{
    public const string FileName = "world.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static readonly object gate = new object();
    private static WorldSettings current = new WorldSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Current settings; the file is checked again at most once per second.
    public static WorldSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged(false);
                }
                return current;
            }
        }
    }

    public static void Start(Action<string, string> logger)
    {
        lock (gate)
        {
            log = logger;
            WorldSettingsUpgrade.Run(FilePath, logger);
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("WORLD", FilePath + " created with the default values");
                }
                catch (Exception e)
                {
                    log("WORLD", "could not create " + FilePath + ": " + e.Message);
                }
            }
            ReloadIfChanged(true);
        }
    }

    private static void ReloadIfChanged(bool atStart)
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            WorldSettings? read = JsonSerializer.Deserialize<WorldSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            Fix(read);
            current = read;
            log("WORLD", (atStart ? "" : "read again: ") + FilePath + ": " + (read.Enabled ? "on" : "OFF") + ", '" + read.Name + "', seed " +
                (read.Seed == 0 ? "random" : read.Seed.ToString()) + ", " + read.MaxPlayers + " player(s), enemies " +
                (read.Enemies.Enabled ? "on" : "off") + ", carriers " + (read.Carriers.Enabled ? "on" : "off"));
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("WORLD", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            log("WORLD", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    // "wall", "nexus" or "none". A file with no edgeMode is from before the key: its old switch edgeWall (true = the wall, false = no limit)
    // still decides, even when WorldSettingsUpgrade could not rewrite the file. Anything else is refused with a log line and gives the wall.
    private static string ReadEdgeMode(WorldSettings s)
    {
        string mode = (s.EdgeMode ?? "").Trim().ToLowerInvariant();
        if (mode.Length == 0)
        {
            bool oldSwitchOff = s.UnknownKeys != null && s.UnknownKeys.TryGetValue("edgeWall", out JsonElement old) && old.ValueKind == JsonValueKind.False;
            return oldSwitchOff ? WorldSettings.EdgeModes.None : WorldSettings.EdgeModes.Wall;
        }
        if (mode == WorldSettings.EdgeModes.Wall || mode == WorldSettings.EdgeModes.Nexus || mode == WorldSettings.EdgeModes.None) return mode;
        log("WORLD", "edgeMode '" + s.EdgeMode + "' in " + FileName + " is not wall, nexus or none: using wall");
        return WorldSettings.EdgeModes.Wall;
    }

    // Puts every value in a range the world can work with.
    private static void Fix(WorldSettings s)
    {
        s.Name = string.IsNullOrWhiteSpace(s.Name) ? "Open World" : s.Name.Trim();
        if (s.Name.Length > 32) s.Name = s.Name.Substring(0, 32);
        s.MaxPlayers = Math.Clamp(s.MaxPlayers, 1, 128);
        s.LandFraction = Math.Clamp(s.LandFraction, 0.1f, 1f);
        s.SizeScale = Math.Clamp(s.SizeScale, 1f, 4f);
        s.BiomeScale = Math.Clamp(s.BiomeScale, 1f, 6f);
        s.Layout = string.IsNullOrWhiteSpace(s.Layout) ? "rings" : s.Layout.Trim().ToLowerInvariant();
        s.EdgeMode = ReadEdgeMode(s);
        s.EdgeMargin = Math.Clamp(s.EdgeMargin, 6f, 120f);
        s.EdgeNexusDistance = Math.Clamp(s.EdgeNexusDistance, 0f, 300f);
        s.BossArenaSize = Math.Clamp(s.BossArenaSize, 24f, 240f);
        s.BossArenaMinDistance = Math.Clamp(s.BossArenaMinDistance, 0f, 600f);
        s.MeowzaGuardMinTier = Math.Clamp(s.MeowzaGuardMinTier, 1, 10);
        s.EventBossChance = Math.Clamp(s.EventBossChance, 0f, 1f);
        s.EventBossCheckSeconds = Math.Clamp(s.EventBossCheckSeconds, 10f, 86400f);
        s.EventBossMaxAlive = Math.Clamp(s.EventBossMaxAlive, 0, 8);
        s.EventBossLifetimeSeconds = s.EventBossLifetimeSeconds <= 0f ? 0f : Math.Clamp(s.EventBossLifetimeSeconds, 60f, 86400f);
        s.EventBossList = (s.EventBossList ?? new List<WorldSettings.EventBossEntry>()).Where(b => b != null && !string.IsNullOrWhiteSpace(b.Boss)).ToList();
        foreach (WorldSettings.EventBossEntry entry in s.EventBossList)
        {
            entry.Boss = entry.Boss.Trim();
            entry.Weight = Math.Clamp(entry.Weight, 0f, 1000f);
            entry.MinRegionTier = Math.Clamp(entry.MinRegionTier, 0, 10);
            entry.Zones ??= new List<string>();
            entry.RequiredEvents ??= new List<string>();
            entry.AnnounceOnSpawn ??= "";
            entry.AnnounceOnDeath ??= "";
            entry.ArenaTile = (entry.ArenaTile ?? "").Trim();
            entry.ArenaSize = entry.ArenaSize <= 0f ? 0f : Math.Clamp(entry.ArenaSize, 24f, 240f);
        }
        s.BossArenaBosses = new Dictionary<string, WorldSettings.ArenaSettings>(
            (s.BossArenaBosses ?? new Dictionary<string, WorldSettings.ArenaSettings>()).Where(p => p.Value != null),
            StringComparer.OrdinalIgnoreCase);
        foreach (WorldSettings.ArenaSettings arena in s.BossArenaBosses.Values)
        {
            arena.Tile ??= "";
            arena.Layout ??= new List<string>();
        }
        s.Spawn ??= new WorldSettings.SpawnSettings();
        s.Spawn.SafeZoneRadius = Math.Clamp(s.Spawn.SafeZoneRadius, 0f, 300f);
        s.NexusPortal ??= new WorldSettings.NexusPortalSettings();
        WorldSettings.EnemySettings e = s.Enemies ??= new WorldSettings.EnemySettings();
        e.SpawnRadius = Math.Clamp(e.SpawnRadius, 40f, 400f);
        e.DespawnRadius = Math.Clamp(e.DespawnRadius, e.SpawnRadius + 30f, 800f);
        e.ViewRadius = e.ViewRadius <= 0f ? 0f : Math.Clamp(e.ViewRadius, 40f, 800f);
        e.SiteSpacingTiles = Math.Clamp(e.SiteSpacingTiles, 1.5f, 30f);
        e.MaxAlive = Math.Clamp(e.MaxAlive, 1, 130);
        e.GroupSizeMax = Math.Clamp(e.GroupSizeMax, 1, 8);
        e.WakeRadius = Math.Clamp(e.WakeRadius, 10f, 300f);
        e.RespawnScale = Math.Clamp(e.RespawnScale, 0.05f, 100f);
        if (e.HealthMultiplier <= 0f) e.HealthMultiplier = 1f;
        e.Skip ??= new List<string>();
        WorldSettings.CarrierSettings c = s.Carriers ??= new WorldSettings.CarrierSettings();
        c.MaxAtOnce = Math.Clamp(c.MaxAtOnce, 0, 12);
        c.EverySeconds = Math.Max(10f, c.EverySeconds);
        c.LifetimeSeconds = Math.Max(30f, c.LifetimeSeconds);
        c.MinDistance = Math.Max(0f, c.MinDistance);
        c.MaxDistance = Math.Max(c.MinDistance + 50f, c.MaxDistance);
    }

    // Default file (the reader skips the comments).
    private const string DefaultFileText =
@"// Open world of the server (terrain 'Basic'). Reloaded when it changes; the map values (seed, landFraction) apply the next
// time the world is built (when the first player arrives after everybody left).
{
  // false: no portal in the Nexus and /world refuses.
  ""enabled"": true,

  // Name on the Nexus portal and in the island mission (""Free <name> from Imperial control"").
  ""name"": ""Open World"",

  // Players in the world at the same time.
  ""maxPlayers"": 16,

  // Seed of the map: the same seed makes the same world. 0 = a new random world each time it is built.
  ""seed"": 201219,

  // Size of the world: 1 = the client's default radius (650 units), 1.3333 = a third wider. The regions grow with it.
  ""sizeScale"": 1.3333,

  // Size of each island and biome (1 = the disk sizes of the game's config, 24.5 to 61 units). Bigger = fewer, larger regions with room for enemies.
  ""biomeScale"": 2.5,

  // ""rings"": concentric rings by the game's elevation bands, the tier going up outwards (Ruined City in the center, then the
  // lowlands, midlands, highlands, Noble Estates and Imperial Palace around the whole map; the variant of each ring comes from its
  // direction on the Sergeant's map). ""original"": the twelve zones placed like the Sergeant's map (highlands in the corners).
  // ""random"": islands made of random disks (biomeScale and landFraction apply to this one only).
  ""layout"": ""rings"",

  // Build the world when the server starts (and again when the map settings change), before any player comes in, so the launcher
  // shows it and the first player does not wait. false: it is built when the first player arrives.
  ""pregenerate"": true,

  // What happens to a plane that flies out of the world:
  //   ""wall""  an invisible wall: a plane closer than edgeMargin units to the border is stopped and put back inside.
  //   ""nexus"" no wall: a plane that goes edgeNexusDistance units past the border is sent back to Rebel City (what the original
  //           server did when a player flew out of the map).
  //   ""none""  no limit: the plane flies on past the border.
  ""edgeMode"": ""wall"",
  ""edgeMargin"": 24,
  ""edgeNexusDistance"": 20,

  // Fraction of the world's circle that is land (the rest is water).
  ""landFraction"": 0.6,

  // Boss arenas: each world boss (Ambassador, Ra Generator, Noble Politician, Lobbyist, Pharaoh...) lives in its own region of the
  // game, a square of bossArenaSize units (whole 12-unit cells of the floor grid) inside its zone with its own floor, cliffs and
  // colors. Arenas stay bossArenaMinDistance apart.
  ""bossArenas"": true,
  ""bossArenaSize"": 36,
  ""bossArenaMinDistance"": 150,
  // One boss by its unit name: ""size"", ""tile"" (a region of the game's territoryTiles, ""none"" = no arena) and ""layout"" (rows
  // of a wall drawing, one character per 3 units: W = wall, o = the center, space = keep, anything else = no wall). Example:
  // ""ufo"": { ""size"": 48, ""layout"": [ ""W...W"", ""..o.."", ""W...W"" ] }
  ""bossArenaBosses"": {},

  // Island mission (the game's ""Kill N remaining bosses guarding Meowza""): every boss the zones keep whose unit tier is at least
  // meowzaGuardMinTier guards Meowza (each one counts once). When the last one dies, meowzaTransport sends every player of the
  // world to The Great Leader's Command Center (DungeonFinalBoss) 10 seconds later.
  ""meowzaGuardMinTier"": 7,
  ""meowzaTransport"": true,
  // meowzaGuidance: while the island mission is the active quest, the game's quest pointer (edge of the screen, with the boss's
  // picture and distance) shows the nearest guard. A guard not in the world yet comes in asleep where it lives so it can be shown.
  ""meowzaGuidance"": true,
  // questGuidance: the same pointer at the nearest unit of the active Pub quest (kill and collect goals not done yet). A world
  // boss the zones keep comes in asleep where it lives; an ordinary unit is only shown when one is alive somewhere in the world.
  ""questGuidance"": true,

  // Event bosses: every eventBossCheckSeconds the server rolls eventBossChance (the game's own spawnChance is 0.1) and one boss of
  // eventBossList appears in a zone near the players, announced in the chat. At most eventBossMaxAlive are alive at once, and one
  // nobody kills leaves after eventBossLifetimeSeconds (0 = stays). An entry: boss (unit name), weight, zones (names; empty = every
  // zone of at least minRegionTier), requiredEvents (ids of the game's calendar, for example ""event_daily_sunday"": the boss only
  // appears while one runs, like a popup set piece), announceOnSpawn and announceOnDeath ({boss} and {zone} in the text).
  // arenaTile: the ground painted under the boss where it appears (a name of the game's territoryTiles, """" = none), kept
  // after it dies or leaves; arenaSize: its side in units (0 = 1.25 times bossArenaSize, to the nearest whole 12-unit cell: 48). Kai, Jinn and Rei had their own ground in the
  // original game: egyptianboss (picked by comparing every tile of the game in the world with videos of the fights).
  // The game's own island config that said which boss appears where is empty in every build, so this list is rebuilt.
  ""eventBosses"": true,
  ""eventBossChance"": 0.1,
  ""eventBossCheckSeconds"": 300,
  ""eventBossMaxAlive"": 1,
  ""eventBossLifetimeSeconds"": 1800,
  // eventBossAlwaysVisible: every player knows an event boss at any distance (its arrow on the radar), past enemies.viewRadius.
  ""eventBossAlwaysVisible"": true,
  // eventBossGuidance: while an event boss is alive, the quest pointer (edge of the screen, with its picture and distance) shows
  // the nearest one, before the active quest. When it dies or leaves, the pointer goes back to the quest.
  ""eventBossGuidance"": true,
  ""eventBossList"": [
    { ""boss"": ""raceboss"", ""minRegionTier"": 3 },
    { ""boss"": ""treasureship"", ""minRegionTier"": 3 },
    { ""boss"": ""kraken"", ""minRegionTier"": 4 },
    { ""boss"": ""spiderboss"", ""minRegionTier"": 6 },
    { ""boss"": ""kaiju"", ""minRegionTier"": 6, ""arenaTile"": ""egyptianboss"" },
    { ""boss"": ""raijin"", ""minRegionTier"": 6, ""arenaTile"": ""egyptianboss"" },
    { ""boss"": ""thunderboss"", ""minRegionTier"": 6, ""arenaTile"": ""egyptianboss"" }
  ],

  // Where players are born (the center of the starting beach) and the radius around it with no enemy spawn site (units). Keep it smaller
  // than the beach (about 68 units at the default size): a safe zone that covers the whole beach leaves City Ruins without enemies.
  // The Map tab of Server > Open world draws it.
  ""spawn"": { ""x"": 0, ""y"": 8.5, ""rotation"": 0, ""safeZoneRadius"": 30 },

  // The portal to the world in the Nexus (u, v of the Nexus map, like the dungeon carriers of dungeons.json).
  ""nexusPortal"": { ""enabled"": true, ""u"": 58, ""v"": 9, ""rot"": 0 },

  // Enemies: they only exist near the players. The type of enemy comes from the region (beach, lowlands, midlands, highlands,
  // mountains, highmountains). The AI is the same as everywhere else (enemies.json / the Enemy AI tab).
  ""enemies"": {
    ""enabled"": true,
    ""spawnRadius"": 150,
    ""despawnRadius"": 260,
    // A client is only told about the enemies within viewRadius units of its plane (so the radar shows no arrows for the far ones).
    // 0 = every enemy to every player. Keep it above wakeRadius.
    ""viewRadius"": 90,
    ""siteSpacingTiles"": 4,
    ""maxAlive"": 100,
    ""groupSizeMax"": 4,
    ""wakeRadius"": 75,
    ""respawnScale"": 1.0,
    ""healthMultiplier"": 1.0,
    ""tierOffset"": 0,
    ""skip"": []
  },

  // Dungeon carriers that appear in the world (the dungeons come from dungeons.json).
  ""carriers"": {
    ""enabled"": true,
    ""maxAtOnce"": 2,
    ""everySeconds"": 180,
    ""lifetimeSeconds"": 600,
    ""minDistance"": 120,
    ""maxDistance"": 520
  }
}
";
}
