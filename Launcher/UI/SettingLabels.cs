using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Names and descriptions of the known keys of the server config files, in English (translated through lang\*.json).
// In English the description below is shown; in another language its translation, or else the comment above the key
// in the file. Keys that are not listed show their own name and the
// comment of the file, so new server settings appear in the launcher without changing it.
internal static class SettingLabels
{
    public sealed record SettingInfo(string Title, string Description = "", string[]? Choices = null);

    private static readonly Dictionary<string, SettingInfo> Known = new Dictionary<string, SettingInfo>(StringComparer.OrdinalIgnoreCase)
    {
        // ---------------------------------------------------------------- progression.json
        ["planeXpMultiplier"] = new SettingInfo("Plane XP multiplier",
            "XP of each kill (1 = rebuilt formula: base health x xpTiers of the tier x xpMultiplier of the unit)."),
        ["pilotXpMultiplier"] = new SettingInfo("Pilot XP multiplier",
            "Multiplies the pilot XP the planes give (1 = original)."),
        ["capXpPerKill"] = new SettingInfo("Limit the XP per kill (original rule)",
            "Original rule: one kill gives at most half of the current level; at the top level, at most xpLimitForMaxLevel."),
        ["permadeath"] = new SettingInfo("Permadeath",
            "On = original: a destroyed plane leaves the account (the pilot keeps the XP the plane already gave in real time). Off = the plane goes back to the hangar and keeps counting for the pilot."),
        ["deathPilotXpBonus"] = new SettingInfo("Extra pilot XP when a plane goes down",
            "Pilot XP comes in real time: part of the value of each hangar plane (90% in this game version, 65% in older ones). The rest only came from retiring the plane, and this client has no button for it. How much of that rest the pilot gets when the plane goes down: 0 = original, 1 = all of it."),
        ["skillLoadoutSlots"] = new SettingInfo("Skill loadouts per pilot",
            "0 = the game's base value; the original sold more in the store."),
        ["hangarSlots"] = new SettingInfo("Hangar slots (planes per account)",
            "The original had 2 and sold more."),
        ["startingPilotLevel"] = new SettingInfo("Starting pilot rank", "Rank of a new pilot."),
        ["startingUnlocks"] = new SettingInfo("Starting unlocks",
            "Unlocks every new account gets (plane classes and other unlock items). The pre-release Big Bird and Angler, unfinished planes of the original game, come only from here or from an account's unlocks."),
        ["unlockAllClasses"] = new SettingInfo("All classes unlocked", "Every plane class is unlocked from the start, except the pre-release Big Bird and Angler."),
        ["unlockClassesByLevel"] = new SettingInfo("Unlock classes by plane level",
            "Classes are unlocked by the level of the planes, following the game's \"unlocks\" rules."),
        ["postFightDetails"] = new SettingInfo("Show the damage done after bosses", "The \"you did X% of the damage\" text after bosses."),
        ["killSkillTrigger"] = new SettingInfo("\"On kill\" pilot skills", "OnKill pilot skills fire when the player kills an enemy."),
        ["randomPortrait"] = new SettingInfo("Random portrait for pilots without one",
            "Needs portraits_config.txt from plugin 1.20.0 or newer."),
        ["validateSkills"] = new SettingInfo("Check pilot skills on the server",
            "The server checks the points, requirements and top level of the pilot skills."),
        ["careerRewards"] = new SettingInfo("Career rewards",
            "Career rewards (Pilot School timeline). Example: { \"id\": \"career_reward_rank5\", \"pilotLevel\": 5, \"rewards\": [ { \"type\": \"PilotXp\", \"amount\": 10 } ] }. Types delivered today: PilotXp, PlaneXp and Unlock (id = unlock item)."),
        ["events"] = new SettingInfo("Scheduled events",
            "The game's own calendar (weekday double XP and the bounty weeks), read in UTC: whether the start and the end are announced, what a running event gives and where. /events lists what runs and what comes next."),

        // ---------------------------------------------------------------- items.json
        ["lootEnabled"] = new SettingInfo("Enemies drop loot", "Enemies drop loot bags."),
        ["lootRolls"] = new SettingInfo("Loot rolls per kill", "How many times the loot of each kill is rolled (1 = original)."),
        ["normalLootTable"] = new SettingInfo("Loot table of common enemies",
            "Table used when the unit has no loot of its own (file in loot_tables, without .json)."),
        ["bossLootTable"] = new SettingInfo("Loot table of bosses and chests",
            "File in loot_tables (without .json) used by bosses and chests that have no loot of their own."),
        ["useGameUnitLoot"] = new SettingInfo("Use the loot written in the game's units",
            "Also rolls the loot written in the game's units (built-in tables, like the dungeon key some enemies drop). Named tables (lootTableId) only existed on the original server: a file in loot_tables with that id (or a pattern in \"replaces\") takes their place."),
        ["dungeonDifficulty"] = new SettingInfo("Dungeon loot difficulty",
            "Difficulty of the dungeons for \"..._normal\", \"..._difficult\" and \"..._lethal\" loot entries.",
            new[] { "normal", "difficult", "lethal" }),
        ["extraLootTables"] = new SettingInfo("Extra loot tables on every kill",
            "Also rolls the extra tables of loot_tables on every kill, on top of the unit's own loot: the crafting copper and catalysts. Off: enemies only drop their own loot."),
        ["bossMinionLoot"] = new SettingInfo("Loot of summons, formation pieces and the minions of bosses",
            "What summons, formation pieces and the units a boss or an event boss brings or summons drop. packs = only health and steam packs, at their usual odds. all = the same loot as any other enemy. The leader and the boss itself are not affected.",
            new[] { "packs", "all" }),
        ["lootBagLifetime"] = new SettingInfo("Time a loot bag stays in the world (seconds)", "0 = the game's value, 30."),
        ["sharedCargoForAllPlanes"] = new SettingInfo("Cargo shared by all planes", "Original rule: one cargo pod for every plane of the account."),
        ["extraCargoSlots"] = new SettingInfo("Extra cargo slots", "Extra plane cargo slots for every account."),
        ["extraStorageSlots"] = new SettingInfo("Extra storage slots", "Extra account storage slots for every account."),
        ["keepCargoOnDeath"] = new SettingInfo("Keep the cargo when the plane goes down", "Original: a destroyed plane loses its cargo."),
        ["keepEquippedOnDeath"] = new SettingInfo("Keep the equipped items when the plane goes down",
            "Original: a destroyed plane loses its equipped items."),
        ["deathSalvageRandomEquipment"] = new SettingInfo("Equipped items saved when the plane goes down",
            "Equipped items that go to the storage when the plane goes down (DeathLootConfig.salvageRandomEquipment). The \"death\" config is empty in this game version, so the original here is 0."),
        ["degradeSalvagedItems"] = new SettingInfo("Saved items lose condition",
            "Items saved when the plane goes down lose condition (wear), and supercharged ones lose the bonus."),
        ["mulchOnTrash"] = new SettingInfo("Recycle items thrown in the trash",
            "Recycling an item in the inventory always destroys it. On: it also pays the recycling currency (the game's \"mulching\" config). Off: the item is destroyed for nothing."),
        ["reforgeEnabled"] = new SettingInfo("Reforge and supercharge in the Workshop", "The game's \"reforging\" config."),
        ["startingCurrencies"] = new SettingInfo("Starting currencies", "Currencies of a new account."),
        ["startingIngredients"] = new SettingInfo("Starting ingredients",
            "Ingredients of a new account, for example { \"ingredient_copper\": 10 }."),
        ["startingStorageItems"] = new SettingInfo("Starting storage items",
            "Items a new account gets in the storage, for example [\"armor_2\", \"engine_speed_2\"] (ids in catalog\\item_catalog.md)."),
        ["exportItemCatalog"] = new SettingInfo("Export the item catalog",
            "Writes catalog\\item_catalog.md and .json when the server starts and the game version changed."),

        // ---------------------------------------------------------------- stores.json
        ["purchasesEnabled"] = new SettingInfo("Purchases enabled",
            "Off: the stores open, but every purchase is refused."),
        ["priceMode"] = new SettingInfo("How prices are charged",
            "currency = the account pays with its own gold and iron (like the original, without the Steam packages; give gold with /currency gold N, items.json startingCurrencies or the Accounts tab). free = every product costs 0 and the game shows \"100% off\".",
            new[] { "currency", "free" }),
        ["discountPercent"] = new SettingInfo("Discount on every price (%)",
            "Percent taken off every price, from 0 to 100. The game shows it as \"x% off\". A product can have its own value in the product rules."),
        ["showPreRelease"] = new SettingInfo("Sell pre-release products",
            "The game marks a few trails and emotes as pre-release and does not show them. On = they are sold too."),
        ["stores"] = new SettingInfo("Rules per store",
            "Keys: store_general, store_hangar, store_storage, store_skill_loadouts. Each store has \"enabled\" and \"sections\" (section id, for example general_account, general_keys, general_sales) with \"enabled\", \"include\" and \"exclude\": lists of product ids or \"tag:<tag>\". \"include\" adds products to what the game's rule puts in the section. general_sales is the sale shelf: empty until you add products to its \"include\". Example: { \"store_general\": { \"sections\": { \"general_keys\": { \"enabled\": false } } } }"),
        ["products"] = new SettingInfo("Rules per product",
            "By product id (for example hangar_slot, store_skill_loadout_slot, store_key_eye). \"enabled\": false hides it everywhere. \"discount\": percent off (0-100). \"stock\": units the whole server can sell (0 = no limit). \"maxPerAccount\": times each account can buy it (0 = the game's own limit). Example: { \"hangar_slot\": { \"discount\": 50, \"maxPerAccount\": 5 } }"),

        // ---------------------------------------------------------------- network.json
        ["serverName"] = new SettingInfo("Server name", "Name shown in the server lists of the launchers."),
        ["allowOtherPlayers"] = new SettingInfo("Players of other PCs can join",
            "On: players of other PCs (local network, Radmin, Hamachi, internet) can join. Off: only the game of this PC. Changes when the server restarts."),
        ["showInServerSearch"] = new SettingInfo("Show up in the server search",
            "Answers the \"find servers\" of the launchers on the local network and on VPNs. Off: players type the address in Connect by IP."),
        ["maxPlayers"] = new SettingInfo("Maximum players", "Players at the same time. Whoever comes when it is full gets \"server full\"."),
        ["nexusCount"] = new SettingInfo("Number of Nexus",
            "How many Nexus the server runs (1 to 8). Each extra one has its own UDP port and its own crowd; the players pick one in the game's options menu (Teleport to other Nexus). Changes when the server restarts."),
        ["extraNexusPort"] = new SettingInfo("First port of the extra Nexus (UDP)",
            "Nexus 2 uses this UDP port, Nexus 3 the next one, and so on. Forward them in the router too. Changes when the server restarts."),
        ["maxPlayersPerNexus"] = new SettingInfo("Maximum players per Nexus",
            "Players at the same time in each Nexus (0 = no limit besides the maximum players). Only matters with more than one Nexus."),
        ["nexusCombat"] = new SettingInfo("Nexus combat",
            "On: players shoot and use every skill in the Nexus (secondary weapon, maneuvers, clouds, turrets and mines), and the other players of that Nexus see it. There is no damage between players. Each player needs Steambirds Quieter 1.33.0 or newer to shoot there. Off: the Nexus is peaceful, as in the original game."),
        ["chatCommands"] = new SettingInfo("Who can use chat commands",
            "Commands like /xp, /dungeon and /items: host (only the game of this PC), everyone or none. The player commands (/leave, /players, /redeem, /stall, /friends, /addfriend, /events) always work.",
            new[] { "everyone", "host", "none" }),
        ["welcomeMessage"] = new SettingInfo("Welcome message", "Extra chat message for every player who arrives at the Nexus (empty = none)."),
        ["passwordLogin"] = new SettingInfo("Accounts with username and password",
            "On: a new Steam player registers in the game (name, e-mail, password). Accounts that already exist keep logging in through Steam. Off: one account per Steam ID. A game opened without Steam always asks for a username and password, either way (Quieter plugin)."),
        ["httpPort"] = new SettingInfo("Login port (TCP)",
            "Port of the login (the launcher opens the game with OZY_URL=http://<ip>:<port>/ozy). Players of other PCs type it after the IP when it is not 6443. Changes when the server restarts."),
        ["nexusPort"] = new SettingInfo("Nexus port (UDP)", "Changes when the server restarts."),
        ["tutorialPort"] = new SettingInfo("Tutorial port (UDP)", "Changes when the server restarts."),
        ["dungeonPort"] = new SettingInfo("Dungeon port (UDP)", "Changes when the server restarts."),
        ["worldPort"] = new SettingInfo("Open world port (UDP)", "Changes when the server restarts."),
        ["combatSimPort"] = new SettingInfo("Combat Sim port (UDP)", "Changes when the server restarts."),
        ["searchPort"] = new SettingInfo("Server search port (UDP)",
            "Port that answers the server search of the launchers (they search on 6444 unless set otherwise in their Settings tab). Changes when the server restarts."),

        // ---------------------------------------------------------------- world.json (open world)
        // "enabled" and "name" are generic keys: only world.json shows them through a settings page.
        ["enabled"] = new SettingInfo("Open world on", "Off: no portal in the Nexus and /world refuses."),
        ["name"] = new SettingInfo("World name", "Name on the Nexus portal and in the island mission (\"Free <name> from Imperial control\"). Used when Generated island name is off."),
        ["generatedName"] = new SettingInfo("Generated island name",
            "On: the Nexus portal and the island mission use a name built from the world seed, in the style of the original islands (Albatross Island, Cassin's Guyot, Graham Peninsula). The same seed always gives the same name, and a new seed gives a new name. Players see it as Name (players/limit). Off: the World name above is used. The name of the current seed is shown under the map."),
        ["seed"] = new SettingInfo("World seed", "The same seed always makes the same world. 0 = a new random world every time it is built. \"Reroll world\" writes a new random seed."),
        ["sizeScale"] = new SettingInfo("World size", "1× = the game's own size (radius 650 units), 2× = twice as wide. The zones grow with it. The default is 1.33×. Drag the slider."),
        ["biomeSizes"] = new SettingInfo("Biome sizes",
            "How big each biome is compared with the game (1×). The rings still fill the world, so a bigger biome takes room from the others. The ground, the borders and the spawn sites follow the new sizes the next time the world is built. City Ruins is the center, then the lowlands, midlands, highlands, Noble Estates and Imperial Palace. World size scales all of them together."),
        ["layout"] = new SettingInfo("How the world is generated",
            "rings = concentric rings by the game's elevation, the tier going up outwards (Ruined City in the center, Imperial Palace around the whole map). original = the twelve zones placed like the Sergeant's map in the tutorial (highlands in the corners). random = islands made of random disks.",
            new[] { "rings", "original", "random" }),
        ["biomeScale"] = new SettingInfo("Island size (random layout)", "Only for the random layout: size of each island and biome (1 = the game's disk sizes)."),
        ["landFraction"] = new SettingInfo("Land fraction (random layout)", "Only for the random layout: how much of the world is land (0.1 to 1); the rest is water."),
        ["pregenerate"] = new SettingInfo("Build the world before players come in",
            "The world is built when the server starts and again when the map settings change, so it shows here and the first player does not wait. Off: it is built when the first player arrives."),
        ["edgeMode"] = new SettingInfo("At the edge of the world",
            "wall = an invisible wall: a plane that gets close to the border is stopped and put back inside. nexus = no wall: a plane that flies out of the map is sent back to Rebel City, like the original game. none = no limit: the plane flies on past the border.",
            new[] { "wall", "nexus", "none" }),
        ["edgeMargin"] = new SettingInfo("Edge wall distance", "Only for the wall: how many units from the border the wall stands."),
        ["edgeNexusDistance"] = new SettingInfo("Distance past the edge before Rebel City",
            "Only for nexus: how many units past the border a plane may fly before it is sent back to Rebel City (the original game used 20). It is warned in the chat as soon as it crosses the border."),
        ["bossArenas"] = new SettingInfo("Boss arenas",
            "Each world boss (Ambassador, Ra Generator, Noble Politician, Lobbyist, Pharaoh...) lives in its own region of the game, with its own floor, cliffs and colors, inside its zone. Off: the bosses spawn on the zone's normal ground."),
        ["bossArenaSize"] = new SettingInfo("Boss arena size", "Side of each square boss arena in units (24 to 240), rounded to whole 12-unit floor cells. One boss can have its own size in the file (bossArenaBosses)."),
        ["bossArenaMinDistance"] = new SettingInfo("Distance between boss arenas", "The arenas are placed at least this many units apart when the zone has room."),
        ["bossArenaSafeZone"] = new SettingInfo("Safe zone around boss arenas", "No ordinary enemy group spawns closer than this to the sides of a boss arena, or of a live event boss's arena, in units (12 to 300)."),
        ["bossArenaFleeDistance"] = new SettingInfo("Distance at which common enemies flee a boss arena",
            "Ordinary enemies that come closer than this to the arena of a living world boss or event boss, in units, stop chasing, turn around and fly straight away from it (0 to 300). 0 = off: they follow you into the fight."),
        ["meowzaGuardMinTier"] = new SettingInfo("Lowest tier of Meowza's guards",
            "The island mission asks players to kill the remaining bosses guarding Meowza: every boss the zones keep with at least this tier (1 to 10). Each one counts once."),
        ["meowzaTransport"] = new SettingInfo("Go to Meowza when the guards are down",
            "When the last boss guarding Meowza dies, every player in the open world goes to The Great Leader's Command Center 10 seconds later. Off: they stay in the world."),
        ["meowzaGuidance"] = new SettingInfo("Point at the nearest guard of Meowza",
            "While the island mission is the active quest, a pointer at the edge of the screen shows the nearest boss guarding Meowza, with its picture and distance. A guard that is not in the world yet comes in asleep where it lives so the pointer can show it."),
        ["questGuidance"] = new SettingInfo("Point at the active Pub quest's units",
            "While a Pub quest is the active quest, the same pointer shows the nearest unit its unfinished goals need. A world boss the zones keep comes in asleep where it lives; an ordinary unit is only shown when one is alive somewhere in the world."),
        ["eventBosses"] = new SettingInfo("Event bosses",
            "From time to time one of the game's event bosses (Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning Boss, Treasure Ship) appears in a zone near the players, announced in the chat with its direction. Which bosses and where is eventBossList in the file."),
        ["eventBossChance"] = new SettingInfo("Chance of an event boss", "Rolled every check (0 to 1). The game's own value is 0.1."),
        ["eventBossCheckSeconds"] = new SettingInfo("Seconds between event boss checks", "How often the chance is rolled while a player is in the open world."),
        ["eventBossMaxAlive"] = new SettingInfo("Event bosses alive at once", "No new one appears while this many are alive."),
        ["eventBossLifetimeSeconds"] = new SettingInfo("Event boss stays for (seconds)", "An event boss nobody kills leaves after this long, when no player is near it. 0 = it stays until it is killed."),
        ["eventBossQuietSeconds"] = new SettingInfo("Event boss ground stays clear for (seconds)", "After an event boss is killed, no enemy or boss spawns near its arena for this long, and ordinary enemies still keep out of it (0 to 3600). With no arena of its own, the place it died counts. 0 = they come back at once."),
        ["eventBossAlwaysVisible"] = new SettingInfo("Event bosses seen from anywhere",
            "Every player in the open world knows an event boss at any distance, so its arrow shows on the radar right away. Off: it only shows within the enemy view radius, like any other enemy."),
        ["eventBossGuidance"] = new SettingInfo("Point at the nearest event boss",
            "While an event boss is alive, the pointer at the edge of the screen shows the nearest one, with its picture and distance, before the active quest. When it dies or leaves, the pointer goes back to the quest."),

        // ---------------------------------------------------------------- social.json (friends, flocks, trading, stalls, teleport)
        ["friendsEnabled"] = new SettingInfo("Friend list", "Off: the friend list stays empty."),
        ["maxFriends"] = new SettingInfo("Friends per player", "Blocked and muted players do not count."),
        ["flocksEnabled"] = new SettingInfo("Flocks", "Off: no flocks on this server (the Flock Hall answers with an error)."),
        ["requireFounderToken"] = new SettingInfo("Flock founder token is spent",
            "The game's rule: creating a flock takes one create_flock_token from the plane's cargo, and the Flock Hall only shows the create page to a player who carries one (give it with /item create_flock_token). Off: nothing is taken."),
        ["maxMembers"] = new SettingInfo("Members per flock", "0 = the game's value, 60."),
        ["maxFlocksPerPlayer"] = new SettingInfo("Flocks per player", "0 = the game's value, 3."),
        ["rejoinSeconds"] = new SettingInfo("Wait between two flock joins (seconds)",
            "A player who already joined several flocks has to wait this long between two joins. -1 = the game's value, 86400; 0 = no limit."),
        ["rejoinAfterJoins"] = new SettingInfo("Joins before the wait starts", "-1 = the game's value, 5."),
        ["autoBanMutes"] = new SettingInfo("Mutes that ban a member", "A member muted by this many flockmates is banned from the flock. -1 = the game's value, 5; 0 = never."),
        ["inactiveSeconds"] = new SettingInfo("Seconds until a member shows as inactive", "-1 = the game's value, 7 days."),
        ["tradeEnabled"] = new SettingInfo("Safe trade between players", "Player menu > Trade, or /trade NAME. Off: trades are refused."),
        ["tradeTaxes"] = new SettingInfo("Fee on trades", "Off: a trade between two players costs nothing."),
        ["stallsEnabled"] = new SettingInfo("Sale stalls",
            "A vendor opens a stall with /stall (or the stall key of the Quieter plugin): it shows in the world for the other pilots. Off: stalls are refused."),
        ["stallRadius"] = new SettingInfo("Radius of a stall (units)",
            "Pilots this close to a stall can trade with its vendor at once, and two stalls cannot be closer than twice this. The game's own value is 5."),
        ["stallAutoTrade"] = new SettingInfo("Stall trades open without the vendor accepting",
            "A pilot inside the radius who picks Trade on the vendor gets the trade window at once. Off: the vendor answers each request as usual."),
        ["toPlayersInWorld"] = new SettingInfo("Teleport to players in the open world",
            "The game's own teleport to a player on the same server (radar key, friend list, /tp NAME). Off: the open world turns it off for its players (applies when they join the world)."),
        ["joinPlayerServers"] = new SettingInfo("Join Server (friends and flockmates)",
            "Go to the server where a friend or flockmate is (Rebel City or the open world). Dungeons and the tutorial are private."),
        ["spawnNearTarget"] = new SettingInfo("Be born next to the friend you joined", "After Join Server the plane is born close to that friend instead of at the spawn point."),
        ["arrivalDistance"] = new SettingInfo("Distance from the friend (units)", "How far from the friend the plane is born."),

        // ---------------------------------------------------------------- enemies.json
        ["chatWarnings"] = new SettingInfo("Wave and boss messages in the chat",
            "Server messages in the game chat when a wave starts or a boss shows up."),
        ["mountSync"] = new SettingInfo("Gun mounts follow each other",
            "A gun mount starts its burst some seconds after the mount it follows reloads, as the game's config says (the Blizzard's seven mounts one after the other, a warning mount and then the attack). Off: every mount of a unit fires on its own clock, all at once."),
        ["elementalSusceptibility"] = new SettingInfo("Enemy weakness and resistance to elements",
            "The elemental part of a hit is multiplied by what the enemy takes from that element, as the game's unit files say: weakness x2, weak x1.5, resist x0.5, resist more x0.25, armor x0 (a flamer takes double from water and half from fire). An element the unit does not list takes x0.99. Off: every enemy takes the element as it comes."),
        ["wallCollision"] = new SettingInfo("Enemies stop at walls",
            "The enemies are stopped by the walls of the map (pillars, narrowings, the sides of a corridor, the wall lines of the open world) and slide along them, instead of flying through. Off: they are only kept inside the area of their room. A unit type with \"passesWalls\": true always goes through."),
        ["globalHealthMultiplier"] = new SettingInfo("Health multiplier of all enemies",
            "Multiplies the health of every enemy of the server (tutorial, Nexus and dungeons). 1 = the game's health; in the dungeons it is multiplied by the health multiplier of each dungeon (Maps and dungeons tab)."),
    };

    public static SettingInfo For(string key)
    {
        return Known.TryGetValue(key, out SettingInfo? info) ? info : new SettingInfo(key);
    }

    // Title in the launcher language (keys the launcher does not know show their own name).
    public static string Title(string key) => Known.TryGetValue(key, out SettingInfo? info) ? L.T(info.Title) : key;

    // Description in the launcher language (see the comment at the top).
    public static string Description(string key, string fileComment)
    {
        SettingInfo info = For(key);
        if (L.IsEnglish) return info.Description.Length > 0 ? info.Description : fileComment;
        if (L.Has(info.Description)) return L.T(info.Description);
        return fileComment.Length > 0 ? fileComment : info.Description;
    }
}
