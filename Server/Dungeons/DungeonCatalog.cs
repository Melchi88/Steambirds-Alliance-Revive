using System.Globalization;
using System.Net;
using System.Text.Json;
using Lidgren.Network;

// Dungeons the host offers (dungeons.json, in the server folder; read again when it changes):
//   - which map file each dungeon uses (the community can make other versions of a dungeon and the host picks one);
//   - which dungeons are on (and from when: "opensAt"), the health multiplier of each one (difficulty);
//   - where the entrance portals (dungeon carriers) stand in the Nexus.
//
// The dungeons of the tutorial campaign (Quests\TutorialCampaign.cs: "Dungeon_tut_03" and "Dungeon_tut_05") are entries too, so the
// host picks their map and health, but they are not offered like the others: no carrier, not in the mission list by themselves and
// not in /dungeons. Only the tutorial mission of a player leads there (and /dungeon NAME, for testing).
//
// The entrance is the client's own dungeon portal (Portal prefab 11 with the "dungeon portal" flag and the dungeon type,
// e.g. "DungeonBomb"): the client shows the name and tier from its Texts/dungeons table and the number of players.
// Flying into it sends ServerSendMeThroughPortal to the Nexus, which switches the client to the dungeon server.
// The chat command /dungeon X does the same without the portal.
public static partial class DungeonCatalog
{
    public const string FileName = "dungeons.json";

    // ================================================================== file

    public sealed class CatalogFile
    {
        public string Note { get; set; } = "";
        public NexusPortals NexusPortals { get; set; } = new NexusPortals();
        public int MaxPlayers { get; set; } = SteambirdsShared.DungeonEntryRules.PlayersDefault;
        public float AutoExitSeconds { get; set; } = 180f;
        // How long the drop ship of a dungeon key waits with its doors open in the Nexus (KeyCarriers.cs). 10 to 99: the client
        // shows "--" instead of the countdown above 99.
        public float KeyCarrierSeconds { get; set; } = 60f;
        // How players get into the dungeons: "both" (the carriers outside the city AND the Mission Transport at the end of
        // the main ramp), "portals" (only the carriers) or "missionTransport" (only the Mission Transport mission list).
        public string EntryMode { get; set; } = "both";
        // true (default): the doors of a boss room close behind the player until the room is clear, as in the original
        // game. They open again if nobody alive is left inside (DungeonServer.BossDoors.cs), so a party is never locked out.
        public bool LockBossRooms { get; set; } = true;
        // true (default): a map that names a "nextDungeon" (Meowza's Throne -> The Three Brothers -> the Inner Sanctum) makes a carrier to it
        // when its condition is met, next to the exit carrier of the Nexus (DungeonServer.Units.cs). The players go on to a new run of the
        // next map without a key. false: only the exit carrier of the Nexus; the keys of the dungeons still lead to each of them.
        public bool ChainPortals { get; set; } = true;
        // true (default): in the Rebel City the game's quest arrow points at the carrier of the dungeon the tracked mission needs (The Dig, The
        // Vaults, a bounty done in one dungeon), when the city has that carrier (Quests\NexusQuestPointer.cs). false: no arrow in the city.
        public bool NexusQuestPointer { get; set; } = true;
        // Dungeon enemies: multiplier on every fire rate, and the most bullets per second one unit may put out
        // (0 = no limit). The original units used one gun pattern at a time; the server fires all the guns of the template.
        public float FireRateScale { get; set; } = 1f;
        public float MaxBulletsPerSecond { get; set; } = 10f;
        // Which enemies a player's client knows about. The game draws an arrow at the edge of the screen for every enemy it knows,
        // so "room" (the default) tells a player only about the units of the room the plane is in (and the ones the plane is
        // about to enter, EnemyViewMarginTiles), and the arrows do not give the way away. "all" tells every player about every
        // unit that exists in the dungeon (the arrows then point at all of them).
        public string EnemyView { get; set; } = EnemyViewRoom;
        // How close to a room (tiles) the plane must be to start knowing its enemies; it keeps knowing them until one tile further.
        public float EnemyViewMarginTiles { get; set; } = 0.5f;
        // Fog of war: the floor (and with it the minimap, which draws what the client knows of the floor) is told to a player piece by
        // piece, as the plane gets near it, so the minimap only shows where the player has been (and what is a few tiles ahead, which the
        // screen shows anyway). In a procedural dungeon the pieces are its rooms and the way to a room is told when the player reaches it;
        // in a fixed dungeon they are blocks of 4 x 4 tiles. false: the whole floor at once.
        public bool FogOfWar { get; set; } = true;
        // One dungeon modifier per run (the game's dungeonmod_* buffs: a help and a drawback). The list follows
        // items.json dungeonDifficulty. false: no modifier.
        public bool Modifiers { get; set; } = true;
        // The quest pointer of the mission (the game's own flag per mission: Quests\MissionQuests.cs): the brown circle at the edge of the
        // screen that points at the boss of the mission in the dungeons whose quest has guidance on. false: never.
        public bool QuestPointer { get; set; } = true;
        // How near (tiles) the plane must be to a piece of the floor for it to be told. A little more than the screen shows.
        public float FogOfWarTiles { get; set; } = 5f;
        // Map files (maps folder, without .json) of the Nexus (Rebel City) and of the walker tutorial. Empty or missing
        // file = the default map (DefaultNexusMap / "tutorial_walker"). Another version is made in the map editor.
        public string NexusMap { get; set; } = DefaultNexusMap;
        public string TutorialMap { get; set; } = DefaultTutorialMap;
        // Difficulty scaling of the enemies by the pilots near them, for every dungeon (Shared\Maps\DifficultyRules.cs). Off unless the
        // file says "enabled": true. An entry of "dungeons" may carry its own "difficulty", which replaces this one for that dungeon.
        public SteambirdsShared.DifficultySettings Difficulty { get; set; } = new SteambirdsShared.DifficultySettings();
        // Entering and joining (DungeonCatalog.Rules.cs, Shared\Maps\DungeonEntryRules.cs; docs/dungeon-server.md). dungeonsOpen false closes
        // every dungeon (the game's doesntSpawnDungeons); joinWindowSeconds is how long after a run starts others can still join it (0 = until it
        // ends); portalOpenSeconds how long the carrier an item opens in a dungeon stays (0 = until the automatic exit) and the two duplicate
        // numbers keep a second carrier to the same dungeon from being made too close to a recent one. An entry may carry its own maxPlayers and
        // joinWindowSeconds, which replace these for that dungeon.
        public bool DungeonsOpen { get; set; } = true;
        public float JoinWindowSeconds { get; set; } = SteambirdsShared.DungeonEntryRules.JoinWindowDefault;
        public float PortalOpenSeconds { get; set; } = SteambirdsShared.DungeonEntryRules.PortalOpenDefault;
        public float PortalDuplicateRadius { get; set; } = SteambirdsShared.DungeonEntryRules.DuplicateRadiusDefault;
        public float PortalDuplicateSeconds { get; set; } = SteambirdsShared.DungeonEntryRules.DuplicateSecondsDefault;
        // Friends: how many pilots over a run's limit (and past its join window) may still come in by Join Server on a friend or a flockmate in
        // the run (-1 = always, the game's own rule; 0 = the limit is firm). An entry may carry its own "friendJoinExtra".
        public int FriendJoinExtra { get; set; } = SteambirdsShared.DungeonEntryRules.FriendJoinExtraDefault;
        // The enemy AI of the dungeons (DungeonCatalog.AiRules.cs): true = a unit whose AI file says which pilot to go for does it (the Meowza
        // fights). false = every unit goes for the nearest. An entry may carry its own "aiTargetPriority".
        public bool AiTargetPriority { get; set; } = SteambirdsShared.AiRoomRules.TargetPriorityDefault;
        // Units far from every pilot freeze (Shared\Maps\AiRoomRules.cs): the distance, 0 = never (the default in dungeons). An entry may carry
        // its own "freezeDistance".
        public float FreezeDistance { get; set; } = SteambirdsShared.AiRoomRules.DungeonFreezeDefault;
        public List<Entry> Dungeons { get; set; } = new List<Entry>();
    }

    public const string DefaultNexusMap = SteambirdsShared.DefaultMaps.Nexus;
    public const string DefaultTutorialMap = "tutorial_walker";

    // Why a procedural dungeon has no layout to play (null = it has one). Set by the dungeon server.
    public static Func<Entry, string?>? ProceduralProblem;

    // Dungeon types whose runs roll no modifier unless their entry says "modifiers": true (the boss fights).
    public static readonly HashSet<string> NoModifierByDefault = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "DungeonFinalBoss", "Dungeon3Brothers", "DungeonFinalBoss2", "DungeonOrbitroid", "Dungeon_tut_03", "Dungeon_tut_05"
    };

    // The dungeons of the tutorial missions, and what each one uses when dungeons.json has no entry for it.
    private static readonly Entry[] campaignDefaults = SteambirdsShared.CampaignDungeons.All
        .Select(c => new Entry { Type = c.Type, Map = c.Map, Name = c.Name, InNexus = false })
        .ToArray();

    public static bool IsCampaign(string type) => SteambirdsShared.CampaignDungeons.IsCampaign(type);

    public const string EnemyViewRoom = "room";
    public const string EnemyViewAll = "all";

    public const string EntryBoth = "both";
    public const string EntryPortals = "portals";
    public const string EntryMissionTransport = "missionTransport";

    public sealed class NexusPortals
    {
        public bool Enabled { get; set; } = true;
        public UV Start { get; set; } = new UV { U = -18f, V = -21f };
        public UV Step { get; set; } = new UV { U = 15f, V = 0f };
        public float Rot { get; set; }
    }

    public sealed class UV
    {
        public float U { get; set; }
        public float V { get; set; }
    }

    public sealed class Entry
    {
        // Terrain of the client (territories[].name; also the key of Texts/dungeons): "DungeonBomb", "DungeonSneezy"...
        public string Type { get; set; } = "";
        // Map file in the maps folder, without .json.
        public string Map { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Enabled { get; set; } = true;
        public bool InNexus { get; set; } = true;
        public float HealthMultiplier { get; set; } = 1f;
        // Optional date and time (local time of the host, "yyyy-MM-dd HH:mm", e.g. "2026-11-20 18:00"): before it the
        // dungeon is closed.
        public string OpensAt { get; set; } = "";
        // Optional repeating schedule (off by default; 0 = off): the dungeon is open for OpenForMinutes out of every RepeatEveryMinutes,
        // counted from OpensAt (with no OpensAt, from midnight of 1 January 2000, so 60 and 10 open it for the first 10 minutes of every
        // hour). Both have to be above 0 and OpenForMinutes below RepeatEveryMinutes, else the dungeon is simply always open after
        // OpensAt. Only the entrance follows the schedule: a run that is going on does not close with it.
        public int RepeatEveryMinutes { get; set; }
        public int OpenForMinutes { get; set; }
        public string Note { get; set; } = "";
        // Procedural mode: instead of the fixed `map`, each instance gets a layout built from the rooms in
        // procedural_dungeons\<ProceduralFolder> (docs/procedural-dungeons.md). Seed 0 = a new layout for every instance and a
        // fixed seed = always the same layout. If the folder cannot generate, the dungeon falls back to the fixed map.
        public bool Procedural { get; set; }
        public string ProceduralFolder { get; set; } = "";
        public long Seed { get; set; }
        // This dungeon's runs roll a modifier (only while the top-level "modifiers" is on). Missing = the default of the
        // type: off for the Meowza fights (DungeonFinalBoss, DungeonFinalBoss2), the Three Brothers and the Urchin (DungeonOrbitroid),
        // on for the rest.
        public bool? Modifiers { get; set; }
        // This dungeon's own difficulty scaling, replacing the one of the whole file (null = the whole file's applies).
        public SteambirdsShared.DifficultySettings? Difficulty { get; set; }
        // This dungeon's own number of pilots per run and join window, replacing the top-level ones (null = the top-level ones apply).
        public int? MaxPlayers { get; set; }
        public float? JoinWindowSeconds { get; set; }
        // This dungeon's own friend-join rule, replacing the top-level one (null = the top-level one applies).
        public int? FriendJoinExtra { get; set; }
        // This dungeon's own AI rule, replacing the top-level one (null = the top-level one applies).
        public bool? AiTargetPriority { get; set; }
        // This dungeon's own freezing distance, replacing the top-level one (null = the top-level one applies).
        public float? FreezeDistance { get; set; }

        public string Label => string.IsNullOrWhiteSpace(Name) ? Type : Name;

        // True when the repeating schedule applies (see RepeatEveryMinutes).
        public bool HasSchedule => RepeatEveryMinutes > 0 && OpenForMinutes > 0 && OpenForMinutes < RepeatEveryMinutes;

        // First opening of the schedule: opensAt, else a fixed midnight so a cycle always falls on the same minutes. False = opensAt is not a date.
        private bool TryAnchor(out DateTime anchor)
        {
            anchor = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Local);
            return string.IsNullOrWhiteSpace(OpensAt) ||
                DateTime.TryParse(OpensAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out anchor);
        }

        // When the dungeon next opens (opensAt in the future, or the start of the next window of the repeating schedule); null = it is
        // open now by the clock, or it has no opening to come. The mission list shows these as "upcoming" (MissionTransport.Upcoming).
        public DateTime? NextOpening(DateTime now)
        {
            if (!TryAnchor(out DateTime anchor)) return null;
            if (now < anchor) return anchor;
            if (!HasSchedule) return null;
            double minutes = (now - anchor).TotalMinutes;
            if (minutes % RepeatEveryMinutes < OpenForMinutes) return null;
            // From the anchor, not from now: the mission list compares this time between checks, so it must not drift.
            return anchor.AddMinutes((Math.Floor(minutes / RepeatEveryMinutes) + 1) * RepeatEveryMinutes);
        }

        public bool RollsModifier => Modifiers ?? !NoModifierByDefault.Contains(Type);

        public bool IsOpen(DateTime now, out string reason)
        {
            reason = "";
            if (!DungeonsOpen)
            {
                reason = "every dungeon is closed in " + FileName + " (\"dungeonsOpen\")";
                return false;
            }
            if (!Enabled)
            {
                reason = "turned off in " + FileName;
                return false;
            }
            if (!string.IsNullOrWhiteSpace(OpensAt))
            {
                if (!DateTime.TryParse(OpensAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime opens))
                {
                    reason = "\"opensAt\" invalid (" + OpensAt + ")";
                    return false;
                }
                if (now < opens)
                {
                    reason = "opens at " + opens.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
                    return false;
                }
            }
            if (HasSchedule && NextOpening(now) is DateTime again)
            {
                reason = "closed until " + again.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " (open " + OpenForMinutes +
                    " min out of every " + RepeatEveryMinutes + ")";
                return false;
            }
            // A procedural dungeon whose folder cannot make a layout has nothing to play: its carrier is not offered (it comes back when
            // the folder is fixed). The server fills this in (DungeonServer.ProceduralProblemOf).
            if (Procedural && ProceduralProblem?.Invoke(this) is string problem)
            {
                reason = "no layout ready: " + problem;
                return false;
            }
            return true;
        }
    }

    // ================================================================== state

    private static CatalogFile catalog = Default();
    private static string loadedFrom = "";
    private static DateTime loadedDate = DateTime.MinValue;
    private static readonly object padlock = new object();
    private static Action<string, string> logger = (_, _) => { };

    // Nexus portals already sent: shortId -> dungeon type (the same for every connection that got it).
    private static readonly Dictionary<int, string> portalTypes = new Dictionary<int, string>();

    // Dungeon server address (for the RegisteredHost of the portals).
    private static IPEndPoint dungeonEndpoint = new IPEndPoint(IPAddress.Loopback, 1113);
    private static long dungeonHostId = 3;
    private static string gameVersion = "201219.1413";

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static void Start(IPEndPoint endpoint, long hostId, string version, Action<string, string> log)
    {
        lock (padlock)
        {
            dungeonEndpoint = endpoint;
            dungeonHostId = hostId;
            gameVersion = version;
            logger = log;
        }
        Reload();
    }

    // Where the dungeon server is, for the carriers other servers (the open world) put in front of the player.
    public static IPEndPoint Endpoint => dungeonEndpoint;
    public static long HostId => dungeonHostId;
    public static string GameVersion => gameVersion;

    public static string FilePath()
    {
        string[] folders = { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (string folder in folders)
        {
            string path = Path.Combine(folder, FileName);
            if (File.Exists(path)) return path;
        }
        return Path.Combine(folders[0], FileName);
    }

    // Map test mode (MapTest): dungeons.json is ignored and the only dungeon is this entry.
    private static CatalogFile? onlyCatalog;

    public static void UseOnly(Entry entry)
    {
        lock (padlock)
        {
            onlyCatalog = new CatalogFile
            {
                Note = "map test",
                NexusPortals = new NexusPortals { Enabled = false },
                Dungeons = new List<Entry> { entry }
            };
        }
    }

    // Reads dungeons.json again if it changed. Without the file: Iron Lair and Bomb Factory, on.
    public static CatalogFile Reload()
    {
        lock (padlock)
        {
            if (onlyCatalog != null) return onlyCatalog;
            string path = FilePath();
            DateTime date = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (path == loadedFrom && date == loadedDate) return catalog;
            loadedFrom = path;
            loadedDate = date;

            if (!File.Exists(path))
            {
                catalog = Default();
                logger("DUNGEON", path + " does not exist: the default dungeons apply (" + string.Join(", ", catalog.Dungeons.Select(d => d.Type)) + ")");
                return catalog;
            }

            try
            {
                CatalogFile? read = JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(path), Options);
                if (read == null) throw new InvalidDataException("empty file");
                read.Dungeons = (read.Dungeons ?? new List<Entry>()).Where(d => d != null && !string.IsNullOrWhiteSpace(d.Type)).ToList();
                foreach (Entry d in read.Dungeons)
                {
                    if (string.IsNullOrWhiteSpace(d.Map)) d.Map = DefaultMapFor(d.Type);
                    if (d.HealthMultiplier <= 0f) d.HealthMultiplier = 1f;
                }
                read.EntryMode = NormalizeEntryMode(read.EntryMode);
                if (read.FireRateScale <= 0f) read.FireRateScale = 1f;
                read.NexusPortals ??= new NexusPortals();
                read.NexusPortals.Start ??= new UV();
                read.NexusPortals.Step ??= new UV();
                catalog = read;
                DateTime now = DateTime.Now;
                logger("DUNGEON", path + ": " + catalog.Dungeons.Count + " dungeon(s); open: " +
                    string.Join(", ", catalog.Dungeons.Where(d => d.IsOpen(now, out _)).Select(d => d.Label + " (" + d.Map + ")")));
            }
            catch (Exception e)
            {
                logger("DUNGEON", "ERROR in " + path + ": " + (e is JsonException j ? "invalid JSON: " + j.Message : e.Message) +
                    " (the previous list stays)");
            }
            return catalog;
        }
    }

    // The dungeons the host offers (carriers, mission list...): every entry but the tutorial campaign's.
    public static IReadOnlyList<Entry> All()
    {
        return Reload().Dungeons.Where(d => !IsCampaign(d.Type)).ToList();
    }

    // Every dungeon that can be played, the tutorial campaign's included (from dungeons.json, else the built-in entry).
    public static IReadOnlyList<Entry> AllWithCampaign()
    {
        List<Entry> list = Reload().Dungeons.ToList();
        foreach (Entry d in campaignDefaults)
        {
            if (!list.Any(x => x.Type.Equals(d.Type, StringComparison.OrdinalIgnoreCase))) list.Add(d);
        }
        return list;
    }

    public static int MaxPlayers => Math.Max(1, Reload().MaxPlayers);
    public static float AutoExitSeconds => Reload().AutoExitSeconds;
    public static float KeyCarrierSeconds => Math.Clamp(Reload().KeyCarrierSeconds, 10f, 99f);
    public static string EntryMode => Reload().EntryMode;
    public static bool LockBossRooms => Reload().LockBossRooms;
    public static bool ChainPortals => Reload().ChainPortals;
    public static bool NexusQuestPointer => Reload().NexusQuestPointer;
    public static float FireRateScale => Reload().FireRateScale;
    public static float MaxBulletsPerSecond => Reload().MaxBulletsPerSecond;
    // true (the default): a player only knows the enemies of the room the plane is in. Anything but "all" counts as "room".
    public static bool EnemyViewByRoom => !string.Equals(Reload().EnemyView?.Trim(), EnemyViewAll, StringComparison.OrdinalIgnoreCase);
    public static float EnemyViewMarginTiles => Math.Clamp(Reload().EnemyViewMarginTiles, 0f, 3f);
    public static bool FogOfWar => Reload().FogOfWar;
    public static bool Modifiers => Reload().Modifiers;
    public static bool QuestPointer => Reload().QuestPointer;
    public static float FogOfWarTiles => Math.Clamp(Reload().FogOfWarTiles, 2f, 12f);

    // Map file of the Nexus / of the tutorial chosen by the host (dungeons.json). A name without a file falls back to
    // the default map (logged once), so a typo never takes the Nexus or the tutorial down.
    public static string NexusMapId => ChosenMap(Reload().NexusMap, DefaultNexusMap, "nexusMap");
    public static string TutorialMapId => ChosenMap(Reload().TutorialMap, DefaultTutorialMap, "tutorialMap");

    private static readonly HashSet<string> missingMapsLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static string ChosenMap(string? chosen, string fallback, string field)
    {
        string id = (chosen ?? "").Trim();
        if (id.Length == 0 || string.Equals(id, fallback, StringComparison.OrdinalIgnoreCase)) return fallback;
        if (File.Exists(Maps.FilePath(id))) return id;
        lock (padlock)
        {
            if (missingMapsLogged.Add(field + ":" + id))
                logger("DUNGEON", FileName + ": \"" + field + "\" = \"" + id + "\" has no file in the maps folder (" +
                    Maps.FilePath(id) + "): the default map '" + fallback + "' is used");
        }
        return fallback;
    }

    // The carriers outside the city are offered.
    public static bool PortalsEnabled => Reload().EntryMode != EntryMissionTransport;
    // The Mission Transport (the mega carrier at the end of the main ramp) lists the dungeons.
    public static bool MissionTransportEnabled => Reload().EntryMode != EntryPortals;

    public static string NormalizeEntryMode(string? text)
    {
        string t = (text ?? "").Trim().Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();
        if (t == "portals" || t == "portal" || t == "carriers") return EntryPortals;
        if (t == "missiontransport" || t == "mission" || t == "missions" || t == "transport") return EntryMissionTransport;
        return EntryBoth;
    }

    // Entry by terrain ("DungeonBomb"), map id ("dungeon_bomb"), name or a piece of them ("bomb").
    public static Entry? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = text.Trim();
        IReadOnlyList<Entry> list = AllWithCampaign();
        Entry? exact = list.FirstOrDefault(d =>
            string.Equals(d.Type, t, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(d.Map, t, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(d.Name, t, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;
        return list.FirstOrDefault(d =>
            d.Type.Contains(t, StringComparison.OrdinalIgnoreCase) ||
            d.Map.Contains(t, StringComparison.OrdinalIgnoreCase) ||
            d.Name.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    // The dungeon whose map file is this one (the "nextDungeon" of a map names a map, not a terrain); null when no entry plays it.
    public static Entry? FindByMap(string map)
    {
        string wanted = map.Trim();
        return All().FirstOrDefault(d => d.Enabled && d.Map.Equals(wanted, StringComparison.OrdinalIgnoreCase)) ??
               All().FirstOrDefault(d => d.Map.Equals(wanted, StringComparison.OrdinalIgnoreCase));
    }

    public static Entry? FirstOpen()
    {
        DateTime now = DateTime.Now;
        return All().FirstOrDefault(d => d.IsOpen(now, out _));
    }

    // ================================================================== Nexus portals

    // One dungeon carrier per open dungeon with "inNexus", in a row. Called once per Nexus connection.
    public static int SendNexusPortals(NetServer server, NetConnection connection, double now, Action<string, string> log)
    {
        CatalogFile cat = Reload();
        if (!cat.NexusPortals.Enabled) return 0;
        if (cat.EntryMode == EntryMissionTransport)
        {
            log("DUNGEON", "[nexus] entryMode is 'missionTransport': no dungeon carriers outside the city (the mega carrier lists them)");
            return 0;
        }
        DateTime clock = DateTime.Now;
        int sent = 0;
        int index = 0;
        var names = new List<string>();
        foreach (Entry d in cat.Dungeons)
        {
            if (!d.InNexus || !d.IsOpen(clock, out _)) continue;
            float u = cat.NexusPortals.Start.U + cat.NexusPortals.Step.U * index;
            float v = cat.NexusPortals.Start.V + cat.NexusPortals.Step.V * index;
            index++;
            Ground.ToWorld(u / Ground.CellSize, v / Ground.CellSize, out float x, out float y);
            int id = WorldObjects.NewShortId();
            lock (padlock) portalTypes[id] = d.Type;
            WorldObjects.SendDungeonPortal(server, connection, id, x, y, cat.NexusPortals.Rot, dungeonEndpoint, dungeonHostId,
                d.Label, gameVersion, d.Type, MaxPlayersOf(d), now);
            PortalCounts.Track(server, connection, id, false, d.Type);
            names.Add(d.Label + " " + id);
            sent++;
        }
        if (sent > 0) log("DUNGEON", "[nexus] " + sent + " dungeon carrier(s): " + string.Join(", ", names));
        return sent;
    }

    // Where those carriers stand now, in world units.
    public static List<(float X, float Y)> NexusPortalPlaces()
    {
        CatalogFile cat = Reload();
        var places = new List<(float X, float Y)>();
        if (!cat.NexusPortals.Enabled || cat.EntryMode == EntryMissionTransport) return places;
        DateTime clock = DateTime.Now;
        foreach (Entry d in cat.Dungeons)
        {
            if (!d.InNexus || !d.IsOpen(clock, out _)) continue;
            float u = cat.NexusPortals.Start.U + cat.NexusPortals.Step.U * places.Count;
            float v = cat.NexusPortals.Start.V + cat.NexusPortals.Step.V * places.Count;
            Ground.ToWorld(u / Ground.CellSize, v / Ground.CellSize, out float x, out float y);
            places.Add((x, y));
        }
        return places;
    }

    // ServerSendMeThroughPortal in the Nexus: the dungeon of the portal, if it is one of these and still open.
    public static Entry? NexusPortal(int shortId, out string reason)
    {
        reason = "";
        if (!PortalsEnabled)
        {
            reason = "entryMode is missionTransport";
            return null;
        }
        string? type;
        lock (padlock)
        {
            if (!portalTypes.TryGetValue(shortId, out type)) return null;
        }
        Entry? entry = Find(type);
        if (entry == null)
        {
            reason = type + " left the " + FileName;
            return null;
        }
        if (!entry.IsOpen(DateTime.Now, out reason)) return null;
        return entry;
    }

    public static string Describe(Entry d)
    {
        bool open = d.IsOpen(DateTime.Now, out string reason);
        return d.Label + " [" + d.Type + ", map " + d.Map + (d.Procedural ? ", procedural " + d.ProceduralFolder + (d.Seed != 0 ? " seed " + d.Seed : "") : "") +
            (Math.Abs(d.HealthMultiplier - 1f) > 0.001f ? ", health x" + Maps.Num(d.HealthMultiplier) : "") +
            "]" + (open ? "" : " (closed: " + reason + ")");
    }

    // ================================================================== defaults

    public static string DefaultMapFor(string type)
    {
        switch (type.ToLowerInvariant())
        {
            case "dungeonbomb": return "dungeon_bomb";
            case "dungeonsneezy": return "dungeon_sneezy";
            case "dungeonobstacle": return "dungeon_obstacle";
            case "dungeonarena1": return "dungeon_arena";
            case "dungeonarena2": return "dungeon_arena2";
            case "dungeongrind": return "dungeon_grind";
            case "dungeoneye": return "dungeon_eye";
            case "dungeonfire": return "dungeon_fire";
            case "dungeonice": return "dungeon_ice";
            case "dungeonsnake": return "dungeon_snake";
            case "dungeonthief": return "dungeon_thief";
            case "dungeonspace": return "dungeon_space";
            case "dungeontemple": return "dungeon_temple";
            case "dungeonrescue": return "dungeon_rescue_by_ulisesvolador";
            case "dungeonfinalboss": return "dungeon_finalboss";
            case "dungeonfinalboss2": return "dungeon_finalboss2";
            case "dungeon3brothers": return "dungeon_3brothers";
            case "dungeonorbitroid": return "dungeon_orbitroid_by_yebin";
            case "dungeon_tut_03": return "dungeon_forward_base";
            case "dungeon_tut_05": return "dungeon_catipede_nest";
            default: return type.ToLowerInvariant();
        }
    }

    private static CatalogFile Default()
    {
        return new CatalogFile
        {
            Dungeons = new List<Entry>
            {
                new Entry { Type = "DungeonSneezy", Map = "dungeon_sneezy", Name = "Iron Lair" },
                new Entry { Type = "DungeonBomb", Map = "dungeon_bomb", Name = "Bomb Factory" }
            }
        };
    }
}
