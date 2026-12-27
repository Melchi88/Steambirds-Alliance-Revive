# Walker tutorial ("Training Grounds") and the exit to the Nexus (`Server\Tutorial*.cs`)

Last reviewed: 20/12/2026.

Technical reference of the rebuilt tutorial (client 201219.1413). The code is `Tutorial.cs`, `Tutorial.Commands.cs`, `.Helpers.cs`, `.Host.cs`, `.Instructor.cs`, `.Script.cs`, `.Session.cs` and `.Versions.cs`. The map is based on the Open Beta video (https://www.youtube.com/watch?v=zr8a4QtMWSU, channel Iczel Gaming, 2019) and on the client's `configBinary`. The missions that come after it: `docs/tutorial-campaign.md`.

## Map in a file
- The floor, walls, points, areas, script lines, gates, checkpoints and signs live in `Server\maps\tutorial_walker.json`. The format is in `docs/map-format.md`.
- The **script is in the file too** (`script` section of `tutorial_walker.json`: spawns, rules, barks, `/step`), run by the `Server\Scripting\` engine (`docs/map-script.md`). `Tutorial.Script.cs` only keeps the crate gates, the exit carrier and the automatic exit; `Tutorial.Host.cs` connects the engine to the session. A new account played it from start to finish: the 8 stages ran in order (hangar, drones, corridor, gas ring, crate, boss gate, boss, exit), with checkpoints and the automatic exit.
- The measures below (in tiles a, b) became u = 12a, v = 12b in the file. The profile and the pillar are in the "drawing": 84 rows × 20 columns, si −8..11, sj 0..83.

## No plugin needed
- The game connects to the server with just `OZY_URL` + `-connecttolocal` (the launcher builds this when it opens the game). The QuieterPlugin plugin is optional to play (client fixes).
- The data the plugin exports lives in `Server\data` (outside git: each player generates their own with `SteambirdsGameFiles.exe`). `GameDataFiles.cs` looks there first, then in BepInEx:
  - `actions_config.txt` (clouds and maneuvers)
  - `units_config.txt` (1641 units)
  - `mapinfo_config.txt` (ClientMapInfo of 10 terrains)
  - `ground_assets.txt`, `portraits_config.txt`
- These files are for version 201219.1413: `SteambirdsGameFiles.exe` writes them again from each player's own copy of the game.
- To turn BepInEx off: rename `winhttp.dll` in the game folder.

## What exists in the client and what was only on the server
- `Dungeons/dungeon_tutorial` and the units' AIs **are empty** in every version checked (201219.1413, 190828.2045, 190426.2227). The video is the only source of the map.
- Texts:
  - Signs `newtutorialwalkergroundsign1..10` and `6_2` come from the `lore` table.
  - Sign `11` ("Basic training: COMPLETE!") comes from the `portal` event of the ClientMapInfo.
  - Barks (`bark`) go through `ClientShowUnitChat` (7332), format 4, with the portraits `sergeant` / `bosscat`.
- Portal (prefab 11): with the dungeon type empty, the art is `PortalCarrierPrefab` (carrier). In the 2019 video, the tutorial sent you to "Gull Mountain"/City Ruins.

## ClientMapInfo (`MapInfo.cs`)
- Copper format (Lidgren, bits LSB first): string autoRespawn, short nKeys + strings, short nEvents + events, 3 bools.
  - Event: string trigger, once_key, timeout_key, varint duration, bool + condition, int nReactions, reactions (3 strings + 4 floats).
  - Condition: int code, string name, 3 floats, int nSub + sub.
- Condition codes: And 1, Not 3, InventoryOpen 9, LowHealth 10, OnceKeySet 14, NotOnceKeySet 15, ApplicationFocused 18, **PlayerNearPos 31** (x, y, radius).
- Time triggers: `repeatEvery_N`, `each_N`, `onceAfter_N`, `after_N`. The position of these triggers is 0, so `lore_text_relative_pos` uses F0/F1 as an absolute position.
- The per-terrain record (`MapInfo`) reads the original bytes, adds events and rewrites.
- The tutorial adds 1 event per sign: `repeatEvery_1` + PlayerNearPos(x, y, radius) → `lore_text_relative_pos` (key, LoreTextClient). It works without the server's LoreText entity, which never showed up. The event is built by `Maps.AddSigns` from the map's `signs`.
- Text rotation: `Quaternion.Euler(0, 0, rot)`. The LoreTextClient prefab already comes out diagonal to the floor with rotation 0 (confirmed in the test: with 45 the text stood upright on the screen). The signs use **0**.

## Dark look (abyss around)
- A cell with no tile: the client draws the floor of the default territory (grass/water, white clouds), and the tutorial looked like daytime.
- Now there are "void" tiles up to 4 tiles around all the floor (`floor.voidMargin` 4 in the map): territory 63 (dungeontutorialwalker), pieces with `territoryIDOverride` 74 (dungeonsky, groundTag `_none_`), asset 0, no walls.
- Result: light, fog, blue clouds (firecloud) and the purple of the tutorial minimap, without floor. 
- The tutorial's `groundFloorHeight` inherits 19 from `default`.

## Scale
- 1 px of the minimap (1080p) ≈ 1.1 units (walker speed 3 un/s). The gate in the video is 4 crates from wall to wall.

## Layout (sub-cells of 3 un; si = 4a, sj = 4b; middle at si = 2)
- Floor: tiles a −1..2, b 0..17, plus the arena a −2..3, b 17..21.
- Profile (free width in sub-cells, per row sj):

| sj | Width | Section |
|---|---|---|
| 1–9 | 6 | starting room (pillar at si 1–2, sj 7) |
| 10 | 4 | |
| 11–23 | 6 | hangar |
| 24 | 2 | |
| 25–30 | 4 | anteroom |
| 31 | 2 | wall `tutorialwall0` |
| 32–41 | 4 | |
| 42–47 | 6 | ring |
| 48–56 | 4 | |
| 57 | — | gate (4 crates) |
| 58–66 | 4 | |
| 67 | — | boss gate |
| 68–82 | 8, 12, 14, 16×9, 14, 12, 8 | arena (48 × 45 un) |

- Crate walls: rotation 0, at the center of the sub-cell, with no wall underneath (the `WallCollider` comes from the `isWall` unit).
- Boss at (0.5; 19.9); carrier at the center of the arena (0.5; 18.9).

## Enemies
- Pre-placed and still (asleep); they wake by proximity, by the script or with a shot. The tutorial is private (one world per player) and sends all the enemies to the client, without the `enemies.viewRadius` view radius.
- Hangar: **5 Training Turrets** (`tutorialcannon`) on the left wall.
  - **`fixed`** behavior (today the AI `generic_fixed`): it does not turn, it shoots with the unit's rotation + the weapon's angle. They are invulnerable, with range 40.
  - Position: a −0.125; b from 3.375 to 5.375, every 0.5. **Rotation 315 (facing +b).**
  - The `tutorialcannon` weapon has multiBullets 2 and **multiSpread 180**: the two bullets leave at −90° and +90° of the front (GunWielder: mountRotation − spread/2·(n−1) + ownerRotation), so they cross the room in both directions of a.
  - The art (TutorialEnemyTurret) has the barrel at +90° of the front. With rotation 45 (3rd version), the bullets went along the corridor.
  - They wake at b ≥ 2.9, one every 0.35 s (staggered bursts), and sleep at b ≥ 6.3.
  - Weapon: mode 7, 0.85 shots/s, speed 2, 10 s, damage 0.01.
- Drones 1 (anteroom, wake at 9 un) and drones 2 (wake when the wall falls).
- Ring of 14 gas drones, with a 70° opening at the entrance.
- Supply crate.
- Boss: created at "Prepare yourself!".

## The other versions
The client asks for a training by its terrain (`ServerSendMeToTutorial`): the basic one of the plane's class, and, from Rebel City, the second one of a class flown for the first time (`doesSpawnAdditionalTutorials`). `Server\Tutorial.Versions.cs` plays the one that was asked for:

| Terrain | Who | Map | Signs, lines |
|---|---|---|---|
| `DungeonTutorialWalker` | walker-type classes, basic | `tutorial_walker.json` (or `dungeons.json` `tutorialMap`) | `newtutorialwalkergroundsign*`, `newtutorialally*` |
| `DungeonTutorialWalker2` | walker-type, second | `tutorial_walker2.json` | `newtutorialwalker2groundsign*`, `newtutorialwalker2ally3` |
| `DungeonTutorial` | planes, basic | `tutorial_air.json` | `newtutorialgroundsign*` |
| `DungeonTutorial2` | planes, second | `tutorial_air2.json` | `newtutorial2groundsign*`, `newtutorial2ally*` |

Reconstruction: no layout of the last three was found, so they reuse the walker's course and script with their own texts and units; the planes' corridors are one sub-cell (3 units) wider on each side, because a plane does not stop. Only the two basic ones lead to the First Mission. Not played in the game.

## Exit
- Exit portal (flags 2|4) → `SendMarkDungeonFinished` + `ServerSendMeThroughPortal` → `ClientPortalResult` + `ClientSwitchToServerWithPlane`.
- **First mission.** The game's quest `tut_01` ("First Mission", `Quests/quests_tutorial`) is kill 3 of `trainA01` (the texts call it Scavenger Convoy) in the open world, and the talk `tut_01_complete` then sends the pilot to Rebel City. Leaving the tutorial with that mission still open goes to the open world (`LeaveTutorial` in `Program.Transfers.cs`), not the Nexus. The carrier is aimed at the world. An account that already finished the mission, or a world that cannot be built, still goes to the Nexus. Accounts that finished the walker before this mission existed are not pulled back; `/reset_tutorial` or playing the tutorial again starts it. See `docs/quests.md`.
- The exit carrier's spawn always carries a velocity of (0, 0) (`WorldObjects.cs`): without it the client extrapolates a server entity with the "unset" value and the carrier walked away down the corridor.
- Safety exit: 90 s after the portal, or `/leave` after the boss, the server marks the tutorial and leaves by the same path as the carrier (the open world while the first mission is open, otherwise the Nexus; wired in `Program.Transfers.cs`).

## Chat commands (tutorial)
`/step N` (1 drones, 2 ring, 3 crate, 4 boss gate, 5 portal), `/portal`, `/leave`, `/restart`, `/tutorialhelp`. `/restart` also picks up the new map if the file changed.

## Pending

- The crate drops one of four tier 1 engines (`tutorial_walker_chest`: speed, destruction, power, repair) and XP already exists (`docs/items-and-loot.md`, `docs/progression.md`); the crate still needs a check in the game. Nexus: see `docs/nexus-rebel-city.md`.
- The map file is chosen by `tutorialMap` in `dungeons.json` (default `tutorial_walker`; Server > Maps and dungeons). A new version must keep what the script uses (checked when the map is read).
