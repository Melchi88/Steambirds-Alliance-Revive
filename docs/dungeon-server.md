# Dungeon server (port 1113)

Last reviewed: 20/12/2026.

How the dungeons run: the UDP server of ServerRole Dungeon, its host settings, the entrances, the rooms and what a unit does in them. The state of each item is in `CHECKLIST.md` (section 8). Map format: `docs/map-format.md`. The 17 recreated dungeons: `docs/dungeons-190828.md`; The Dig: `docs/the-dig.md`; procedural ones: `docs/procedural-dungeons.md`. Host options: `Server\dungeons.json` (also the "Maps and dungeons" page of the launcher). The flight of each type is an AI (`"ai"`), not the `behavior` field. The room ids of the maps are in English (`cleared:foreman_room`).

## Architecture

- Dungeon UDP server: port **1113** (`dungeonPort` of `network.json`), ServerRole **Dungeon (2)**, RegisteredHost id 3. Nexus 1111 (role 0), tutorial 1112 (role 3), open world 1114 (role 1, id 4).
- `Dungeons\DungeonCatalog.cs`: reads `dungeons.json` (reread when it changes). Per dungeon: `type` (client terrain), `map` (file), `name`, `enabled`, `inNexus`, `healthMultiplier`, `opensAt`, `note`, `modifiers` (optional; missing = off for DungeonFinalBoss, DungeonFinalBoss2, Dungeon3Brothers and DungeonOrbitroid, on for the rest). Globals: `nexusPortals` (where the carriers stand in the Nexus), `maxPlayers`, `autoExitSeconds`, `entryMode`, `lockBossRooms`, `fireRateScale`, `maxBulletsPerSecond`, `modifiers`. Without the file only Iron Lair and Bomb Factory apply. The file that ships lists every dungeon and turns on Iron Lair, Bomb Factory, The Dig, The Urchin's Sea and the two dungeons of the tutorial missions (Forward Base, Catipede Nest).
- `Dungeons\DungeonMapData.cs`: reads the dungeon sections of the map (cache by file date and health multiplier). The types go to `Enemies` with the prefix `<map>/` (the `summon` of an AI state is looked up first with the prefix of the summoner's map). Conditions: `cleared:<room>`, `death:<type>`, `quest:<id>` (always true for now), joined with `+`.
- `Dungeons\DungeonServer*.cs` (`.cs`, `.Commands`, `.Helpers`, `.Session`, `.Tick`, `.Units`): one **instance per dungeon type**, with several players (`Session.Members`); 0.1 s tick under the game lock. A player who enters a dungeon of the same type that is already running (not finished) joins the same instance (see `docs/multiplayer-and-accounts.md`).
- `Dungeons\DungeonServer.Script.cs` + `Scripting\`: if the map has a `script` section, the dungeon server runs the script together with rooms and bosses (`docs/map-script.md`).
- `Dungeons\DungeonKeys.cs` and `Dungeons\KeyCarriers.cs` (`key_*` keys / "summon a drop ship", only in the Nexus; *The drop ship of a key* below) and `Dungeons\MissionTransport.cs` (mission list of the giant carrier; *Mission Transport* below).
- `Dungeons\DungeonServer.UnitCarriers.cs`: an item with the actions `nearunit` + `dungeon` (the Pain Idol) used next to that unit inside a dungeon opens a carrier to that dungeon where the unit stood (below).
- `GameData\MonoHash.cs`: Mono string hash. `StatefulEffectId(name) = (short)hash`; `TemplateHash = (short)(h ^ (h >> 16))`.

## Flow

1. Nexus: on the connection's first spawn, `DungeonCatalog.SendNexusPortals` creates a Portal (prefab 11) per open dungeon with `inNexus`: flags 1|2 (dungeon, on), `dungeonType` = terrain (the client shows the name and tier from `Texts/dungeons`), end of energy = now + 10⁶. The Mission Transport (`entryMode`) is the other entrance.
2. `ServerSendMeThroughPortal` in the Nexus (or `ServerMissionJoin`, or a `key_*` key) → `ClientPortalResult` + server switch to 1113 with the plane (`ClientSwitchToServerWithPlane`; `DungeonServer.SetPending(account, type)`). `/dungeon X` does the same from the chat.
3. Dungeon, `ServerSetSessionTicket`: `PrepareSession` creates or picks the instance before the welcome; `WriteClientWelcome` carries `terrainName` = type (TerrainConfig: light, music, territory) and `scenario` = type (the HUD shows the name). Then: floor (`Map.WriteFloor`) and the terrain's ClientMapInfo with the signs.
4. Spawn at the last checkpoint (or `spawn`). The first spawn creates the gates and starts the dungeon.
5. Rooms: assembled asleep when the player gets within 3 tiles of the area; they wake on entering. Group `room:<room>` = enemies that count toward clearing; `extra:<room>` = chests, walls, invulnerables, still units, wrecks and `excludeFromRoomClear`. `closesOnEnter`: gates with `room` = this room are reborn behind the player and reopen when the room is cleared, or when nobody alive is left inside (`DungeonServer.BossDoors.cs`), **if** `lockBossRooms` is on (default on). *(reviewed 21/12/2026)*
6. Gates: one wall per free sub-cell. `damageable` = barricade (one broken wall brings the whole gate down); otherwise invulnerable and opened by `opensWhen`.
7. Deaths: `sequence`, `onDeath` (`*DEATH` wrecks disappear in 6 s), `barks` (`ClientShowUnitChat`), `periodicSummon`, `durationSeconds`, `dpsChest`, `chainReaction`. A dead boss or miniboss takes the periodic summons with it.
8. End: `exit.when` (or all boss rooms cleared) → the rest of the boss rooms explode, exit carrier (flags 2|4) at `exit.point` after 2.5 s, automatic return after `autoExitSeconds`. `SendMarkDungeonFinished` and entering the carrier mark the type in `finishedDungeonTypes` and take the player to the Nexus with the same plane. When the last player leaves, the instance is discarded.
9. Commands (all in English): `/dungeons`, `/dungeon X`, `/dungeonhelp` (on any server); inside the dungeon `/room [N]`, `/boss`, `/restart` (`/restart new`), `/seed`, `/leave` (`/leave` and `/restart` also exist in the tutorial). `DungeonServer.Command` runs before the tutorial and the enemies. Full list: `Chat commands.md`.

## Iron Lair and Bomb Factory (the first ones turned on)

- **Iron Lair / SN-Z (a reconstruction):** the map became a **donut**: a ring of open floor around a square chamber in the middle (4 openings, one per side) where the players are born; the boss room is the whole arena, so the SN-Z wakes at the spawn. The SN-Z circles **non-stop** around the ring (`ai: "generic_route"`, `route: "ring"`, 24 points in `routes`, `speedMultiplier` 1.6; `RouteTarget` in `Enemies.Ai.cs`). Attacks: slow **non-homing** shots (weapon 5 `mainphase1_2`; `homingBullets` off), a **mine** (`sneezybomb`, `ai: "generic_mine"`, `contactRadius` 7) every 7 s (max 3, they do not count toward clearing the room) that stays still where it was dropped, does not shoot, only arms itself (`Armed`) when no player is inside the radius — so a mine dropped on top of the player does not explode by itself —, shows the trigger area in red (`visualEffect: "detectionZone_1"`, an effect of the game itself; sizes 1–3, **the ring radius in the client was not measured**) and explodes when a player enters it (`onContact`). A mine that is hit or just dropped does not explode: it only arms after the players leave the ring. Shot down from outside it just disappears, with no `onDeath`, and when it explodes it drops `sneezyblast` (template `bombbossexploderBIG`: two rings of 16 bullets, the wide one reaches 50 u; it lives 1.2 s). **At half health** (state `phase1` of the AI `dungeon_sneezy_sneezy` in `ai\brains\dungeons\sneezy\`, `healthBelow 0.5`; it was `phases[0]` until 24/11): 8 s of shield (`tankShield`, ignores damage), the weapons aiming at the player (0–2 machine guns and 16–18 `mainphase4`; `maxBulletsPerSecond` of `dungeons.json` limits the total). On death: the `sneezyDEATH` wreck and the exit carrier in the middle. It was rebuilt from the description of someone who played the original; the ring size, the route, the bomb interval and the phase are map data (`Server\maps\dungeon_sneezy.json`). About the client data: the bullets of weapons 4–5, 7–12, 14 and 16–18 only fly 6–10 u (speed × duration come from the client); only the machine guns 0–2 reach 20 u, which is why the ring is only ~22 u in radius at the center of the strip. The "toggle_safety" layer of 190426 (10 s shield at 90/70/50/30/10%) and the squads `sneezyforce1–3` are no longer used.
- **Bomb Factory:** The Bomb Maker has 0 weapons → `periodicSummon` of `bombbossexploder` (2 every 5 s, max 6). Overseer Charles (no weapons) drops `homingbomb` every 7 s. `bombdungeontreasureBIG` (10000 hp in the client, the original's DPS meter) became a `dpsChest` with 1000 health and 25 s.

## What the first tests taught

- **The ring of a barrel is one shooter that is born when the barrel dies.** `bombbarrelboom` (art `!EnemyInvisible`, 1 weapon of 360 degrees, 12 bullets) is in the original the shooter of ONE ring, born when the visible barrel (`bombbarrel`) explodes; placed on the map it shot a ring around itself for ever. The barrel carries `onDeath: "bombbarrelboom"` and the shooter has `aggroRadius 0`, `firstShotDelay 0`, `shotRange 999`, `excludeFromRoomClear` and `durationSeconds 1.5` (or the same on its AI, see *Enemies in dungeons*). The same for `firebarrel` / `firebarrelboom` (Reeducation Camp, the ring lasts 3 s).
- Difficulty (health and damage per tier) was left alone on purpose: the project owner compensates with items that improve the plane.
- Invisible armed units are left as placed (`docs/dungeons-190828.md`, *Armed invisible units*); one without a weapon (`trapbutton`) is not even created (`Enemies.IsControllerOnly`).

## Old builds checked

190426.2227, 190609.2106, 190709.0120, 190828.2045 and 190911.1941: all `Dungeons/dungeon_*` empty. Of these five only 190426 has `additionalStates` (config versions not in this list have them too: `docs/original-boss-ai.md`) (53 units), `includedStates` (74), `namedUnitStates` and `difficultyTable` (114, "standardBoss") in the units. A future state machine interpreter would need them exported again from 190426 (`VersoesAntigas\`, outside git; the scripts that did it once left the repository).

## Map test mode

`SteambirdsServer.exe --test-map "<map.json>"` starts only the Nexus (login port) and the dungeon server, with that map as the only dungeon: used by the **Play test** button of the map editor. The test loadout selects the pilot plane and equipment. God items are on unless that loadout turns them off, and each plane upgrade has a level (all at the cap unless the loadout says otherwise). God mode and a 1x–5x speed multiplier are client-side cheats enabled only for map tests. Details in `docs/map-format.md` ("Map test") and `Server\Dungeons\MapTest.cs`.

## A carrier out of a unit: the Pain Idol

The game's way into The Urchin's Sea (`DungeonOrbitroid`): when Golden Rei dies, the *Mysterious Spiky Box* (`orbitroid_entrance`, invulnerable, `generic_idle`) appears at the far end of The Three Brothers' arena (`maps\dungeon_3brothers.json`: an enemy of the boss encounter with `"wakes": "death:thunderboss3B"`, so it is in `extra:brothers_arena` and the end of the dungeon does not blow it up). The Pain Idol (`summon_orbitroid`, crafted at the Workshop) has three actions: `nearunit` (`orbitroid_entrance`), `dungeon` (`DungeonOrbitroid`) and `playerbuff` (*Painful Sensation*).

- `ItemActions.Read` turns `nearunit` into an effect and gives its unit to the `dungeon` effect, which is then no drop ship (a `key_*` key) but a carrier at the unit.
- Check, before the item is spent: the player is on the dungeon server, the plane is alive and within `NearUnitRadius` (8 u) of a living unit of that template, and the target dungeon is in `dungeons.json` and open (`inNexus` does not matter). Otherwise the use is refused, the item stays, and the chat says where to use it.
- Use: the unit explodes (its `explosionPrefab`; marked as removed, not a kill), the chat tells the run, and 2.5 s later a dungeon carrier (flags 1|2, the client shows the name and tier of the target) stands at the unit's place for every player of the instance. It leaves with the automatic exit (`Session.AutoExitAt`, the countdown shows it); with no automatic exit it stays. `/restart` takes it away with the other objects.
- `ServerSendMeThroughPortal` on the dungeon server with that carrier's id: `ClientPortalResult` true, the dungeon the player is in is marked finished (as the exit carrier does), and the player switches to the target dungeon with the plane (`SendToDungeon`; a second player joins the first one's instance).

Rebuilt: the client's `NearUnitAction` does nothing and checks nothing, so the box's place, the distance, the explosion and how long the carrier stays are the server's choice. The Nexus carrier of The Urchin's Sea (`inNexus`) stays as an extra way in.

## The drop ship of a key (19/12/2026, played)

A `key_*` key used in the Nexus summons a carrier under the plane (`Dungeons\KeyCarriers.cs`), for every player of that Nexus. The client's `Portal` has the animations; its spawn options choose the state:

1. **Coming up, 15.5 s:** flags 1 (power off), `timeStart` = now, `timeFinish` = now + 15.5. The client plays `appear`; no countdown, nobody can enter.
2. **Waiting, `keyCarrierSeconds` (60):** the options of a living entity cannot change, so a second portal (new id, flags 1|2, `timeFinish` = the end) takes the same place and the first one is removed 0.1 s later. The client opens the doors and shows the countdown (`--` above 99 s, so the setting is limited to 10 to 99).
3. **Leaving:** at 0 the client closes the doors and plays `disappear` (15.5 s) by itself; the server removes the entity 17 s after the end.

`ServerSendMeThroughPortal` asks `KeyCarriers.EntryOf` before the fixed Nexus carriers, so a key works whatever `entryMode` is. The place is right under the plane; another carrier (a key's, a dungeon's, the open world's, the Mission Transport), another player's plane (12 u), the spawn point (10 u) or a building's dock (8 u) moves it to the nearest place clear of them all. A plane that is over it when the doors open enters, so the player who used the key has to move off to wait; another player who flies over it later enters too. Rebuilt: the place, the 60 s and one drop ship per dungeon at a time.

## Storage carrier before a boss

The original game put a small carrier with crates in the room before a boss (Meowza's entrance): a plane that docks on it gets the window of its storage and nothing else. In the client it is the prefab `StorageCarrier` (21 of `prefab_table.txt`): a `StorageBuilding` (the script of the Nexus storage) with the art `StorageCarrierPrefab`, a dock collider of radius 1.3 (the Nexus storage has 2.1) and no building music, so it was made to be used outside the Nexus. Nothing in the `configBinary` of this build or of the five older ones mentions it: the original server spawned it by prefab id, so where and for how long it stayed is a reconstruction.

A dungeon map lists it in `buildings` (`prefab` 21, `u`, `v`, `rot`, and optionally `leavesAfter` seconds and `leavesWhen` condition; format in `docs/map-format.md`). `DungeonServer.Buildings.cs` sends it with `WorldObjects.SendBuilding` when the dungeon starts and to a player that joins later, removes it with `SendRemoval` when it has to leave (chat line "<name> has left."), and keeps its id in `Session.Objects` so `/restart` removes it. Only prefab 21 is accepted in a dungeon (`Shared\Maps\DungeonBuildings.cs`, shared with the map editor); another prefab is ignored and warned. The storage window needs nothing else on the server: the dock is done by the client (`Building.OnTriggerEnter2D`, `StorageBuilding.OnDock` -> `PlayerHud.OpenStorage`) and `InventoryHandler.Handle` answers the swap, move and sort messages whatever the role of the server is. The map editor places it with the *Storage carrier* tool. **Not tested in the game:** docking inside a dungeon, the window opening there, and the carrier leaving while a plane is docked. No shipped map has one yet (Meowza's entrance in `dungeon_finalboss.json` is the place of the original).

## Dungeon modifiers

The game's `configBinary` has the buffs `dungeonmod_*` (titles in `Texts/en-US/buffs`, the notice in `conversations`) and the tags `dungeonmods_normal`, `dungeonmods_difficult` and `dungeonmods_lethal`. `buffPools` is empty in this build, so the roll is a reconstruction (`Server\Dungeons\DungeonModifiers.cs`).

`dungeons.json` `modifiers` (default on; the switch *Dungeon modifiers* in Server > Maps and dungeons > Dungeon settings) rolls one modifier when an instance starts. Everyone who joins that run gets the same one, as an account buff that expires on leaving the server (`ClientAddPlayerBuff` when the plane spawns; a respawn that still has it does not show the notice again). The pool is the tag of `items.json` `dungeonDifficulty`. Broken Axis is one entry in the lethal list; a plane that flies always-forward gets `dungeonmod_broken_axis_plane`, and one that hovers gets `dungeonmod_broken_axis_dualstick`. The client applies the stat changes (guns, steam, speed, armor regen, damage taken, camera, minimap) and opens the conversation. The server multiplies kill XP by `xpMod` (Fast Learner, 1.25). The "2x plane upgrades" line in the difficult and lethal notices is the game's text; the loot tables already follow `dungeonDifficulty`, and the buffs carry no second loot multiplier. A map test does not roll one. A dungeon entry with `"modifiers": false` never rolls one; the two Meowza fights (DungeonFinalBoss, DungeonFinalBoss2), The Three Brothers and The Urchin's Sea (DungeonOrbitroid) default to off when the field is missing (`DungeonCatalog.NoModifierByDefault`). Not played yet.

## What a player's game knows about the enemies

The client draws an arrow at the edge of the screen for every enemy it knows. The server used to send every unit of the dungeon to every player, and a room is built when the plane comes within 3 tiles (`SpawnAheadTiles`), so the radar pointed at the rooms ahead, the branches and the ones left behind, and gave the way away (rooms 2 to 5 of the Bomb Factory were built before the plane woke the first). Now `dungeons.json` `enemyView` (default `room`) makes each player only know the units of the rooms their plane is in or about to enter: `DungeonServer.UpdateEnemyView` (every tick, after the rooms) works out, per player, the rooms whose area is within `enemyViewMarginTiles` (0.5) of the plane (they stay known until half a tile further, so nothing blinks at a door) and gives `Enemies.SetHiddenGroups` the groups (`room:<name>`, `extra:<name>`) of all the others; `Enemies.UpdateInterest` (the same machinery as the open world's `viewRadius`, `Enemies.Interest.cs`) then tells the client about a unit when its room becomes known (the normal spawn message) and takes it away with a `vanished` kill when it stops being known. The units of the other rooms still exist and fight (nothing changes in the server); units with no room group (gate pieces, the player's turrets) are always known; the spawns of a map's `script` belong to the room they stand in (a procedural room's by the prefix of the group, a fixed map's by the area that holds their places) and are hidden with it. It applies to every dungeon, fixed ones too (measured on the 17 fixed maps: from the middle of a room a player knows only that room); the tutorial is not included. A player who joins a running dungeon knows no room until their plane has a position. `"enemyView": "all"` brings the old behavior back (also the switch *Enemy arrows only for the room you are in* in Server > Maps and dungeons > Dungeon settings). Not tried in the game yet; what to look at: arrows only for the room in use, enemies of the next room appearing as the plane comes in (a margin of 0 makes them appear only inside).

## The floor and the minimap: fog of war

The minimap of the client is drawn from the floor tiles it has been told (`MiniRadar`, the `OnCellSet` event of its territory grid), and the same tiles are the floor and walls drawn in the world; `ClientReceiveTerrainTiles` messages merge into what it has. With `dungeons.json` `fogOfWar` (default on; the switch *Fog of war in the dungeons* of Dungeon settings) every dungeon tells each player its floor in pieces (`DungeonServer.Reveal.cs`, `FloorFog`), and a piece goes when the plane gets within `fogOfWarTiles` (5) of it. In a procedural dungeon the pieces are the `layout.reveal` of the map (rooms, made by `Shared\Procedural\LayoutReveal.cs`), the start room goes with the first floor message and the whole way from the start to a room goes when the player reaches it (the zone of its checkpoint); in a fixed dungeon they are blocks of 4 x 4 tiles of whatever the map tells the client (floor, decor, collisions, abyss) and the first floor is what is near where the plane starts. `Maps.WriteFloor(..., only, written)` writes a subset of the tiles (decor, collisions and abyss go with the piece of the nearest floor tile) and `WriteBlank` turns tiles empty; a restart with another layout blanks the old floor and sends the first floor of the new one. `"fogOfWar": false` sends the whole floor at once.

A procedural dungeon whose folder cannot make a layout is closed (`DungeonServer.ProceduralProblemOf` through `DungeonCatalog.ProceduralProblem`): no carrier, not in the Mission Transport, `/dungeon` says why. So is one whose first layout of this run is still being made: the first time the catalog lists a procedural dungeon (at the start, before anyone logs in) `FirstLayoutState` starts `PrepareNext` in the background and the dungeon is closed ("the first layout is being generated") until the layout is ready (`layout ready` in the log) or the attempt has failed (the dungeon then opens and plays its fixed map). After that the dungeon is never closed for a layout again; the next one is made ahead as before.

The `script` of a room is merged into the dungeon's script with the room's prefix (`Shared\Procedural\RoomScript.cs`, `docs/map-script.md`); the units of a room's script are hidden from a player that is not in the room (`HideScriptGroups`).

## Procedural dungeons

An entry of `dungeons.json` with `"procedural": true`, `"proceduralFolder": "<folder of procedural_dungeons>"` and `"seed"` (0 = a layout for each instance, else always that one) is played from a layout instead of its `map`. Code: `Server\Dungeons\DungeonServer.Procedural.cs` (the folder, the generation, the layout made ahead in the background, the fallback), `ZoneCheckpoints.cs` (checkpoints by room), `Maps.FromText` and `DungeonMapData.FromText` (maps that are not files), and the generator and assembler of `Shared\Procedural\`. The instance keeps `Session.Procedural` (seed, labels of the rooms and who hangs on whom, read from the `layout` section of the map); the ClientMapInfo signs come from the map of the running instance (`generatedMaps`). The checkpoints of the map have `label` and `area`: a plane inside the area has reached the checkpoint; each player keeps the last one, and `s.Checkpoint` is the most advanced of the players in the instance now (`Maps.Checkpoint.Rank`: route room n, then the branch rooms of n by depth). `/room 3b2` jumps through `SkipToLayout`: the rooms on the way from the start (by the parents in the layout) count as cleared and their gates open. Failure to generate: the instance plays the fixed map and says so in the chat. To try it: Server > Maps and dungeons, tick *Procedural* on a dungeon (the rooms folder is filled in; `dungeon_bomb` has test rooms for the Bomb Factory), look at the preview (*Reroll* in the row picks another layout and writes its seed), Save; the server reads `dungeons.json` again by itself and the next entry plays a generated layout (`/seed` in the dungeon tells which). The format, the generator and the launcher tools: `docs/procedural-dungeons.md`.

## Host settings (`Server\dungeons.json`)

Also in the launcher: Server > Maps and dungeons. Per dungeon: `type`, `map`, `name`, `enabled`, `inNexus`, `healthMultiplier`, `opensAt`, `note`, `modifiers`. Global:

| Key | Default | What it does |
|---|---|---|
| `nexusMap` | `nexus_by_ulisesvolador` | Map file (`maps\*.json`, no extension) of the Nexus (Rebel City). `nexus` is the project's rebuild. A name without a file falls back to the default (logged once) |
| `tutorialMap` | `tutorial_walker` | Map file of the walker tutorial, same rules. The tutorial map must keep what the tutorial script needs (checked when the file is read) |
| `maxPlayers`, `autoExitSeconds` | 10, 180 | Players per instance; seconds before the automatic return after the exit carrier appears |
| `entryMode` | `both` | How players enter dungeons: `both` (carriers outside the city and the Mission Transport), `portals`, `missionTransport` |
| `questPointer` | `true` | The quest arrow points at the mission's target in a dungeon (`docs/quests.md`). Only the dungeons whose mission quest has a pointer in the game's data get one |
| `keyCarrierSeconds` | `60` | How long the drop ship of a dungeon key waits in the Nexus with its doors open, 10 to 99 seconds (*The drop ship of a key*, above) |
| `lockBossRooms` | `true` | `true`: the doors of a boss room close behind the player until the room is clear (the original behaviour); they open again when nobody alive is left inside *(reviewed 21/12/2026)* |
| `fireRateScale` | `1` | Multiplies every fire rate of dungeon enemies |
| `maxBulletsPerSecond` | `10` | Most bullets per second one dungeon unit may put out; its active guns slow down together until it fits (`0` = no limit). Only for maps without the variable `maxBulletsPerSecond` (the maps of the release have it: `docs/map-format.md`) |
| `enemyView`, `enemyViewMarginTiles` | `room`, 0.5 | *What a player's game knows about the enemies*, below |
| `fogOfWar`, `fogOfWarTiles` | on, 5 | *The floor and the minimap*, below |
| `modifiers` | on | *Dungeon modifiers*, above |

**Units alive at once.** There is no host setting. A dungeon takes everything its map places (walls of gates and towers under turrets, and
the pieces of the formations of the placed units, included) plus 200 for missiles and summons (`DungeonServer.DungeonUnitCap`), so no map,
however big, loses a unit to the limit; what is left of the limit only stops summons that would never end. A map's `values.maxEnemies`
still decides instead. The limit is soft: what belongs to a unit already made (formation pieces, boss parts, its wreck) is made past it,
and players' turrets and mines are outside it. The open world has its own rule (`docs/open-world.md`).

**Why the bullet limit.** The original units picked ONE gun pattern at a time with a state machine that is in no client build (only the
190426 build had part of it). The server fires every gun of the template together, so the Slicer (`mazedrawer`, four guns) put out about
70 bullets per second and SN-Z about 50. `Enemies.Ai.cs` `DungeonFireScale` does the math per unit, per shot.

## Mission Transport

The mega carrier at the end of the main ramp (`nexus.json`, prefab 30) opens the client's mission list. `Dungeons\MissionTransport.cs`
answers `ServerListMissions` (12000) with one mission per open dungeon (the mission id of the game's own `missions` config, taken from the
`configBinary` by terrain: `dungeon_bomb`, `DQ_KEB_sneezy`...) and `ServerMissionJoin` (12001) with `SWITCH_SERVER`, then sends the player
to the dungeon server like a carrier does. Mission and squad ids are stable hashes of the terrain name. The game itself hides missions of
a much higher tier than the plane while there are missions of the plane's tier.

## Enemies in dungeons

- **The damage to the player is applied by the client, from bullets;** the server has no contact damage. A unit with no `gunMounts` in the
  client (`homingbomb`, `homingbomblayer`, `flakblimp`, `flakblimpbig`, `bomberjet`, `fatblimp`, `bombboss`, `bombfuse`) never hurts anybody
  by touching; its size and weapon range are the client's and cannot be changed on the server.
- **`preferredDistance` must not be larger than the weapon range** (range = speed x bullet duration): `chase` and `circle` orbit at
  `preferredDistance`, and a unit that orbits farther than it can shoot circles the player without firing (the robot mines had a range of about 3.3 and an orbit of 7).
- **Bombs and mines.** The flights `kamikaze` and `mine` are the AIs `generic_kamikaze` and `generic_mine`. A kamikaze aims a little ahead of
  the player at 60% of its top speed and **explodes on contact** (`contactRadius`, default 1.4 u): the unit goes and releases its `onDeath`
  (the `bombbarrelboom` ring, 12 slow bullets, damage 1.5), with no XP or loot. The explosion also happens when the player shoots the bomb
  down. `generic_mine` uses the same trigger but neither moves nor shoots. The ring can also come from the bomb's own AI: a `deathSummons`
  line with an AI for `bombbarrelboom` that has `firstShotDelay` 0, `durationSeconds` 1.5 and `excludeFromRoomClear` (`Server\ai\README.md`).
- `periodicSummon.countsForRoomClear` (default true): `false` means the bombs dropped by carriers and blimps do not count toward clearing the room.
- Map fields that dungeon maps use: `chainReaction` `{radius, delaySeconds}` on a unit type (when one unit with it dies, every other unit with it
  within `radius` goes off `delaySeconds` later: Bomb Factory barrels and loose bombs), `aimLead` (`1` = full lead aim), `shotRange`, `guns`,
  `fireRateMultiplier`, `invulnerable`; and the map's `collisions` `[{name, minU, maxU, minV, maxV}]`, solid scenery: every wall sub-cell (3 u)
  whose center is inside the rectangle is closed in the floor message (`Map.AddCollision`, `WriteFloor`), also on tiles without a drawn floor
  (the Nexus has none). Format: `docs/map-format.md`.
- Units of a wave and summoned units hunt the player from the start (`Aggro` is set at creation). When 1 to 3 units are left in a room and
  nothing changes, the chat says which ones, every 30 s.
- The 17 maps are half the width and height they were first made (`"scaled": 0.5`: every u/v multiplied by 0.5 and the drawing resampled);
  enemy flight distances (`preferredDistance`, `aggroRadius`) were not scaled, they are real distances. The script that did it left the
  repository (`docs/dungeons-190828.md`).
- **Loot.** The loot of the dungeon units does not exist in the game (201219). The tables are `loot_tables\dungeon_chest`, `dungeon_chest_big`,
  `dungeon_miniboss` (a class item one tier above, extras, health, scrap) and `dungeon_no_loot` (walls, barrels, bombs, mines, wrecks: an empty
  roll, because an empty `rolls` is rejected by the loader); bosses use `boss.json`; 40 bosses and minibosses use the rates of meowzaDB
  (`loot_tables\meowzadb\`). Tables reload by themselves every 2 s (`Server\loot_tables\README.md`, `docs/items-and-loot.md`).
- Reconstructions: bomb behavior, cadence and loot values.

### Known limits

- Electric Belt and Bullet Belt: 1 hp, hit radius 0, tiny art and bullets that live about 3 u (client data). They cannot be shot or made bigger
  from the server. Electric Belt is invulnerable and does not count to clear a room.
- Slicer and Bouncer have no name in the game: the text exists in the client table (`Texts/en-US/units`) and no cause was found in the server.
- Nexus collision walls use the wall art of territory 37 (`wallTag nexus`). If it has none, the game logs "No walls found" and the colliders still exist.
