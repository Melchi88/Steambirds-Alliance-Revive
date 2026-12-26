using System.Text.Json;
using System.Text.Json.Serialization;
using SteambirdsShared;

// World settings file: the text written as the default world.json.
public static partial class WorldSettingsFile
{
    // Default file (the reader skips the comments).
    private const string DefaultFileText =
@"// Open world of the server (terrain 'Basic'). Reloaded when it changes; the map values (seed, landFraction) apply the next
// time the world is built (when the first player arrives after everybody left).
{
  // false: no portal in the Nexus and /world refuses.
  ""enabled"": true,

  // Name on the Nexus portal and in the island mission (""Free <name> from Imperial control"").
  // Used when generatedName is false.
  ""name"": ""Open World"",

  // true: the portal and the island mission use a name built from the world seed, in the style of the original
  // islands (Albatross Island, Graham Peninsula). The same seed always gives the same name. Players see
  // ""Name (players/limit)"". false: the name above is used.
  ""generatedName"": false,

  // Players in the world at the same time.
  ""maxPlayers"": 16,

  // Seed of the map: the same seed makes the same world. 0 = a new random world each time it is built.
  ""seed"": 201219,

  // Size of the world: 1 = the client's default radius (650 units), 1.3333 = a third wider. The regions grow with it.
  ""sizeScale"": 1.3333,

  // Size of each island and biome (1 = the disk sizes of the game's config, 24.5 to 61 units). Bigger = fewer, larger regions with room for enemies.
  ""biomeScale"": 2.5,

  // Size of each biome compared with the game (1 = the game's own size). The rings still fill the world, so a bigger biome takes space from
  // the others. beach is City Ruins, then lowlands, midlands, highlands, mountains (Noble Estates) and highmountains (Imperial Palace).
  // The ground, the borders and the spawn sites follow it the next time the world is built. The same shares are used for every layout.
  ""biomeSizes"": { ""beach"": 1, ""lowlands"": 1, ""midlands"": 1, ""highlands"": 1, ""mountains"": 1, ""highmountains"": 1 },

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
  // eventBossQuietSeconds: after an event boss is killed its ground stays clear this long: no enemy or boss spawns within
  // bossArenaSafeZone of it and ordinary enemies still keep out (0 to 3600; 0 = they come back at once).
  ""eventBossQuietSeconds"": 300,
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
    // Enemy density: 1 keeps the spawn spacing below and gives each player the per-player count. 2 (default) places twice as many
    // spawn sites and lets each player keep twice as many enemies alive nearby. 4 is the fullest.
    ""density"": 2,
    ""spawnRadius"": 150,
    ""despawnRadius"": 260,
    // A client is only told about the enemies within viewRadius units of its plane (so the radar shows no arrows for the far ones).
    // 0 = every enemy to every player. Keep it above wakeRadius.
    ""viewRadius"": 90,
    ""siteSpacingTiles"": 4,
    ""maxAlive"": 100,
    // Most enemies from spawn sites one map region (a biome zone) keeps alive at once, whoever is in it. Players close together (within
    // spawnRadius of each other) share one maxAlive count. 0 = no regional limit.
    ""maxAlivePerRegion"": 400,
    ""groupSizeMax"": 4,
    ""wakeRadius"": 75,
    ""respawnScale"": 1.0,
    ""healthMultiplier"": 1.0,
    ""tierOffset"": 0,
    ""skip"": [],
    // true: only finished units spawn: the ones with an AI or a formation of their own marked ready (made by hand, with an AI
    // assistant from a description, or converted from the original game). Units with only a generic AI, or with one generated in
    // batch and not reviewed, stay out. Units a tutorial mission asks for, and a boss you ask for, spawn anyway.
    ""readyOnly"": false
  },

  // Dungeon carriers that appear in the world (the dungeons come from dungeons.json). mode: ""timer"" (one every everySeconds at a
  // random place), ""kills"" (only dropped by enemies, carrierDrops below) or ""both"". Edited in the launcher: Server > Maps and dungeons.
  ""carriers"": {
    ""enabled"": true,
    ""mode"": ""timer"",
    ""maxAtOnce"": 2,
    ""everySeconds"": 180,
    ""lifetimeSeconds"": 600,
    ""minDistance"": 120,
    ""maxDistance"": 520
  },

  // Carriers dropped by the enemies the players shoot down (carriers.mode ""kills"" or ""both""). The tier of the biome where the
  // enemy fell picks the dungeon: one whose tier is at most tierRange away, the closer the likelier. The same dungeon never has two
  // carriers. chance and bossChance are percentages for each enemy. tutorialBoost multiplies them for the carriers of the tutorial
  // mission dungeons, which only drop for a pilot who has not finished that mission; takeTutorialMission gives the pilot the
  // mission when they fly into its carrier. nearEnemy: the carrier appears about ""distance"" units from the enemy (false: at a
  // random place, as the timer does). ""dungeons"" holds what differs per dungeon type, for example
  // { ""DungeonBomb"": { ""enabled"": false, ""tier"": 4 } }.
  ""carrierDrops"": {
    ""chance"": 1.0,
    ""bossChance"": 10.0,
    ""tierRange"": 2,
    ""tutorialBoost"": 4.0,
    ""takeTutorialMission"": true,
    ""maxAtOnce"": 2,
    ""cooldownSeconds"": 120,
    ""lifetimeSeconds"": 600,
    ""nearEnemy"": true,
    ""distance"": 40,
    ""countSummoned"": false,
    ""announce"": true,
    ""dungeons"": {}
  }
}
";
}
