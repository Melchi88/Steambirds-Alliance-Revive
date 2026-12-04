# Walker tutorial ("Training Grounds") and the exit to the Nexus (`Server\Tutorial*.cs`)

Technical reference of the rebuilt tutorial (client 201219.1413). Written on 14/11/2026 (4th version) and reviewed on 29/11/2026 (current names; the code is `Tutorial.cs`, `Tutorial.Commands.cs`, `.Helpers.cs`, `.Instructor.cs`, `.Script.cs`, `.Session.cs`). Based on the Open Beta video (https://www.youtube.com/watch?v=zr8a4QtMWSU, channel Iczel Gaming, 2019) and on the client's `configBinary`.

## Map in a file (v5)
- Since v5, the floor, walls, points, areas, script lines, gates, checkpoints and signs live in `Server\maps\tutorial_walker.json`. The format is in `docs/map-format.md`.
- Since 23/11 the **script is also in the file** (`script` section of `tutorial_walker.json`: spawns, rules, barks, `/step`), run by the `Server\Scripting\` engine (`docs/map-script.md`). `Tutorial.Script.cs` only keeps the crate gates, the exit carrier and the automatic exit; `Tutorial.Host.cs` connects the engine to the session. **Played on 23/11** by a player with a new account: the 8 stages ran in order (hangar, drones, corridor, gas ring, crate, boss gate, boss, exit), with checkpoints, the automatic exit and the dungeon marked on the account.
- The measures below (in tiles a, b) became u = 12a, v = 12b in the file. The profile and the pillar are in the "drawing": 84 rows × 20 columns, si −8..11, sj 0..83.

## No plugin (3rd version)
- The game connects to the server with just `OZY_URL` + `-connecttolocal` (the launcher builds this when it opens the game; before it was `Run game.ps1`, removed on 23/11). The QuieterPlugin plugin is optional to play (client fixes and data export).
- The data the plugin exports lives in `Server\data` (outside git: each player generates their own with `SteambirdsGameFiles.exe`). `GameDataFiles.cs` looks there first, then in BepInEx:
  - `actions_config.txt` (clouds and maneuvers)
  - `units_config.txt` (1641 units)
  - `mapinfo_config.txt` (ClientMapInfo of 10 terrains)
  - `ground_assets.txt`, `portraits_config.txt`
- These files are fixed for version 201219.1413 (the `.txt` files of old plugins, with Portuguese words, must be rewritten).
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
- The tutorial adds 1 event per sign: `repeatEvery_1` + PlayerNearPos(x, y, radius) → `lore_text_relative_pos` (key, LoreTextClient). It works without the server's LoreText entity, which never showed up. Since v5 the event is built by `Maps.AddSigns` from the map's `signs`.
- Text rotation: `Quaternion.Euler(0, 0, rot)`. The LoreTextClient prefab already comes out diagonal to the floor with rotation 0 (confirmed in the test: with 45 the text stood upright on the screen). The signs use **0**.

## Dark look (abyss around)
- A cell with no tile: the client draws the floor of the default territory (grass/water, white clouds), and the tutorial looked like daytime.
- Now there are "void" tiles up to 4 tiles around all the floor (`floor.voidMargin` 4 in the map): territory 63 (dungeontutorialwalker), pieces with `territoryIDOverride` 74 (dungeonsky, groundTag `_none_`), asset 0, no walls.
- Result: light, fog, blue clouds (firecloud) and the purple of the tutorial minimap, without floor. Confirmed in the 3rd version test.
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

## Exit
- Exit portal (flags 2|4) → `SendMarkDungeonFinished` + `ServerSendMeThroughPortal` → `ClientPortalResult` + `ClientSwitchToServerWithPlane`.
- **Cause of the "vanished" carrier (found in the 4th version):**
  - The spawn went with only position and rotation.
  - The client extrapolates server entities with `position + velocity × time` (UnitUpdateCollection.Extrapolate). Without the velocity field, it uses the FieldUpdate "unset" value (1234567.9; −1234567.9).
  - Since the Portal has `minUpdateInterval` 1000, the extrapolation is not limited: the carrier walked off diagonally (+x, −y), down the corridor. The player saw it "down there", near the ring.
  - Now the spawn (`WorldObjects.cs`) always sends the velocity (0, 0) (mask 1|2|4).
- Safety exit kept: 90 s after the portal, or `/leave` after the boss, the server marks the tutorial and sends the player to the Nexus (wired in `Program.Transfers.cs`).

## Chat commands (tutorial)
`/step N` (1 drones, 2 ring, 3 crate, 4 boss gate, 5 portal), `/portal`, `/leave`, `/restart`, `/tutorialhelp`. `/restart` also picks up the new map if the file changed.

## Pending
- Check in the game that v5 (map in a file) came out the same as v4.4 (played from start to finish on 23/11).
- The crate drops one of the three tier 1 engines (`tutorial_walker_chest`; the tier 999 speed engine is not in it) and XP already exists (`docs/items-and-loot.md`, `docs/progression.md`); the crate still needs a check in the game. Nexus: see `docs/nexus-rebel-city.md`.

- The map file is chosen by `tutorialMap` in `dungeons.json` (default `tutorial_walker`; 24/11, "Maps and dungeons" screen of the launcher). A new version must keep what the script uses (checked when the map is read).
