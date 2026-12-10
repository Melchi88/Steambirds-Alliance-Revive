# Steambirds Alliance Revive — Checklist

**Status on 08/12/2026** — launcher **0.14.0** (released 08/12/2026), **0.15.0 in progress** (`docs\update-notes-0.15.0.md`), Steambirds Quieter plugin **1.34.0** (released with 0.14.0), client **201219.1413** (`download_depot 386010 386011 58813776496064724`). The 0.10.1 log shipped inside 0.11.0 and is not a separate release. The four projects (`Server`, `Launcher`, `QuieterPlugin`, `GameFiles`) build. This file only holds the **state** of each item; the how and why are in the notes of `docs\` (table in `CLAUDE.md`) and in the update notes of each version.

**Legend:** `- [x]` done (built; a playtest nobody asked for does not keep it open) · `- [ ] 🟡` partial (it is in the code, but a named piece is still missing or the answer is empty) · `- [ ]` missing.

**Tested in the game up to 23/11** (3 PCs, no exception on the server or in the game): login and per-player accounts, hangar and the 15 classes, XP, the walker tutorial from start to finish, the Nexus, multiplayer in the Nexus, in 6 dungeons and in the open world, permadeath, loot, inventory, paints, friends, the default flock and proximity chat. After that date, only what each update note marks as played counts.

**04/12/2026:** anything whose only open note was "needs to be played" or "not tested" is done. What is still open is a piece the code does not do.

**Protocol:** the client knows 232 network messages (`MessageCatalog.cs`); about 150 already appear on the server, some only in the log or answered empty. The numbers between backticks are the message IDs.

## Summary

| # | Area | Done | Partial | Missing |
|---|---|---|---|---|
| 1 | Base: connection, login and account | 14 | 0 | 0 |
| 2 | Plane, classes and hangar | 13 | 1 | 0 |
| 3 | Pilot, permadeath and progression | 13 | 0 | 1 |
| 4 | Combat and enemies | 15 | 1 | 0 |
| 5 | Items, inventory and loot | 17 | 0 | 0 |
| 6 | Rebel City (Nexus) and buildings | 10 | 0 | 2 |
| 7 | Open world (islands) | 14 | 1 | 1 |
| 8 | Dungeons and tutorials | 23 | 2 | 2 |
| 9 | Quests, missions and conversations | 9 | 2 | 1 |
| 10 | Social: chat, friends, flocks and trade | 9 | 0 | 0 |
| 11 | Combat Sim | 5 | 0 | 0 |
| 12 | Server switching | 5 | 0 | 0 |
| 13 | Audio, interface and extras | 5 | 2 | 0 |
| 14 | Code and repository | 8 | 0 | 0 |
| 15 | Base launcher — Client tab (intermediate goal) | 12 | 0 | 0 |
| 16 | Launcher — Server tab | 15 | 0 | 0 |
| 17 | Standalone launcher (final goal) | 9 | 0 | 0 |
| 18 | Editors: maps, AI and formations | 25 | 0 | 0 |
| | **Total** | **221** | **9** | **7** |

Notes and appendices are outside the count.

## Notes: what comes from the client and what was recreated

The client brings the **data** (the server reads the 1953 files of the `configBinary` directly); the **rules** lived on the original server and were recreated.

- **From the client:** units, weapons (patterns and sync between weapons since 0.9.0), clouds, maneuvers, classes, items, skills, XP tables, `pilotScore`, buffs, texts, conversations, stores (`store`) and the world algorithm (`WorldLayout`).
- **Empty in every build (recreated):** enemy AI, the room layout of the dungeons, the Rebel City and tutorial maps, XP per kill (from `xpTiers`), named loot tables, `death`, career rewards and the shelves and purchase of the stores.
- **Only existed on the server (recreated):** open world (spawns, respawn, carriers), the dungeon script, authoritative loot and inventory, flocks and friends, shared dungeons, `PlayerRelay` (multiplayer) and the economy (no microtransactions: gold and iron of the account, `stores.json`).
- **Still missing:** the special dungeon scripts, `nextDungeon`, the bosses in Appendix C that have no brain of their own, the quest set pieces, the superior salvage of the scheduled events, the squads' power levels and the quest guide of the open-world missions.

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
- [x] Every player joins as admin (avoids the disconnect after 120 s idle); who uses the chat commands is chosen in `network.json` (`chatCommands`)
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
- [x] Permanent plane upgrades (`_accumulatedItems` and `Permanents_`, kept per plane and sent with the inventory)
- [ ] 🟡 Pre-release classes Big Bird and Angler (plugin 1.32.0, host gives `playerclass_bigbird` / `playerclass_angler`): Angler's anchor does nothing (a stub in the game data)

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
- [ ] Death rule of build 201219 (no permadeath: items worn, `deathUpgradeReduction` 0.5); `"permadeath": true` is the launch rule (`docs/progression.md`)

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

## 5. Items, inventory and loot

Code in `Server\Items`, doc in `docs/items-and-loot.md`.

- [x] Cargo (12 slots, shared between the planes) and storage (16 slots)
- [x] Catalog of all the items (`catalog\item_catalog.md` and `.json`, rewritten at every start)
- [x] Loot when killing enemies: loot bags, `ClientInvAdd`, `ServerReportItemPickup`; in the tutorial, the dungeons and the world
- [x] Loot tables in files (`loot_tables\`: `normal`, `boss`, dungeons, tutorial), with reconstructed values
- [x] Drops of 40 bosses and minibosses with the meowzaDB rates (`loot_tables\meowzadb\`, `tools\import_meowzadb_drops.ps1`)
- [x] Per-player loot with several players; moving items between the plane and the storage; recycling (`mulching`, `newscrap`); tested on 23/11
- [x] Pickup notices (`22110`, `22111`, `14528`)
- [x] Move, equip, room-shared drop, trash and favorite items (`17407`, `60901`...); plugin 1.25.0 restores the client's world drop (right-click, drag, cargo drop buttons)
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
- [ ] Maybe: a helipad with an "H" on the elevated building near the Store

## 7. Open world (islands)

Code in `Server\World`, doc in `docs/open-world.md`.

- [x] World server (terrain `Basic`, port 1114): welcome, floor, spawn, players in the same world; tested on 22 and 23/11
- [x] Map generated by seed (`WorldGenerator`): rings by elevation, beach in the center to highmountains at the edge (`layout` `rings`, default); sub-region name on the screen
- [x] Enemy spawns per region: groups (leader and followers) or solitary, only near the players, asleep until someone gets close, respawn
- [x] Dungeon carriers in the world (`dungeons.json`: `maxAtOnce`, `everySeconds`, `lifetimeSeconds`)
- [x] Server > Open world page of the launcher: map per zone with players and carriers; tested on 22/11
- [x] The Open world map draws what the settings do (safe zone, spawn sites per biome, reach at the mouse, world edge, carrier distance; 0.15.0, checked in the launcher window)
- [x] Enemies of each biome editable (Server > Open world > Enemies of each biome: exact groups, AI, formation and minimum alive per enemy; `world-enemies.json`)
- [x] Biome boss and carrier requested from the launcher's map (right click)
- [x] Boss arenas: each world boss's own hidden region of the game stamped in its zone, the boss spawns there (`WorldArenas`, `bossArenas`); size, spot and walls rebuilt
- [x] View radius of the enemies (`enemies.viewRadius`)
- [x] Other players as green radar markers at any distance (plugin 1.28.0, `docs/open-world.md`); in every map, dungeons too, through the squads the server sends (`Server\Social\Squads.cs`) and the plugin's `PlayerRadarAnyDistance` (1.31.0)
- [x] Safe zone at spawn (`spawn.safeZoneRadius`) and teleport (`12006`, heard when the client finishes one)
- [x] Event bosses and popup set pieces (EventBossesConfig, PopupSetpieceConfig): Kraken, Race Boss, White Spider, Kaiju, Raijin, Lightning Boss and Treasure Ship appear on a chance, announced in the chat, seen at any distance and shown by the quest pointer, Kai, Jinn and Rei on an arena painted under them (`world.json` `eventBosses`; the game's `island` config is empty, so the list is rebuilt); the minor set-piece bosses are the kept biome bosses
- [ ] Quest set pieces (QuestSetpieceConfig: the `SP_5XHMT_*` units of the thief, ice, fire and arena entrances)
- [x] Island quest: shown again (plugin 1.29.0), guards of Meowza counted (tier 7+ kept bosses), quest pointer to the nearest guard, trip to Meowza, and `54199` Completed sent when the Meowza fight is won (the client shows New and Failed by itself)
- [ ] 🟡 Scheduled events: start and end announced, `/events`, double XP in the zone or dungeon of the weekday; the game's own list (UGUIUpcomingEventsList) is built by the client from its config; "superior salvage" not done

## 8. Dungeons and tutorials

Docs: `docs/dungeon-server.md`, `docs/dungeons-190828.md`, `docs/dungeon-tuning.md`, `docs/tutorial.md`, `docs/map-script.md`.

- [x] Walker tutorial rebuilt from the Open Beta video (`maps\tutorial_walker.json`); played from start to finish on 23/11
- [x] Tutorial script in the map file (`script` section, engine in `Server\Scripting\`)
- [x] Completed dungeon marked on the account (`/reset_tutorial` undoes it)
- [x] End of the dungeon: Big Treasure as a DPS chest (`dpsChest`) and the loot of the chests; checked on 23/11
- [x] 17 dungeons of 190828 recreated in `maps\dungeon_*.json` (the room layout is in no build)
- [ ] 🟡 `nextDungeon` (Meowza → Three Brothers → Inner Sanctum) is not read. The dungeon server (port 1113) already wakes rooms, runs gates, waves, shield phases, checkpoints and the exit
- [x] Script (`script`) in the dungeons: the engine runs the same verbs as the tutorial (say, wake, gates, portal and the rest)
- [x] Iron Lair rebuilt like the original (donut arena, SN-Z on a route)
- [x] Fixes of the 22/11 test (4× smaller maps, `lockBossRooms`, `maxBulletsPerSecond`, chain reaction, Slicer and Bouncer named in the map)
- [x] Boss phase barks (`bark`) and dungeon loot (`loot_tables\dungeon_*.json` + meowzaDB)
- [x] Enemies without a weapon in the client (bombs, mines, jets): `generic_kamikaze` and `generic_mine`
- [x] Mission Transport (`12000`/`12001`): lists the open dungeons as missions
- [x] Nexus collision (`collisions` of the map) and the ClientMapInfo of the dungeon terrains
- [x] Storage carrier before the boss (prefab 21, `buildings` of a dungeon map; `docs/dungeon-server.md`): the dungeon server sends and removes it, the map editor places it
- [x] Entering a dungeon: carriers of the Nexus and the world, `key_*` keys, the Pain Idol's carrier and `/dungeon NAME`
- [ ] 🟡 Thief ambush (`ambush` of `dungeon_thief.json`): the server does not read it yet
- [x] Procedural dungeons (`procedural_dungeons\<folder>`, the switch, folder, seed and Reroll of Server > Maps and dungeons): generator, assembler, checkpoints by room, `/room 3b2`, preview with Play test, the host's file and the creator's file, scripts in rooms, fog of war, and a closed carrier when the folder cannot generate. The script of a room is edited in the Script tab of the room mode (section 18)
- [x] Procedural dungeon settings in two files: `_dungeonassets.json` (creator: look, unit types, limits) and `_dungeonhost.json` (host: AI and formation of the units, gates, shape of the dungeon), merged by `DungeonFiles`; per-room changes to a unit type (`typeOverrides`) except the host's fields; checked on 100 layouts, not played
- [x] Server only uses a procedural dungeon and the Room editor tab makes it: the table (Map file / Rooms folder in one cell, Seed and Reroll only on procedural rows), the Procedural tab of the Server page (the host's file), and the Room editor tab (Rooms, Dungeon, Check, Preview, New dungeon); no window but the room editor of one room (checked in the real window)
- [x] Room mode of the Map editor: a room of a procedural dungeon opens in the Map editor tab (Room and Encounters tabs, Door tool, unit types of the dungeon with only the room's fields open, Check room, Save in the dungeon's folder, Play test, neighbors of a door); the 20 pilot rooms round-trip unchanged (checked in the real window and with a test of all the rooms)
- [x] Enemy view in the dungeons (`dungeons.json` `enemyView`): a player's game only knows the enemies of the room the plane is in, so the radar arrows do not give the way away
- [x] Armed invisible units: an invisible unit with no gun is not created. Barrel shooters (`bombbarrelboom`, `firebarrelboom`) fire only from the barrel's `onDeath`. The other named traps stay as placed (`docs/dungeons-190828.md`)
- [x] The Dig drill (`docs/the-dig.md`): straight route; turrets and magnet bombs hurt it; a drone heals it only after a pilot reaches that drone, and spends its own health; its death fails the run
- [ ] Special mechanics: Horus key and altar (The Vaults), altars with curses (Temple of Bast), ambush (Super Secret Base), conveyors (Venom Compound), nurse rails (Home for Special Children), heat vents
- [ ] Other tutorial terrains (`DungeonTutorial`, `DungeonTutorial2`, `DungeonTutorialWalker2`)
- [x] The Urchin's Sea (`DungeonOrbitroid`, Yebin's arena `maps\dungeon_orbitroid_by_yebin.json`): Pain Idol at the Mysterious Spiky Box after The Three Brothers (rebuilt) and a carrier in the Nexus
- [x] Dungeon modifiers (buffs `dungeonmod_*`, one per run from the loot difficulty; off by default for the Meowza fights, Three Brothers and the Urchin)

## 9. Quests, missions and conversations

- [x] Quest givers: the Pub (`tavern`) offers the game's quests; the Workshop (`crafter`) answers the crafting recipes (section 5)
- [x] Pub quests (`Server\Quests\`, `quests.json`, `docs/quests.md`): 112 hunts and collects and 14 world-boss quests, a fixed daily set per player
- [x] Boss and squad bounties and the daily reward (`docs/quests.md`)
- [x] Accept, check and hand in (`54188`–`54199`) for the Workshop recipes, the Pub quests, the bounties and the daily reward
- [x] Active quest (`54190`, `54091`): `54090` carries the Pub quests, part-paid recipes and the history (`Quests\PlayerQuests.cs`). The choice is saved per account (`quests.activeQuestId`), carried in the welcome and cleared with `54091` when the quest is handed in, dropped or run out; the open world's pointer follows it (`Quests\ActiveQuests.cs`). The client itself only lets a mission quest or the island mission be active (`onlyMissionQuestsCanBeActive`)
- [x] Quest rewards (`54197`/`54198`) for the crafting recipes and the Pub quests
- [ ] 🟡 Quest dialogues and guide arrow (`7334`, `54088`, `12007`): the Sergeant's start and completion lines of a dungeon's mission (`Quests\QuestDialogues.cs`) and the pointer to the mission's boss in the dungeons the game turns it on for (`dungeons.json` `questPointer`). `12007` (where a goal can be done) still answers empty; the open-world hunt missions, which carry most of the other lines, are not in the mission list
- [x] Carrier missions: the list and the entry (section 8), `ClientMissionsChanged` `12002` when the list changes, the schedule (dungeons with a future `opensAt`) and `ClientMissionsPickFollowUpMission` `12003` when a run is done (`Dungeons\MissionUpdates.cs`). Only dungeon missions are listed
- [ ] 🟡 Mission squads (`13500`–`13504`): the open world and each dungeon instance are one squad, so the radar of a dungeon shows the teammates (the plugin already does it in the open world) (`Social\Squads.cs`). `ClientSquadSetPowerLevel` `13505` is not sent
- [x] Conversations (`27100`–`27103`): a request is answered by starting the conversation, `/conversation ID` starts any of the 62, and the reports go to the log (`Quests\Conversations.cs`). No flow of ours starts one by itself: the ones only the server started (`skydungeonfail`, `mission_already_completed`) belong to content we do not have
- [x] Batch barks (`ClientShowBatchSpeech` `7333`): a dungeon map bark written `"keyA|keyB"` is said as one batch (`Quests\BatchSpeech.cs`)
- [ ] Missions on a repeating schedule (after March 2020 the Meowza fight came once an hour); `opensAt` is one date (`docs/quests.md`)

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

## 11. Combat Sim

- [x] Combat Sim server (role CombatSim): modes, variants, places and builds
- [x] Join and start (`602`/`603`)
- [x] Immediate rewards, per period and "slots" (`601`, `606`–`609`)
- [x] Leaderboard (`604`/`605`, `/leaderboards/*`)
- [x] Flock Combat Sim notice (`11736`)

## 12. Server switching

- [x] Nexus ↔ tutorial carrying the same plane, with XP and level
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
- [ ] 🟡 GIF recorder: the plugin (1.31.0, `GifRecorder`) switches on the client's own recorder (last 7 s, Capture GIF key, clip of a bug or abuse report) and keeps a `.json` of details next to each GIF; seen recording in the game, the key and the report clip not tried
- [ ] 🟡 Death clips: every death is a GIF on the player's PC, made by the plugin since 1.31.1 (the game's own clip was lost in the dungeon -> Nexus switch); a copy goes to a server on another PC (`death-clips\`, `death-clips.json`); a real remote death in Rebel City arrived (07/12), 1.31.1 not tried in the game yet

## 14. Code and repository

- [x] Repository on GitHub (`Vithor14/Steambirds-Alliance-Revive`) and `Push to GitHub.ps1` (only `main`)
- [x] Server split by topic; big files in `partial`
- [x] Identifiers, comments, logs, READMEs, docs, update notes and maps in English; the one Portuguese text is the launcher translation (`pt-BR.json`); map fields in English (format `steambirds-map`); the ids and notes inside the shipped maps in English too (29/11, `nexus.json` finished on 30/11); no compatibility layer for the Portuguese names
- [x] Installation `README.md` and `CONTRIBUTING.md`
- [x] Server published as an executable (`Build launcher.ps1`) and launcher release (`Build launcher release.ps1`); the flow on a PC without the project still needs to be tested. Since 29/11 the zip carries `recomplauncher.json` at the top; the host settings (29/11) and the maps, rooms, AI files and loot tables (03/12) are in `server\defaults\` (created in `server\` only when missing), so an update never replaces them; a new host settings file has to be added to `$hostSettingFiles` and a new data folder to `$releaseFolders`
- [x] Update notes of each version in `docs\`: English and Portuguese for 0.5.0 to 0.9.0, English only from 0.10.0
- [x] Discord community: invite in `README.md`, in `CONTRIBUTING.md` and in the launcher
- [x] Game files outside GitHub: `SteambirdsGameFiles.exe` takes the `configBinary`, the plugin `.txt` files and the editor pictures from each player's copy of the game

## 15. Base launcher — Client tab (intermediate goal)

- [x] Launcher with the tabs Client, Server, Map editor, Room editor, Enemy AI, Formation and Settings (`Launcher\`, WinForms .NET 8); the launcher starts the server and opens the game
- [x] Settings tab: light and dark theme, game folder, shortcuts to folders and files
- [x] Welcome page (nothing loaded): whether this launcher is current, the notes of the latest release (and a newer patch, when one exists), PLAY / CREATE cards that open those tabs, and Discord and Ko-fi; the header buttons do the same; Settings can open PLAY at start; tabs by key; editor links only after CREATE
- [x] Languages: English by default and `lang\pt-BR.json`; `_template.json` and `.missing.json` for the community
- [x] Player name (default = Steam account)
- [x] Quieter plugin options (fixes, logs, diagnostic exports) on the Client tab; saved in the plugin's BepInEx config
- [x] Server list on the local network (UDP broadcast 6444) and on VPNs (Radmin, Hamachi, ZeroTier), Connect by IP, and the community server in every launcher (typed and featured servers checked over HTTP)
- [x] Client > Servers and game: one page with the server list (state dot per row), Pilot, Game and Quieter plugin cards above PLAY; PLAY installs or updates an older plugin by itself (checked in the launcher window 07/12)
- [x] PLAY already pointing at the chosen server (this PC with `-connecttolocal`, another PC without)
- [x] New launcher look (header, grouped tabs, themes)
- [x] Discord Rich Presence (plane, rank and place; on the host, the server). The application id is `LauncherInfo.DiscordApplicationId`
- [x] GIFs page: the GIFs this PC's game saved (deaths and Capture GIF key, any server): play, save a copy, open the folder, delete to the Recycle Bin (checked in the launcher window with sample clips)

## 16. Launcher — Server tab

- [x] Host from the launcher: start, stop, restart, colored console with a filter, log per session and `server-report.txt`
- [x] Accounts saved on the host's PC; view, edit and delete accounts (pilot, planes, currencies, portrait); tested on 22/11
- [x] Network and multiplayer: addresses for the other players, Windows Firewall rule and `network.json`
- [x] World map with the position of each player; tested on 22/11
- [x] Settings: Progression, Items and loot, Enemies and difficulty (each key becomes a field, the comment becomes the explanation)
- [x] Initial state of new accounts (rank, unlocks, currencies, ingredients, storage)
- [x] Store tab (price mode, discount, stock, limit, shelves) and money on the accounts
- [x] Portrait per account (Portrait column and "Reroll portrait")
- [x] Console by level, command bar ("Run for") and chat monitor per map
- [x] Maps and dungeons: file of the Nexus, the tutorial and each dungeon, map preview, when each dungeon opens
- [x] Social page (friends, flocks, trading, stalls, teleport): lists the flocks and members and edits `social.json`
- [x] Redeem codes page (make and edit the host's codes, uses and state) and Abuse reports page (read the reports, filter, copy)
- [x] Deaths page: the deaths of every player with their GIF (the copies of players on other PCs and the host's own game's, read in place; delete to the Recycle Bin; checked in the launcher window with sample clips)
- [x] Discord feed of the deaths (Deaths > Discord tab): every death posted to the host's own webhook with its GIF, or as text only when there is none, optionally with the items it cost; guide to make the webhook, test message, sentence template, discord.json kept out of releases and backups (docs/discord-deaths.md; posted to a real channel 07/12; the host's own deaths were text only until plugin 1.31.1, not tried yet)
- [x] Reset to defaults on every Server page that keeps settings (the project's `Server\*.json` embedded; the old file kept in `server\_backup`; 0.15.0, checked in the launcher window)

## 17. Standalone launcher (final goal)

- [x] Open the Steam console with the `download_depot` ready and detect when the download ends
- [x] Client tab explains the Quieter plugin (what it fixes and what is lost without it)
- [x] Run the game (PLAY); tested on two PCs on 22/11
- [x] The launcher updates itself from the latest GitHub release (Settings > General; one question at startup). Programs are replaced; accounts, maps, rooms, AI, loot and host settings stay. Off when `RECOMPLAUNCHER=1`, inside the project folder, or on a build that is not the published exe (`docs\recomplauncher.md`)
- [x] Detect Steam and the login (folder from the registry, logged-in account); Steam closed does not block Play, the game asks for a username and password (plugin 1.27.0)
- [x] First-run window (download the game, choose the folder)
- [x] Place the files the game needs to log in through Steam (`steam_appid.txt`, plugin in `BepInEx`; BepInEx comes from `SteambirdsGameFiles.exe`)
- [x] RecompLauncher (`docs\recomplauncher.md`): `recomplauncher.json`, the setup step `SteambirdsGameFiles.exe --prepare`, Play with `gameFolder` already written, settings that are not replaced on update, one data folder (`--data` / `RECOMPLAUNCHER_DATA`, the manifest passes `{data}`), `--game <folder>` on the launcher and game controller navigation (0.13.0; the controller was tested with scripted input, not with a real pad yet). Linux and macOS are out of scope: the launcher and the depot are Windows only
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
- [x] The 17 dungeons open in the editor (the `.json` is the source); the host chooses the file of each dungeon, and the community can swap versions
- [x] Map editor: Shielded boxes tool (a gate of invulnerable boxes, the unit type made by itself) and Storage carrier tool; checked in the editor window
- [x] Map editor: invisible collision rectangles can be created, moved, resized and edited in Points; not tested in the game
- [x] World floor of a map (`floor.worldTile`, 0.10.0): the server still reads it; the editor sets a ground by picking a terrain now
- [x] Map editor: Appearance rebuilt (0.13.0): terrain table with filters, a terrain applies at once (Ctrl+Z), floor piece frequencies (`floor.pieceWeights`); checked in the launcher window, not played
- [x] Map editor: View > Floor and wall look (0.13.0): fog tint on the floor, wall contrast, shadow, outline and light edge; checked in the launcher window
- [x] Map editor: rotation of decorations and buildings; enemies and encounters per map (`types`, `encounters`)
- [x] Map editor: Script tab (0.13.0): rules (conditions and actions picked from lists of what the map has), spawns, stages, speakers, the completion rule and the `/step` jumps; renaming a rule, group, id, gate, point, area, line, room or unit type changes the script too; Check script; room mode edits a room's script; checked in the editor window
- [x] Map Maker maps (`map_maker_floors`, `_decor`, `_enemies`, `_effects`, `_terrain`): catalogs of pieces, decorations, enemies, effects and terrains
- [x] Play test button (`SteambirdsServer.exe --test-map`): Test loadout picks the plane and, per slot (main gun, alternate main gun, secondary attack, engine, armor), any item the plane can wear, with search, filters and sorting (checked in the window); God mode or 1–5x speed
- [x] AI editor (Enemy AI tab): states, transitions, behaviors, a simulator with the server's code and weapons from the `configBinary`; title = file name, rename with F2; **Set as the default AI for this unit** writes the map, biome or `enemies.json` default and marks the specific AI for the unit
- [x] Enemy AI: Whole AI page (0.14.0, first the Life and death tab): first shot delay, lifetime, room clear and units left where the unit dies, in the AI file; checked in the launcher window, not played
- [x] Formation editor (Formation tab): members (also summoned ones), links, points, open the AI of the leader and of the members
- [x] Enemy AI and Formation tabs redesigned (0.14.0): context bar, folding panels, sections, one simulator toolbar, problems panel, layout remembered, several summon lines per state; checked in the launcher window
- [x] Enemy AI and Formation: new generic options (0.15.0): arc move, hold facing, sway, unit swap (`becomes`, also at birth), `turned` and `summonerInState` conditions, formation `killBehind`; the Rhino, Bomb Kitten, Catipede and Pufferfish are made with them (`docs\enemy-ai.md`); checked in the simulator and the launcher window, not played in the game
- [x] Map, world and AI editor talk to each other: changing the AI or the formation in one changes it in the other; the unit list is the same in the three
- [x] Settings > Units (`server\unit-origins.json`): where each unit comes from; every unit picker lists what is assigned (Enemy AI, Formation, map editor, biome enemies, units of a procedural dungeon); *Fill from maps and world lists*; checked in the real window
- [x] Room editor of procedural dungeons (the Room editor tab: sheet of rooms, New room, Copy from a map, Dungeon settings of the creator, Check, Preview, New dungeon; a room is edited in the Map editor tab, in room mode: floor, walls, doors, enemies, decoration, unit overrides, neighbors of a door, Play test of one room). The script of a room is edited in the Script tab (room mode), same as the map's

The global open-world map in the editor was **dropped on 24/11**; the open world is edited in the launcher's Open world page.

---

## Suggested order for the MVP

0. (Done) Launcher and server building and running together, per-player accounts, server search, VPN and Connect by IP.
1. (Done) Multiplayer of the Nexus and the dungeons, and the open world with spawns per region, carriers and the Open world page.
2. (Done) Stores, social, variants, keys, XP boost, retiring a plane, class abilities, turrets, Mission Transport, the editors and the weapons. A playtest that was never asked for does not keep an item open.
3. Special dungeon scripts that the engine does not run yet: the Vaults key, Bast altar curses, the thief ambush, conveyors, nurse rails, heat vents, and `nextDungeon`. The Dig drill is done.
4. What a player hits in a normal run before a new mode: enemies that fly through walls (the active quest, the guide arrow and the carrier follow-up `12002`/`12003` are done; `12007` is the part of the guide still open).
5. (Mostly done) Event bosses and scheduled events. Still missing: the quest set pieces and the superior salvage of the weekday events.
6. Brains for the Appendix C bosses that still have none, then Combat Sim, then the rest of sections 9 to 12 (squad power levels). (The map editor's Script tab is done, so the scripts of step 3 are not written by hand only.)

## Appendix A — Classes (15)

All tested in the game on 22/11 (creation, spawn and starting items): walker, assault, medic, rapier, tank, olfaithful, duster, support, paladin, wizard, engineer, pirate, siegetank, daggerknight, vampire.
Pre-release in the game data: bigbird and angler. The client drops them at load; plugin 1.32.0 loads them, hidden until the host gives their unlock item (`docs/progression.md`). Not flown yet.

## Appendix B — Terrains of the `mapinfo`

- Served: Nexus (Rebel City), DungeonTutorialWalker (Training Grounds), Basic (open world), and the recreated dungeon terrains (Dungeon3Brothers, DungeonFinalBoss, DungeonFinalBoss2 and the other `dungeon_*.json` maps), and DungeonOrbitroid (The Urchin's Sea, Yebin's arena).
- No map: DungeonTutorial, DungeonTutorial2 and DungeonTutorialWalker2.

## Appendix C — Bosses of `units_config.txt` (44)

A boss with a file in `Server\ai\brains` already has a hand-made AI and counts as done (arenacube, avatar, berserker, bombboss, dragonsnake01, escortevilorb, iceboss, meowza, meowza2, octopus, smokeboss, sneezy, summonermaster, swarmboss, turbineking, ufo, plus the world set pieces Ambassador, Inquisitor, the train, Sergeant Pup and Five Star). Since 0.13.0 the world bosses clockboss, crawler, gargantua, hypnotist, jester, kaiju, kaiju3B, kraken, notra, pharaoh, phoenix5, raceboss, raijin, raijin3B, solarissun, spiderboss, sprinkles, tank, teslahq, thunderboss and thunderboss3B have one in `Server\ai\brains\world` too: a reconstruction from the names of their gun groups, not the original. `*DEATH` units are wrecks, not a second brain. The ids below have no brain of their own and still run a generic one:

bosstrain01 (a formation), orbitroid, orbitroid_lasergrid and orbitroid_minion (the Urchin's arena, `maps\dungeon_orbitroid_by_yebin.json`: the Urchin runs `generic_chase`).
