# Procedural dungeons

Last reviewed: 20/12/2026.

A procedural dungeon is not one map file: the server makes a layout for each dungeon that starts, from the
**rooms** of a folder (`server\procedural_dungeons\<dungeon>\`) and the settings of the dungeon (two files, `_dungeonassets.json` and `_dungeonhost.json`), and plays it like a fixed map.
Everything here is in English; the launcher texts are translated in `Launcher\lang\pt-BR.json`.

Code: `Shared\Procedural\` (compiled into the server and the launcher: room files, generator, assembler), `Server\Dungeons\DungeonServer.Procedural.cs`
(the layout of an instance), `DungeonServer.Reveal.cs` (fog of war); the tools of the launcher: `Launcher\UI\MapsPage.Procedural.cs` and
`ProceduralHostPanel.cs` (Server), `RoomEditorTab.cs`, `RoomSheetPanel.cs`, `DungeonAssetsPanel.cs` (Room editor), `ProceduralPreviewPanel.cs` (both),
`Launcher\Editor\RoomDocument.cs`, `RoomSettingsPage.cs`, `RoomDoors.cs`, `MapCanvas.Room.cs` (room mode of the Map editor).

## The folder of a dungeon

```
procedural_dungeons\dungeon_bomb\
  _dungeonassets.json    the creator's settings: the look, the unit types, the unit that closes a gate, the geometry limits (follows the release on an update)
  _dungeonhost.json      the host's settings: the AI of the units, the gates, the shape of the dungeon (copied from server\defaults when missing, never replaced)
  start\ common\ loot\ miniboss\ boss\ trophy\      the rooms, one file each, by type
```

The type of a room is the folder it is in; its id is the file name. One start room, a main route of common rooms and minibosses, a boss room at
the end, loot rooms and trophy rooms in branches. `Server\procedural_dungeons\dungeon_bomb\` holds the 20 pilot rooms of the Bomb Factory (the
enemies of the rooms of `maps\dungeon_bomb.json` on plain rectangular floors, two sizes each); any community folder works the same way.
The two tutorial mission dungeons have folders made the same way (`dungeon_forward_base`, 20 rooms; `dungeon_catipede_nest`, 14 rooms;
`docs\tutorial-campaign.md`): their boss rooms must keep the unit the mission counts.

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
  Unit types are the dungeon's (`_dungeonassets.json`); a room that names a type the dungeon does not have is left out of the draw, with the reason.
- `typeOverrides`: `{ "<unit type>": { <fields> } }`, what this room changes of a unit type: its health, its role, what it shoots, its barks... (any field of
  the type except `template` and the host's fields below). The assembler makes the type `r5b2.<type>` of it for that room (the dungeon's type with the room's
  fields on top and the host's AI under it), and everything the room says about the type (enemies, waves, gates, script spawns, `death:<type>`) follows.
- `weight` (how likely among the rooms of its type), `unique`, `name`, `author`, `note`.

A room with an error is left out of the draw (the server logs why; the launcher shows it in red in the Rooms page of the Room editor).

## The two settings files

One for who makes the dungeon, one for who hosts it (`Shared\Procedural\DungeonFiles.cs` merges them into the one object the generator, the assembler and the
server read, and takes it apart again for the launcher's forms). A field in the wrong file is an error that names the right one.

| `_dungeonassets.json` (the creator's) | `_dungeonhost.json` (the host's) |
|---|---|
| name, terrain, territory, key item, `values`, `floor` (the art) | `types.<id>`: the AI (`ai`), the `formation`, what the unit leaves when it dies (`onDeath`, `sequence`, `durationSeconds`, `visualEffect`) and what it summons (`periodicSummon`): the same in every room |
| `types`: every other field of a unit type (what a room may change) | `doors.gates` (`mode` `none` / `bosses` / `random` / `all`, `density`) and `doors.lootGate` |
| `doors.gateType` (the unit that closes a gate) | `generator`: the direction of the route, `mainPath`, `minibosses`, `lootRooms`, `trophyRooms`, `branches`, `corridors` (`chance`, `oneTile`), `loops` (`min`, `max`, `touching`, `reconnectChance`) |
| `generator`: `minRoomTiles`, `maxRoomTiles`, `maxExtentTiles`, the search limits, `corridors` (`straightMax`, `lMax`, `zMax`, `maxBends`), `loops.maxTiles` | |

Every value is optional (the defaults are `Shared\Procedural\DungeonSettings.cs`). A type with no AI or formation in the host's file runs the generic chase, and
*Check dungeon* says so. The AI of a unit is never per room: it is chosen once per dungeon in Server > Maps and dungeons > Procedural. What a room may change is the rest of the
type (`typeOverrides`).

## What the generator makes

The same seed, rooms and settings always make the same layout, on every PC. The start of the map is always the middle of the start room.
**Rooms touch when they can.** `corridors.chance` (the host) is how often a connection that could touch takes a corridor of one tile instead.
**`corridors.oneTile`** (the host, off by default) forces that corridor: every connection of the route and of the branches is a corridor of exactly one tile, a door that cannot be joined that way is not used, and doors that end up touching do not open by themselves. The chance does nothing while it is on. Extra loops still use their own corridor (`loops.maxTiles`). The switch is *Always a corridor of one tile* in Server > Procedural > Corridors and loops; the neighbor drawn on a door of the Room editor follows the same rule.
**The start room has one exit only** (since 0.11.0): the route leaves through one of its doors and no branch or loop uses the others, so they stay wall.
**The last room is a trophy room** (since 0.11.0): behind the boss hangs the biggest trophy room of the folder (the trophy rooms of the branches avoid that size
when a smaller one exists), reached through the boss only (no loop joins it) and required (a boss that cannot carry it makes the route be made again). A folder
with no trophy room has none. For a chest with a time limit in it, put a unit type with `dpsChest` in the room (the Bomb Factory's `bomb_trophy_vault_grand`: the
first shot starts the clock, broken in time it becomes the reward, otherwise the dud with common loot). The rooms are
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

Two places, kept apart, because most people who run a server never make assets (the launcher opens on a welcome page with nothing loaded: PLAY builds the
Client and Server tabs, CREATE builds the editors, among them the Room editor). Nothing in the Server tab makes a room or a dungeon; nothing in the Room
editor starts a server. No step of this is a window: everything is a tab, a sub-tab or a drop-down, and the room itself is edited in the Map editor tab.

### Server > Maps and dungeons (using a dungeon)

The table has, after *In the Nexus* and *Health ×* (which every dungeon has), the switch **Procedural** and one cell, **Map file / Rooms folder**: the map
file of a fixed dungeon, or the folder of rooms of a procedural one. The switch is not offered for an arena or a boss-only dungeon, nor for **The Dig**:
the drill follows one route, so that row stays a map file (`DungeonRescue` in `ProceduralRules`). *Seed* and *Reroll* exist only on a procedural row. The value of the other kind is kept
(switching Procedural back and forth loses nothing), and the server still plays the map file when the folder cannot generate. With a procedural row selected:

| button | what it does |
|---|---|
| Reroll (in the row) | another layout that really generates; its seed goes into the row |
| Use this seed | the seed of the layout in the card at the right goes into the row |
| Procedural settings... | goes to the **Procedural** tab of the page, on this dungeon |
| Open in the Room editor | the Room editor tab on this dungeon; it exists only once CREATE was opened |

The **Procedural** tab is the host's side of a dungeon (`_dungeonhost.json`, its own *Save* and *Restore defaults*; a drop-down picks the dungeon): *Route*,
*Side rooms*, *Corridors and loops*, *Gates* (a slider: no gates, boss and minibosses, some at random, every room), *Units* (the AI or the formation of each
unit type; below the table, as text, what the unit leaves when it dies and what it summons) and *Preview* (the layout drawn tile by tile with the numbers of
the checkpoints, corridors, loops, gates and route, the list of rooms, the real map, zoom and move with the mouse, *Play test this layout*). *Restore
defaults* puts back the release's file, or the gates and the shape of the dungeon to the generator's defaults. The creator's file is never written from here.

### Room editor tab (CREATE: making a dungeon)

A drop-down at the top picks the dungeon (a folder of `server\procedural_dungeons`). **Help** (or F1) opens the help of the tab (`UI\RoomEditorHelp.cs`), the same window as the other editors, with a search box. The pages:

| page | what it does |
|---|---|
| Rooms | the **sheet** of the rooms: one row per type (start, common, loot, miniboss, boss, trophy), every room drawn at the same scale with its doors, a red or yellow dot when the server leaves it out or warns, and at the end of each row an empty frame *+ New <type> room* (a click makes one); click selects, double-click edits, *List* shows the table, a filter by type. *New room...* opens a panel in the page (type, name, size from 2 x 2 to 6 x 6 tiles, the sides with a door) and makes the room; *Copy from a map...* (an area of a fixed dungeon's map becomes a room: its floor, its enemies, and the unit types they use copied into `_dungeonassets.json` after a question); *Edit...* (or a double-click; the room opens in the Map editor tab), *Duplicate*, *Delete*. Three check boxes (off by default, kept in `launcher.json`) add the game's things to the sheet and to the selected room: *Game floor and walls*, *Enemy sprites* (turned the way they face) and *Gates and destroyable walls*; with any on, the sheet draws the rooms bigger (`Editor\RoomPainter.cs`, which draws with the Map editor's canvas). *Shadow and contrast* (off by default) draws the walls and the gates with the Map editor's look (*View > Floor and wall look*: contrast, shadow, outline, edge light), with the art or on the plain plan; the *Floor and wall look* button beside it has the same sliders, and both pages share `map-editor-look.json` |
| Dungeon | the creator's file (`_dungeonassets.json`, its own *Save*): *Look* (name, terrain, territory, key item, the unit that closes a gate), *Limits* (room and layout sizes, corridor shapes, the search limits) and *Unit types* (the base types the rooms may name: id, name, game unit, add and remove; below the table, as text, every field of the type except the host's) |
| Check | reads the folder as the server does, makes 300 layouts, assembles each map and runs the map editor's checks on it, lists the rooms that never come out |
| Preview | the same preview as the Server tab's, for the files as they are saved |
| New dungeon | makes a folder: its two settings files (terrain, territory and floor taken from a dungeon of the game) and one 3 x 3 room of each type, or a copy of another procedural dungeon |

### Room mode of the Map editor (editing one room)

*Edit...*, a double-click, *New room* and *Copy from a map* of the Rooms page open the room in the **Map editor** tab, in *room mode*: the editor that makes
maps edits the room, so it has everything the Map editor has (floor and wall painting, decoration, buildings, enemies and their groups, areas, points, routes,
gates, the Script tab, undo and redo, the pictures of the game). Dragging a room `.json` onto the launcher opens it here when the path is `procedural_dungeons/<dungeon>/<type>/<id>.json`; Save writes it into this server's folder and does not delete the file that was dropped. `File > Back to the Room editor` goes back to the Rooms page, which reads the files again.

How a room becomes a document (`Editor\RoomDocument.cs`): the room is opened as a map-format tree. Its own content is the same sections a map has, and what the
dungeon decides is put in to be drawn: the terrain and the territory (the textures of the floor and the walls), the floor art (`drawingPieces` and its frequencies, `pieceWeights`) and the unit
types (the dungeon's types, with the host's fields, and what the room changes on top of them: `typeOverrides`). Saving takes them out again: the types become
`typeOverrides` again (only the fields that differ from the dungeon's type, objects field by field, and never `template` or the host's fields), the floor
keeps its drawing and pieces, and the room is moved so its lowest tile is 0, 0 (the doors, points, enemies and everything that has a place go with it).
`doors`, `weight`, `unique`, `author`, `note`, the script and everything else of the file stay in the tree, so undo and redo carry them too. The area `hall`
and the point `center` follow the floor while they were the size of it when the room was opened; a room that had no encounter gets an empty one (area
`hall`) so the Enemy tool has a room, and it is not written while it is empty. All 20 pilot rooms open and save back the same, also when moved on the map.

What is different from a map:

| | |
|---|---|
| Tabs | **Room** instead of Map (name, type, weight, `unique`, author, note, the exit of a boss room, the wall thickness, the table of doors with the wall and the gate of each, and the neighbors); *Encounters* instead of Rooms (the encounters of the room); Units, Gates, Objects and Script as in a map; Objects leaves out lines, invisible walls, checkpoints and signs, and Script leaves out variables and steps |
| Tools | **Door** (new): a click on the outer wall of the floor puts a door marker there or takes it away; before the click the map shows which (a see-through door on the wall that would open, orange with the reason when that door would leave the room out of the draw; a cross on the door that would be taken away). No Entrance (the middle of the start room is it), Checkpoint, Line, Sign or Shielded gate (the dungeon decides them, or they need a unit type the room has not); Exit only in a boss room. **Destroyable box** and **Shielded box** put one block of a wall of the dungeon: the room needs no unit type for it, the gate names the game's wall (`Shared\Maps\DungeonWalls.cs`) and a room that does is not left out for an unknown type |
| Units | the types are the dungeon's: nothing is added, copied, deleted or renamed; the game unit and the host's fields (AI, formation, what a unit leaves when it dies, what it summons) are locked; any other field is the room's to change |
| Check | *Tools > Check room* and the first line of the Room tab are the server's own parser (`RoomFile.Parse`): the room is closed by its wall ring, whole tiles, 2 x 2 to 6 x 6, every part at least 2 tiles wide, a door only on a tile on the outside with wall to open and floor behind. The text says why a room is left out of the draw |
| Save | writes `procedural_dungeons\<dungeon>\<type>\<id>.json` (the type is the folder: changing it in the Room tab moves the file); with errors it asks first and writes it anyway if the user wants to go on later; no *Save as* |
| Neighbors | *Show a neighbor on a door* draws, translucent next to the room, a room of the folder the generator could hang on the chosen door, with the corridor that joins them (touching, straight, L or Z; only a corridor of one tile when `corridors.oneTile` is on), and the arrows go through them all; none = the door could never open |
| Play test | the game on a map made of this room alone: its doors closed, you start in the middle, a boss room has its exit (`Core\RoomPlayTest.cs`) |
| Edit the file text | the room file as it would be saved, with waves, gates, script and everything the forms do not draw |

## Release

The release zip carries the whole folder (rooms, `_dungeonassets.json`, `_dungeonhost.json`) in `server\defaults\procedural_dungeons\`, and each file is
created in `server\procedural_dungeons\` when it is not there (`SettingsDefaults`, `docs\recomplauncher.md`). Rooms and `_dungeonassets.json` follow the
release: what an update adds, changes or removes reaches the PC, with a copy of what a creator had changed in `server\_backup` (`ReleaseContent`).
`_dungeonhost.json` is the host's and is never replaced. A shipped room that was deleted stays deleted until a release changes it. `recomplauncher.json` lists the whole folder and the host file of every shipped dungeon
in `saves`, and the release script warns when a host file is missing there.

## Not done

Nothing the room editor lacks is known. A room is edited in the Map editor tab (room mode), which draws inner walls with the Walls tool, puts enemies in any encounter of the room
(the Unit tool's *Room* box lists all of them) and has the Encounters tab with its waves, the gate tools and the Script tab; what no form draws is edited in *Edit the file text*.
Nothing here has been played in the game yet. *(reviewed 23/12/2026)*
