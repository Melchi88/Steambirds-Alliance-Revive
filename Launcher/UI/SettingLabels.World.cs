using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of world.json (the open world) and enemies.json. Keys that world.json shares with another file have their own
// entry as "world.json:<key>".
internal static partial class SettingLabels
{
    private static void AddWorld(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- world.json: the world
        // "enabled" and "name" are generic keys: only world.json shows them through a settings page.
        labels["enabled"] = new SettingInfo("Open world on",
            "% Check **On:** the Nexus has a portal to the open world.\n" +
            "% Cross **Off:** no portal, and /world refuses.");
        labels["name"] = new SettingInfo("World name",
            "% Globe Shown on the Nexus portal and in the island mission (\"Free <name> from Imperial control\").\n" +
            "% Info Used only when [Generated island name](show:server/world.generatedName) is off.");
        labels["generatedName"] = new SettingInfo("Generated island name",
            "% Check **On:** the island gets a name made from the world seed, like the original ones (Albatross Island, Graham Peninsula). Same seed, same name. The portal shows it as Name (players/limit).\n" +
            "% Cross **Off:** the [world name](show:server/world.name) is used.");
        labels["world.json:maxPlayers"] = new SettingInfo("Maximum pilots in the open world",
            "% People Pilots at the same time in the open world. A pilot who flies into the portal of a full world stays outside.\n" +
            "% Info Friends can still [join over the limit](show:server/world.friendJoinExtra); the [server's limit](show:server/network.maxPlayers) applies on top.");
        labels["friendJoinExtra"] = new SettingInfo("Pilots over the limit for friend joins",
            "Lets a pilot into a full open world through **Join Server** on a friend or flockmate.\n" +
            "% Info **-1** = always (the game's rule). **0** = the limit is firm. **3** = up to 3 over it.\n" +
            "% Warning The portal in the Nexus always stops at the limit, and the server's limit still applies.",
            ValueNote: "always (the game's rule)");
        labels["chatDistance"] = new SettingInfo("Chat reach (units, 0 = the whole world)",
            "How far a chat line or quick chat travels in the open world.\n" +
            "{figure:chat.reach}\n" +
            "% Globe **0** = everyone in the world reads it (the game).\n" +
            "% Pin **50 to 5000** = only pilots within that distance: local talk for big worlds.\n" +
            "% Info Whispers and flock chat are not affected.");

        // ---------------------------------------------------------------- map generation
        labels["layout"] = new SettingInfo("How the world is generated",
            "{figure:world.layouts}\n" +
            "% Info **Rings by elevation:** the tier rises from the Ruined City in the middle out to the Imperial Palace around the map.\n" +
            "% Pin **The game's twelve zones:** placed like the Sergeant's map in the tutorial (highlands in the corners).\n" +
            "% Star **Random islands:** islands made of random disks.",
            new[] { "rings", "original", "random" });
        labels["sizeScale"] = new SettingInfo("World size",
            "Drag the slider: **1×** = the game's size (radius 650 units), **2×** = twice as wide. The zones grow with it.\n" +
            "% Info The default is **1.33×**.");
        labels["biomeSizes"] = new SettingInfo("Biome sizes",
            "How big each biome is compared with the game (1×).\n" +
            "% Info The rings still fill the world, so a bigger biome takes room from the others. From the middle out: City Ruins, lowlands, midlands, highlands, Noble Estates, Imperial Palace.\n" +
            "% Link [World size](show:server/world.sizeScale) scales all of them together.");
        labels["seed"] = new SettingInfo("World seed",
            "The number the map is drawn from.\n" +
            "% Lock The **same seed** always makes the same world.\n" +
            "% Lightning **0** = a new random world every time.\n" +
            "% Restart **Reroll world** (top of the Map tab) writes a new one.");
        labels["pregenerate"] = new SettingInfo("Build the world before players come in",
            "% Check **On:** built when the server starts and when map settings change, so it shows here and the first player does not wait.\n" +
            "% Cross **Off:** built when the first player arrives.");
        labels["wallDensity"] = new SettingInfo("Wall density (1 = the game's, 0 = no walls)",
            "How many wall strips the zones get.\n" +
            "% Info **1** = the game's spacing, **2** = twice as many, **0.5** = half, **0** = none. The start area and the boss arenas stay clear.");
        labels["biomeScale"] = new SettingInfo("Island size (random layout)",
            "% Info Only for the [random layout](show:server/world.layout): size of each island and biome (**1** = the game's disks).");
        labels["landFraction"] = new SettingInfo("Land fraction (random layout)",
            "% Info Only for the [random layout](show:server/world.layout): how much of the world is land, 0.1 to 1. The rest is water.");

        // ---------------------------------------------------------------- the edge of the world
        labels["edgeMode"] = new SettingInfo("At the edge of the world",
            "What happens to a plane that reaches the border.\n" +
            "{figure:world.edge}\n" +
            "% Stop **An invisible wall:** the plane is stopped and put back inside.\n" +
            "% Home **Back to Rebel City:** it flies out and is sent home, like the original game.\n" +
            "% Play **No limit:** it flies on past the border.",
            new[] { "wall", "nexus", "none" });
        labels["edgeMargin"] = new SettingInfo("Edge wall distance",
            "% Info Only with the [invisible wall](show:server/world.edgeMode): how many units from the border the wall stands.");
        labels["edgeNexusDistance"] = new SettingInfo("Distance past the edge before Rebel City",
            "% Info Only with [Back to Rebel City](show:server/world.edgeMode): how far past the border a plane may fly before it is sent home (the original game: 20). The chat warns as soon as it crosses.");

        // ---------------------------------------------------------------- boss arenas and guidance
        labels["bossArenas"] = new SettingInfo("Boss arenas",
            "% Check **On:** each world boss (Ambassador, Ra Generator, Pharaoh...) has its own region in its zone, with its own floor, cliffs and colors.\n" +
            "% Cross **Off:** bosses appear on the zone's normal ground.");
        labels["bossArenaSize"] = new SettingInfo("Boss arena size",
            "% Info Side of each square arena, 24 to 240 units, rounded to whole 12-unit floor cells. One boss can have its own size in the file (`bossArenaBosses`).");
        labels["bossArenaMinDistance"] = new SettingInfo("Distance between boss arenas",
            "% Info Arenas are placed at least this far apart, when the zone has room.");
        labels["bossArenaSafeZone"] = new SettingInfo("Safe zone around boss arenas",
            "% Shield No ordinary enemy group appears closer than this to a boss arena (also a live event boss's), 12 to 300 units.");
        labels["bossArenaFleeDistance"] = new SettingInfo("Distance at which common enemies flee a boss arena",
            "Ordinary enemies that come closer than this to the arena of a living world boss or event boss, in units, stop chasing, turn around and fly straight away from it (0 to 300). 0 = off: they follow you into the fight.");
        labels["meowzaGuardMinTier"] = new SettingInfo("Lowest tier of Meowza's guards",
            "The island mission asks players to defeat the bosses guarding Meowza.\n" +
            "% Info Every boss of this tier or higher (1 to 10) is a guard; each counts once.\n" +
            "% Link Or pick them [by level](show:server/world.meowzaGuardLevel).");
        labels["meowzaGuardLevel"] = new SettingInfo("Meowza's guards by level (0 = by tier)",
            "% Info **0:** guards are chosen [by tier](show:server/world.meowzaGuardMinTier).\n" +
            "% Pin **1 to 99:** the bosses the game's own island list gives a level window with this level (the game's island is for level 9). Chosen when the world is built.");
        labels["meowzaTransport"] = new SettingInfo("Go to Meowza when the guards are down",
            "% Check **On:** when the last guard dies, everyone in the open world goes to The Great Leader's Command Center 10 seconds later.\n" +
            "% Cross **Off:** they stay in the world.");
        labels["meowzaGuidance"] = new SettingInfo("Point at the nearest guard of Meowza",
            "% Pin While the island mission is active, an arrow at the screen edge shows the nearest guard, with its picture and distance. A guard not in the world yet waits asleep at its home so the arrow can show it.");
        labels["questGuidance"] = new SettingInfo("Point at the active Pub quest's units",
            "% Pin While a [Pub quest](show:server/quests) is active, the arrow shows the nearest enemy its goals need.\n" +
            "% Info A world boss waits asleep where it lives so it can be shown; an ordinary enemy only shows while one is alive.");

        // ---------------------------------------------------------------- island timer
        labels["islandTimerSeconds"] = new SettingInfo("Island timer (seconds, 0 = never)",
            "The original server ended an island after about an hour.\n" +
            "{figure:world.island}\n" +
            "% Clock An island with pilots for this long ends, and then [the action below](show:server/world.islandTimerAction) happens. **0** = never.\n" +
            "% Info A reconstruction: the game's own numbers are 3600, 3600 and 900 seconds.");
        labels["islandTimerRandomSeconds"] = new SettingInfo("Extra random island time (seconds)",
            "% Clock Each island gets 0 to this many seconds added, so they do not all end together.");
        labels["islandTimerAction"] = new SettingInfo("When the island timer ends",
            "The chat warns first, so nobody is caught by surprise.\n" +
            "% Home **restart:** everyone is sent back to Rebel City and the next pilot finds a new world (the game's choice).\n" +
            "% Lightning **meowza:** everyone goes to the fight at The Great Leader's Command Center ([Go to Meowza](show:server/world.meowzaTransport) must be on).",
            new[] { "restart", "meowza" });
        labels["islandTimerWaitSeconds"] = new SettingInfo("Warning time before the island ends (seconds)",
            "% Clock How long pilots have after the chat warning. The chat warns again 60 seconds before the end.");

        // ---------------------------------------------------------------- event bosses
        labels["eventBosses"] = new SettingInfo("Event bosses",
            "{figure:world.event}\n" +
            "% Lightning **On:** from time to time an event boss (Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning Boss, Treasure Ship) appears near the players, announced with its direction.\n" +
            "% Cross **Off:** no event bosses.\n" +
            "% Folder Which bosses appear where is `eventBossList` in the file.");
        labels["eventBossChance"] = new SettingInfo("Chance of an event boss",
            "% Info Rolled [every few seconds](show:server/world.eventBossCheckSeconds), 0 to 1. The game's value: **0.1** (1 in 10).");
        labels["eventBossCheckSeconds"] = new SettingInfo("Event boss check every (seconds)",
            "% Clock How often the [chance](show:server/world.eventBossChance) is rolled while a player is in the world.");
        labels["eventBossMaxAlive"] = new SettingInfo("Event bosses alive at once",
            "% Info No new one appears while this many are alive.");
        labels["eventBossLifetimeSeconds"] = new SettingInfo("Event boss stays for (seconds)",
            "% Clock An event boss nobody kills leaves after this long, once no player is near. **0** = stays until killed.");
        labels["eventBossQuietSeconds"] = new SettingInfo("Event boss ground stays clear for (seconds)",
            "After an event boss is killed, no enemy or boss spawns near its arena for this long, and ordinary enemies still keep out of it (0 to 3600). With no arena of its own, the place it died counts. 0 = they come back at once.");
        labels["eventBossAlwaysVisible"] = new SettingInfo("Event bosses seen from anywhere",
            "% Eye **On:** every pilot knows an event boss at any distance, so its arrow is on the radar at once.\n" +
            "% Cross **Off:** only within the normal view radius.");
        labels["eventBossGuidance"] = new SettingInfo("Point at the nearest event boss",
            "% Pin While an event boss lives, the screen-edge arrow shows the nearest one, before the active quest.");
    }

    private static void AddEnemies(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- enemies.json
        labels["chatWarnings"] = new SettingInfo("Wave and boss messages in the chat",
            "% Info Server messages in the game chat when a wave starts or a boss appears.");
        labels["mountSync"] = new SettingInfo("Gun mounts follow each other",
            "{figure:enemy.mounts}\n" +
            "% Check **On:** a gun starts its burst a while after the gun it follows reloads, as in the game's files (the Blizzard's seven guns fire one after another; a warning gun fires before the attack).\n" +
            "% Cross **Off:** every gun fires on its own clock, often all at once.");
        labels["elementalSusceptibility"] = new SettingInfo("Enemy weakness and resistance to elements",
            "{figure:enemy.elements}\n" +
            "% Check **On:** the elemental part of a hit is multiplied by what the enemy takes from that element (weakness ×2, weak ×1.5, resist ×0.5, resist more ×0.25, armor ×0; an element not listed ×0.99).\n" +
            "% Cross **Off:** every enemy takes elements as they come.");
        labels["wallCollision"] = new SettingInfo("Enemies stop at walls",
            "{figure:enemy.walls}\n" +
            "% Check **On:** enemies are stopped by walls and slide along them.\n" +
            "% Cross **Off:** they fly through, only kept inside their room.\n" +
            "% Info A unit type with `\"passesWalls\": true` always goes through.");
        labels["globalHealthMultiplier"] = new SettingInfo("Health multiplier of all enemies",
            "{figure:enemy.health}\n" +
            "% Lightning Multiplies the health of **every** enemy of the server, in the open world, dungeons, tutorial, Nexus and Combat Sim. **1** = the game's health; a new install uses **0.7**.\n" +
            "% Link Each dungeon also has [its own multiplier](show:server/maps), on top of this one.");
    }
}
