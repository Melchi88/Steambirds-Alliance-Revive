# Open world (terrain `Basic`, ServerRole.World)

Status (22/11/2026): tested in the game (the Nexus portal, the floor, the zones, enemies, carriers and the launcher map worked). Also tested with a test client that speaks the game's messages (joins port 1114, receives and
parses the whole floor, region names, enemies and carriers; the Nexus portal switches the plane to the world).
Code in `Server\World\`, settings in `Server\world.json`, port `worldPort` (1114) in `network.json`.

## What the client brings and what was rebuilt

The client has the data structures (`WorldLayout`, `GroundAssetContainer`, `TerritoryTileSerializer`) and the tables in the
`configBinary`, but the program that filled the map ran on the original server and is in no client build (`island` and
`named_spawn_rules` are empty files, like the Nexus map).

| From the client's data (exact) | Rebuilt (reconstruction) |
|---|---|
| `territories` -> `Basic`: `originElevation` 100, `distancePerElevation` 8.575, disk radius 24.5 to 61.25, `maxAllowedOverlapOnSubterritory` 0.9, `islandRequiredPreTerritories` beach, the regions and their elevation bands, `tier`, `secondsPerStandardEnemyIn10x10`, wall `strip` rules | Where the land is: disks placed at random from the seed (`landFraction` of `world.json`), each disk a variant of the region at its center |
| `territoryTiles`: IDs, `continuityGroup`, `closeCanyonGroup`, `groundTag`, `cliffTag`, `fenceTag`, `scatterTag`, scatter probability, scale and rotation (with `basedOn` inheritance) | Wall strips: how the `strip` numbers (distance, length, straightness) are laid out on the 3-unit wall grid |
| `groundAssets` + `ground_assets.txt`: IDs, weights, flips of every floor piece | Which enemies live in which region and where (`WorldEnemyPools`, spawn sites) |
| Canyon floor between regions (`WorldLayout.MakeWideCanyons`) and the choice of the floor pieces (`PlaceGroundAssetsForCell`, `FourPieceTileUtils`): ported from the client code | Dungeon carriers: which one, where, for how long |

## Flow

1. **Way in:** the Nexus sends a Portal (prefab 11, flags `2`, dungeon type `Basic`) at `world.json` > `nexusPortal` (default `u 72, v 9`, just past the Mission Transport carrier); flying into
   it sends `ServerSendMeThroughPortal`, answered with `ClientPortalResult` and `ClientSwitchToServerWithPlane` to port 1114.
   `/world` does the same from anywhere.
2. **Welcome:** role `1` (World), terrain and scenario `Basic`. The map is built here when the world is empty (about 100 ms for
   a seed, `WorldGenerator`), and kept while at least one player is in it. The last player to leave discards it.
3. **Floor:** `ClientReceiveTerrainTiles` in chunks of 200 tiles, the nearest to the spawn point first (about 9000 tiles,
   300 KB). The client adds every chunk to its grid.
4. **Spawn:** `world.json` > `spawn` (the center of the starting beach), a few units apart for each player.
5. **While playing** (`WorldServer.Tick`, every 0.5 s):
   - region name: `ReceiveCurrentSubterritoryName` (`62683`) with the base name (`beach`, `lowlands`, `midlands`, `highlands`,
     `mountains`, `highmountains`, the keys of `Texts/<lang>/territories`) when it changes;
   - enemies: spawn sites near the players (see below);
   - carriers: every `carriers.everySeconds` one open dungeon of `dungeons.json` gets a carrier on free land, for
     `lifetimeSeconds` (the client shows the countdown); the chat says the direction. `ServerSendMeThroughPortal` on a carrier sends
     the player to that dungeon, which returns to the Nexus as always.
6. **Other players:** the relay (`PlayerRelay`, room `world`) already sends every plane to every client, at any distance. The green markers on the ring around the local plane are the client's radar (`Radar`). Outside the Nexus the client hides a player who is not in the squad (`GameClient.IsUnitSquadVisible`) and anyone past `radarPlayerCutoff`, and it caps how many non-friends it draws. The server puts the players of a room in one squad (`Server\Social\Squads.cs`), which is the game's own way past the first filter, and the plugin (1.28.0 as `WorldPlayerRadar.cs`, since 1.31.0 `QuieterPlugin\GameConfigTweaks.cs`, `[Fixes] PlayerRadarAnyDistance`) sets the distance cutoff and the cap in the game's config to "no limit" in every map, so every player on the map is a green marker in the direction they are. A player who is on the screen is still the plane itself. A friend keeps the game's star and a flockmate keeps the game's other color. Dungeons keep the game's own rules. Off with `Fixes` / `OpenWorldPlayerRadar`.
7. **Way out:** the menu's "Return to Rebel City" (`ServerSendMeToNexus`) or `/leave`.

## The map (`WorldGenerator`)

- `sizeScale` of `world.json` (default 2) sets the radius: 650 x scale, so 1300 units and 217 x 217 cells of 12 units. The client sizes its tile grid from the radius of the welcome message (`WorldServer.RadiusFor`), and every region band grows with the scale (elevation uses distance / scale), so the layout is the same, only bigger, with more islands. The grid is the client's (rotated 45 degrees, `Ground.cs`); only the cells whose center is inside the
  circle exist; the last 36 units are water.
- Elevation falls with the distance from the center: `100 - distance / 8.575`. Bands: beach 92..100 (about 0..69 units), lowlands
  72..92, midlands 51..72, highlands 31..51, mountains 18..31, highmountains 0..18 (past the land limit, so rare or none).
  Each band has variants (`lowlands`, `lowlands2`, `lowlands3`): the variant of a disk is random.
- Land = disks of radius 24.5 to 61.25 until `landFraction` of the circle is land; a disk may overlap existing land up to 90%.
  The start is one big beach disk and a ring of six more. (This is the `"random"` layout; the default `"rings"` and the
  `"original"` layout give every cell of land a zone, see below.)
- Canyon floor (`canyonFloor`) takes the cell between two regions of different `closeCanyonGroup` (the cell of the higher tile ID),
  so every island except the beach has a one-cell canyon ring. Cliff pieces appear where the `continuityGroup` changes.
- Walls: strips of 3-unit sub-cells inside each region that has `wallPlacement: strip`; none within 36 units of the spawn point.
- The floor pieces are chosen with a seeded generator per cell, so the same seed gives the same world.
- Since 0.10.0 the weighted pick of the pieces and the scatter roll live in `World\WorldFloorLook.cs`, which a map that is not the open world can use too (`floor.worldTile` in the map file, `docs/map-format.md`: an arena or a dungeon with the ground of a biome or a boss zone). The world generator calls the same functions, in the same order, so a world of a given seed is the same as before (checked: three seeds, 1135 scatter pieces, the tiles hash the same with the code before and after).

## Enemies (`WorldEnemyPools`, `WorldServer.Sites.cs`)

- The game's units are filed by region: `Units/01 - Beach`, `11/12/13` lowlands, `21/22/23` midlands, `31/32/33` highlands, `41`
  mountains, `51` highmountains. The first digit is the band and the second the variant (`lowlands2` -> `12`). `GRP<n>_x` +
  `GRP<n>_xleader` are a group, `SLO<n>_x` / `SLO-x` / `SOL<n>_x` a solo enemy (so are `SPC`, `HVY`, `XXX_` and `unit_` files: each unit comes alone), `BOS` bosses and their parts (a boss is created only when the host asks, see
  "Lists, bosses and requests" below). Helpers of other units
  (controllers, grenades, clones, exploders...) and what units fire (names ending in missile, bomb, laser, fireball, hammer...) are left out by name.
- A region has "spawn sites" on a jittered grid (`siteSpacingTiles`). A player within `spawnRadius` makes the site create one
  group (a leader and followers, or one solo) of the region's pool, asleep: it wakes when a player is within `wakeRadius`, or on a hit.
  Farther than `despawnRadius` from every player the group is taken away. After the group dies the site rests
  `secondsPerStandardEnemyIn10x10 x enemies x respawnScale`.
- No site is placed within `spawn.safeZoneRadius` of the spawn point (30 units; it was 70 until 0.15.0, which covered the whole starting beach,
  about 68 units wide in the `rings` layout, and left City Ruins with no enemy). A biome that ends up with no site has no enemies and cannot
  keep its `minimum`; the Map tab's *Spawn sites* layer counts the sites per biome and warns about a biome with none.
- The type is `world/<template>` (the game's unit, free to roam, no area limit). A unit with no AI picked for its biome runs `generic_chase`. Biome lists, exact group counts, `generic_orbit_leader` and the boss formations are in *Lists, bosses and requests* (`world-enemies.json`, `formations.json`, `Server/ai/brains/world`).
- The server limit is 140 enemies per instance; `maxAlive` (100) stays under it.

### What each client is told about (`Enemies.Interest.cs`, `viewRadius`)

The client draws an arrow at the edge of the screen for **every** enemy it knows (`Radar.GetRadarEntities` has a distance cutoff
only for other players, `radarPlayerCutoff`), so telling everybody about every enemy within `despawnRadius` (260) filled the screen
with arrows. The original server did not do that: the client's own PVS code (`PVSCollection`, `EntityDescriptor.visibleRadius`,
`GlobalConfig.networkCutoff`) sends a unit only to the viewpoints within its radius. The open world does the same with
`enemies.viewRadius` (default 90, just above `wakeRadius`):

- Each tick, for every player with a plane, an enemy within `viewRadius` of it is sent with the normal spawn message and is
  remembered in `Instance.Known[peer]`. One that is beyond `viewRadius` + 15% (at least +8 units, so it does not flicker at the edge) is
  taken away with a kill message of the "vanished" kind (`Fizzled`, no explosion), which also removes its arrow.
- Updates, shots and kills of an enemy go only to the players who know it. The turrets and mines of a player stay known to the owner
  at any distance (the engineer's teleport to a turret needs them).
- `viewRadius` 0 turns it off (everybody gets everything, as before). It is read every tick, so editing `world.json` applies at once.
  Dungeons and the tutorial do not ask for it and keep sending everything. It is a reconstruction: the value of `networkCutoff` is in the
  game's config but not read here.

## Tests

- `world.json` is created on the first start; `/worldinfo` and `/carrier` help to see what the world is doing.
- To check the generator without the game: build `Server`, then a small program that references `SteambirdsServer.csproj`, sets the
  current directory to `Server` and calls `ConfigBinary.Load`, `WorldData.Load` and `WorldGenerator.Build`.

## Edge of the world (`edgeMode`)

What happens to a plane that flies out of the world is the host's choice, `world.json` > `edgeMode` (Server > Open world > World settings,
"At the edge of the world"; applies at once). The server checks ten times per second (`WorldServer.Edge.cs`):

| `edgeMode` | Behavior |
|---|---|
| `"wall"` (default) | An invisible wall. Every wall tag of the client has art, so the border is kept by the server: a plane closer than `edgeMargin` (24) units to the border is put back 14 units inside with no velocity (`ClientTeleportToCoordinatesAfterTime`), and the chat says so every 8 s. It is a soft wall: the plane crosses a few units before the server notices (a client with a very high ping crosses more). |
| `"nexus"` | No wall, the way players remember the original server: the plane may cross the border; the chat warns it ("You are leaving the world...", every 8 s) and a plane that goes `edgeNexusDistance` (20) units past the border is sent back to Rebel City 1.5 s later, through the same list as the other players the world sends away (`Session.Returns`). The 20 comes from the original server's "off map" rule (`WorldMaker.IsPlayerOffMap`, radius + 20); the consequence of that rule is not in the client, so sending the player to the Nexus is a reconstruction. |
| `"none"` | No limit: nothing is checked and the plane flies on. Every map lookup of the world is bounds-checked (`WorldMap.InGrid`), so this breaks nothing; there is just nothing out there. |

`edgeMode` replaced the old switch `edgeWall` (true = the wall, false = no limit). An older `world.json` is rewritten once when the server
starts (`WorldSettingsUpgrade.cs`): only the `edgeWall` line (and the comment above it, if the host left it as it was) changes, to the
same behavior as `edgeMode`, and `edgeNexusDistance` is added under `edgeMargin`. If the file cannot be written the server still honors the old key.

## Nexus carriers (22/11)

`dungeons.json` > `nexusPortals` now starts at `u -18, v -21` with a `step` of 15 (half of the old values). The portal of the open world is
at `u 72, v 9` (`world.json` > `nexusPortal`).

## Rings layout (05/12, 0.12.0, default)

`world.json` > `layout` is `"rings"` by default (`WorldRings.cs`). The world is concentric rings, and the tier goes up from the center
outward:

| Ring (elevation band of the game) | Zones | Share of the land |
|---|---|---|
| beach 92..100 (center, spawn) | City Ruins | about 1% |
| lowlands 72..92 | Mecha Hunting Grounds, Local Guard Post, Poison Farms | 7% |
| midlands 51..72 | Dog Base, Graveyard, Fishing Zone | 16% |
| highlands 31..51 | Robot Factory, Hospital Area, Egyptian Dig | 24% |
| mountains 18..31 | Noble Estates | 19% |
| highmountains 0..18 (edge) | Imperial Palace | 33% |

- **Sources.** The game's own data: each region's elevation band and the elevation that falls from `originElevation` at the center
  with the distance. The developers' blog post "Background, Background" (steambirds.com, 25/12/2016) shows the world as "a giant
  pancake" of ragged concentric rings with a dark center. The post does not name the colors.
- **Rebuilt: the scale.** The band widths keep the game's proportions, but elevation 0 is put at the edge of the land, so every band
  (Imperial Palace too) is on the map. At the default `sizeScale` 1.3333 that is 8.31 units per elevation point, against the game's
  8.575. With the game's exact scale and the client's radius of 650, the land would end inside the mountains band. The outer rings
  are large because a ring's area grows with its radius.
- **Rebuilt: the borders.** Each point is moved by a smooth two-octave noise before its elevation is read. The noise fades out
  inside the inner 20% of the land, so the beach stays round around the spawn.
- **Rebuilt: the variants.** In a ring with several variants, a point takes the variant whose site on the Sergeant's map
  (`WorldZones.Original`, below) is closest in compass angle, with a small noise on the angle. So Mecha Hunting Grounds is north,
  Local Guard Post east, Poison Farms south-west, Graveyard west, Fishing Zone east, Dog Base north and south, Egyptian Dig north-west,
  Hospital Area south-west and Robot Factory south-east.
- The map keeps its elevation scale (`WorldMap.UnitsPerElevation`), which the live World map tab and the position chat command use.

## Boss arenas (05/12, 0.12.0)

Code: `Server\World\WorldArenas.cs` (called by `WorldGenerator` after the zones are laid out, before the canyons and walls).

**From the game:**

- `territories` > `Basic` lists 19 hidden regions next to the twelve zones. Each has `minElevation`/`maxElevation` 1000, so the
  elevation bands never pick it, plus `sortOrder -1`, `secondsPerStandardEnemyIn10x10 0` and `maxBossEnemies 0`. Eleven of them
  belong to the world bosses: `ufoboss` (Ambassador, `ufo`), `solarisboss` (Ra Generator, `solarissun`), `sprinklesboss`
  (Noble Politician), `notraboss`, `hypnotistboss` (Lobbyist), `pharaohboss`, `teslahqboss`, `gargantuaboss`, `crawlerboss`,
  `clockboss` and `tankboss`. These are also the 800-unit entries of `islandQuestEnemies`. The others (`nobleboss`,
  `industrialboss`, `militaryboss`, `egyptianboss`, `fireboss`, `iceboss`, `thiefboss`, `highlandsboss`) look like dungeon boss rooms; `egyptianboss` is the arena of the event bosses Kai, Jinn and Rei (Event bosses, below).
- Each has its own `territoryTiles` entry (IDs 46 to 56): its own `continuityGroup`, so the client draws cliffs all around it,
  and `closeCanyonGroup` `_any_`, so it has no canyon ring. It also has its own floor set in `ground_assets.txt`
  (`<boss>_center`, `_cliff_inside`, `_cliff_outside`, `_cliff_side`), walls, scatter pieces (`solarisboss_decor_01`,
  `ufoboss_decor_01..03`, `notraboss_acid_01/02`...), fog, ambient light and cloud colors.
- The client's `BossSpawnConfig` (read from the IL of `Assembly-CSharp`) has these fields:
  - `boss`
  - `minDistanceBetween` (default 150)
  - `maxOnMap` (default -1)
  - `subterritory`
  - `subterritorySize` (default 2)
  - `additionalRadiusToClearNearbySpawning`
  - `walls`
  - `layout`, an `ASCIIMap`

  `SetpieceBossSpawnConfig` adds `targetTerritories` and `minor`. `IslandConfig` holds `setpieceBosses`, `eventBosses`,
  `questSetpieces` and `popupSetpieces`. `WorldLayout.PlaceMap` writes a layout onto the wall grid around its `o`:
  `W` is a wall, `.` (exterior) and `-` (interior) clear the wall in the "Exclusive" mode, and `s` is the start.
  `WorldMaker.PushWallsToSubterritory` and `FindWallCellsNearSubterritoryBorders` fix up the walls along the border.
  So the original server stamped the boss's region under the boss and its wall layout on top. The values were in the `island`
  config, which is empty in every client build. The subclass of `WorldMaker` that did the work is not in the client.

**Rebuilt:**

- **Which region goes with which boss.** It is the hidden region whose name without `boss` starts the boss's unit name
  (`ufo` → `ufoboss`, `solarissun` → `solarisboss`, `clockboss` → `clockboss`). The arenas go to the bosses each zone keeps
  (`WorldEnemyLists.Minimums`, the boss choices of the zone plus the host's boss).
- **Shape.** An arena is a square of whole 12-unit cells, with its sides along the floor grid. That grid is turned 45 degrees
  from x and y, like every cliff of the game, so on screen and on the launcher's map the square is a diamond. No client code reads
  `subterritorySize` (the code that used it ran on the original server only), so the original shape is not known. A square is the
  closest guess: the size is a whole number, unlike the game's disk radius and its clear radius, which are decimals, and the
  ASCII layouts are rectangles. (Before 05/12 the arenas were disks.)
- **Size and spot.** The side is `bossArenaSize` units (36, so 3 x 3 cells), rounded to whole cells. The square's middle cell is a
  random cell of the boss's zone, with a cell of the zone all around the square, out of the spawn's safe zone, and at least
  `bossArenaMinDistance` (150) from the other arenas.
  When no such spot exists, the arena takes the spot most inside the zone (at least 60%) and the log marks it "squeezed".
  The arena's cells take the boss's tile kind but keep the zone: the region name on the screen, the tier and the enemy lists
  are the zone's. (The game has no text for the hidden regions.)
- **Walls.** The zone's wall strips skip the arena. There is no layout by default, because the original ones are lost.
  `bossArenaBosses.<unit>.layout` draws one: rows of characters, one per 3-unit wall sub-cell, rows along +b and columns along +a
  of the client's grid. `W` is a wall, `o` the center (the middle of the drawing when there is none), a space keeps what is
  there, and any other character clears the wall.
- **Spawns.** Each arena has one spawn site at its center. A boss with an arena in its zone only spawns there (still asleep until
  a player is within `wakeRadius`). Other kept units and ordinary groups never use it, and no ordinary site is placed within one
  cell of an arena. Dungeon carriers stay out of arenas.
- `world.json`:
  - `bossArenas` (on/off)
  - `bossArenaSize` (side in units, 24 to 240)
  - `bossArenaMinDistance` (0 to 600)
  - `bossArenaBosses` (per boss unit: `size`, `tile`, which is another `territoryTiles` name or `none`, and `layout`)

  The first three are on Server > Open world > World settings. A change builds the waiting world again.
  `world-map.json` lists the arenas (`arenas`: boss, tile, zone, x, y, size, cells), and the launcher's World map draws each square
  with the boss's name.
- Tested 05/12 on seed 201219 (rings, default size), with the squares of 36 units (3 x 3 cells): all 11 arenas were placed inside their zones,
  none squeezed, no floor piece was missing, the world built in 148 ms, and the launcher's map shows them. Not played in the game yet.

## Island mission: the guards of Meowza (05/12, 0.12.0)

Code: `Server\World\WorldServer.Meowza.cs`.

**From the game:** on the world server the client builds the mission by itself (`ActiveQuestUI.SetupIslandQuest` /
`UpdateIslandQuest`, texts `quest_island_*` of `Texts/en-US/ui`): "Free <zone> from Imperial control", reach level
`questIslandQuestRecommendedLevel`, "Kill N remaining bosses guarding Meowza", "Take down the Great Leader Meowza". N is
`GameClient.NumWorldBossesRemaining`: `bossesRemaining` of `ClientWelcomeMessage`, then each `ClientSetNumBossesRemaining`
(`18380`). The goal is ticked at 0. The last goal is ticked by `ClientReceiveIslandQuestNotification` (`54199`, `int` = `QuestNotifyType`:
New, Completed, Failed, Cancelled), which the server sends since 0.13.0 (see "The notice `54199`" below).

**Why it did not show, and the fix:** the `global` config of build 201219 has `completelyDisableIslandQuests: true` (next to
`restartOverworldInsteadOfMeowza: true` and the `triggerFinalPhaseAfterTimeout*` timers, which only the original server read): the
game turned the mission off before it closed. With that flag `QuestManager.GetConnectedIslandQuestId` returns null and the
mission never draws. The plugin (1.29.0 as `IslandMission.cs`, since 1.31.0 `QuieterPlugin\GameConfigTweaks.cs`) sets the flag to false on the object
`SBConfig.GetGlobalConfig` returns (`GameBase.globals` comes from the same call), checked once a second; off with `Fixes` / `IslandMission`. The panel also needs the player's
`activeQuestId` to be the island id, `Q-island-` + the server's procId (`QuestManager.ISLAND_QUEST_PREFIX`), so the world welcome
sends `Q-island-revive-world-1` (`WorldServer.IslandQuestId`); `[-]` (`CyclePlayerActiveQuest`) still switches quests. The game's
requirements stay: `questIslandQuestRequirements` asks for a finished tutorial and `tut_complete` (sent in `prevQuests` once a
tutorial is done). The zone in the title is `procName` of the welcome (`GetConnectedIslandServerName`; in Meowza the previous one), so the
world sends its `name` from `world.json` ("Open World"); the other servers still send "revive".

**Rebuilt:**

- **The guards.** When a world is built, every boss the zones on the map keep (`WorldEnemyLists.Minimums`, the same bosses the
  arenas use) whose unit tier is at least `meowzaGuardMinTier` (7) is a guard, as many times as the zone keeps it. With the default
  lists: hypnotist (8), jester (7), notra (10), sprinkles (9), solarissun (10), ufo (10), so 6. The original game had about 20 per island.
- **The count.** It goes in the welcome message and, through a boss counter of the `[world]` role in `Enemies.Messages.cs`, in every
  `ClientSetNumBossesRemaining` of the world (instead of the bosses alive). A guard counts when its kept leader dies, not when it is
  taken away because every player flew off. A guard that comes back after dying does not count again. A boss the host spawns from
  the World map is not a guard.
- **The end.** When the last guard dies the chat says so, and 10 seconds later every player in the world goes to
  `DungeonFinalBoss` (The Great Leader's Command Center) with their plane, all into the same run. `enabled` of that dungeon in
  `dungeons.json` only hides its carrier, so the trip works either way. `meowzaTransport: false` keeps the players in the world.
- `world.json`: `meowzaGuardMinTier` (1 to 10), `meowzaTransport` and `meowzaGuidance`, also on Server > Open world > World settings.
  A new world starts the mission again.

### The quest pointer (05/12, 0.12.0)

Code: `Server\World\WorldServer.Guidance.cs` (who), `Server\Enemies.Guidance.cs` (the message and the view exception).

**From the game:** the brown circle at the edge of the screen with the unit's picture, a pointer and the distance is the client's
quest guidance. `ClientChooseGuidanceTarget` (`54088`, `int shortId`, 0 clears) sets `GameClient.localPlayerGuidanceTargetId`;
`Radar.UpdateAngles` pins that unit to the screen edge while it is off screen, `Radar.UpdateOnscreenQuestEnemyMarker` marks it
while it is on screen, `MiniRadar` has its `questIndicator`, and when it dies near the player `GameClient.ClientKillUnit` shows
"Mission complete" (`PlayerHud.ShowMissionComplete`). The client looks the unit up among the ones it knows, so the original server
kept the target "distantly viewed" (`EntityHandler.UnmakeEntityDistantlyViewed` when cleared). `global`: `questGuidanceEnabled`
true, `questGuidanceInterval` 8, `questGuidanceHysteresis` 15. `ServerSetPlayerActiveQuest` (`54190`) tells the server when `[-]`
changes the active quest.

**Rebuilt:** the server code that picked the target is not in the client.

- What it shows follows the active quest (`ServerSetPlayerActiveQuest`; the island mission until the player picks another one).
  Island mission: the nearest guard of Meowza still counted. A Pub quest taken: the nearest unit of its kill and collect goals that
  are not done yet (`QuestHandler.GuidanceUnits`; goals bound to a dungeon are left out). Anything else: no pointer.
- The target is chosen again every `questGuidanceInterval` seconds (and at once when it dies), and a new one only replaces it when
  closer by more than `questGuidanceHysteresis` units.
- The target is always known to that player, outside `enemies.viewRadius` too (`Enemies.Interest.cs`).
- A kept boss (a guard, or a world boss a Pub quest asks for) that is not in the world comes in asleep at its arena, or at the free
  site of its zone nearest to the player, so the pointer has a unit. One waiting its "wait time for spawn" after a death is
  skipped. An ordinary unit of a hunt is not spawned for the pointer: it is only shown when one is alive somewhere in the world.
- A group with someone's target is not taken away when every player is far from it.
- The island pointer goes away for everyone when no guard is left. `meowzaGuidance: false` turns off the island pointer,
  `questGuidance: false` the Pub quest one.
- Only the open world sends it: dungeons hide the rooms a player is not in, and the game's `fallbackGuidanceTargets`
  (`portal_<terrain>`, pointing at a dungeon's carrier) are not used yet.

## Original zones layout (22/11)

`world.json` > `layout` `"original"` (the default until 0.11.2): the world is the twelve zones of the game's own world map (the picture the
Sergeant shows in the tutorial conversation) instead of random islands (`"random"` keeps the old disks, with `biomeScale` and
`landFraction`). `WorldZones.cs` lays one or more weighted Voronoi sites per zone, with the border shaken by a smooth noise:

| Zone (game text) | Tile | Folder of its enemies | Place |
|---|---|---|---|
| City Ruins (Ruined City) | `beach` | `01` | center |
| Mecha Hunting Grounds | `lowlands` | `11` | north of the center |
| Local Guard Post | `lowlands2` | `12` | east of the center |
| Poison Farms | `lowlands3` | `13` | south-west of the center |
| Dog Base (and Dog Base South) | `midlands` | `21` | north and south |
| Graveyard | `midlands2` | `22` | west band |
| Fishing Zone | `midlands3` | `23` | east |
| Robot Factory | `highlands` | `31` | south-east corner |
| Hospital Area | `highlands2` | `32` | south-west corner |
| Egyptian Dig (Archeological Dig Site) | `highlands3` | `33` | north-west corner |
| Noble Estates | `mountains` | `41` | north-east |
| Imperial Palace | `highmountains` | `51` | a margin around the whole map, thicker in the far north-east |

The names come from `Texts/lore` (`territory_tile_<tile>_name`) and the ingredient texts ("Found on Island in ... area"); the client
itself shows "Now entering: <zone>" when the plane flies over a tile. The positions were read from the picture of the map; Hospital
Area is not labeled in it, so it sits in the unlabeled corner. Imperial Palace is the endgame destination, so the other zones are that
same picture shrunk to the inner 86% of the land radius and the land outside that, all the way around, is `highmountains`. The
north-east site still reaches further in. The border of the ring wiggles with the same noise as the other borders. `sizeScale` is
now 1.3333 (radius about 867).

## Open world page of the launcher (22/11; tabs since 0.7.1)

Server tab > Open world (`Launcher\UI\WorldPage.cs`, `Launcher\UI\WorldMapPage.cs`, `WorldMapView.cs`). Since 0.7.1 this screen has four tabs: Map (this section), Enemies, Enemies of each biome, and World settings (the last three are in *Lists, bosses and requests* below; the Enemies tab fills the window). The server writes two files in its folder
(`Server\World\WorldLive.cs`): `world-map.json` when the world is built (the zone of every cell) and `world-live.json` every second
while somebody is in it (players, carriers, counts; `"active": false` when empty, also at server start). The page draws the world with
one color per zone, the spawn point, the carriers and the players (a dot with its heading and name). Hovering a player shows plane,
level, pilot rank, zone, position, distance from the center, health, shots, hits and time in the world; hovering a carrier shows its
countdown; hovering the map shows the coordinates and the zone. Clicking a player selects it (and the list at the right). The lists
at the right show the players and the carriers. It reads the server folder of the launcher (`server\`), so it follows the server the
launcher starts.

**What the settings do, on the map (0.15.0).** The row *Show on the map* draws the safe zone, the spawn sites, the reach of an enemy group
around the mouse (`spawnRadius`, `wakeRadius`, `viewRadius`, `despawnRadius`; the tooltip under the pointer lists each circle with its radius and what it does), the world edge (`edgeMode`) and the carrier distance ring
(`carriers.minDistance` to `maxDistance`). The circles are read from `world.json` (`Launcher\Core\WorldOverlaySettings.cs`) and move when it is
saved. The sites are the server's own list (`WorldServer.BuildSites`), saved in `world-map.json` as `sites` (`[x, y, legend index, arena]`) with
`siteSettings` (`safeZoneRadius`, `siteSpacingTiles`): when `world.json` no longer matches those, the tab says the sites are from before the
change. The legend counts the sites per biome.

## Built in advance, settings and reroll (22/11)

- **Standby world** (`WorldServer.Standby.cs`, `pregenerate` in `world.json`, on by default): the server builds the world when it starts,
  before anybody joins, and writes `world-map.json` and a `world-live.json` with `"standby": true`. The first player takes that world over
  (the log says "the world built in advance goes to its first player"). When the last player leaves, the world is discarded and the next
  standby is built at once (a new random seed when `seed` is 0). If the map settings of `world.json` change (seed, size, layout,
  biome scale, land fraction, spawn point, site spacing, skipped units) while nobody is in the world, the standby is built again.
  With players inside nothing changes until the world is empty.
- **Launcher, Server > Open world** (0.7.1; the page was called World map until 0.13.0): four tabs, Map, Enemies (spawn numbers; this tab fills the window), Enemies of each biome, and World settings. The settings tab edits the scalar keys of `world.json` (on/off, name,
  maximum players, how it is generated, size, seed, build in advance, island size and land fraction for the random layout, what happens at the edge of the world).
  The nested keys (enemies, carriers, spawn point, Nexus portal) stay in the file (Settings tab, Files). **Reroll world** writes a new random
  seed in `world.json`; the server rebuilds the standby world within a second and the Map tab shows it. With players inside it asks first.

## Lists, bosses and requests (24/11)

Launcher: Server > Open world > **Enemies** tab (spawn numbers) and **Enemies of each biome** tab (groups, AI and boss per biome). Server: `World\WorldEnemyLists.cs`, `WorldEnemyPools.cs`, `WorldServer.Requests.cs`.

- **Numbers.** The tab edits `world.json` > `enemies` in place (`JsoncFile.ApplyChangesIn`: the comments stay, a key the object lacks is added):
  `spawnRadius`, `despawnRadius`, `wakeRadius`, `viewRadius`, `maxAlive`, `siteSpacingTiles`, `groupSizeMax`, `respawnScale`,
  `healthMultiplier` and `enabled`, plus `spawn.safeZoneRadius` (0.15.0; it is in the `spawn` object). The server rereads them every second
  (`siteSpacingTiles` and `safeZoneRadius` only matter when the world is built). *Reset to defaults* puts the project's values back (0.15.0).
  `tierOffset` is in the file but nothing reads it yet, so the tab does not show it.
- **Lists per biome.** `world-enemies.json` (written by the launcher, gitignored, reread when it changes) holds what the host changed:
  `regions.<tile name>` (`beach`, `lowlands`, `lowlands2`...) with `groups`, `boss`, `ai`, `formations` and `minimum`. `ai` is `{ "<unit>": "<AI id>" }`: the AI file (`Server\ai\brains`) each unit runs in that biome (`WorldEnemyLists.AiFor`); a unit that is not in it runs `generic_chase`. `formations` is `{ "<unit>": "<formation id>" }`: when that unit leads a group or spawns alone, the whole formation is born with it and the random escorts are not (`WorldEnemyLists.HostFormation`). On the Enemies list, Formation is the column before AI, and the two are not both set: choosing a formation turns the AI cell off and overrides an AI picked for that unit (the leader runs the formation's leader AI); choosing an AI turns the formation cell off. Empty keeps the formation the AI names, or the one bound to the unit when the AI is generic. The launcher offers, for each enemy, the AIs made for it (their `units` list) first and then the generic ones. A unit with its own AI is a type of its own (`world/<unit>~<AI id>`). A group is `{ "name", "solo", "leaders", "members", "counts" }` (`counts` is `{ "<unit>": n }`, see below):
  a leader and its followers, or `solo: true` (a spawn site creates one enemy of `members`). A region with `groups` in the file uses
  them instead of the game's groups; a region that is not in the file keeps the game's (`WorldEnemyPools.For` / `DefaultsFor`). Units
  that are not in the catalog, walls, player planes and the `enemies.skip` of `world.json` are ignored. A site picks the group when it
  spawns, so a change reaches new spawns only; groups already on the map stay until they die. Regions with no enemies keep their sites
  (the host may fill them later) and look again every 20 s.
- **Game's lists.** The server writes `world-enemy-defaults.json` (gitignored) every time it builds the pools: per region the zone name,
  tier, the game's groups and the boss choices. The launcher reads it to show what is default and to go back to it.
- **A unit born as another unit (09/12, 0.15.0).** An AI whose first state has `becomes` swaps the unit at birth (`Server\Enemies.Become.cs`, `BirthBecomes`): the spawn site makes the unit the biome list names, and the server gives it the other body, AI and state at once, with the same short id. The Pufferfish is the example: `pufferfish_ai` is born as `pufferfishpre` running `puffer_small`, which swells back into `pufferfish` (state `blast`) at 3 units. An AI file whose `units` names a unit is its default when exactly one file lists it, so the four units of 0.15.0 (`unicorn`, `ninjaA`, `centipede01`, `pufferfish`) need no entry in the biome list; an entry still wins.
- **Amounts and escorts (25/11).** Without `counts` a spawn site creates a random group (a leader and 2 up to `groupSizeMax` units of the members). With `counts` the group is exact: one leader of `leaders` (at random) and **every** unit of `members`, each as many times as `counts` says (a unit without an entry counts as 1, 0 = none, at most 30). The launcher edits Amount, Formation and AI on the enemy's own row (Formation before AI; choosing one turns the other cell off) (*Random group* takes the amounts off). The AI list is the ones made for that unit, then the generic ones. The formation list is only the formations whose leader is that unit. The original game's Five Star group was a leader with 5 escorts. The unit created first as the leader is the group's leader (`Enemy.Leader` of the others, `Enemies.SetLeader`), and an AI whose state moves with `orbitLeader` (`generic_orbit_leader`) makes the escorts circle it; without a leader they circle the player. Reconstruction: the ring and the speed are our values, the game's numbers are not known.
- **Minimum alive in the biome (04/12).** `minimum` is `{ "<unit>": n }` (0 to 8): while a player is within `spawnRadius` of the biome, the world keeps at least that many of that unit alive there. A missing unit uses the built-in count in `Shared\Maps\WorldBiomeMinimum.cs`. City Ruins (`beach`) keeps **2** `fivestarleader` and **2** `trainA01`, because those two bosses are too small to stay rare. Each is born with the formation bound to it and sleeps until a player is within `wakeRadius`. When one of those dies, another nearby site replaces it at once. Every other boss of a biome stays at **1** (the boss unit, with its formation or its parts, asleep). `wait` is `{ "<unit>": seconds }` (0 to 3600): after a kept unit dies, the next one waits that long. A boss waits **120**. `fivestarleader` and `trainA01` wait **0**. Leaving the area does not start the wait. A boss the host spawns from the map counts toward the minimum. `0` on `minimum` turns that unit off. The launcher columns are *Min in biome* and *Wait time for spawn*; a value equal to the built-in one is not written. Not played yet.
- **Bosses.** The `BOS<n>` units of a folder (`Units/<code> - .../BOS<n>_<unit>`) with the same number are one boss with its parts and
  minions (`WorldEnemyPools.BossGroup`): Gargantua with its fists and laser, Clockboss with its hands and twelve numbers, the train with
  its cars, the Hypnotist with its minion and pet... The boss is the strongest unit of the group that is not a part (by name: hands, fists,
  numbers, shell, minions...); the rest come with it, except the death model, what it fires or drops (mines, missiles, chests, grenades),
  clones and the controllers/masters of the original scripts, and the invisible units (the claws of the Berserker are attack boxes).
  A region offers the bosses of its folder, the strongest first, except Egyptian Dig (`pharaoh`), Noble Estates (`hypnotist`) and Imperial
  Palace (`notra`) first, which `PreferredBoss` sets; the first is the biome's boss. The host picks another (any unit of the game, which
  then comes alone if it is not a boss of the game) per region in the tab (`regions.<tile>.boss`). Reconstruction: no original boss AI. Unless a formation names `leaderAi` (the Sergeant Pup uses `world_podleader`), the
  boss is the unit with the `generic_chase` AI (type `world/boss/<unit>`) and each part or minion another one with `generic_chase` too
  (`world/part/<unit>`). The host can replace either AI in the biome list. The server writes the groups with their parts in
  `world-enemy-defaults.json` (`bosses`). The *Enemies of each biome* tab lists the bosses of the biome (and their parts) after the groups so each can be given an AI (`regions.<tile>.ai`, by unit name, used for the boss and for its parts).
- **Bosses with units attached (26/11).** Formations live in `Server\ai\formations\` (see `docs/enemy-ai.md`). `shield_convoy` is the train (`trainA01`, cars, tip): everyone but the tip is shielded while the tip lives, with no `tankShield` bubble, and the tip's death kills the convoy. `sergeant_pup` locks four pods in a row; the leader wears `enemyShieldZone_1` (the small purple enemy bubble; `tankShield` is the player tank) until the last pod dies, then `world_podleader` goes to Alone (`summonsAtMost` with `role` `pod`). `five_star` puts five `fivestar` on a pentagon around `fivestarleader` (place `points`, motion `patrol`: a straight line to the next vertex, a pause while they turn, then the next). The pentagon does not turn with the leader, and each star flies to the next vertex at its own speed. If the leader dies they keep walking it around that spot. The leader runs `spin_ignore` (it stays, turns slowly and shoots at any distance). This replaces the random escorts of that world group. A generic AI still picks the formation bound to the unit; a specific AI brings one only when it names it. An old `formations.json` next to the server is still imported. Reconstruction: spacing 1.7, the pod slots and the ring radius are ours.
- **Ambassador (26/11).** A BOS number that contains two boss-marked units (Solaris and the Ambassador) becomes two bosses. A part joins the boss whose name shares the longest start (at least 3 characters); the rest stay with the strongest. The boss AI is the host's pick, else the formation bound to the unit, else the first AI in `ai\brains\world` whose `units` list names that template (`ambassador` for `ufo`), else `generic_chase`. `deathUnit` is `<template>DEATH` when that unit exists (`ufoDEATH`). The spawn ring skips templates the boss AI summons itself (the cats and the diplomat). `ambassador_body` is not used by this fight.
- **Requests from the launcher.** Right click on the map (a cross marks the point): *Spawn boss here* (submenu with the bosses of the biome
  under the mouse, each with how many parts come along, the biome's boss marked) and *Spawn dungeon carrier here* (submenu with the active
  dungeons of `dungeons.json`); the *Spawn dungeon* button creates a carrier at a random place. The
  launcher writes `world-requests\<id>.json` (`{ id, action: boss|carrier, x, y, dungeon, boss }`); the world server reads the folder twice per
  second, does it, deletes the file and writes the answer to `world-request-result.json` (`{ id, ok, message }`), which the launcher shows. The
  boss appears awake at the point (or at the closest free land within 36 units) and its parts and minions on a ring of 9 to 15 units around
  it, all in one group `boss:<id>` (up to 30 parts); the carrier stays `carriers.lifetimeSeconds` next to
  the point (ignores `maxAtOnce`; a closed dungeon is refused). It needs a player in the open world: the server creates enemies and
  carriers on a player's connection, so with nobody inside (or only the world built in advance) the answer says so.
- Tested: building, the server writing the lists and bosses of the 12 regions, the refusal with nobody in the world, and the edit of
  `world.json`. Not tested in the game: the boss and the carrier appearing, the tab with real clicks.

## The notice `54199` of the island mission (0.13.0)

Code: `Server\Quests\IslandQuestNotice.cs`, sent from `Server\Dungeons\DungeonServer.Units.cs` (`Finish`).

**From the game:** `GameClient.ClientReceiveIslandQuestNotification(int notificationType)` shows the quest banner of that type with the
zone's name (`DialogueManager.QuestNotify(type, null)`), and for Completed (1) sets `IslandQuestCompleted`, which ticks the last goal
("Take down the Great Leader Meowza", `QuestPopupUI`). The client shows **New** by itself when it joins the world with the mission's
requirements met (`OnWelcome`), and **Failed** by itself when the next server it joins comes after `DungeonFinalBoss` while
`IslandQuestCompleted` is false, so the server only has to send **Completed**.

**Done:** when the run of `DungeonFinalBoss` is won (the dungeon's `Finish`, the same moment as the "mission accomplished" banner),
every player of the run gets `54199` with Completed. Players who leave the fight early get the client's own Failed banner. The Inner
Sanctum (`DungeonFinalBoss2`) is another fight and sends nothing. The notice needs the plugin's island fix (1.29.0): with the game's own
`completelyDisableIslandQuests: true` the client ignores it.

## Event bosses and popup set pieces (0.13.0)

Code: `Server\World\WorldServer.EventBosses.cs`; the boss creation shared with the launcher's "Spawn boss here" is `CreateBoss` in
`WorldServer.Requests.cs`.

**From the game:** the units of the "54 - ... Event" folders (Kraken and its tentacles, Race Boss and its track, White Spider and its
webs, Kaiju and its bubbles, Raijin, Lightning Boss and the Treasure Ship), the level each one is meant for (`islandQuestEnemies`), and the shape
of the tables the original server read (`IslandConfig.eventBosses`: `spawnChance` 0.1, `EventBossSpawnConfig` with a `spawnWeight`;
`PopupSetpieceConfig`: `limitAlive`, `requiredEvents`, and the texts `announceOnSpawn` / `announceOnDeath` of `Texts/en-US/popupSetpieces`;
`setpieceBosses` with `minorSetpieceBossRespawnTime`). The `island` config itself is empty in every build, so which boss appears where
and how often is rebuilt. The minor set-piece bosses are the bosses each zone keeps (they respawn after the biome's wait time).

**Rebuilt:**

- Every `eventBossCheckSeconds` (300) while a player is in the world the server rolls `eventBossChance` (0.1). On a hit it picks a boss of
  `eventBossList` by `weight`: one that is not alive and whose `requiredEvents` (ids of the game's calendar, see
  `docs/scheduled-events.md`) are running. A zone fits it when it is in `zones` (zone name, region name or base), or, with no zones, when its
  tier is at least `minRegionTier` (lowlands 2, midlands 3, highlands 4 to 5, mountains 6, highmountains 8; the defaults are Race Boss and
  Treasure Ship 3, Kraken 4, White Spider, Kaiju, Raijin and Lightning Boss 6).
- The spot is a free place on land 140 to 420 units from a random player, out of the spawn's safe zone and 45 units from any boss arena.
  The boss comes with its parts and minions (the same group as the launcher's "Spawn boss here"), awake, free to roam. Its AI is the one the
  host gave it (Enemy AI tab), else the brain made for that unit in `Server\ai\brains\world` (Kraken, Race Boss, White Spider, Kaiju, Raijin
  and Lightning Boss have one), else the generic one (the Treasure Ship).
- The chat announces it with the direction (`announceOnSpawn`, default "An event boss appeared in {zone}: {boss}."), says so when it dies
  (`announceOnDeath`, default "{boss} has been defeated!") and when it leaves: a boss nobody kills goes away after `eventBossLifetimeSeconds`
  (1800, 0 = stays) once no player is within 160 units of it. At most `eventBossMaxAlive` (1) are alive at once. A boss that needs an
  event (`requiredEvents`) is a popup set piece of that event.
- Finding it: the boss spawns past the view radius (`enemies.viewRadius`, 90), so with `eventBossAlwaysVisible` (true) every player
  knows it at any distance (its arrow on the radar), and with `eventBossGuidance` (true) the quest pointer shows the nearest event boss
  before the active quest, back to the quest when it dies or leaves (`Enemies.SetAlwaysKnown`, `WorldServer.Guidance.cs`). The game's
  pointer says "Mission complete" when its unit dies near the player, so killing an event boss shows it too.
- **Arena.** A boss whose entry has an `arenaTile` (a `territoryTiles` name) gets that ground painted under it where it appears, a square of
  whole cells, `arenaSize` units a side (0 = 1.25 times `bossArenaSize`, to the nearest whole cell: 36 x 1.25 = 45, so 48 units, 4 x 4 cells, centered on the boss). It stays after the boss dies or leaves, until the world
  is built again. Only the zone's own ground is painted (not water, canyons or boss arenas); its walls go, and the zone stays. The tiles of the
  square and the ring around it are built again (`WorldGenerator.RebuildTiles`) and sent to every player in the world
  (`WorldFloor.SendTiles`; the client puts a tile over the one it has). Videos of the original Kai bounty show Kai on ground of its own
  (teal fog, paved floor, palace cliffs); which tile it was is not in the game data, so Kai, Jinn and Rei use `egyptianboss`, the one
  that matched when every tile of the game was painted in the world and compared with the videos (09/12/2026). Reconstruction.
  `WorldServer.EventArenas.cs`.
- `/eventboss [unit]` (the host's PC only, inside the world) calls one now, ignoring the chance and the events; `/worldinfo` lists the ones alive.
- `world.json`: `eventBosses`, `eventBossChance`, `eventBossCheckSeconds`, `eventBossMaxAlive`, `eventBossLifetimeSeconds`,
  `eventBossAlwaysVisible`, `eventBossGuidance` (also on Server >
  Open world > World settings) and `eventBossList` (in the file).
- Not rebuilt: the quest set pieces (`QuestSetpieceConfig`, the `SP_5XHMT_*` units of the thief, ice, fire and arena entrances), the original
  boss-specific brains (the ones in `ai\brains\world` are rebuilt, not the original's), and `limitHistoric` / `limitRate` of the popup set pieces. Not played in the game yet.
