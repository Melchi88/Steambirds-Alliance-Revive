# Steambirds Alliance Revive — Checklist

**Status on 04/12/2026** — launcher **0.11.1** (released 04/12/2026), **0.12.0 in progress** (`docs\update-notes-0.12.0.md`), Steambirds Quieter plugin **1.28.0**, client **201219.1413** (`download_depot 386010 386011 58813776496064724`). The 0.10.1 log shipped inside 0.11.0 and is not a separate release. The four projects (`Server`, `Launcher`, `QuieterPlugin`, `GameFiles`) build. This file only holds the **state** of each item; the how and why are in the notes of `docs\` (table in `CLAUDE.md`) and in the update notes of each version.

**Legend:** `- [x]` done · `- [ ] 🟡` partial (it exists, but it still needs to be played, only writes to the log or answers empty) · `- [ ]` missing.

**Tested in the game up to 23/11** (3 PCs, no exception on the server or in the game): login and per-player accounts, hangar and the 15 classes, XP, the walker tutorial from start to finish, the Nexus, multiplayer in the Nexus, in 6 dungeons and in the open world, permadeath, loot, inventory, paints, friends, the default flock and proximity chat. After that date, only what each update note marks as played counts.

**Not played yet:** stores and slots, variants, whispers, flock chat, creating flocks, teleport and "Join Server", secure trade, dungeon keys, XP boost, retiring a plane, loadouts, class abilities, turrets, `enemies.viewRadius`, Mission Transport, Nexus collision, the enemy list per biome, the AI and formation editors with the changes from 0.8.0 on, and the weapon sync (0.9.0).

**Protocol:** the client knows 232 network messages (`MessageCatalog.cs`); about 150 already appear on the server, some only in the log or answered empty. The numbers between backticks are the message IDs.

## Summary

| # | Area | Done | Partial | Missing |
|---|---|---|---|---|
| 1 | Base: connection, login and account | 12 | 2 | 0 |
| 2 | Plane, classes and hangar | 8 | 5 | 0 |
| 3 | Pilot, permadeath and progression | 2 | 11 | 0 |
| 4 | Combat and enemies | 6 | 10 | 0 |
| 5 | Items, inventory and loot | 6 | 11 | 0 |
| 6 | Rebel City (Nexus) and buildings | 3 | 5 | 3 |
| 7 | Open world (islands) | 5 | 5 | 3 |
| 8 | Dungeons and tutorials | 7 | 16 | 3 |
| 9 | Quests, missions and conversations | 0 | 8 | 3 |
| 10 | Social: chat, friends, flocks and trade | 1 | 4 | 4 |
| 11 | Combat Sim | 0 | 0 | 5 |
| 12 | Server switching | 2 | 1 | 2 |
| 13 | Audio, interface and extras | 4 | 1 | 0 |
| 14 | Code and repository | 7 | 1 | 0 |
| 15 | Base launcher — Client tab (intermediate goal) | 8 | 2 | 0 |
| 16 | Launcher — Server tab | 4 | 7 | 0 |
| 17 | Standalone launcher (final goal) | 4 | 4 | 0 |
| 18 | Editors: maps, AI and formations | 11 | 8 | 0 |
| | **Total** | **90** | **101** | **23** |

Notes and appendices are outside the count.

## Notes: what comes from the client and what was recreated

The client brings the **data** (the server reads the 1953 files of the `configBinary` directly); the **rules** lived on the original server and were recreated.

- **From the client:** units, weapons (patterns and sync between weapons since 0.9.0), clouds, maneuvers, classes, items, skills, XP tables, `pilotScore`, buffs, texts, conversations, stores (`store`) and the world algorithm (`WorldLayout`).
- **Empty in every build (recreated):** enemy AI, the room layout of the dungeons, the Rebel City and tutorial maps, XP per kill (from `xpTiers`), named loot tables, `death`, career rewards and the shelves and purchase of the stores.
- **Only existed on the server (recreated):** open world (spawns, respawn, carriers), the dungeon script, authoritative loot and inventory, flocks and friends, shared dungeons, `PlayerRelay` (multiplayer) and the economy (no microtransactions: gold and iron of the account, `stores.json`).
- **Still missing:** quests, missions and squads, Combat Sim, scheduled events, iron for pilot XP played, the original AI of each boss (Appendix C).
- **To check:** whether the `configBinary` brings loot tables per enemy, quest lists and the mission schedule (the server should log which of the 1953 files come empty, and compare with build 190828).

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
- [ ] 🟡 Every player joins as admin (avoids the disconnect after 120 s idle); who uses the chat commands is chosen in `network.json` (`chatCommands`); tested on 23/11
- [ ] 🟡 Multiplayer: the `PlayerRelay` repeats planes, shots, names, clouds and the data of who is online (Nexus, world, dungeons); tested on 22 and 23/11; `GunFireBatch` `62327` and clouds for whoever joins later are missing

## 2. Plane, classes and hangar

- [x] Create a plane (`ClientAddPlane`), spawn with class, variant and account, starting items of the 15 classes (`PlayerData.cs`)
- [x] Plane selection (save slot) and options menu
- [x] The 15 classes tested in the game on 22/11 (Appendix A)
- [x] Flight model per class (`Planes\PlayerPlaneTemplates.cs`)
- [x] Class unlock by plane level (`unlocks` of the `configBinary`)
- [x] Change plane in the hangar (`15839`); tested on 23/11
- [x] Remove a plane from the list (`ClientRemovePlane` `55111`)
- [x] Plane XP and level: XP per kill reconstructed, `ClientUpdatePlayer` `61589`, `highestLevels`
- [ ] 🟡 Variants and skins (`15910`/`15909`): bought and unlocked on 23/11, but the Variant menu did not send the switch
- [ ] 🟡 Hangar slots (`hangarSlots` + store `store_hangar`); needs to be played
- [ ] 🟡 Retire a plane (`12153`: removes the plane, pays the pilot XP and the currency); needs to be played
- [ ] 🟡 XP boost (`planexpboost`, `48944`); needs to be played
- [ ] 🟡 Permanent plane upgrades (`_accumulatedItems`); `upgradeCaps` and `Permanents_` still to check

## 3. Pilot, permadeath and progression

Code in `Server\Progression`, doc in `docs/progression.md`.

- [x] Permadeath: the plane leaves the account and the pilot keeps 90% of its value (`"permadeath": false` returns the plane to the hangar); tested on 23/11
- [x] Skill tree (`65037`, `65039`, `65040`) checked as in the client
- [ ] 🟡 Death screen (`43727`) and the boss post-fight text (`61590`)
- [ ] 🟡 Equipment saved on death (`deathSalvageRandomEquipment` in `items.json`; default 0, like the original)
- [ ] 🟡 Pilot XP and rank (`pilotXpTargets`, `pilotScore`); the rank rises in real time
- [ ] 🟡 Skill loadouts (`65042`, `65044`, `12152`; store `store_skill_loadouts`)
- [ ] 🟡 Damage bonus of clouds and blasts (`Skills\DamageBoost.cs`; shown by plugin 1.23.0); needs to be played
- [ ] 🟡 Skill triggers (`65038` OnKill and the reports)
- [ ] 🟡 Career rewards (`12159`–`12162`): the client only has ids and icons; the list is in `progression.json`
- [ ] 🟡 Portrait rolled by the server with the plugin 1.20.0+ pieces (`12150`/`12151`)
- [ ] 🟡 Account buffs (`48945`–`48947`, `/buff`); nothing gives buffs yet (consumables)
- [ ] 🟡 Nearby players (`35051`) and `IncrementPlayerStats` (`879`)
- [ ] 🟡 Admin tools in the chat (`/xp`, `/level`, `/rank`, `/pilot`, `/buff`, `/portrait`...); tested on 23/11 by remote players

## 4. Combat and enemies

- [x] Player input, maneuvers and superspeed; the player's shots take health from the server's enemies
- [x] Clouds and blasts of the skills created by the server and repeated to the other players of the room (`TriggerOtherPlayerSkill`); tested on 23/11
- [x] Bosses with phases, encounters and waves (`enemies.json`); sleeping enemies that wake by proximity
- [x] Enemy death (`KillUnitsBatch`), wrecks with an effect sequence (`/wreck`) and the HUD of remaining bosses
- [x] Test commands in the chat (`/enemy`, `/spawn`, `/boss`, `/wave`, `/catalog`, `/brains`...)
- [x] AI in files (`Server\ai`: behaviors, state AIs and formations; every unit runs an AI; reread when it changes); `docs/enemy-ai.md`
- [ ] 🟡 Weapons read from the `configBinary` (spread, sprinkler, sync between weapons, `mountSync`; 0.9.0); needs to be played
- [ ] 🟡 Original AI of each enemy: generic ones for the armed units; Ambassador, Inquisitor, train, Sergeant Pup, Five Star and the dungeon bosses were recreated by hand (Appendix C)
- [ ] 🟡 Elemental weakness and resistance of the enemies (`namedSusceptibilities` of the `configBinary`, `enemies.json` `elementalSusceptibility`); needs to be played
- [ ] 🟡 Damage of the poison clouds (with numbers) and of the bash to enemies; needs to be played (`Skills\CloudDamage.cs`)
- [ ] 🟡 Class abilities on the server (medic heal, dagger knight shield shown by plugin 1.23.0, turrets and mines); the heal was tested on 23/11
- [ ] 🟡 Visual rotation of the turrets (`FIELDMASK_GUNS`); needs to be played
- [ ] 🟡 Enemies go through walls (they are only kept inside the room's area)
- [ ] 🟡 Allies: `ServerSpawnGreenTeamAlly` `23584` is only registered
- [ ] 🟡 Effects: wrecks use `ClientInstantEffect` `58535`; `ClientCloudEffect` `32571` goes out for poison, damage boost and shields; `ServerReportCloudEffect` `27911` is missing
- [ ] 🟡 Screen effects (`ScreenEffects.cs`, `enemies.json` > `effects`); needs to be played

## 5. Items, inventory and loot

Code in `Server\Items`, doc in `docs/items-and-loot.md`.

- [x] Cargo (12 slots, shared between the planes) and storage (16 slots)
- [x] Catalog of all the items (`catalog\item_catalog.md` and `.json`, rewritten at every start)
- [x] Loot when killing enemies: loot bags, `ClientInvAdd`, `ServerReportItemPickup`; in the tutorial, the dungeons and the world
- [x] Loot tables in files (`loot_tables\`: `normal`, `boss`, dungeons, tutorial), with reconstructed values
- [x] Drops of 40 bosses and minibosses with the meowzaDB rates (`loot_tables\meowzadb\`, `tools\import_meowzadb_drops.ps1`)
- [x] Per-player loot with several players; moving items between the plane and the storage; recycling (`mulching`, `newscrap`); tested on 23/11
- [ ] 🟡 Pickup notices (`22110`, `22111`, `14528`)
- [ ] 🟡 Move, equip, room-shared drop, trash and favorite items (`17407`, `60901`...); plugin 1.25.0 restores the client's world drop (right-click, drag, cargo drop buttons); shared drops and trash need in-game verification
- [ ] 🟡 Consume and sort items (`60902`, `60903`)
- [ ] 🟡 Inventory replies (`37467`, `37468`, `16147`) and audit (`61999`)
- [ ] 🟡 Ingredients and reforging at the Workshop (`12157`, `12155`/`12156`, `61591`)
- [ ] 🟡 Workshop crafting: the game's 398 recipes (`Server\Crafting\`, `crafting.json`, `docs/crafting.md`); not tested in the game
- [ ] 🟡 Copper, steel and catalyst drops: `extra` loot tables in `loot_tables\ingredients\` (`items.json` `extraLootTables`, `docs/crafting.md`); not tested in the game
- [ ] 🟡 Condition, wear, soulbound and supercharge (kept per item)
- [ ] 🟡 Tutorial supply crate: one of the four tier 1 engines (speed, destruction, power, repair)
- [ ] 🟡 Consumables: dyes and trails (tested on 23/11), variants, keys and XP boost
- [ ] 🟡 Career rewards of the item type in the inventory (`PendingRewardItems`)

## 6. Rebel City (Nexus) and buildings

- [x] Map in `maps\nexus.json`: floor, runways, surrounding city and 9 buildings; docking at all of them without the plane getting stuck (since 03/12 the default is the community version `nexus_by_ulisesvolador`, same buildings; docking on it not checked here)
- [x] Flock Hall visible (needs plugin 1.18.0+)
- [x] Nexus portal to the open world (`world.json` > `nexusPortal`)
- [ ] 🟡 Check in the game: runway tips, city around the Flock Hall, Flock Hall without the "HANGAR" signs (plugin 1.19.0)
- [ ] 🟡 Stores and slots (`store_general`, `store_hangar`, `store_storage`, `store_skill_loadouts`): shelves and purchase done; in-game tests in `docs/stores.md`
- [ ] 🟡 Pilot's Pub and Workshop: the Pub offers the game's quests (section 9) and the Workshop lists the crafting recipes (section 5); neither tested in the game
- [ ] 🟡 Flock Hall: flocks made on the server (section 10); creating and managing flocks is missing
- [ ] 🟡 Mission carrier: lists the dungeons as missions; nobody entered through it (section 8)
- [ ] Pilot School: tutorials of the other classes (section 8)
- [ ] Combat Sim (section 11)
- [ ] Maybe: a helipad with an "H" on the elevated building near the Store

## 7. Open world (islands)

Code in `Server\World`, doc in `docs/open-world.md`.

- [x] World server (terrain `Basic`, port 1114): welcome, floor, spawn, players in the same world; tested on 22 and 23/11
- [x] Map generated by seed (`WorldGenerator`), regions beach to highmountains and the sub-region name on the screen
- [x] Enemy spawns per region: groups (leader and followers) or solitary, only near the players, asleep until someone gets close, respawn
- [x] Dungeon carriers in the world (`dungeons.json`: `maxAtOnce`, `everySeconds`, `lifetimeSeconds`)
- [x] Server > World map tab of the launcher: map per zone with players and carriers; tested on 22/11
- [ ] 🟡 Enemies of each biome editable (Server > World map > Enemies of each biome: exact groups, AI, formation and minimum alive per enemy; `world-enemies.json`); needs to be played
- [ ] 🟡 Biome boss and carrier requested from the launcher's map (right click); creation with a player was not tested
- [ ] 🟡 View radius of the enemies (`enemies.viewRadius`); needs to be played
- [ ] 🟡 Other players as green radar markers at any distance (plugin 1.28.0); needs to be played (`docs/open-world.md`)
- [ ] 🟡 Safe zone at spawn (`spawn.safeZoneRadius`); teleport (`12006`) not handled
- [ ] Set-piece bosses, event bosses and set pieces that appear (IslandConfig, EventBossesConfig, PopupSetpieceConfig; the data comes in the `configBinary`)
- [ ] Island quests (`54199`)
- [ ] Scheduled events (UGUIUpcomingEventsList)

## 8. Dungeons and tutorials

Docs: `docs/dungeon-server.md`, `docs/dungeons-190828.md`, `docs/dungeon-tuning.md`, `docs/tutorial.md`, `docs/map-script.md`.

- [x] Walker tutorial rebuilt from the Open Beta video (`maps\tutorial_walker.json`); played from start to finish on 23/11
- [x] Tutorial script in the map file (`script` section, engine in `Server\Scripting\`)
- [x] Completed dungeon marked on the account (`/reset_tutorial` undoes it)
- [x] End of the dungeon: Big Treasure as a DPS chest (`dpsChest`) and the loot of the chests; checked on 23/11
- [ ] 🟡 17 dungeons of 190828 recreated in `maps\dungeon_*.json` (the room layout is in no build); played on 23/11: Bomb Factory, Crypt of Cathulhu, Laser Playground, The Arena and, in part, Command Center; the other 11 are missing
- [ ] 🟡 Dungeon server (port 1113): waking rooms, gates, waves, shield phases, checkpoints, exit; `nextDungeon` (Meowza → Three Brothers → Inner Sanctum) is missing
- [ ] 🟡 Script (`script`) also in the dungeons: the engine runs, the verbs of the special scripts are missing
- [ ] 🟡 Iron Lair rebuilt like the original (donut arena, SN-Z on a route); failed on 23/11, needs adjusting
- [ ] 🟡 Fixes of the 22/11 test (4× smaller maps, `lockBossRooms`, `maxBulletsPerSecond`, chain reaction...); the names of Slicer and Bouncer are missing
- [ ] 🟡 Boss phase barks (`bark`) and dungeon loot (`loot_tables\dungeon_*.json` + meowzaDB)
- [ ] 🟡 Enemies without a weapon in the client (bombs, mines, jets): `generic_kamikaze` and `generic_mine`; only the Bomb Factory was checked
- [ ] 🟡 Mission Transport (`12000`/`12001`): lists the open dungeons as missions; needs to be played
- [ ] 🟡 Nexus collision (`collisions` of the map) and the ClientMapInfo of the dungeon terrains; needs to be played
- [ ] 🟡 Storage carrier before the boss (prefab 21, `buildings` of a dungeon map; `docs/dungeon-server.md`): the dungeon server sends and removes it, the map editor places it; no shipped map has one yet and docking in a dungeon was not played
- [ ] 🟡 Entering a dungeon: carriers of the Nexus and the world (used on 23/11); `key_*` keys and `/dungeon NAME` not played
- [ ] 🟡 Thief ambush (`ambush` of `dungeon_thief.json`): the server does not read it yet
- [ ] 🟡 Procedural dungeons (`procedural_dungeons\<folder>`, the switch, folder, seed and Reroll of Server > Maps and dungeons): generator, assembler, checkpoints by room, `/room 3b2`, preview with Play test (a tab in Server and in the Room editor), the Procedural tab of the Server page (the host's file), the Room editor tab (the creator's file), scripts in rooms, a closed carrier when the folder cannot generate; the whole Bomb Factory played on 1/12 with test rooms; the fog of war (`fogOfWar`, every dungeon) and the Play test of a layout need to be played; the first layout is made before the first login (the carrier waits for it); the 20 pilot rooms of the Bomb Factory, the room sheet and editor (neighbors of a door, text, Play test of one room, Check, New dungeon, New room, Copy from a map) and `floor.pieces` in rooms exist but have not been played; waves, gates and scripts of a room are edited as text
- [x] Procedural dungeon settings in two files: `_dungeonassets.json` (creator: look, unit types, limits) and `_dungeonhost.json` (host: AI and formation of the units, gates, shape of the dungeon), merged by `DungeonFiles`; per-room changes to a unit type (`typeOverrides`) except the host's fields; checked on 100 layouts, not played
- [x] Server only uses a procedural dungeon and the Room editor tab makes it: the table (Map file / Rooms folder in one cell, Seed and Reroll only on procedural rows), the Procedural tab of the Server page (the host's file), and the Room editor tab (Rooms, Dungeon, Check, Preview, New dungeon); no window but the room editor of one room (checked in the real window)
- [x] Room mode of the Map editor: a room of a procedural dungeon opens in the Map editor tab (Room and Encounters tabs, Door tool, unit types of the dungeon with only the room's fields open, Check room, Save in the dungeon's folder, Play test, neighbors of a door); the 20 pilot rooms round-trip unchanged (checked in the real window and with a test of all the rooms)
- [ ] 🟡 Enemy view in the dungeons (`dungeons.json` `enemyView`): a player's game only knows the enemies of the room the plane is in, so the radar arrows do not give the way away; needs to be played
- [ ] Check the other armed invisible units of the dungeons still closed
- [ ] 🟡 The Dig drill (`docs/the-dig.md`): straight route; turrets and magnet bombs hurt it; a drone heals it only after a pilot reaches that drone, and spends its own health; its death fails the run; needs to be played
- [ ] Special mechanics: Horus key and altar (The Vaults), altars with curses (Temple of Bast), ambush (Super Secret Base), conveyors (Venom Compound), nurse rails (Home for Special Children), heat vents
- [ ] Other tutorial terrains (`DungeonTutorial`, `DungeonTutorial2`, `DungeonTutorialWalker2`) and `DungeonOrbitroid`
- [ ] 🟡 Dungeon modifiers (buffs `dungeonmod_*`, one per run from the loot difficulty); needs to be played

## 9. Quests, missions and conversations

- [ ] 🟡 Quest givers: the Pub (`tavern`) offers the game's quests; the Workshop (`crafter`) answers the crafting recipes (section 5)
- [ ] 🟡 Pub quests (`Server\Quests\`, `quests.json`, `docs/quests.md`): 112 hunts and collects and 14 world-boss quests, a fixed daily set per player; not tested in the game
- [ ] 🟡 Boss and squad bounties and the daily reward (`docs/quests.md`); not tested in the game
- [ ] 🟡 Accept, check and hand in quests (`54188`–`54199`): done for the Workshop recipes, the Pub quests, the bounties and the daily reward; missions are missing
- [ ] 🟡 Active quest and list (`54190`, `54090`, `54091`): `54090` carries the Pub quests, part-paid recipes and the history (`Quests\PlayerQuests.cs`); the active quest is not handled
- [ ] 🟡 Quest rewards (`54197`/`54198`): answered for the crafting recipes and the Pub quests; other quests get an empty list
- [ ] Quest dialogues and guide arrow (`7334`, `54088`, `12007`)
- [ ] 🟡 Carrier missions: list and entry exist (section 8); `12002`, `12003` and the schedule are missing
- [ ] Mission squads (`13500`–`13505`)
- [ ] 🟡 Conversations: `ServerReportConversationStart/End` arrive; `ClientStartConversation` `27100` and `ServerRequestConversation` `27101` are missing
- [ ] Batch barks (`ClientShowBatchSpeech` `7333`)

## 10. Social: chat, friends, flocks and trade

Code in `Server\Social`, doc in `docs/social.md`.

- [x] Server messages in the chat, NPC barks and `/` commands unknown to the client
- [ ] 🟡 Chat between players: proximity played on 23/11; whisper and flock chat done, not played
- [ ] 🟡 Friends (list per account, add, remove, block, mute); list played on 23/11
- [ ] 🟡 Flocks (create, join, leave, invites, roles, kick, ban; `flocks.json`); default flock played on 23/11
- [ ] 🟡 Secure trade between players (`12500`–`12508`); needs to be played
- [ ] Sale stalls (`60871`/`22615`)
- [ ] Spectate and follow players (`17500` and the viewpoints)
- [ ] Redeem codes (`30006`), which could become codes made by the host
- [ ] Abuse report (could write to a file of the host)

## 11. Combat Sim

- [ ] Combat Sim server (role CombatSim): modes, variants, places and builds
- [ ] Join and start (`602`/`603`)
- [ ] Immediate rewards, per period and "slots" (`601`, `606`–`609`)
- [ ] Leaderboard (`604`/`605`, `/leaderboards/*`)
- [ ] Flock Combat Sim notice (`11736`)

## 12. Server switching

- [x] Nexus ↔ tutorial carrying the same plane, with XP and level
- [x] Nexus → dungeon and back with the same plane, also from the open world; tested on 23/11 with 3 players
- [ ] 🟡 Go to another player's server (`43983`/`46627`, Nexus ↔ open world); tested only with a test client
- [ ] Several Nexus and switching between them (`28738`); the list comes from `procs` in the login
- [ ] Accounts between different hosts (account per host or transfer)

The in-game server list that mirrors the launcher's was **dropped on 24/11** (Vithor's decision).

## 13. Audio, interface and extras

- [x] Sounds sent by the server (`7335`): `/sound`, `/soundall` and the `sound` action of the scripts
- [x] Currency and purchases: the store charges gold and iron of the account; iron for pilot XP (`54391`) on the fall and on retirement (not played)
- [x] Debug and admin settings (`/debug`, `/god`, `/watchai`, `ServerQuery` `45861`)
- [x] Screenshot and audit (`/screenshot`, `/audit`) and server statistics (`/stats`, `/serverstats on`)
- [ ] 🟡 Music: plugin 1.26.0 plays the game's tracks for the title screen, the server role, the terrain and a boss (`MusicFix`); needs to be played

## 14. Code and repository

- [x] Repository on GitHub (`Vithor14/Steambirds-Alliance-Revive`) and `Push to GitHub.ps1` (only `main`)
- [x] Server split by topic; big files in `partial`
- [x] Identifiers, comments, logs, READMEs, docs, update notes and maps in English; the one Portuguese text is the launcher translation (`pt-BR.json`); map fields in English (format `steambirds-map`); the ids and notes inside the shipped maps in English too (29/11, `nexus.json` finished on 30/11); no compatibility layer for the Portuguese names
- [x] Installation `README.md` and `CONTRIBUTING.md`
- [x] Server published as an executable (`Build launcher.ps1`) and launcher release (`Build launcher release.ps1`); the flow on a PC without the project still needs to be tested. Since 29/11 the zip carries `recomplauncher.json` at the top; the host settings (29/11) and the maps, rooms, AI files and loot tables (03/12) are in `server\defaults\` (created in `server\` only when missing), so an update never replaces them; a new host settings file has to be added to `$hostSettingFiles` and a new data folder to `$releaseFolders`
- [x] Update notes of each version in `docs\`: English and Portuguese for 0.5.0 to 0.9.0, English only from 0.10.0
- [x] Discord community: invite in `README.md`, in `CONTRIBUTING.md` and in the launcher
- [ ] 🟡 Game files outside GitHub: `SteambirdsGameFiles.exe` takes the `configBinary`, the plugin `.txt` files and the editor pictures from each player's copy; the full flow on a clean PC is missing

## 15. Base launcher — Client tab (intermediate goal)

- [x] Launcher with the tabs Client, Server, Map editor, Room editor, Enemy AI, Formation and Settings (`Launcher\`, WinForms .NET 8); the launcher starts the server and opens the game
- [x] Settings tab: light and dark theme, game folder, shortcuts to folders and files
- [x] Welcome page (nothing loaded): whether this launcher is current, the notes of the latest release (and a newer patch, when one exists), PLAY / CREATE cards that open those tabs, and Discord and Ko-fi; the header buttons do the same; Settings can open PLAY at start; tabs by key; editor links only after CREATE
- [x] Languages: English by default and `lang\pt-BR.json`; `_template.json` and `.missing.json` for the community
- [x] Player name (default = Steam account)
- [x] Quieter plugin options (fixes, logs, diagnostic exports) on the Client tab; saved in the plugin's BepInEx config
- [x] Server list on the local network (UDP broadcast 6444) and on VPNs (Radmin, Hamachi, ZeroTier) and Connect by IP
- [x] PLAY already pointing at the chosen server (this PC with `-connecttolocal`, another PC without)
- [ ] 🟡 New launcher look (header, grouped tabs, themes); checked by screenshots, real use is missing
- [ ] 🟡 Discord Rich Presence (plane, rank and place; on the host, the server); the Discord app still has to be created and tested

## 16. Launcher — Server tab

- [x] Host from the launcher: start, stop, restart, colored console with a filter, log per session and `server-report.txt`
- [x] Accounts saved on the host's PC; view, edit and delete accounts (pilot, planes, currencies, portrait); tested on 22/11
- [x] Network and multiplayer: addresses for the other players, Windows Firewall rule and `network.json`
- [x] World map with the position of each player; tested on 22/11
- [ ] 🟡 Settings: Progression, Items and loot, Enemies and difficulty (each key becomes a field, the comment becomes the explanation)
- [ ] 🟡 Initial state of new accounts (rank, unlocks, currencies, ingredients, storage)
- [ ] 🟡 Store tab (price mode, discount, stock, limit, shelves) and money on the accounts
- [ ] 🟡 Portrait per account (Portrait column and "Reroll portrait")
- [ ] 🟡 Console by level, command bar ("Run for") and chat monitor per map
- [ ] 🟡 Maps and dungeons: file of the Nexus, the tutorial and each dungeon, map preview, when each dungeon opens
- [ ] 🟡 Friends and flocks: lists the flocks and members and edits `social.json`

## 17. Standalone launcher (final goal)

- [x] Open the Steam console with the `download_depot` ready and detect when the download ends
- [x] Client tab explains the Quieter plugin (what it fixes and what is lost without it)
- [x] Run the game (PLAY); tested on two PCs on 22/11
- [x] The launcher updates itself from the latest GitHub release (Settings > General; one question at startup). Programs are replaced; accounts, maps, rooms, AI, loot and host settings stay. Off when `RECOMPLAUNCHER=1`, inside the project folder, or on a build that is not the published exe (`docs\recomplauncher.md`)
- [ ] 🟡 Detect Steam and the login (folder from the registry, logged-in account); Steam closed does not block Play, the game asks for a username and password (plugin 1.27.0, not played)
- [ ] 🟡 First-run window (download the game, choose the folder); the full flow is missing
- [ ] 🟡 Place the files the game needs to log in through Steam (`steam_appid.txt`, plugin in `BepInEx`; BepInEx comes from `SteambirdsGameFiles.exe`)
- [ ] 🟡 RecompLauncher support (29/11, builds and validated against the official schema; testing it in RecompLauncher and with the game is missing): `recomplauncher.json` at the repo root and at the top of the release zip. The player picks the game's depot folder, the setup step runs `SteambirdsGameFiles.exe --prepare` (progress lines, the reason last, "Already built" so an update does not open the game again) and Play opens the launcher with `gameFolder` already written. Four launcher settings on the game's page, accounts and host settings as saves, looks off. Settings and data ship in `server\defaults\`, created only when missing (`Shared\Defaults\SettingsDefaults.cs`). The launcher's own update stays off when `RECOMPLAUNCHER=1`. Missing: `--data` / `RECOMPLAUNCHER_DATA`, `--game` in the launcher, controller use, Linux and macOS, the catalog entry. `docs\recomplauncher.md`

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
- [ ] 🟡 Map editor: world floor (`floor.worldTile`, 0.10.0): a map can use the ground of the open world (pieces by weight and scatter); checked in the editor window and with a server test program, not played in the game
- [ ] 🟡 Map editor: rotation of decorations and buildings (not checked against the game); enemies and encounters per map (`types`, `encounters`); no tab to edit the `script`
- [ ] 🟡 Map Maker maps (`map_maker_floors`, `_decor`, `_enemies`, `_effects`): catalogs of pieces, decorations, enemies and effects; the last three need to be played
- [ ] 🟡 Play test button (`SteambirdsServer.exe --test-map`): Test loadout picks plane/equipment and enables God mode or 1–5x speed; tested only with a test client
- [ ] 🟡 AI editor (Enemy AI tab): states, transitions, behaviors, a simulator with the server's code and weapons from the `configBinary`; title = file name, rename with F2; **Set as the default AI for this unit** writes the map, biome or `enemies.json` default and marks the specific AI for the unit
- [ ] 🟡 Formation editor (Formation tab): members (also summoned ones), links, points, open the AI of the leader and of the members; needs to be played
- [ ] 🟡 Map, world and AI editor talk to each other: changing the AI or the formation in one changes it in the other; the unit list is the same in the three
- [x] Settings > Units (`server\unit-origins.json`): where each unit comes from; every unit picker lists what is assigned (Enemy AI, Formation, map editor, biome enemies, units of a procedural dungeon); *Fill from maps and world lists*; checked in the real window
- [ ] 🟡 Room editor of procedural dungeons (the Room editor tab: sheet of rooms, New room, Copy from a map, Dungeon settings of the creator, Check, Preview, New dungeon; a room is edited in the Map editor tab, in room mode: floor, walls, doors, enemies, decoration, unit overrides, neighbors of a door, Play test of one room): checked in the real window, not played; waves and scripts are drawn only as far as the Map editor draws them

The global open-world map in the editor was **dropped on 24/11**; the open world is edited in the launcher's World map tab.

---

## Suggested order for the MVP

0. (Done) Launcher and server building and running together, per-player accounts, server search, VPN and Connect by IP.
1. (Done) Multiplayer of the Nexus and the dungeons, and the open world with spawns per region, carriers and the World map page.
2. **Test in the game what is only compiled:** stores and slots (`docs/stores.md`), social (section 10), variants, dyes, keys, XP boost, retiring a plane, class abilities, turrets, Mission Transport, and the editors and weapons of 0.8.0 and 0.9.0.
3. Turn on the other dungeons in `dungeons.json` one by one, playing each (the Iron Lair needs adjusting), and make the special scripts (drill, Vaults key, altars, ambushes, conveyors, `nextDungeon`).
4. Quests and carrier missions, first checking what the `configBinary` brings.
5. Standalone launcher: test the full flow on a PC without the project (game download, `SteambirdsGameFiles.exe`, choosing the maps).
6. The bosses' original AI (Appendix C), Combat Sim and the rest of sections 9 to 13.

## Appendix A — Classes (15)

All tested in the game on 22/11 (creation, spawn and starting items): walker, assault, medic, rapier, tank, olfaithful, duster, support, paladin, wizard, engineer, pirate, siegetank, daggerknight, vampire.

## Appendix B — Terrains of the `mapinfo`

- Served and played: Nexus (Rebel City), DungeonTutorialWalker (Training Grounds), Basic (open world).
- Map recreated, still to be played: Dungeon3Brothers, DungeonFinalBoss (played up to the boss room on 23/11) and DungeonFinalBoss2.
- No map: DungeonTutorial, DungeonTutorial2, DungeonTutorialWalker2 and DungeonOrbitroid.

## Appendix C — Bosses of `units_config.txt` (44)

The original AI of each one has to be recreated (today `clockboss` is only used as a generic boss). The dungeon bosses already have phases and barks in the `dungeon_*.json` maps; those in `Server\ai\brains\dungeons` and `world` already have a hand-made AI.

arenacube, avatar, berserker, bombboss, bosstrain01, clockboss, crawler, DQ_KS_23MID_whalesharkDEATH, dragonsnake01, escortevilorb, gargantua, hypnotist, iceboss, jester, kaiju, kaiju3B, kraken, meowza, meowza2, meowza2DEATH, notra, octopus, orbitroid, orbitroid_lasergrid, orbitroid_minion, orbitroidDEATH, pharaoh, phoenix5, raceboss, raijin, raijin3B, smokeboss, sneezy, solarissun, spiderboss, sprinkles, summonermaster, swarmboss, tank, teslahq, thunderboss, thunderboss3B, turbineking, ufo.
