# Steambirds Alliance Revive — Checklist

**Status on 25/12/2026** — launcher **0.20.0** in progress (0.19.0 closed 21/12/2026), Steambirds Quieter plugin **1.45.0**, client **201219.1413** (`download_depot 386010 386011 58813776496064724`). The notes of the version in progress are `docs\notes\update-notes-0.20.0.md` and `release-notes-0.20.0.md` (`docs\releasing.md`). The four projects (`Server`, `Launcher`, `QuieterPlugin`, `GameFiles`) build. This file only holds the **state** of each item; the how and why are in the notes of `docs\` (table in `CLAUDE.md`) and in the update notes of each version.

**Legend:** `- [x]` done (built; a playtest nobody asked for does not keep it open) · `- [ ] 🟡` partial (it is in the code, but a named piece is still missing or the answer is empty) · `- [ ]` missing.

**Tested in the game up to 23/11** (3 PCs, no exception on the server or in the game): login and per-player accounts, hangar and the 15 classes, XP, the walker tutorial from start to finish, the Nexus, multiplayer in the Nexus, in 6 dungeons and in the open world, permadeath, loot, inventory, paints, friends, the default flock and proximity chat. After that date, only what each update note marks as played counts.

**04/12/2026:** anything whose only open note was "needs to be played" or "not tested" is done. What is still open is a piece the code does not do.

**Protocol:** the client knows 232 network messages (`MessageCatalog.cs`); 231 appear in the server code outside the log decoders (only `24120`, `ClientShowPlaneSelection`, does not), some of them only answered empty. The numbers between backticks are the message IDs.

## Summary

| # | Area | Done | Partial | Missing |
|---|---|---|---|---|
| 1 | Base: connection, login and account | 14 | 0 | 0 |
| 2 | Plane, classes and hangar | 13 | 1 | 0 |
| 3 | Pilot, permadeath and progression | 14 | 0 | 0 |
| 4 | Combat and enemies | 24 | 1 | 0 |
| 5 | Items, inventory and loot | 17 | 0 | 1 |
| 6 | Rebel City (Nexus) and buildings | 11 | 0 | 1 |
| 7 | Open world (islands) | 24 | 0 | 1 |
| 8 | Dungeons and tutorials | 31 | 1 | 3 |
| 9 | Quests, missions and conversations | 12 | 1 | 0 |
| 10 | Social: chat, friends, flocks and trade | 11 | 0 | 0 |
| 11 | Combat Sim | 5 | 0 | 0 |
| 12 | Server switching | 5 | 0 | 0 |
| 13 | Audio, interface and extras | 7 | 0 | 0 |
| 14 | Code and repository | 9 | 0 | 0 |
| 15 | Base launcher — Client tab (intermediate goal) | 13 | 0 | 0 |
| 16 | Launcher — Server tab | 23 | 0 | 0 |
| 17 | Standalone launcher (final goal) | 10 | 0 | 0 |
| 18 | Editors: maps, AI and formations | 65 | 0 | 0 |
| | **Total** | **308** | **4** | **6** |

Notes and appendices are outside the count.

## Notes: what comes from the client and what was recreated

The client brings the **data** (the server reads the 1953 files of the `configBinary` directly); the **rules** lived on the original server and were recreated.

- **From the client:** units, weapons (patterns and sync between weapons since 0.9.0), clouds, maneuvers, classes, items, skills, XP tables, `pilotScore`, buffs, texts, conversations, stores (`store`) and the world algorithm (`WorldLayout`).
- **Empty in every build (recreated):** enemy AI, the room layout of the dungeons, the Rebel City and tutorial maps, XP per kill (from `xpTiers`), named loot tables, `death`, career rewards and the shelves and purchase of the stores.
- **Only existed on the server (recreated):** open world (spawns, respawn, carriers), the dungeon script, authoritative loot and inventory, flocks and friends, shared dungeons, `PlayerRelay` (multiplayer) and the economy (no microtransactions: gold and iron of the account, `stores.json`).
- **Still missing:** the special dungeon scripts (the Vaults key, Bast altars, the thief ambush, conveyors, nurse rails, heat vents), the bosses in Appendix C that have no brain of their own, the quest set pieces and the quest guide of the open-world hunt missions. Left open on purpose on 23/12/2026, because each one needs maps or AI built on many assumptions: the special scripts and the thief ambush (section 8), the quest set pieces (section 7) and the open-world hunt missions in the mission list (section 9). Added to this list on 24/12/2026: two dungeons of later builds, the Apex Military Academy and the Boss Arena (section 8), and two leftovers that had only a note in `docs/original-boss-ai.md`: eleven unit scripts (section 4, converted the same day) and the unit loot of the old configs (section 5). `docs/pending-analysis.md` has the details and what is left to analyze.

---

## 1. Base: connection, login and account

- [x] Client of build 201219.1413 downloaded with `download_depot`; the game connects to the local server with just `OZY_URL` + `-connecttolocal` (the launcher builds it), without the plugin
- [x] Ozy HTTP: `/region`, `/user/login` (Steam ticket), `/user/self`, `/user/queue_check`, `/maintenance_info`, `/alive`
- [x] Copper/Lidgren UDP: approval, hail, clock sync and `ClientWelcomeMessage` with the full PlayerData
- [x] All 232 messages decoded field by field in the log (the ones without handling too)
- [x] Client error logs (`/user_uploads/*`) written to `client-uploads`
- [x] EULA and legal notices (`acceptances.json` of each account)
- [x] Game data in `Server\data` (plugin) and the `configBinary` read straight from the installed folder (DarkConfig + LZMA)
- [x] Automatic report of each test (`server-report.txt` when the server stops) and an optional diagnostic plugin
- [x] One account per player (`accounts\steam_<SteamID>\`, `account.json`, `inventory.json`); tested on 22/11
- [x] Server open to other PCs (LAN, Radmin, Hamachi, public IP): `network.json`, `/players`, notice of who joins and leaves, notice of a player who did not arrive (UDP port to open)
- [x] Login by username and password: a game opened without Steam shows the game's screen (plugin 1.27.0, account `user_<name>`); `passwordLogin` still makes a new Steam player register. Not played (`docs/admin-tools.md`)
- [x] `/msg_interface_config`: the client never calls it; it answers empty
- [x] Every player joins as admin (avoids the disconnect after 120 s idle); who uses the chat commands is chosen in `network.json` (`chatCommands`, `host` in new installs; player commands stay open)
- [x] Multiplayer: the `PlayerRelay` repeats planes, shots (one `GunFire` or one `GunFireBatch` `62327` per server turn), names, clouds (also to a player who joins later) and who is online (Nexus, world, dungeons); 0.13.0, not played yet; one id per plane on every screen, so turrets and mines join their owner (0.14.0, not played)

## 2. Plane, classes and hangar

- [x] Create a plane (`ClientAddPlane`), spawn with class, variant and account, starting items of the 15 classes (`PlayerData.cs`)
- [x] Plane selection (save slot) and options menu
- [x] The 15 classes tested in the game on 22/11 (Appendix A)
- [x] Flight model per class (`Planes\PlayerPlaneTemplates.cs`)
- [x] Class unlock by plane level (`unlocks` of the `configBinary`)
- [x] Change plane in the hangar (`15839`); tested on 23/11
- [x] Remove a plane from the list (`ClientRemovePlane` `55111`)
- [x] Plane XP and level: XP per kill reconstructed, `ClientUpdatePlayer` `61589`, `highestLevels`
- [x] Variants and skins (`15910`/`15909`): the server checks the unlock, saves the variant and sends `ClientUpdatePlaneVariant`
- [x] Hangar slots (`hangarSlots` + store `store_hangar`)
- [x] Retire a plane (`12153`: removes the plane, pays the pilot XP and the currency)
- [x] XP boost (`planexpboost`, `48944`)
- [x] Permanent plane upgrades (`_accumulatedItems` and `Permanents_`, kept per plane and sent with the inventory); `/maxstats` puts those of the current plane at the class caps (not played yet)
- [ ] 🟡 Pre-release classes Big Bird and Angler (host gives `playerclass_bigbird` / `playerclass_angler`; only games with plugin 1.43.0 join while one is in use): Angler's anchor does nothing (a stub in the game data)

## 3. Pilot, permadeath and progression

Code in `Server\Progression`, doc in `docs/progression.md`.

- [x] Permadeath: the plane leaves the account and the pilot keeps 90% of its value (`"permadeath": false` returns the plane to the hangar); tested on 23/11
- [x] Skill tree (`65037`, `65039`, `65040`) checked as in the client
- [x] Death screen (`43727`) and the boss post-fight text (`61590`)
- [x] Equipment saved on death (`deathSalvageRandomEquipment` in `items.json`; default 0, like the original)
- [x] Pilot XP and rank (`pilotXpTargets`, `pilotScore`); the rank rises in real time
- [x] Skill loadouts (`65042`, `65044`, `12152`; store `store_skill_loadouts`)
- [x] Damage bonus of clouds and blasts (`Skills\DamageBoost.cs`; shown by plugin 1.23.0)
- [x] Skill triggers (`65038` OnKill and the reports)
- [x] Career rewards (`12159`–`12162`): the client only has ids and icons; the list is in `progression.json`
- [x] Portrait rolled by the server with the plugin 1.20.0+ pieces (`12150`/`12151`)
- [x] Account buffs (`48945`–`48947`, `/buff`): dungeon modifiers and `playerbuff` consumables grant them
- [x] Nearby players (`35051`) and `IncrementPlayerStats` (`879`)
- [x] Admin tools in the chat (`/xp`, `/level`, `/rank`, `/pilot`, `/buff`, `/portrait`...)
- [x] Death rule of build 201219 (no permadeath: equipped items wear one level per crash, half of the upgrades are lost) as options of Server > Progression (`deathItemWear`, `deathWearCargo`, `deathUpgradeReduction`, `deathUpgradeRounding`); it is the default of a new install, `"permadeath": true` is the launch rule and hides the wear options (`docs/progression.md`; 0.20.0)

## 4. Combat and enemies

- [x] Player input, maneuvers and superspeed; the player's shots take health from the server's enemies
- [x] Clouds and blasts of the skills created by the server and repeated to the other players of the room (`TriggerOtherPlayerSkill`); tested on 23/11
- [x] Bosses with phases, encounters and waves (`enemies.json`); sleeping enemies that wake by proximity
- [x] Enemy death (`KillUnitsBatch`), wrecks with an effect sequence (`/wreck`) and the HUD of remaining bosses
- [x] Test commands in the chat (`/enemy`, `/spawn`, `/boss`, `/wave`, `/catalog`, `/brains`...)
- [x] AI in files (`Server\ai`: behaviors, state AIs and formations; every unit runs an AI; reread when it changes); `docs/enemy-ai.md`
- [x] Weapons read from the `configBinary` (spread, sprinkler, sync between weapons, `mountSync`; 0.9.0)
- [ ] 🟡 Original AI of each enemy: armed units run a generic brain, and every boss with a file in `Server\ai\brains` has a hand-made one (21 world bosses got one in 0.13.0, rebuilt from the names of their gun groups). The four unit ids left in Appendix C still run a generic brain
- [x] Elemental weakness and resistance of the enemies (`namedSusceptibilities` of the `configBinary`, `enemies.json` `elementalSusceptibility`)
- [x] Damage of the poison clouds (with numbers) and of the bash to enemies (`Skills\CloudDamage.cs`)
- [x] Class abilities on the server (medic heal, dagger knight shield shown by plugin 1.23.0, turrets and mines)
- [x] Visual rotation of the turrets (`FIELDMASK_GUNS`)
- [x] Enemies stop at the walls of the map and slide along them (`Enemies.Walls.cs`, `enemies.json` `wallCollision`, `passesWalls` per type); 0.13.0, not played yet
- [x] Allies: `ServerSpawnGreenTeamAlly` `23584` spawns the engineer's turrets and the raptor's mines (`Enemies.SpawnAllies`)
- [x] `ServerReportCloudEffect` `27911` is accepted and ignored (no client of this build sends it); `ClientCloudEffect` `32571` checked against the client for poison, damage boost and shields; wrecks use `ClientInstantEffect` `58535`
- [x] Screen effects (`ScreenEffects.cs`, `enemies.json` > `effects`)
- [x] The game's own boss scripts of config 190510 (shields, summons, gun switches) as AIs (`Server\ai\brains\original\`, 0.19.0): 22 bosses and 3 helpers; The Grinder, both Traitor Phoenixes and the big Poison God head of the dungeons run them; checked in the simulator, not played, plus the pilots-near resistance ladder on 21 of them (0.20.0): 10 from the 2018 scripts, 11 reconstructed; every boss, miniboss and boss part has it by role, set per unit in Settings > Units
- [x] The game's own scripts of config 190510 for eleven more units as AIs (0.20.0, 24/12/2026): the Robot of Unusual Design and its mine layer, the Hound of Meowza, five locked treasures, a missile's jet and two quest set-piece units; the Highlands robots run them by default, the rest where a map names them (`docs/original-boss-ai.md`, *The eleven small units*)
- [x] Status effects on enemies (Slow, Confuse, Jam, Weaken, Burn, Shielded, Blind), units immune to Confuse and `/effect` (0.20.0; `docs/enemies.md`)
- [x] The game's unit data: spawn protection, regeneration, hidden from AI, not counted as kills or minions, units that never sleep (0.20.0; `docs/enemies.md`)
- [x] `ServerReportPlayerEffect` `13289` recorded and `ServerShowInstantEffect` `60850` forwarded to the other players (0.20.0)
- [x] Mine blasts slow the enemies by the level of the mine (0.20.0; `docs/enemies.md`)
- [x] Enemies far from every pilot freeze, whole families together: world 20 units, dungeons off, each a setting (0.20.0; `docs/enemies.md`)
- [x] Which pilot a unit goes for (`targetPriority`): the Meowza fights go for the best equipped pilot; a host switch for the world and each dungeon (0.20.0)
- [x] Weapons: what each bullet does (scatter, per bullet speed and life, turn, piercing, through walls, guaranteed hit, effect with its numbers) read from the `configBinary`; the weapon list and the simulator use it, the server does not act on it (0.20.0; `docs/enemy-ai.md`, *Guns*)

## 5. Items, inventory and loot

Code in `Server\Items`, doc in `docs/items-and-loot.md`.

- [x] Cargo (12 slots, shared between the planes) and storage (16 slots)
- [x] Catalog of all the items (`catalog\item_catalog.md` and `.json`, rewritten at every start)
- [x] Loot when killing enemies: loot bags, `ClientInvAdd`, `ServerReportItemPickup`; in the tutorial, the dungeons and the world
- [x] Loot tables in files (`loot_tables\`: `normal`, `boss`, dungeons, tutorial), with reconstructed values
- [x] Drops of 40 bosses and minibosses with the meowzaDB rates (`loot_tables\meowzadb\`)
- [ ] Unit loot of the old configs (up to build 191109, 142 units): not read, the loot tables are the reconstructed ones (`docs/original-boss-ai.md`, *Still open*)
- [x] Per-player loot with several players; moving items between the plane and the storage; recycling (`mulching`, `newscrap`); tested on 23/11
- [x] Pickup notices (`22110`, `22111`, `14528`)
- [x] Move, equip, room-shared drop, trash and favorite items (`17407`, `60901`...); plugin 1.25.0 restores the world drop; plugin 1.40.0 right-click moves a storage item, and the scrap key recycles the storage while that window is open (tier 10 stays)
- [x] Consume and sort items (`60902`, `60903`)
- [x] Inventory replies (`37467`, `37468`, `16147`) and audit (`61999`)
- [x] Ingredients and reforging at the Workshop (`12157`, `12155`/`12156`, `61591`)
- [x] Workshop crafting: the game's 398 recipes (`Server\Crafting\`, `crafting.json`, `docs/crafting.md`)
- [x] Copper, steel and catalyst drops: `extra` loot tables in `loot_tables\ingredients\` (`items.json` `extraLootTables`, `docs/crafting.md`)
- [x] Condition, wear, soulbound and supercharge (kept per item; salvage wears the item, reforge and supercharge run at the Workshop)
- [x] Tutorial supply crate: one of the four tier 1 engines (speed, destruction, power, repair)
- [x] Consumables: dyes and trails, variants, keys and XP boost
- [x] Career rewards of the item type in the inventory (`PendingRewardItems`)

## 6. Rebel City (Nexus) and buildings

- [x] Map in `maps\nexus.json`: floor, runways, surrounding city and 9 buildings; docking at all of them without the plane getting stuck (since 03/12 the default is the community version `nexus_by_ulisesvolador`, same buildings; docking on it not checked here)
- [x] Flock Hall visible: it is the guild props of the map (`nexus` and `nexus_by_ulisesvolador` both place them); the plugin no longer turns its art on (1.31.0)
- [x] Nexus portal to the open world (`world.json` > `nexusPortal`)
- [x] Runway tips, the city around the Flock Hall, and the the Flock Hall without the "HANGAR" signs (the art that carried them is no longer turned on)
- [x] Stores and slots (`store_general`, `store_hangar`, `store_storage`, `store_skill_loadouts`): shelves and purchase (`docs/stores.md`)
- [x] Pilot's Pub and Workshop: the Pub offers the game's quests (section 9) and the Workshop lists the crafting recipes (section 5)
- [x] Flock Hall: create, join, leave, invites, roles, kick and ban (section 10)
- [x] Mission carrier: lists the open dungeons as missions and enters them (section 8)
- [ ] Pilot School: tutorials of the other classes (section 8)
- [x] Combat Sim (section 11)
- [x] Nexus combat (host option `network.json` `nexusCombat`, off by default): shots and every skill in the Nexus, seen by the other players there (plugin 1.33.0; `docs/nexus-rebel-city.md`); not played yet
- [x] A helipad with an "H" on the elevated building near the Store (the new Nexus has it)

## 7. Open world (islands)

Code in `Server\World`, doc in `docs/open-world.md`.

- [x] World server (terrain `Basic`, port 1114): welcome, floor, spawn, players in the same world; tested on 22 and 23/11
- [x] Generated island name (`world.json` `generatedName`, off by default; Server > Open world > World settings): the Nexus portal and the island mission use a name built from the seed in the style of the original island list (`Shared\Maps\IslandNames.cs`)
- [x] Map generated by seed (`WorldGenerator`): rings by elevation, beach in the center to highmountains at the edge (`layout` `rings`, default); sub-region name on the screen
- [x] Enemy spawns per region: groups (leader and followers) or solitary, only near the players, asleep until someone gets close, respawn
- [x] Enemy density and biome size (`world.json` `density`, `biomeSizes`; more spawn sites and enemies per player, a slider per biome)
- [x] Only finished units spawn, as a host option (`world.json` `enemies.readyOnly`, Enemies tab); not played in game
- [x] Dungeon carriers in the world on a timer (`world.json` `carriers`: `maxAtOnce`, `everySeconds`, `lifetimeSeconds`); never two of one dungeon
- [x] Carriers dropped by enemies, the dungeon picked by the biome's tier, boosted for missed tutorial missions (`world.json` `carrierDrops`; Server > Maps and dungeons > Open world carriers); not played in game
- [x] Server > Open world page of the launcher: map per zone with players and carriers; tested on 22/11
- [x] The Open world map draws what the settings do (safe zone, spawn sites per biome, reach at the mouse, world edge, carrier distance; 0.14.1, checked in the launcher window)
- [x] Enemies of each biome editable (Server > Open world > Enemies of each biome: exact groups, AI, formation and minimum alive per enemy; `world-enemies.json`)
- [x] Biome boss and carrier requested from the launcher's map (right click)
- [x] Boss arenas: each world boss's own hidden region of the game stamped in its zone, the boss spawns there (`WorldArenas`, `bossArenas`); size, spot and walls rebuilt; safe zone without spawns around them (`bossArenaSafeZone`); common enemies flee the arena of a living boss (`bossArenaFleeDistance`)
- [x] View radius of the enemies (`enemies.viewRadius`)
- [x] Other players as green radar markers at any distance (plugin 1.28.0, `docs/open-world.md`); in every map, dungeons too, through the squads the server sends (`Server\Social\Squads.cs`) and the plugin's `PlayerRadarAnyDistance` (1.31.0)
- [x] Safe zone at spawn (`spawn.safeZoneRadius`) and teleport (`12006`, heard when the client finishes one)
- [x] Event bosses and popup set pieces (EventBossesConfig, PopupSetpieceConfig): Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning Boss and Treasure Ship appear on a chance, announced and shown by the quest pointer; Kai, Jinn and Rei on an arena painted under them; the ground of a killed one stays clear for 5 minutes (`eventBossQuietSeconds`) (`world.json` `eventBosses`; the game's `island` config is empty, so the list is rebuilt)
- [ ] Quest set pieces (QuestSetpieceConfig: the `SP_5XHMT_*` units of the thief, ice, fire and arena entrances)
- [x] Island quest: shown again (plugin 1.29.0), guards of Meowza counted (tier 7+ kept bosses), quest pointer to the nearest guard, trip to Meowza, and `54199` Completed sent when the Meowza fight is won (the client shows New and Failed by itself)
- [x] Scheduled events: start and end announced, `/events`, double XP and a superior salvage (one tier more, catalysts twice as likely, one more unit) in the zone or dungeon of the weekday; the game's own list (UGUIUpcomingEventsList) is built by the client from its config and shows no news today (the newest entry is from 2019; 0.20.0)
- [x] Home leash: the enemies the game leashes turn back, show "!", fly home and heal (`world.json` `enemies.homeLeash`; 0.20.0)
- [x] Spawn pacing from the game's numbers, guards of Meowza by level and an island timer, off (`world.json` `enemies`; 0.20.0)
- [x] Difficulty scaling, a reconstruction and off: health, fire rate and group size by the pilots near; open world and dungeons (0.20.0)
- [x] Other global rules of the game's config and the world `territories` keys audited: pacing, loot, island rules and the territories keys (0.20.0; `docs/open-world.md`)
- [x] Open world: chat reach, wall density and a friend joining over the limit (`world.json` `chatDistance`, `wallDensity`, `friendJoinExtra`; 0.20.0)

## 8. Dungeons and tutorials

Docs: `docs/dungeon-server.md`, `docs/dungeons-190828.md`, `docs/tutorial.md`, `docs/map-script.md`.

- [x] Walker tutorial rebuilt from the Open Beta video (`maps\tutorial_walker.json`); played from start to finish on 23/11
- [x] After the walker, the open world and First Mission (kill 3 Scavenger Convoys, quest `tut_01`) before Rebel City (`docs/tutorial.md`, `docs/quests.md`)
- [x] Tutorial script in the map file (`script` section, engine in `Server\Scripting\`)
- [x] Completed dungeon marked on the account (`/reset_tutorial` undoes it)
- [x] End of the dungeon: Big Treasure as a DPS chest (`dpsChest`) and the loot of the chests; checked on 23/11
- [x] 17 dungeons of 190828 recreated in `maps\dungeon_*.json` (the room layout is in no build)
- [x] `nextDungeon` (Meowza → Three Brothers → Inner Sanctum): a chain carrier beside the exit one opens a new run of the next map with no key (`dungeons.json` `chainPortals`, Map editor > Next dungeon; 0.20.0)
- [x] Script (`script`) in the dungeons: the engine runs the same verbs as the tutorial (say, wake, gates, portal and the rest)
- [x] Iron Lair rebuilt like the original (donut arena, SN-Z on a route)
- [x] Fixes of the 22/11 test (4× smaller maps, `lockBossRooms`, `maxBulletsPerSecond`, chain reaction, Slicer and Bouncer named in the map)
- [x] Boss phase barks (`bark`) and dungeon loot (`loot_tables\dungeon_*.json` + meowzaDB)
- [x] Enemies without a weapon in the client (bombs, mines, jets): `generic_kamikaze` and `generic_mine`
- [x] Mission Transport (`12000`/`12001`): lists the open dungeons as missions
- [x] Nexus collision (`collisions` of the map) and the ClientMapInfo of the dungeon terrains
- [x] Storage carrier before the boss (prefab 21, `buildings` of a dungeon map; `docs/dungeon-server.md`): the dungeon server sends and removes it, the map editor places it
- [x] Entering a dungeon: carriers of the Nexus and the world, `key_*` keys (a drop ship comes up, waits 60 s and leaves; 0.20.0), the Pain Idol's carrier and `/dungeon NAME`
- [ ] 🟡 Thief ambush (`ambush` of `dungeon_thief.json`): the server does not read it yet
- [x] Procedural dungeons (`procedural_dungeons\<folder>`, the switch, folder, seed and Reroll of Server > Maps and dungeons): generator, assembler, checkpoints by room, `/room 3b2`, preview with Play test, the host's file and the creator's file, scripts in rooms, fog of war, and a closed carrier when the folder cannot generate. The script of a room is edited in the Script tab of the room mode (section 18)
- [x] Procedural dungeon settings in two files: `_dungeonassets.json` (creator: look, unit types, limits) and `_dungeonhost.json` (host: AI and formation of the units, gates, shape of the dungeon), merged by `DungeonFiles`; per-room changes to a unit type (`typeOverrides`) except the host's fields; checked on 100 layouts, not played
- [x] Server only uses a procedural dungeon and the Room editor tab makes it: the table (Map file / Rooms folder in one cell, Seed and Reroll only on procedural rows), the Procedural tab of the Server page (the host's file), and the Room editor tab (Rooms, Dungeon, Check, Preview, New dungeon); no window but the room editor of one room (checked in the real window)
- [x] Room mode of the Map editor: a room of a procedural dungeon opens in the Map editor tab (Room and Encounters tabs, Door tool, unit types of the dungeon with only the room's fields open, Check room, Save in the dungeon's folder, Play test, neighbors of a door); the 20 pilot rooms round-trip unchanged (checked in the real window and with a test of all the rooms)
- [x] Enemy view in the dungeons (`dungeons.json` `enemyView`): a player's game only knows the enemies of the room the plane is in, so the radar arrows do not give the way away
- [x] Armed invisible units: an invisible unit with no gun is not created. Barrel shooters (`bombbarrelboom`, `firebarrelboom`) fire only from the barrel's `onDeath`. The other named traps stay as placed (`docs/dungeons-190828.md`)
- [x] Settings of one placed unit (0.17.0): unit, exact position, delay after the trigger, how long a fly-in takes to reach the point, bullet limit, a second unit on the same spot; a unit type can attack another unit (`docs/map-format.md`; run on the server with a fake pilot, not played)
- [x] The Dig drill (`docs/the-dig.md`): straight route, towers and turrets, enemies timed by the drill, a drone a pilot sends to heal it, the drill's death fails the run after 18 s, the "Defend the Drill" panel (plugin 1.41.0), layout by Ulisesvolador; the changes of 0.17.1 and 0.17.2 not played since 14/12; a new install has The Dig on
- [ ] Special mechanics: Horus key and altar (The Vaults), altars with curses (Temple of Bast), ambush (Super Secret Base), conveyors (Venom Compound), nurse rails (Home for Special Children), heat vents
- [ ] Apex Military Academy (`DungeonSky`, tier 6, mission `dungeon_sky`, added 06/11/2019): 45 units and a catalyst in the config, no map and no AI (`docs/dungeons-190828.md`)
- [ ] Boss Arena (`DungeonBossArena`, added 12/03/2020): 107 `BA_*` missions, 10 treasure units and the `B1`–`B3` catalysts in the config, no map and no missions (`docs/dungeons-190828.md`)
- [x] The other Training Grounds (`DungeonTutorial`, `DungeonTutorial2`, `DungeonTutorialWalker2`), rebuilt on the walker's course (`docs/tutorial.md`); not played
- [x] Tutorial missions `tut_02` to `tut_05`: two open-world targets and the Forward Base and Catipede Nest dungeons, listed and editable like any dungeon (optional Nexus carrier and procedural rooms), their units and walls grouped in the editors (`docs/tutorial-campaign.md`); run with a headless client, not played
- [x] The Urchin's Sea (`DungeonOrbitroid`, Yebin's arena `maps\dungeon_orbitroid_by_yebin.json`): Pain Idol at the Mysterious Spiky Box after The Three Brothers (rebuilt) and a carrier in the Nexus
- [x] Dungeon modifiers (buffs `dungeonmod_*`, one per run from the loot difficulty; off by default for the Meowza fights, Three Brothers and the Urchin)
- [x] Dungeon pilot cap per run, join window, dungeons open switch, carrier lifetime and the refund when a dungeon does not open (Server > Maps and dungeons > Joining; 0.20.0)
- [x] Live player counts on the portals (`ClientReceivePortalUpdate` `35053`) and auto-teleport (`ClientTriggerAction` `12005`, map script `autoTeleport`; 0.20.0)
- [x] Friend join rules of the `territories` config: a friend joins over the limit in the open world, a dungeon run and Rebel City (`friendJoinExtra`, `nexusFriendJoinExtra`); the idle kicks and teleport safety are the client's own (0.20.0)

## 9. Quests, missions and conversations

- [x] Quest givers: the Pub (`tavern`) offers the game's quests; the Workshop (`crafter`) answers the crafting recipes (section 5)
- [x] Pub quests (`Server\Quests\`, `quests.json`, `docs/quests.md`): 112 hunts and collects and 14 world-boss quests, a fixed daily set per player
- [x] Boss and squad bounties and the daily reward (`docs/quests.md`)
- [x] Accept, check and hand in (`54188`–`54199`) for the Workshop recipes, the Pub quests, the bounties and the daily reward
- [x] Active quest (`54190`, `54091`, `54090`): saved per account (`quests.activeQuestId`) and carried in the welcome, the open world's pointer follows it (`Quests\ActiveQuests.cs`); the client only lets a mission quest or the island mission be active (`onlyMissionQuestsCanBeActive`)
- [x] Quest rewards (`54197`/`54198`) for the crafting recipes and the Pub quests
- [ ] 🟡 Quest dialogues and guide arrow (`7334`, `54088`, `12007`): the Sergeant's start and completion lines of a dungeon's mission (`Quests\QuestDialogues.cs`) and the pointer to the mission's boss in the dungeons the game turns it on for (`dungeons.json` `questPointer`). `12007` (where a goal can be done) answers from the missions and the carrier schedule (0.20.0); the open-world hunt missions, which carry most of the other lines, are not in the mission list
- [x] Carrier missions: the list and the entry (section 8), `ClientMissionsChanged` `12002` when the list changes, the schedule (dungeons with a future `opensAt`) and `ClientMissionsPickFollowUpMission` `12003` when a run is done (`Dungeons\MissionUpdates.cs`). Besides the dungeons, only the tutorial missions are listed
- [x] Mission squads (`13500`–`13504`): the game's own grouping (pilots within 30 units, a flock together, one squad per dungeon run) or everybody of the room, so the radar shows the squad (`Social\Squads*.cs`, `squadGrouping`; 0.20.0)
- [x] Conversations (`27100`–`27103`): a request is answered by starting the conversation, `/conversation ID` starts any of the 62, and the reports go to the log (`Quests\Conversations.cs`). The tutorial missions start their own (`tut_01_start` to `tut_05_firstKillGoal0`). The ones only the server started (`skydungeonfail`, `mission_already_completed`) belong to content we do not have
- [x] Batch barks (`ClientShowBatchSpeech` `7333`): a dungeon map bark written `"keyA|keyB"` is said as one batch (`Quests\BatchSpeech.cs`)
- [x] Missions on a repeating schedule (after March 2020 the Meowza fight came once an hour): `repeatEveryMinutes` and `openForMinutes` of a dungeon, counted from `opensAt`, off until the host sets them (`docs/quests.md`; 0.20.0)
- [x] Squad power levels (`ClientSquadSetPowerLevel` `13505`): the weaker pilots are lifted towards the strongest one near them, capped (and the stronger ones lowered) by the tier of the dungeon or biome; every part is a setting and `squadMode` turns it to `grouping` or `off` (`docs/social.md`; 0.20.0, the lowering needs plugin 1.45.0)

## 10. Social: chat, friends, flocks and trade

Code in `Server\Social`, doc in `docs/social.md`.

- [x] Server messages in the chat, NPC barks and `/` commands unknown to the client
- [x] Chat between players: proximity, whisper and flock chat
- [x] Friends (list per account, add, remove, block, mute)
- [x] Flocks (create, join, leave, invites, roles, kick, ban; `flocks.json`)
- [x] Secure trade between players (`12500`–`12508`)
- [x] Sale stalls (`60871`/`22615`): `/stall` and the plugin key F6, the sign for the others, one-click trade within the radius (`Social\SaleStalls.cs`)
- [x] Spectate and follow players (`17500`, `14265`, `34455`, `3276`, `3761`): the view of the open world and the dungeons follows the viewpoint (`Admin\Spectate.cs`)
- [x] Redeem codes (`30006`): the host's `redeem-codes.json`, uses in `redeemed-codes.json`, `/redeem` (`Codes\`)
- [x] Abuse report: the plugin sends it to the host, who gets `abuse-reports.txt` (`Admin\AbuseReports.cs`)
- [x] Flock rules of the game's data: the plane XP bonus for each flockmate near (capped; a share of their kills' XP as a second option) and the inactive flock notice (`12004`; off, one pilot or the game's, 0.20.0; `docs/social.md`)
- [x] Open-world trade tokens (a reconstruction) and a chat speed limit, on or off, that tells the spammer (0.20.0; `docs/social.md`)

## 11. Combat Sim

- [x] Combat Sim server (role CombatSim): modes, variants, places and builds
- [x] Join and start (`602`/`603`)
- [x] Immediate rewards, per period and "slots" (`601`, `606`–`609`)
- [x] Leaderboard (`604`/`605`, `/leaderboards/*`)
- [x] Flock Combat Sim notice (`11736`)

## 12. Server switching

- [x] Nexus ↔ tutorial carrying the same plane, with XP and level. Leaving the tutorial with the first mission open goes to the open world (`docs/tutorial.md`)
- [x] Nexus → dungeon and back with the same plane, also from the open world; tested on 23/11 with 3 players
- [x] Go to another player's server (`43983`/`46627`, Nexus ↔ open world)
- [x] Several Nexus and switching between them (`28738`): `nexusCount`, one UDP server and relay room per Nexus, the list in the login `procs` (`docs/multiplayer-and-accounts.md`)
- [x] Accounts between different hosts: export and import a `.sbaccount` file in Server > Players > Accounts (`Core\AccountTransfer.cs`)

The in-game server list that mirrors the launcher's was **dropped on 24/11** (Vithor's decision).

## 13. Audio, interface and extras

- [x] Sounds sent by the server (`7335`): `/sound`, `/soundall` and the `sound` action of the scripts
- [x] Currency and purchases: the store charges gold and iron of the account; iron for pilot XP (`54391`) on the fall and on retirement
- [x] Debug and admin settings (`/debug`, `/god`, `/watchai`, `ServerQuery` `45861`)
- [x] Screenshot and audit (`/screenshot`, `/audit`) and server statistics (`/stats`, `/serverstats on`)
- [x] Music: plugin 1.26.0 plays the game's tracks for the title screen, the server role, the terrain and a boss (`MusicFix`)
- [x] GIF recorder: the plugin (1.31.0, `GifRecorder`) switches on the client's own recorder (last 7 s, Capture GIF key, clip of a bug or abuse report) and keeps a `.json` of details next to each GIF; seen recording in the game, the key and the report clip not tried
- [x] Death clips: every death is a GIF on the player's PC, made by the plugin since 1.31.1 (the game's own clip was lost in the dungeon -> Nexus switch); a copy goes to a server on another PC (`death-clips\`, `death-clips.json`); a real remote death in Rebel City arrived (07/12), 1.31.1 not tried in the game yet

## 14. Code and repository

- [x] Repository on GitHub (`Vithor14/Steambirds-Alliance-Revive`) and `Push to GitHub.ps1` (only `main`)
- [x] Server split by topic; big files in `partial`
- [x] Identifiers, comments, logs, READMEs, docs, update notes and maps in English; the one Portuguese text is the launcher translation (`pt-BR.json`); map fields in English (format `steambirds-map`); the ids and notes inside the shipped maps in English too (29/11, `nexus.json` finished on 30/11); no compatibility layer for the Portuguese names
- [x] Installation `README.md` and `CONTRIBUTING.md`
- [x] Server published as an executable (`Build launcher.ps1`) and launcher release (`Build launcher release.ps1`): the zip carries `recomplauncher.json` and the host settings, maps, rooms, AI files and loot tables in `server\defaults\` (`docs/adding-content-to-the-release.md`); the flow on a PC without the project still needs to be tested
- [x] Update notes of each version in `docs\`: English and Portuguese for 0.5.0 to 0.9.0, English only from 0.10.0
- [x] Discord community: invite in `README.md`, in `CONTRIBUTING.md` and in the launcher
- [x] Game files outside GitHub: `SteambirdsGameFiles.exe` takes the `configBinary`, the plugin `.txt` files and the editor pictures from each player's copy of the game
- [x] The first run explains itself: the export runs on the map test server (terrain catalog map, test pilot, accounts untouched), and the game's chat says it will be slow, shows the progress and closes the game (14/12)

## 15. Base launcher — Client tab (intermediate goal)

- [x] Launcher with the tabs Client, Server, Map editor, Room editor, Enemy AI, Formation and Settings (`Launcher\`, WinForms .NET 8); the launcher starts the server and opens the game
- [x] Settings tab: light and dark theme, game folder, This PC (report and search port), shortcuts to folders and every host settings file
- [x] Welcome page (nothing loaded): whether this launcher is current, the notes of the latest release (and a newer patch, when one exists), PLAY / CREATE cards that open those tabs, and Discord and Ko-fi; the header buttons do the same; Settings can open PLAY at start; tabs by key; editor links only after CREATE
- [x] Languages: English by default, `pt-BR.json` and, from 0.20.0, the game's other languages (`es.json`, `fr.json`, `zh-CN.json`; AI translation, no native review yet); `_template.json` and `.missing.json` for the community
- [x] Player name (default = Steam account)
- [x] Quieter plugin options (fixes, logs, chat filter, storage window) on the Client tab; saved in the plugin's BepInEx config
- [x] Server list on the local network (UDP broadcast 6444) and on VPNs (Radmin, Hamachi, ZeroTier), Connect by IP, and the community server in every launcher (typed and featured servers checked over HTTP)
- [x] Client > Servers and game: one page with the server list (state dot per row), Pilot, Game and Quieter plugin cards above PLAY; PLAY installs or updates an older plugin by itself (checked in the launcher window 07/12)
- [x] PLAY already pointing at the chosen server (this PC with `-connecttolocal`, another PC without)
- [x] New launcher look (header, grouped tabs, themes)
- [x] Discord Rich Presence (plane, rank and place; on the host, the server). The application id is `LauncherInfo.DiscordApplicationId`
- [x] GIFs page: the GIFs this PC's game saved (deaths and Capture GIF key, any server): play, save a copy, open the folder, delete to the Recycle Bin (checked in the launcher window with sample clips)
- [x] Help of the Client tab (0.20.0): F1 with a tutorial and a topic per part, pictures of the tab and **Show me**, the **?** notes rewritten, in English and Portuguese; checked in the launcher window

## 16. Launcher — Server tab

- [x] Host from the launcher: start, stop, restart, colored console with a filter, log per session and `server-report.txt`
- [x] Accounts saved on the host's PC; view, edit and delete accounts (pilot, planes, currencies, portrait); tested on 22/11
- [x] Network and multiplayer: addresses for the other players, Windows Firewall rule and `network.json`
- [x] Router port test and public IP: UPnP asks the router, every port is tried through the public IP, no outside service (0.20.0; a router without NAT loopback stays "not confirmed")
- [x] World map with the position of each player; tested on 22/11
- [x] Settings: Progression, Items and loot, Enemies and difficulty (each key becomes a field, the comment becomes the explanation)
- [x] Initial state of new accounts (rank, unlocks, currencies, ingredients, storage)
- [x] Store tab (price mode, discount, stock, limit, shelves) and money on the accounts
- [x] Store > Sales tab: the Sales shelf off, drawn at random every day from the date (the default) or set by the host with dates; a picker with category pills and picture tiles; one compact bulk bar in Prices and products (0.20.0)
- [x] Server > Crafting page: turn Workshop recipes on or off and set what each one makes (`crafting.json`, comments kept; 0.20.0)
- [x] Server > Progression, Social and Maps and dungeons pages for the 0.20.0 rules: the death rule, the squads, the repeating schedule, the chain portal and the Nexus quest arrow (settings hide when another one makes them moot)
- [x] Portrait per account (Portrait column and "Reroll portrait")
- [x] Console by level, command bar ("Run for"), the list of commands with their arguments, and chat monitor per map
- [x] Maps and dungeons: file of the Nexus, the tutorial and each dungeon, map preview, when each dungeon opens
- [x] Social page (friends, flocks, trading, stalls, teleport): lists the flocks and members and edits `social.json`
- [x] Redeem codes page (make and edit the host's codes, uses and state) and Abuse reports page (read the reports, filter, copy)
- [x] Deaths page: the deaths of every player with their GIF (the copies of players on other PCs and the host's own game's, read in place; delete to the Recycle Bin; checked in the launcher window with sample clips)
- [x] Discord feed of the deaths (Deaths > Discord tab): every death posted to the host's own webhook with its GIF, or as text only when there is none, optionally with the items it cost; guide to make the webhook, test message, sentence template, discord.json kept out of releases and backups (docs/discord-deaths.md; posted to a real channel 07/12; the host's own deaths were text only until plugin 1.31.1, not tried yet)
- [x] Reset to defaults on every Server page that keeps settings (the project's `Server\*.json` embedded; the old file kept in `server\_backup`; 0.14.1, checked in the launcher window)
- [x] Server > Quests page and Server > Store > Currency packages (the "Buy currency" window, a reconstruction that gives the currency and charges nothing real, on by default; 0.20.0)
- [x] Server > Open world: Home leash, Freeze and spawn rules (their distances drawn as circles on the world map), Difficulty, Hints and events; Maps and dungeons: Difficulty, Joining and Freeze at (0.20.0)
- [x] Settings pages: a number box holding the game's own value shows a caption beside it (0.20.0)
- [x] Help of the Server tab (0.20.0): F1 with a tutorial and a topic per page, pictures of the tab, diagrams, and a **?** for every setting with its default, when it applies and the plugin it needs; checked in the launcher window

## 17. Standalone launcher (final goal)

- [x] Open the Steam console with the `download_depot` ready and detect when the download ends
- [x] Client tab explains the Quieter plugin (what it fixes and what is lost without it)
- [x] Run the game (PLAY); tested on two PCs on 22/11
- [x] The launcher updates itself from the latest GitHub release (Settings > General; one question at startup). Programs are replaced; accounts, maps, rooms, AI, loot and host settings stay. Off when `RECOMPLAUNCHER=1`, inside the project folder, or on a build that is not the published exe (`docs\recomplauncher.md`)
- [x] Detect Steam and the login (folder from the registry, logged-in account); Steam closed does not block Play, the game asks for a username and password (plugin 1.27.0)
- [x] Setup window on the first run: download the game or pick its folder, then prepare its files, in one window with three steps (0.17.0; the download and the real export were not run again through the new window)
- [x] Place the files the game needs to log in through Steam (`steam_appid.txt`, plugin in `BepInEx`; BepInEx comes from `SteambirdsGameFiles.exe`)
- [x] Updating delivers the release's maps, AI, formations, rooms and loot tables, removals included, with copies of what differed (0.17.0; run on a scratch 0.16.0 install, not on a published release)
- [x] RecompLauncher (`docs\recomplauncher.md`): `recomplauncher.json`, Play opening the launcher and its setup window, settings kept on update, one data folder (`--data` / `RECOMPLAUNCHER_DATA`), `--game <folder>` and controller navigation. Not tried in RecompLauncher yet; the controller was tested with scripted input, not a real pad. Linux and macOS are out of scope: the launcher and the depot are Windows only
- [x] RecompLauncher catalog entry: the project is listed at https://recomplauncher.com/game/steambirds-alliance-revive (`docs\recomplauncher.md`)

## 18. Editors: maps, AI and formations

Docs: `docs/map-format.md`, `docs/enemy-ai.md`, `Launcher\Editor\README.md`.

- [x] Map format in a file (JSON, `docs/map-format.md`); the server rereads it when it changes, validates it and keeps the last good version
- [x] Visual editor with the game's assets (Map editor tab): floor, walls, points, gates, rooms with enemies, unit types, signs...
- [x] Editor pictures taken from the game itself (`SteambirdsGameFiles.exe` with the plugin in export mode)
- [x] Effect picker with a picture of each visual effect (0.10.0, plugin 1.24.0): the AI state's effect and shield look, the Formation shield link and the map editor's unit type; checked in the launcher window
- [x] Ground asset picker with big pictures, areas and kinds (0.10.0): decoration, single floor pieces and the floor pieces of the map; checked in the launcher window
- [x] Unit picker with pictures, in-game names and a size from big tiles down to a list (0.10.0): map editor, Formation, open world enemies and the Enemy AI tab; checked in the launcher window
- [x] Export to the server: saving checks the map; with errors it writes a draft (`"draft": true`)
- [x] Author, how it was made and description of maps, rooms, AI and formations, asked on the first save and required in every AI, behavior and formation file (editors and release script)
- [x] The 17 dungeons open in the editor (the `.json` is the source); the host chooses the file of each dungeon, and the community can swap versions
- [x] Map editor: Shielded gate tool (a gate of invulnerable boxes, the unit type made by itself) and Storage carrier tool; checked in the editor window
- [x] Map editor: several enemies selected at once, their room picked from a list, *Auto rooms* by position and enemies of no room (`freeEnemies`, server included); checked with a scripted run of the editor, not played
- [x] Map and room editors: Destroyable box and Shielded box tools (one box of the dungeon's wall per click); checked in the editor window, not played (the shield was not seen in game)
- [x] Map editor: invisible collision rectangles can be created, moved, resized and edited in Points; not tested in the game
- [x] Map editor: Selection tab for the enemies selected on the map, there only while some are (0.17.0); checked in the editor window with a script, not played
- [x] World floor of a map (`floor.worldTile`, 0.10.0): the server still reads it; the editor sets a ground by picking a terrain now
- [x] Map editor: Appearance rebuilt (0.13.0): terrain table with filters, a terrain applies at once (Ctrl+Z), floor piece frequencies (`floor.pieceWeights`); checked in the launcher window, not played
- [x] Map editor: View > Floor and wall look (0.13.0): fog tint on the floor, wall contrast, shadow, outline and light edge; checked in the launcher window
- [x] Map editor: rotation of decorations and buildings; enemies and encounters per map (`types`, `encounters`)
- [x] Map editor: Script tab (0.13.0): rules (conditions and actions picked from lists of what the map has), spawns, stages, speakers, the completion rule and the `/step` jumps; renaming a rule, group, id, gate, point, area, line, room or unit type changes the script too; Check script; room mode edits a room's script; checked in the editor window
- [x] Map Maker maps (`map_maker_floors`, `_decor`, `_enemies`, `_effects`, `_terrain`): catalogs of pieces, decorations, enemies, effects and terrains
- [x] Play test button (`SteambirdsServer.exe --test-map`): Test loadout picks the plane and, per slot, any item the plane can wear; God mode or 1–5x speed; god items and a level for each plane upgrade (with the percent that level adds), at the cap unless the loadout says otherwise
- [x] AI editor (Enemy AI tab): states, transitions, behaviors, a simulator with the server's code and weapons from the `configBinary`; title = file name, rename with F2; **Set as the default AI for this unit** writes the map, biome or `enemies.json` default and marks the specific AI for the unit
- [x] Enemy AI: Whole AI page (0.14.0, first the Life and death tab): first shot delay, lifetime, room clear, units left where the unit dies, guns fired on death and a state instead of dying (0.18.0), in the AI file; checked in the launcher window, not played
- [x] Formation editor (Formation tab): members (also summoned ones), links, points, open the AI of the leader and of the members
- [x] Formation states (0.16.0): States tab, ring held to the leader, link rule that changes the state; the Disinfector is made with them; checked in the simulator and the launcher window, not played
- [x] Formation: ring pieces that move out, the leader's AI state as a trigger and delayed deaths (0.16.0); the Ghost Ship's two rings of Skulls are made with them; checked in the simulator and the launcher window, not played
- [x] Enemy AI simulator: shots drawn with the game's bullet sprites, element particles, muzzle flash and hit sparks (0.16.0, export with plugin 1.36.0), leaving from the gun mounts; checked in the launcher window, not compared with a fight
- [x] Enemy AI simulator: visual effect, shield look and engine trail drawn at the size they have in the game (0.17.3); checked in the launcher window
- [x] Enemy AI and Formation tabs redesigned (0.14.0, revised 0.17.0): context bar, folding panels, state cards, one simulator for both (the Formation tab runs the real AIs), states graph, problems panel, layout remembered; checked in the launcher window
- [x] Enemy AI and Formation: new generic options (0.14.1): arc move, hold facing, sway, unit swap (`becomes`, also at birth), `turned` and `summonerInState` conditions, formation `killBehind`; the Rhino, Bomb Kitten, Catipede and Pufferfish are made with them (`docs\enemy-ai.md`); checked in the simulator and the launcher window, not played in the game
- [x] Enemy AI: a summon line can keep its timer when the state is left and entered again (0.15.0, `keepTimer`); off still summons at once on every entry
- [x] Enemy AI: straight course that ignores room, walls and neighbours, **Outside its room**, **Leaves the game** and keeping pace with the drill (0.17.1); checked in a harness on the server code and in the simulator, not played
- [x] Enemy AI: **Route is finished** (`routeDone`, 0.17.3), true once a route flown once has stopped on its last point; the Buried Guardian's stop uses it; checked in the editor lists, not played
- [x] Enemy AI: a state can make the guns take turns, one at a time (0.16.0, `fire.oneAtATime`); checked in a headless simulator run and in the launcher window, not played
- [x] Enemy AI: a state can send its summons away and heal, an AI can come without its group, and summons can die at random times after their leader (0.16.0, `despawnSummons`, `heal`, `comesAlone`, `killSummonsAfterMax`); the Slave Driver and its workers; checked in the simulator and the launcher window, not played
- [x] Help of the editors (0.20.0): a tutorial with diagrams, pictures of the editor, **Show me** and **Load the example** for each of the five, a first-time line, in English and Portuguese; checked in the launcher window
- [x] Enemy AI: thrown units (0.16.0): the `toss` move and a landing point on the summon line; the Robo Bomber and its Brother Bombers are made with them; checked in the simulator and the launcher window, not played
- [x] Enemy AI: a follower can leave its formation place (0.16.0, `leavePlace`); the Setter Master and its Irish Setters are made with it; checked in a headless simulator run and in the launcher window, not played
- [x] Enemy AI and Formation: formation signals (`signaled`) and gun sweep (`fire.sweep`), 0.16.0; the Time Ghost and its clock are made with them (`docs\enemy-ai.md`); checked in a headless simulator run and in the launcher window, not played
- [x] Enemy AI: dash on a locked heading and `hitInState` (0.15.0); the Great Pooper wanders and drops Waste Bombs when hit (`minelayer_ai`, `minelayergrenade_ai`); guide `docs/writing-enemy-ai.md`
- [x] Enemy AI engine additions of 0.18.0 (new conditions, spin, blasts without death guns, speeches by other units, delayed summons, fan gaps, path legs: `docs/enemy-ai.md`); Kai's fight is made with them, checked in a headless simulator and in the launcher window, and played in the game
- [x] Enemy AI: a state can play an engine plume while it lasts (0.15.0, `trail`: `darkSmoke` or `darkSmokeSlow`; the Rhino's dash); needs plugin 1.35.0; checked in the launcher window, not played
- [x] Enemy AI checklist of every unit by biome and dungeon (`docs/enemy-ai-checklist.md`, written by `tools\make_ai_checklist.py`): which units have an AI, which are formation pieces
- [x] Map, world and AI editor talk to each other: changing the AI or the formation in one changes it in the other; the unit list is the same in the three
- [x] Settings > Units (`server\unit-origins.json`): where each unit comes from, leftover categories, *Default AI*, a per-unit AI, and the lists every unit picker reads (`docs/enemy-ai.md`); checked in the real window
- [x] Settings > Units views: units and AI files with who made each, filters, column sorting, default AI shown and picked per unit; checked in the real window
- [x] Room editor of procedural dungeons (the Room editor tab: sheet of rooms, New room, Copy from a map, Dungeon settings of the creator, Check, Preview, New dungeon; a room is edited in the Map editor tab, in room mode: floor, walls, doors, enemies, decoration, unit overrides, neighbors of a door, Play test of one room). The script of a room is edited in the Script tab (room mode), same as the map's
- [x] Drop a `.json` on the launcher window (0.15.0): a map or a room opens in the Map editor, a formation in Formation, an AI, behavior or package in Enemy AI; Save writes it into the server folder; broken JSON or any other JSON shows an error
- [x] Help window with a search box in every editor (0.15.0): F1 in the Map editor, Room editor, Enemy AI, Formation and Settings > Units; every word must match, F3 moves through the matches
- [x] Map editor lists (0.15.1): drag a list taller, Move up / Move down and Sort by name on every list (not where the order counts), Export fields to the clipboard and Import fields from another map (Add or Replace, one undo step); checked in the launcher window
- [x] Map editor: grids, guides and snapping (0.19.0): grid layers that can stop at the walls, rulers with guide lines, wall guides, snap to guides, objects and walls, Measure, presets; checked in the launcher window
- [x] Enemy AI: summons of one unit only vanish (`despawnSummonsUnit`) and a unit held near home (`homeLimit`) (0.20.0); checked in the simulator and the real window
- [x] Enemy AI: a locked orbit spread over an arc (`arc`, a C) and following a center that moves (0.20.0); checked in the simulator and the real window
- [x] Enemy AI: a locked orbit that closes at a pace and turns faster as it closes (`closeRate`, `revolveTo`), `summonerWithin` and `summonInState` (0.20.0); checked in the simulator and the real window
- [x] Enemy AI: a path that arrives in a set time (`arriveSeconds`) and a locked orbit fixed on the map (`absolute`, `around` `summonerSummoner`) (0.20.0); checked in the simulator and the real window
- [x] Enemy AI: the original combat vocabulary (0.20.0): damage taken per state and crowd resistance, adjust and set health, damage and arc conditions, random ways out, fire now, sound, buffs, think time, move limits
- [x] Enemy AI: world awareness (0.20.0): markers, variables, words between units (a map script hears the ones told to the entrances and exits), units and family near, players with a buff near, packs of states, the original `goinghome` states
- [x] Enemy AI: the look of a state (0.20.0): bullet speed and reach, and size, opacity and tint painted by plugin 1.44.0 (not played); radar name and turret aim already work in the stock game
- [x] Enemy AI editor: unit info strip with the game's own rules for the unit; the Unit types page shows and overrides spawn protection and summon limit (0.20.0)
- [x] Settings > Units: crowd resistance per unit (roles, the game's ladder or a formula of the pilots near, a chart) with filters by role (0.20.0; `docs/enemies.md`)
- [x] Map editor Hints tab and Server > Open world > Hints and events: the events, flags and conditions of the game's own client (`clientInfo`, 0.20.0; `docs/map-format.md`)
- [x] Unit type fields with an editor: passes through walls, boss minion, aim lead, preferred distance, aggro radius, status paint, the wreck of a death and the game's rules per unit (regeneration, seen by the AI, never freezes, counts as a kill, immunities), in the Unit types page and the Enemy types list (0.20.0; `docs/enemies.md`)
- [x] Weapon list: a card per mount (color, element, what its bullets do), pick all, none, inverse or one element, a wide view of the editor, and the effects a unit's shots carry in the Enemy AI strip (0.20.0)
- [x] Enemy AI tab: Undo and Redo (Ctrl+Z, Ctrl+Y) per file, also for a behavior file changed from a state; one step for a burst of changes (0.20.0)
- [x] Map editor: the Next dungeon section (next map, carrier point, condition) is read by the server (0.20.0)

The global open-world map in the editor was **dropped on 24/11**; the open world is edited in the launcher's Open world page.

---

## Suggested order for the MVP

0. (Done) Launcher and server building and running together, per-player accounts, server search, VPN and Connect by IP.
1. (Done) Multiplayer of the Nexus and the dungeons, and the open world with spawns per region, carriers and the Open world page.
2. (Done) Stores, social, variants, keys, XP boost, retiring a plane, class abilities, turrets, Mission Transport, the editors and the weapons. A playtest that was never asked for does not keep an item open.
3. Special dungeon scripts that the engine does not run yet: the Vaults key, Bast altar curses, the thief ambush, conveyors, nurse rails and heat vents. The Dig drill and `nextDungeon` are done.
4. What a player hits in a normal run: enemies that go around a wall (they stop at walls and slide along them, there is no pathfinding). The active quest, the guide arrow and the carrier follow-up `12002`/`12003` are done; `12007` answers from the missions and the carrier schedule; the open-world hunt missions are not in the mission list.
5. (Mostly done) Event bosses and scheduled events. Still missing: the quest set pieces.
6. Brains for the Appendix C bosses that still have none, then the rest of sections 9 to 12. (The map editor's Script tab is done, so the scripts of step 3 are not written by hand only.)

## Appendix A — Classes (15)

All tested in the game on 22/11 (creation, spawn and starting items): walker, assault, medic, rapier, tank, olfaithful, duster, support, paladin, wizard, engineer, pirate, siegetank, daggerknight, vampire.
Pre-release in the game data: bigbird and angler. The client drops them at load; plugin 1.32.0 loads them, hidden until the host gives their unlock item (`docs/progression.md`). Not flown yet.

## Appendix B — Terrains of the `mapinfo`

- Served: Nexus (Rebel City), the four Training Grounds terrains, Dungeon_tut_03 and Dungeon_tut_05, Basic (open world), and the recreated dungeon terrains (Dungeon3Brothers, DungeonFinalBoss, DungeonFinalBoss2 and the other `dungeon_*.json` maps), and DungeonOrbitroid (The Urchin's Sea, Yebin's arena).

## Appendix C — Bosses of `units_config.txt` (44)

A boss with a file in `Server\ai\brains` already has a hand-made AI and counts as done: the dungeon bosses, the world set pieces and, in `brains\world`, the world bosses (reconstructions from the names of their gun groups, not the original). `*DEATH` units are wrecks, not a second brain. The ids below have no brain of their own and still run a generic one:

bosstrain01 (a formation), orbitroid, orbitroid_lasergrid and orbitroid_minion (the Urchin's arena, `maps\dungeon_orbitroid_by_yebin.json`: the Urchin runs `generic_chase`).
