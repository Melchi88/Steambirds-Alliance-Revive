# Procedural dungeons

Written on 1/12/2026 (0.10.0). A procedural dungeon is not one map file: the server makes a layout for each dungeon that starts, from the
**rooms** of a folder (`server\procedural_dungeons\<dungeon>\`) and the settings of the dungeon (`_dungeon.json`), and plays it like a fixed map.
Everything here is in English; the launcher texts are translated in `Launcher\lang\pt-BR.json`.

Code: `Shared\Procedural\` (compiled into the server and the launcher: room files, generator, assembler), `Server\Dungeons\DungeonServer.Procedural.cs`
(the layout of an instance), `DungeonServer.Reveal.cs` (fog of war), `Launcher\UI\ProceduralPreviewForm.cs`, `DungeonSettingsForm.cs`,
`RoomSheetForm.cs`, `RoomEditorForm.cs` (the tools).

## The folder of a dungeon

```
procedural_dungeons\dungeon_bomb\
  _dungeon.json          the settings of the dungeon (the host's: the launcher edits it)
  start\ common\ loot\ miniboss\ boss\ trophy\      the rooms, one file each, by type
```

The type of a room is the folder it is in; its id is the file name. One start room, a main route of common rooms and minibosses, a boss room at
the end, loot rooms and trophy rooms in branches. `Server\procedural_dungeons\dungeon_bomb\` holds the 20 pilot rooms of the Bomb Factory (the
enemies of the rooms of `maps\dungeon_bomb.json` on plain rectangular floors, two sizes each); any community folder works the same way.

## A room (`steambirds-room`)

- `floor.drawing`: the floor in cells (4 x 4 cells to a tile, 3 units to a cell; `#` wall, `.` floor, `-` nothing; the first line is the highest).
  The room is **closed by its own wall ring** (1 to 3 cells thick) and made of whole tiles; every part of it is at least 2 tiles wide (no arm that
  looks like a corridor) and it is from 2 x 2 to 6 x 6 tiles.
- `doors`: markers, `{ id, side: "+u" | "-u" | "+v" | "-v", tile, thickness, gate: "auto" | "none" | "lock" }`. The marker says where the wall may open
  (always the two central cells of the outermost tile on that line, through `thickness` cells) and where it leads out. A door opens only when it joins
  another room or a corridor; at most one exit per tile of a room.
- the room's own content, with **local names** (the assembler gives every name the prefix `r<number>.`): `points`, `groups`, `areas`, `routes`,
  `encounters` (`room`, `area`, `wakes`, `miniboss` / `boss`, `enemies` with `type` and `pos`, `waves`), `gates` and `sideGates`, `decor`,
  `collisions`, a storage carrier in `buildings`, and a `script` (`docs/map-script.md`, "In a room of a procedural dungeon"). The boss room has the `exit`.
- `floor.pieces` (`{ p, q, id, name?, rot? }`: the art of one slot of a tile, two slots to a tile in each direction, `rot` in degrees counterclockwise relative to
  the tile): turned and moved with the room (slot `(p, q)` -> `(-q - 1, p)` per quarter turn, `rot` + 90 per turn), on a tile of the room. The rotation follows the
  map format's rule and has not been seen in the game.
- not in a room: `types`, `lines`, `checkpoints`, `values`, `terrain`, `territory`, `key`, `portalItem`, `quest`, `nextDungeon` (the dungeon decides them).
  Unit types are the dungeon's (`_dungeon.json`); a room that names a type the dungeon does not have is left out of the draw, with the reason.
- `weight` (how likely among the rooms of its type), `unique`, `name`, `author`, `note`.

A room with an error is left out of the draw (the server logs why; the launcher shows it in red in Rooms...).

## `_dungeon.json`

The terrain and territory of the dungeon, the `types` its rooms may name (the same fields as a map's `types`), the `doors` (`gateType`, `gates.mode`
`none` / `bosses` / `random` / `all`, `density`, `lootGate`) and the `generator`: the direction of the route (`any`, `random`, `east`, `west`, `north`,
`south` and how hard it pulls), the main path, minibosses, loot rooms (`lootRooms`), trophy rooms, branches (`perRoom`), corridors (straight 1-2 tiles,
L 1-3, Z 2-3, one tile wide, `chance` of a corridor where rooms could touch), loops (`touching`, `maxTiles`, `reconnectChance`), the room and layout
limits and the search limits. Every value is optional (the defaults are `Shared\Procedural\DungeonSettings.cs`). In the launcher: *Generator settings...*.

## What the generator makes

The same seed, rooms and settings always make the same layout, on every PC. The start of the map is always the middle of the start room. The rooms are
numbered along the route (`0` the start ... the boss) and a branch room is `<route room><letter><step>` (`5b2`: the second room of the second branch
off route room 5; the letters follow the doors from the left to the right of the way the route runs through the room). Every room has a checkpoint
(`r5b2.zone N` areas); the checkpoint of the dungeon is the most advanced one of the players that are in it now and goes back when they do.
In the dungeon: `/room`, `/room 3b2`, `/boss`, `/seed`, `/restart`, `/restart new` (`Chat commands.md`).

## In the game

- `dungeons.json`: `"procedural": true`, `"proceduralFolder": "<folder>"`, `"seed"` (0 = a new layout for every instance) on the entry; in the launcher the
  switch, the Rooms folder, the Seed and Reroll of Server > Maps and dungeons. A dungeon whose folder cannot make a layout is closed (no carrier), and so is a
  procedural dungeon whose **first layout of the run is still being made** (it is made ahead the first time the catalog lists it, at the start of the server, so the
  carrier appears in the Nexus when the log says `layout ready`; later layouts are made ahead too but never close the dungeon again). The launcher does not
  let a dungeon be switched to Procedural while its folder cannot generate (the message says why).
- **Fog of war** (`dungeons.json` `fogOfWar`, every dungeon): the floor and the minimap are told to a player as the plane gets near; in a procedural
  dungeon the way from the start to a room is told when the player reaches it. `docs/dungeon-server.md`.
- **Enemy arrows** (`enemyView`, every dungeon): a player's game only knows the enemies of the room the plane is in.

## The tools of the launcher

Server > Maps and dungeons, with a procedural dungeon selected:

| button | what it does |
|---|---|
| Reroll (in the row) | another layout that really generates; its seed goes into the row |
| Full preview... | the layout drawn tile by tile (numbers of the checkpoints, corridors, loops, gates, route), the list of rooms, the real map, zoom and move with the mouse, Play test of the layout |
| New dungeon... | makes a folder: its `_dungeon.json` (terrain, territory and floor taken from a dungeon of the game) and one 3 x 3 room of each type, or a copy of another procedural dungeon |
| Generator settings... | the form of `_dungeon.json` (the gates are a slider: no gates, boss and minibosses, some at random, every room; the unit table has *Edit all fields...*, every field of a type as text; *Restore defaults* puts back the release's file, or the generator defaults) |
| Rooms... | the **sheet** of the rooms: one row per type (start, common, loot, miniboss, boss, trophy), every room drawn at the same scale with its doors, a red or yellow dot when the server leaves it out or warns, and at the end of each row an empty frame *+ New <type> room* (a click makes one); click selects, double-click edits, *List* shows the table, a filter by type; *New room...*, *Copy from a map...* (an area of a fixed dungeon's map becomes a room: its floor, its enemies, and the unit types they use copied into `_dungeon.json` after a question), *Duplicate*, *Delete*, *Check dungeon...* (reads the folder as the server does, makes 300 layouts, assembles each map and runs the map editor's checks on it, lists the rooms that never come out) |
| the room editor (*Edit...*) | the shape in whole tiles (the wall ring closes by itself), the doors, the enemies, name, type, weight, wall thickness; checked after every change by the server's own parser; **the neighbors**: for a door of the room, every room of the folder the generator could hang there (turned, touching or through a straight, L or Z corridor, with the same gaps), drawn translucent next to the room, with arrows to go through them (none = the door could never open); *Edit as text...* (the whole file: waves, gates, script, decoration, notes); *Play test this room* (the game on a map made of this room alone: doors closed, you start in the middle, a boss room has its exit) |

## Release

The release zip carries `server\procedural_dungeons\` with the rooms; the `_dungeon.json` of each dungeon goes to
`server\defaults\procedural_dungeons\<dungeon>\` and is copied next to the rooms only when it is missing (`SettingsDefaults`), so an update never
replaces the values a host chose in the form. A room of the zip is replaced on an update: a community room goes in its own folder or with its own id.

## Not done

The room editor does not draw inner walls (a room that has them keeps its drawing), and waves, gates and scripts are edited as text (*Edit as text...*), not drawn.
Rooms with several encounters are edited with the mouse only on their first one. The editor is a set of windows of the launcher (Rooms..., the room editor), not a
mode of the map editor tab. Nothing here has been played in the game yet.
