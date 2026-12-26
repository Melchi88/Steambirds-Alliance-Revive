using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsShared;

// Host settings of the open world (world.json, next to dungeons.json and enemies.json).
// The file is created with the defaults the first time the server starts and read again when it changes:
// most values apply at once, the map ones (seed, radius, land fraction) apply the next time the world is built
// (the world is built when the first player arrives and discarded when the last one leaves).
public sealed partial class WorldSettings
{
    public string Note { get; set; } = "";

    // false: no portal to the open world in the Nexus and /world refuses.
    public bool Enabled { get; set; } = true;

    // Name of the world on the portal of the Nexus and in the island mission (procName of the welcome).
    // Used when GeneratedName is off. ShownName is what players actually read.
    public string Name { get; set; } = "Open World";

    // On: the portal and the island mission use a name built from the world seed (IslandNames), in the style of the
    // original islands. The same seed always gives the same name. Off: Name is used.
    public bool GeneratedName { get; set; }

    // What the portal, the island mission and the friend list show. "seed" is the seed the world was built with
    // (a settings seed of 0 is replaced when the world is built). With no seed yet, the written name is kept.
    public string ShownName(int seed)
    {
        if (!GeneratedName) return Name;
        int used = seed != 0 ? seed : Seed;
        return used == 0 ? Name : IslandNames.FromSeed(used);
    }

    // Players in the world at the same time (shown as (n/max) on the Nexus portal).
    public int MaxPlayers { get; set; } = 16;

    // Seed of the map. The same seed always gives the same world. 0 = a new random world every time it is built.
    public int Seed { get; set; } = 201219;

    // Size of the world: 1 = the client's default radius (650 units), 1.3333 = a third wider (the default here). The regions grow with it.
    public float SizeScale { get; set; } = 1.3333f;

    // Size of each island and biome (1 = the disk sizes of the game's config, 24.5 to 61 units). Bigger = fewer, larger regions with room for enemies.
    public float BiomeScale { get; set; } = 2.5f;

    // Size of each biome band compared with the game (1 = the game's own share of the radius). The rings still fill the world.
    // Keys: beach, lowlands, midlands, highlands, mountains, highmountains (WorldBiomeScales).
    public Dictionary<string, float> BiomeSizes { get; set; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

    // The hints and events the game's client is told about the open world (flags, once-keys and events): docs/map-format.md ("clientInfo").
    // Left out, with a line in the log, when it has an error (Fix).
    public SteambirdsShared.ClientInfoFile? ClientInfo { get; set; }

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
    // No ordinary enemy group spawns closer than this to the sides of a boss arena, or of a live event boss's (WorldServer.Sites.cs).
    public float BossArenaSafeZone { get; set; } = SteambirdsShared.WorldFileEnsure.BossArenaSafeZoneDefault;
    // Ordinary enemies that come closer than this to the arena of a living boss turn around and leave (WorldServer.KeepOut.cs). 0 = off.
    public float BossArenaFleeDistance { get; set; } = SteambirdsShared.WorldFileEnsure.BossArenaFleeDistanceDefault;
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
    // How long the ground of a killed event boss stays clear of new enemies and bosses (WorldServer.EventQuiet.cs). 0 = off.
    public float EventBossQuietSeconds { get; set; } = SteambirdsShared.WorldFileEnsure.EventBossQuietSecondsDefault;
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
    // Carriers dropped by the enemies the players shoot down (carriers.mode "kills" or "both"; WorldServer.CarrierDrops.cs).
    public CarrierDropSettings CarrierDrops { get; set; } = new CarrierDropSettings();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }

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

    public sealed class DungeonDrop
    {
        public bool Enabled { get; set; } = true;
        // The tier that decides which biomes open it; null = the game's own tier of the dungeon.
        public int? Tier { get; set; }
    }
}

public static partial class WorldSettingsFile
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
            WorldFileEnsure.Apply(FilePath, logger);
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
            log("WORLD", (atStart ? "" : "read again: ") + FilePath + ": " + (read.Enabled ? "on" : "OFF") + ", '" +
                read.ShownName(read.Seed) + "'" + (read.GeneratedName ? " (generated)" : "") + ", seed " +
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
        s.ClientInfo = WorldClientInfo.Checked(s.ClientInfo, log);
        s.Name = string.IsNullOrWhiteSpace(s.Name) ? "Open World" : s.Name.Trim();
        if (s.Name.Length > 32) s.Name = s.Name.Substring(0, 32);
        s.MaxPlayers = Math.Clamp(s.MaxPlayers, 1, 128);
        s.LandFraction = Math.Clamp(s.LandFraction, 0.1f, 1f);
        s.SizeScale = Math.Clamp(s.SizeScale, 1f, 4f);
        s.BiomeScale = Math.Clamp(s.BiomeScale, 1f, 6f);
        s.BiomeSizes ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        var biomeSizes = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (string band in WorldBiomeScales.Bands) biomeSizes[band] = WorldBiomeScales.Of(s.BiomeSizes, band);
        s.BiomeSizes = biomeSizes;
        s.Layout = string.IsNullOrWhiteSpace(s.Layout) ? "rings" : s.Layout.Trim().ToLowerInvariant();
        s.EdgeMode = ReadEdgeMode(s);
        s.EdgeMargin = Math.Clamp(s.EdgeMargin, 6f, 120f);
        s.EdgeNexusDistance = Math.Clamp(s.EdgeNexusDistance, 0f, 300f);
        s.BossArenaSize = Math.Clamp(s.BossArenaSize, 24f, 240f);
        s.BossArenaMinDistance = Math.Clamp(s.BossArenaMinDistance, 0f, 600f);
        s.BossArenaSafeZone = Math.Clamp(s.BossArenaSafeZone, SteambirdsShared.WorldFileEnsure.BossArenaSafeZoneMin, 300f);
        s.BossArenaFleeDistance = Math.Clamp(s.BossArenaFleeDistance, 0f, 300f);
        s.MeowzaGuardMinTier = Math.Clamp(s.MeowzaGuardMinTier, 1, 10);
        s.EventBossChance = Math.Clamp(s.EventBossChance, 0f, 1f);
        s.EventBossCheckSeconds = Math.Clamp(s.EventBossCheckSeconds, 10f, 86400f);
        s.EventBossMaxAlive = Math.Clamp(s.EventBossMaxAlive, 0, 8);
        s.EventBossLifetimeSeconds = s.EventBossLifetimeSeconds <= 0f ? 0f : Math.Clamp(s.EventBossLifetimeSeconds, 60f, 86400f);
        s.EventBossQuietSeconds = Math.Clamp(s.EventBossQuietSeconds, 0f, 3600f);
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
        e.Density = WorldEnemyDensity.Clamp(e.Density);
        e.MaxAlive = Math.Clamp(e.MaxAlive, 1, WorldEnemyDensity.MaxAliveLimit);
        e.MaxAlivePerRegion = Math.Clamp(e.MaxAlivePerRegion, 0, WorldEnemyDensity.RegionMax);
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
        c.Mode = CarrierDropRules.Mode(c.Mode);
        WorldSettings.CarrierDropSettings d = s.CarrierDrops ??= new WorldSettings.CarrierDropSettings();
        d.Chance = Math.Clamp(d.Chance, 0f, 100f);
        d.BossChance = Math.Clamp(d.BossChance, 0f, 100f);
        d.TierRange = Math.Clamp(d.TierRange, 0, CarrierDropRules.MaxTier);
        d.TutorialBoost = Math.Clamp(d.TutorialBoost, 0f, 100f);
        d.MaxAtOnce = Math.Clamp(d.MaxAtOnce, 0, 12);
        d.CooldownSeconds = Math.Max(0f, d.CooldownSeconds);
        d.LifetimeSeconds = Math.Max(30f, d.LifetimeSeconds);
        d.Distance = Math.Clamp(d.Distance, 20f, 300f);
        d.Dungeons = new Dictionary<string, WorldSettings.DungeonDrop>(
            (d.Dungeons ?? new Dictionary<string, WorldSettings.DungeonDrop>()).Where(p => p.Value != null), StringComparer.OrdinalIgnoreCase);
        foreach (WorldSettings.DungeonDrop dungeon in d.Dungeons.Values)
        {
            if (dungeon.Tier.HasValue) dungeon.Tier = Math.Clamp(dungeon.Tier.Value, 0, CarrierDropRules.MaxTier);
        }
        WorldRulesFix.Apply(s);
        WorldTerritoryFix.Apply(s);
    }
}
