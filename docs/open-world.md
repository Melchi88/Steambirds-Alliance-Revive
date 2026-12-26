# Open world (terrain `Basic`, ServerRole.World)

Last reviewed: 20/12/2026.

Tested in the game: the Nexus portal, the floor, the zones, enemies, carriers and the launcher map work; what was added later and not played is said in its section and in `CHECKLIST.md`.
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
3. **Floor:** `ClientReceiveTerrainTiles` in chunks of 200 tiles, the nearest to the spawn point first (thousands of tiles at the default size). The client adds every chunk to its grid.
4. **Spawn:** `world.json` > `spawn` (the center of the starting beach), a few units apart for each player.
5. **While playing** (`WorldServer.Tick`, every 0.5 s):
   - region name: `ReceiveCurrentSubterritoryName` (`62683`) with the base name (`beach`, `lowlands`, `midlands`, `highlands`,
     `mountains`, `highmountains`, the keys of `Texts/<lang>/territories`) when it changes;
   - enemies: spawn sites near the players (see below);
   - carriers: on a timer and/or dropped by enemies (see "Dungeon carriers" below). `ServerSendMeThroughPortal` on a carrier sends
     the player to that dungeon, which returns to the Nexus as always.
6. **Other players:** the relay (`PlayerRelay`, room `world`) already sends every plane to every client, at any distance. The green markers on the ring around the local plane are the client's radar (`Radar`). Outside the Nexus the client hides a player who is not in the squad (`GameClient.IsUnitSquadVisible`) and anyone past `radarPlayerCutoff`, and it caps how many non-friends it draws. The server puts the players of a room in one squad (`Server\Social\Squads.cs`), which is the game's own way past the first filter, and the plugin (`QuieterPlugin\GameConfigTweaks.cs`, `[Fixes] PlayerRadarAnyDistance`) sets the distance cutoff and the cap in the game's config to "no limit" in every map, so every player on the map is a green marker in the direction they are. A player who is on the screen is still the plane itself. A friend keeps the game's star and a flockmate keeps the game's other color. Dungeons keep the game's own rules. Off with `Fixes` / `PlayerRadarAnyDistance`.
7. **Way out:** the menu's "Return to Rebel City" (`ServerSendMeToNexus`) or `/leave`. While the first mission is open (`tut_01`, kill 3 Scavenger Convoys; `docs/tutorial.md`, `docs/quests.md`) that request is sent back to the world, and the Nexus login is too: Rebel City opens when the mission is done.

## Island name (`generatedName`)

The original islands were separate servers. The client does not store their names (the `island` file of every build is empty). The portal of a server that is not a dungeon draws `hostName (numPlayers/maxPlayers)`, which is how "Graham Peninsula (6/60)" was a name plus the players and the limit. This server has one open world, so that name is the world's.

`world.json` > `generatedName` (off by default; Server > Open world > World settings > Generated island name) builds it from the world seed with `Shared\Maps\IslandNames.cs`. The words are the original list: mostly a bird and a landform (Albatross Island, Cassin's Guyot), sometimes a place (Graham Peninsula, Cape Fray, Joonastown) or a word coined from those. The same seed always gives the same name. A settings seed of 0 takes the seed the world was actually built with. Players read it on the Nexus portal, on the tutorial's exit when the first mission sends them to the world, in the island mission ("Free <name> from Imperial control", `procName` of the welcome) and on the friend list. The written `name` is what they read while the switch is off. The line under the map on Server > Open world shows the name of the current seed.

## The map (`WorldGenerator`)

- `sizeScale` of `world.json` (default 1.3333) sets the radius: 650 x scale, about 867 units, in cells of 12 units. The client sizes its tile grid from the radius of the welcome message (`WorldServer.RadiusFor`), and every region band grows with the scale (elevation uses distance / scale), so the layout is the same, only bigger, with more islands. The grid is the client's (rotated 45 degrees, `Ground.cs`); only the cells whose center is inside the
  circle exist; the last 36 units are water.
- Elevation falls with the distance from the center: `100 - distance / 8.575`. Bands: beach 92..100 (about 0..69 units), lowlands
  72..92, midlands 51..72, highlands 31..51, mountains 18..31, highmountains 0..18 (past the land limit, so rare or none).
  Each band has variants (`lowlands`, `lowlands2`, `lowlands3`): the variant of a disk is random.
- Land = disks of radius 24.5 to 61.25 until `landFraction` of the circle is land; a disk may overlap existing land up to 90%.
  The start is one big beach disk and a ring of six more. (This is the `"random"` layout; the default `"rings"` and the
  `"original"` layout give every cell of land a zone, see below.)
- Canyon floor (`canyonFloor`) takes the cell between two regions of different `closeCanyonGroup` (the cell of the higher tile ID),
  so every island except the beach has a one-cell canyon ring. Cliff pieces appear where the `continuityGroup` changes.
- Walls: strips of 3-unit sub-cells inside each region that has `wallPlacement: strip`; none within 36 units of the spawn point. `wallDensity` of `world.json` (1 = the game's spacing, 0 = none) sets how many strips there are.
- The floor pieces are chosen with a seeded generator per cell, so the same seed gives the same world.
- The weighted pick of the pieces and the scatter roll live in `World\WorldFloorLook.cs`, which a map that is not the open world can use too (`floor.worldTile` in the map file, `docs/map-format.md`: an arena or a dungeon with the ground of a biome or a boss zone). The world generator calls the same functions, in the same order, so a seed always gives the same world.

## Enemies (`WorldEnemyPools`, `WorldServer.Sites.cs`, `.Minimums.cs`, `.Spawning.cs`)

- The game's units are filed by region: `Units/01 - Beach`, `11/12/13` lowlands, `21/22/23` midlands, `31/32/33` highlands, `41`
  mountains, `51` highmountains. The first digit is the band and the second the variant (`lowlands2` -> `12`). `GRP<n>_x` +
  `GRP<n>_xleader` are a group, `SLO<n>_x` / `SLO-x` / `SOL<n>_x` a solo enemy (so are `SPC`, `HVY`, `XXX_` and `unit_` files: each unit comes alone), `BOS` bosses and their parts (a boss is created only when the host asks, see
  "Lists, bosses and requests" below). Helpers of other units
  (controllers, grenades, clones, exploders...) and what units fire (names ending in missile, bomb, laser, fireball, hammer...) are left out by name.
- A region has "spawn sites" on a jittered grid (`siteSpacingTiles`). `enemies.density` (default 2) divides that spacing by the
  square root of the density, so 2 places twice as many sites, and gives each player their own alive count: `maxAlive` times the
  density (100 at density 2 keeps 200 near that player), instead of one cap shared by the whole world. Players within
  `spawnRadius` of each other (directly or through a third player) are one group and share one count, so three players side by side
  keep what one keeps; the world stops at 1500 (600 for one player or group), and `maxAlivePerRegion` (default 400, 0 = off) limits the
  enemies from sites in one map region whoever is in it. Server > Open world > Enemies. The sites change the next time the world is built; the count applies at once.
- **The unit limit is soft.** The count is every living unit of the instance: group members, formation pieces, summons and
  wrecks. A new unit, or the leader of a formation, is made only while the count is under the limit (the pieces still owed to the
  units just made count too). What belongs to it is then made even past the limit: formation pieces (summoned ones included), boss
  parts and death wrecks (`CreateEnemy`, `companion`). Nothing else is made until the count is under the limit again. The players'
  turrets, mines and other allies are outside it: never refused, never counted.
- A player within `spawnRadius` makes the site create one
  group (a leader and followers, or one solo) of the region's pool, asleep: it wakes when a player is within `wakeRadius`, or on a hit.
  Farther than `despawnRadius` from every player the group is taken away. After the group dies the site rests
  `secondsPerStandardEnemyIn10x10 x enemies x respawnScale`.
- A leader whose AI has `comesAlone` (the Slave Driver) is placed without the rest of its group, unless the host set the amounts.
  A site does not track what its units summon: a summon whose summoner is gone vanishes once no player is within `despawnRadius`.
- No site is placed within `spawn.safeZoneRadius` of the spawn point (30 units: a radius of 70 covered the whole starting beach,
  about 68 units wide in the `rings` layout, and left City Ruins with no enemy). A biome that ends up with no site has no enemies and cannot
  keep its `minimum`; the Map tab's *Spawn sites* layer counts the sites per biome and warns about a biome with none.
- The type is `world/<template>` (the game's unit, free to roam, no area limit). A unit with no AI picked for its biome runs the formation bound to it, else the AI made for it, else the default AI of Settings > Units (`generic_chase` until the host picks another). Biome lists, exact group counts, `generic_orbit_leader` and the boss formations are in *Lists, bosses and requests* (`world-enemies.json`, `formations.json`, `Server/ai/brains/world`).
- A dungeon instance starts at 140 enemies. The open world raises that to the cap of the sites plus 300 (room for summons, formation pieces and event bosses, so a full world does not refuse a Zookeeper's fence) before it spawns, because one player can keep more than 140.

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
- **Per unit (`networkUpdateCutoff`).** The game's `networkCutoff` is 21, and each unit adds a radius of its own (`EntityDescriptor.visibleRadius`; 0.1 for an entity, and 66 unit types set `networkUpdateCutoff`, which `UnitScript` copies into it). 999 or 9999 means known from anywhere (the Meowza 2 parts, the Orbitroid, `kaiju3B`, `raijin3B`, the hallway turrets, the capture points and spawners of the Military Academy, the Combat Sim master); 15 to 100 is a short reach (the bullet belts, the lasers, the invisible wave makers, the temple towers). Neither number is read: the world uses `viewRadius` for every unit, the dungeons filter by room (`enemyView`), and the event bosses that must be seen from afar have `eventBossAlwaysVisible`. *(reviewed 24/12/2026)*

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

## Dungeon carriers

`world.json` > `carriers.mode` says how they come (`Server\World\WorldServer.Carriers.cs`, `WorldServer.CarrierDrops.cs`, rules
shared with the launcher in `Shared\Maps\CarrierDropRules.cs`; edited in Server > Maps and dungeons > Open world carriers):

- `"timer"` (default): every `carriers.everySeconds` one open dungeon of `dungeons.json` gets a carrier on free land between
  `minDistance` and `maxDistance` of the spawn, at most `maxAtOnce`, for `lifetimeSeconds`. The tutorial's dungeons are left out.
- `"kills"`: only the drops below. `"both"`: the two, each with its own limit.

**Drops** (`carrierDrops`). Each enemy a player shoots down (walls never; summoned units only with `countSummoned`) rolls
`chance` percent, a boss `bossChance`. The tier of the biome where it fell (over water: the nearest land) picks among the open
dungeons whose tier is at most `tierRange` away, weighted `tierRange + 1 - difference`. A dungeon's tier is the one the game
shows on its carrier (`Texts/en-US/dungeons`) unless `dungeons.<type>.tier` says otherwise; `dungeons.<type>.enabled: false`
keeps it out. A pilot whose campaign has not reached mission 3 or 5 also rolls `chance x tutorialBoost` for the Forward Base or
the Catipede Nest (same tier rule); flying into the carrier of their next mission takes it (`takeTutorialMission`). At most
`maxAtOnce` drops, then `cooldownSeconds` without one; the carrier appears about `distance` units from the enemy (`nearEnemy`
false: placed like the timer's) and stays `lifetimeSeconds`. No dungeon ever has two carriers, timer and host requests included.

With the game's tiers, City Ruins (0) only opens the Forward Base of a new pilot, biomes of tier 2 to 5 open the low dungeons,
6 the middle ones and the Imperial Palace (8) the tier 10 ones. Reconstruction: the hosted game's rule is not in the client.

**Live counts on the portals** (0.20.0, `Server\Network\PortalCounts.cs`): the portal of the open world in the Nexus and every dungeon portal (the Nexus's, the carriers of the world and the
ones a dungeon unit makes) show "(players/capacity)" and follow it: the loop that owns a count publishes it (the world's players, the players of the running instance of each dungeon type) and the
loop that sent the portal sends `ClientReceivePortalUpdate` (35053) to its players when the number changed. The client closes the doors of a full portal, so a dungeon portal is full when its
instance has `maxPlayers` players (`dungeons.json`). *(reviewed 21/12/2026)*

## Rings layout (the default)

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
- **Biome size.** `world.json` > `biomeSizes` is a multiplier on each band's share of the radius (1 = the game's own span: beach 8,
  lowlands 20, midlands 21, highlands 20, mountains 13, highmountains 18 elevation points). The bands are fitted so they still
  fill the land: a bigger City Ruins takes room from the rings outside it. The ground, the borders and the spawn sites follow
  on the next build (`WorldBiomeSizes`). At 1 on every band the rings stay on the elevation path, so the land does not move.
  When a band is not 1×, the random layout uses the same shares, and the original layout grows each zone's weight and the Imperial Palace ring.
  Server > Open world > World settings has a slider per band, and one for the world size (`sizeScale`).

## Boss arenas

Code: `Server\World\WorldArenas.cs` (called by `WorldGenerator` after the zones are laid out, before the canyons and walls).

**From the game:**

- `territories` > `Basic` lists 20 hidden regions next to the twelve zones. Each has `minElevation`/`maxElevation` 1000, so the
  elevation bands never pick it, plus `sortOrder -1`, `secondsPerStandardEnemyIn10x10 0` and `maxBossEnemies 0`. Eleven of them
  belong to the world bosses: `ufoboss` (Ambassador, `ufo`), `solarisboss` (Ra Generator, `solarissun`), `sprinklesboss`
  (Noble Politician), `notraboss`, `hypnotistboss` (Lobbyist), `pharaohboss`, `teslahqboss`, `gargantuaboss`, `crawlerboss`,
  `clockboss` and `tankboss`. These are also the 800-unit entries of `islandQuestEnemies`. The others (`nobleboss`,
  `industrialboss`, `militaryboss`, `egyptianboss`, `fireboss`, `iceboss`, `thiefboss`, `highlandsboss`, `dungeon_3`) look like dungeon boss rooms; `egyptianboss` is the arena of the event bosses Kai, Jinn and Rei (Event bosses, below).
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
  ASCII layouts are rectangles.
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
  a player is within `wakeRadius`). Other kept units and ordinary groups never use it. Dungeon carriers stay out of arenas.
- **Safe zone.** No ordinary site is placed within `bossArenaSafeZone` units (60) of the sides of an arena. The distance is
  to the site, around which the group is made. 60 puts the nearest group farther than `wakeRadius` (75) from a pilot in the middle
  of a 36-unit arena; the minimum is 12, one floor cell, the only margin before. A live event boss has the same zone around its
  painted arena (around the spot it appeared at when it has none): no group is made there while it lives, and the groups nobody has
  woken yet leave when it appears. New event bosses and tutorial targets keep out of the zones of the world arenas. The host's
  own spawns (`Spawn boss here`, `/enemy`) go where they are put. The setting is not in the original game.
- **Common enemies flee the boss fights (0.20.0).** While the boss of an arena lives, an ordinary enemy that comes within
  `bossArenaFleeDistance` units (10) of the sides of the arena drops the pilot it was chasing, holds its fire, turns around and flies
  straight away from the middle. It stops 15 units past the line and rests there: a pilot inside the line does not wake it, a pilot outside
  within `wakeRadius` or a shot does. A live event boss has the same zone around its painted arena, or around the boss itself,
  wherever it flies, when it has no painted arena. The zone ends when the boss dies or leaves; that of a killed event boss stays for
  `eventBossQuietSeconds` (Event bosses, below). Only units of ordinary spawn sites (and
  what they summon) flee, a formation as one: not bosses, their parts and minions, the units a biome keeps (the Five Star, the train),
  what the host places by hand, or units that cannot fly (turrets, mines). The exceptions are Doctor Octo (`bosstrain01`) and the
  Jester (`jester`) of Noble Estates: they have no arena and roam the Lobbyist's zone, so they and their minions flee too, unless
  `bossArenaBosses` gives them an arena. Not in the original game; 0 turns it off.
  Code: `Server\World\WorldServer.KeepOut.cs` (the zones), `Server\Enemies.KeepOut.cs` (the flight).
- `world.json`:
  - `bossArenas` (on/off)
  - `bossArenaSize` (side in units, 24 to 240)
  - `bossArenaMinDistance` (0 to 600)
  - `bossArenaSafeZone` (12 to 300)
  - `bossArenaFleeDistance` (0 to 300, 0 = off; applies at once)
  - `bossArenaBosses` (per boss unit: `size`, `tile`, which is another `territoryTiles` name or `none`, and `layout`)

  The first five are on Server > Open world > World settings. A change builds the waiting world again (not `bossArenaFleeDistance`).
  `world-map.json` lists the arenas (`arenas`: boss, tile, zone, x, y, size, cells), and the launcher's World map draws each square
  with the boss's name.

## Island mission: the guards of Meowza

Code: `Server\World\WorldServer.Meowza.cs`.

**From the game:** on the world server the client builds the mission by itself (`ActiveQuestUI.SetupIslandQuest` /
`UpdateIslandQuest`, texts `quest_island_*` of `Texts/en-US/ui`): "Free <zone> from Imperial control", reach level
`questIslandQuestRecommendedLevel`, "Kill N remaining bosses guarding Meowza", "Take down the Great Leader Meowza". N is
`GameClient.NumWorldBossesRemaining`: `bossesRemaining` of `ClientWelcomeMessage`, then each `ClientSetNumBossesRemaining`
(`18380`). The goal is ticked at 0. The last goal is ticked by `ClientReceiveIslandQuestNotification` (`54199`, `int` = `QuestNotifyType`:
New, Completed, Failed, Cancelled), which the server sends (see "The notice `54199`" below).

**Why it did not show, and the fix:** the `global` config of build 201219 has `completelyDisableIslandQuests: true` (next to
`restartOverworldInsteadOfMeowza: true` and the `triggerFinalPhaseAfterTimeout*` timers, which only the original server read): the
game turned the mission off before it closed. With that flag `QuestManager.GetConnectedIslandQuestId` returns null and the
mission never draws. The plugin (`QuieterPlugin\GameConfigTweaks.cs`) sets the flag to false on the object
`SBConfig.GetGlobalConfig` returns (`GameBase.globals` comes from the same call), checked once a second; off with `Fixes` / `IslandMission`. The panel also needs the player's
`activeQuestId` to be the island id, `Q-island-` + the server's procId (`QuestManager.ISLAND_QUEST_PREFIX`), so the world welcome
sends `Q-island-revive-world-1` (`WorldServer.IslandQuestId`); `[-]` (`CyclePlayerActiveQuest`) still switches quests. The game's
requirements stay: `questIslandQuestRequirements` asks for a finished tutorial and `tut_complete` (sent in `prevQuests` once a
tutorial is done). The zone in the title is `procName` of the welcome (`GetConnectedIslandServerName`; in Meowza the previous one), so the
world sends its shown name (`generatedName` builds one from the seed, otherwise `name` of `world.json`, "Open World"); the other servers still send "revive".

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

### The quest pointer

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
- Only the open world sends it: dungeons hide the rooms a player is not in. The game's `fallbackGuidanceTargets` `portal_<terrain>` (an arrow
  to a dungeon's carrier) is used in the Rebel City only (`docs/quests.md`, *Quest pointer in the Rebel City*). *(reviewed 23/12/2026)*

## Original zones layout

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
north-east site still reaches further in. The border of the ring wiggles with the same noise as the other borders. `sizeScale` defaults to 1.3333 (radius about 867).

## Hints and events of the world (`clientInfo`, 0.20.0)

`world.json` has the same `clientInfo` block as a map file (`docs/map-format.md`, "Hints and events"): flags (`homeTeleportOff`, `localTeleportOff`, `respawnWithClass`, `startsAtKeyScreen`),
`persistentKeys` and `events`. The open world already gets the game's own hints for its terrain `Basic` (the first-time tips, the names of the regions); the block adds to them (`mode` `add`) or
replaces them (`replace`). A flag written here beats `social.json`'s `toPlayersInWorld` for the teleport to another player. Positions are `u`/`v` in map units (the world has no named points; the
world is centred on the origin and a tile is 12 u). It is read through `WorldSettings.ClientInfo` (`Server\World\WorldClientInfo.cs` checks it; an error leaves it out, with a line in the log) and
`MapInfo.RegisterAuthored` (`WorldServer.Start`); an older `world.json` gets the key written by `WorldFileEnsure`. Server > Open world has a **Hints and events** tab with the same editor as the map
editor's Hints tab; every change is patched into `world.json` (the rest of the file, comments included, stays as the host wrote it). *(reviewed 21/12/2026)*

## Open world page of the launcher

Server tab > Open world (`Launcher\UI\WorldPage.cs`, `Launcher\UI\WorldMapPage.cs`, `WorldMapView.cs`). Since 0.15.0 the Map tab is the screen: the picture is a square and the width that is left has three tabs, Legend (regions, players, carriers), Enemies (how enemies spawn) and World settings. Enemies of each biome stays its own tab across the window (the list is wide and does not change the picture). The server writes two files in its folder
(`Server\World\WorldLive.cs`): `world-map.json` when the world is built (the zone of every cell) and `world-live.json` every second
while somebody is in it (players, carriers, counts; `"active": false` when empty, also at server start). The page draws the world with
one color per zone, the spawn point, the carriers and the players (a dot with its heading and name). Hovering a player shows plane,
level, pilot rank, zone, position, distance from the center, health, shots, hits and time in the world; hovering a carrier shows its
countdown; hovering the map shows the coordinates and the zone. Clicking a player selects it (and the list at the right). The lists
at the right show the players and the carriers. It reads the server folder of the launcher (`server\`), so it follows the server the
launcher starts.

**What the settings do, on the map.** One fixed row above the map turns on the safe zone, the spawn sites, the reach of an enemy group
(`spawnRadius`, `wakeRadius`, `freezeDistance`, `viewRadius`, `despawnRadius`, and the two pacing distances `minSpawnDistance` and `questSpawnMinDistance`: a spawn site makes no group, and a kept boss is not placed, closer than that to a plane), the world edge (`edgeMode`) and the carrier distance ring
(`carriers.minDistance` to `maxDistance`) and the safe zone around each boss arena (`bossArenaSafeZone`: the arena's square grown by that distance, drawn as a pink dashed diamond, with its sample beside the field in World settings). Each box shows the color and the dash of its circle (freeze: light blue, dash-dot; no new group: violet; boss no closer: pink), and the row does not grow. The same sample sits beside the number that moves that circle (Enemies: On the map and Spawn sites; World settings: World edge). Reach follows the pointer and, when the pointer leaves the map, stays on the last point inside the world (the spawn, until the pointer has entered), marked with a cross. A key in the corner names each circle and its number; a number that is not saved yet is drawn in the accent color, and the circle follows the field before Save. Spawn sites are the one layer that can be turned off. The tooltip under the pointer still lists each reach circle. The circles are read from `world.json` (`Launcher\Core\WorldOverlaySettings.cs`) and from the fields beside the map. The sites are the server's own list (`WorldServer.BuildSites`), saved in `world-map.json` as `sites` (`[x, y, legend index, arena]`) with
`siteSettings` (`safeZoneRadius`, `siteSpacingTiles`): when `world.json` no longer matches those, the tab says the sites are from before the
change. The legend counts the sites per biome.

**Preview with the server closed.** Reroll world writes only a new seed in `world.json`. If the server is not running, the launcher runs `SteambirdsServer.exe --preview-world <temp file>` (`Server\World\WorldPreview.cs`): the same generator, without the floor pieces, and the same spawn sites, written to that temp file and then deleted. `world-map.json` and `world-live.json` are not touched. The map shows a Preview mark. Showing the Map tab builds that picture from the saved `world.json` when it is not already on screen. Nothing of the picture is kept on disk. If the preview cannot be built, the last `world-map.json` stays, with the reason. With the server running and the world empty, the server builds the real world as before. With players inside, the picture does not change until the world is empty.

## Built in advance, settings and reroll

- **Standby world** (`WorldServer.Standby.cs`, `pregenerate` in `world.json`, on by default): the server builds the world when it starts,
  before anybody joins, and writes `world-map.json` and a `world-live.json` with `"standby": true`. The first player takes that world over
  (the log says "the world built in advance goes to its first player"). When the last player leaves, the world is discarded and the next
  standby is built at once (a new random seed when `seed` is 0). If the map settings of `world.json` change (seed, size, layout,
  biome scale, land fraction, spawn point, site spacing, skipped units) while nobody is in the world, the standby is built again.
  With players inside nothing changes until the world is empty.
- **Launcher, Server > Open world:** the Map tab holds the square picture and, beside it, Legend, Enemies (spawn numbers) and World settings. Enemies of each biome is the other tab (a grouped list and a panel since 0.15.0). World settings edits the scalar keys of `world.json` (on/off, name, generated island name,
  maximum players, how it is generated, size, seed, build in advance, island size and land fraction for the random layout, what happens at the edge of the world).
  The nested keys (enemies, carriers, spawn point, Nexus portal) stay in the file (Settings tab, Files), except the enemy numbers, which are the Enemies tab. **Reroll world** writes a new random
  seed in `world.json`. With the server running and the world empty, the server rebuilds the standby world within a second and the map shows it. With the server closed, the map shows a preview and does not write `world-map.json`. With players inside it asks first and the picture stays until the world is empty.

## Lists, bosses and requests

Launcher: Server > Open world > **Enemies** tab (spawn numbers) and **Enemies of each biome** tab (groups, AI and boss per biome). Server: `World\WorldEnemyLists.cs`, `WorldEnemyPools.cs`, `WorldServer.Requests.cs`.

- **Numbers.** The tab edits `world.json` > `enemies` in place (`JsoncFile.ApplyChangesIn`: the comments stay, a key the object lacks is added):
  `spawnRadius`, `despawnRadius`, `wakeRadius`, `viewRadius`, `maxAlive`, `maxAlivePerRegion`, `siteSpacingTiles`, `groupSizeMax`, `respawnScale`,
  `healthMultiplier` and `enabled`, plus `spawn.safeZoneRadius` (it is in the `spawn` object). The server rereads them every second
  (`siteSpacingTiles` and `safeZoneRadius` only matter when the world is built). *Reset to defaults* puts the project's values back.
  `tierOffset` is in the file but nothing reads it yet, so the tab does not show it.
- **Lists per biome.** `world-enemies.json` (written by the launcher, gitignored, reread when it changes) holds what the host changed:
  `regions.<tile name>` (`beach`, `lowlands`, `lowlands2`...) with `groups`, `boss`, `ai`, `formations`, `minimum`, `wait` and `frequency`. `ai` is `{ "<unit>": "<AI id>" }`: the AI file (`Server\ai\brains`) each unit runs in that biome (`WorldEnemyLists.AiFor`); a unit that is not in it runs `generic_chase`. `formations` is `{ "<unit>": "<formation id>" }` or `{ "<unit>": ["<id>", "<id>"] }` (one id stays a string). When that unit leads a group or spawns alone, that formation is born with it and the random escorts are not (`WorldEnemyLists.FormsOf`, `Shared\Maps\WorldFormationVariants.cs`). Several forms: a group or *Spawn boss here* picks one at random; a minimum that covers every form keeps one of each alive, on separate sites. City Ruins keeps `trainA01` as `shield_convoy` and `shield_convoy_2` while its minimum is 2. A host entry replaces that built-in pair, including a single id; clearing it brings the pair back. Choosing a form turns a stored AI off (the leader runs the formation's leader AI). Choosing an AI turns the forms off, including the built-in pair. No entry and no picked AI keeps the built-in list, or the formation the AI names, or the one bound to the unit when the AI is generic. The launcher offers, for each enemy, the AIs made for it (their `units` list) first and then the generic ones, and only the formations whose leader is that unit. A unit with its own AI is a type of its own (`world/<unit>~<AI id>`). A group is `{ "name", "solo", "leaders", "members", "counts" }` (`counts` is `{ "<unit>": n }`, see below):
  a leader and its followers, or `solo: true` (a spawn site creates one enemy of `members`). A region with `groups` in the file uses
  them instead of the game's groups; a region that is not in the file keeps the game's (`WorldEnemyPools.For` / `DefaultsFor`). Units
  that are not in the catalog, walls, player planes and the `enemies.skip` of `world.json` are ignored. A site picks the group when it
  spawns, so a change reaches new spawns only; groups already on the map stay until they die. Regions with no enemies keep their sites
  (the host may fill them later) and look again every 20 s.
- **Only finished units.** `enemies.readyOnly` (off by default; the Enemies tab) leaves unfinished units out
  (`Server\World\WorldServer.Ready.cs`). A unit is finished when the AI it would run in that biome is made for units and ready
  (`madeBy` / `ready` of the AI file, `Server\ai\README.md`); with only a generic AI, when a formation it is born with is ready. It
  filters the groups of the sites, the units a biome keeps (bosses included), the guards of Meowza, event bosses and the quest
  pointer; an unfinished world AI also gives way to the converted original one. Tutorial mission targets, a boss the host asks for,
  formation pieces and summons are not filtered. Boss arenas stay on the map.
- **Home leash.** `enemies.homeLeash` (1 by default; the Enemies tab, *Home leash*) multiplies the distance the game lets a player pull a unit from where it was born: the 90 units with a `maxHomeDistance` (45, 50 or 60 units, 28 for the orbitroid) turn back, show a `!`, fly home at speed 10 without shooting and get half their health back once a player is near. 1 = the game's own, 2 = twice as far, 0 = no leash (clamped to 0-3). Group followers and formation pieces follow their leader, which has the leash; dungeons have none (`docs/enemy-ai.md`, World awareness). *(reviewed 21/12/2026)*
- **Freezing far units.** `enemies.freezeDistance` (20 by default, the game's own number; the Enemies tab, *Freeze*): an enemy whose whole family (what
  it summoned, what summoned it, its formation, its group) has no pilot within that distance of any member stands still and thinks and shoots nothing
  until a pilot comes within it or something hits it (it then stays awake 10 s). Bosses and the other units the game never deactivates keep running.
  0 = never freeze. A sleeping unit wakes by `wakeRadius` first. The world map draws the distance as a light blue circle around a plane (`docs/enemies.md`,
  *Freezing units far from the pilots*). *(reviewed 22/12/2026)*
- **Which pilot a unit goes for.** `enemies.aiTargetPriority` (on by default): a unit whose AI file says which pilot to go for (`targetPriority`, the Meowza
  fights go for the pilot with the most supercharged items) does it when several pilots are near; off = every unit goes for the nearest. Dungeons have the
  same switch in `dungeons.json` (`docs/enemy-ai.md`, World awareness). *(reviewed 22/12/2026)*
- **Game's lists.** The server writes `world-enemy-defaults.json` (gitignored) every time it builds the pools: per region the zone name,
  tier, the game's groups and the boss choices. The launcher reads it to show what is default and to go back to it.
- **A unit born as another unit.** An AI whose first state has `becomes` swaps the unit at birth (`Server\Enemies.Become.cs`, `BirthBecomes`): the spawn site makes the unit the biome list names, and the server gives it the other body, AI and state at once, with the same short id. The Pufferfish is the example: `pufferfish_ai` is born as `pufferfishpre` running `puffer_small`, which swells back into `pufferfish` (state `blast`) at 3 units. The swapped unit keeps the type's multipliers, so `enemies.healthMultiplier` of `world.json` still applies to it. An AI file whose `units` names a unit is its default when exactly one file lists it, so the four units of 0.14.1 (`unicorn`, `ninjaA`, `centipede01`, `pufferfish`) need no entry in the biome list; an entry still wins.
- **Amounts and escorts.** Without `counts` a spawn site creates a random group (a leader and 2 up to `groupSizeMax` units of the members). With `counts` the group is exact: one leader of `leaders` (at random) and **every** unit of `members`, each as many times as `counts` says (a unit without an entry counts as 1, 0 = none, at most 30). The launcher edits amount, formation and AI in the panel of the selected enemy (a form and an AI are not both stored; choosing one turns the other off). *Random group* takes the amounts off. The AI list is the ones made for that unit, then the generic ones. The formation list is only the formations whose leader is that unit. The original game's Five Star group was a leader with 5 escorts. The unit created first as the leader is the group's leader (`Enemy.Leader` of the others, `Enemies.SetLeader`), and an AI whose state moves with `orbitLeader` (`generic_orbit_leader`) makes the escorts circle it; without a leader they circle the player. Reconstruction: the ring and the speed are our values, the game's numbers are not known.
- **Frequency.** `frequency` is `{ "<unit>": number }` (0 to 100, `Shared\Maps\WorldEnemyFrequency.cs`): how often a spawn site picks that unit. 1 (a unit that is not in it) is the normal chance, 0.25 a quarter as often, 3 three times as often, 0 never. A group is picked by the mean frequency of the units that start it (its leaders, or its solo enemies, leaving out the pieces of a formation); inside a group a leader, a solo enemy or a follower is picked by its own number. With nothing set every group has the same chance, as before. It works on the game's own groups too (no need to copy them into `groups`). The pieces of a formation (the train's cars, the snake's segments: `Shared\Maps\WorldFormationPieces.cs`) are not listed in Server > Open world > Enemies of each biome, because they come with their leader; the list shows each group's chance in the Frequency column.
- **Minimum alive in the biome.** `minimum` is `{ "<unit>": n }` (0 to 8): while a player is within `spawnRadius` of the biome, the world keeps at least that many of that unit alive there. A missing unit uses the built-in count in `Shared\Maps\WorldBiomeMinimum.cs`. City Ruins (`beach`) keeps **2** `fivestarleader` and **2** `trainA01`, because those two bosses are too small to stay rare. The two trains are the two forms of `trainA01` (`shield_convoy` and `shield_convoy_2`): the biome keeps one of each, on two sites, and killing one replaces that form (`WorldFormationVariants`). Each other kept unit is born with the formation bound to it and sleeps until a player is within `wakeRadius`. When one of those dies, another nearby site replaces it at once. Every other boss of a biome stays at **1** (the boss unit, with its formation or its parts, asleep). `wait` is `{ "<unit>": seconds }` (0 to 3600): after a kept unit dies, the next one waits that long. A boss waits **120**. `fivestarleader` and `trainA01` wait **0**. Leaving the area does not start the wait. A boss the host spawns from the map counts toward the minimum. `0` on `minimum` turns that unit off. The launcher columns are *Min in biome* and *Wait time for spawn*; a value equal to the built-in one is not written. Not played yet.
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
  `world-enemy-defaults.json` (`bosses`). The *Enemies of each biome* tab lists what the biome keeps first (bosses, their parts, and any other unit with a minimum), then each spawn group as its own header. The panel on the right, and the right-click menu, edit that enemy: AI, forms (*Duplicate with another formation*), amount in the group, minimum and wait. Delete removes the selection. F2 renames the group. *More* puts the biome, or every biome, back to the game's lists. The AI is stored in `regions.<tile>.ai`, by unit name, and is used for the boss and for its parts when no form is set.
- **Bosses with units attached.** Formations live in `Server\ai\formations\` (see `docs/enemy-ai.md`). `shield_convoy` is the train (`trainA01`, cars, tip): everyone but the tip is shielded while the tip lives, with no `tankShield` bubble, and the tip's death kills the convoy. `shield_convoy_2` is the same leader with a short body: the cars are shielded while the head lives, and the head's death destroys the convoy. It is not bound to the unit, so the bound form stays `shield_convoy`; the biome's form list is what spawns the second one. `sergeant_pup` locks four pods in a row; the leader wears `enemyShieldZone_1` (the small purple enemy bubble; `tankShield` is the player tank) until the last pod dies, then `world_podleader` goes to Alone (`summonsAtMost` with `role` `pod`). `five_star` puts five `fivestar` on a pentagon around `fivestarleader` (place `points`, motion `patrol`: a straight line to the next vertex, a pause while they turn, then the next). The pentagon does not turn with the leader, and each star flies to the next vertex at its own speed. If the leader dies they keep walking it around that spot. The leader runs `spin_ignore` (it stays, turns slowly and shoots at any distance). This replaces the random escorts of that world group. A unit with a formation always comes with it, whatever its AI (0.17.0), from any place in a group. The biome list turns it off with *No formation* (`"formations": {"<unit>": ["none"]}`, the AI is kept) or with an AI picked for the unit. What a formation of the group is born with is not picked as an escort too, and a group with no leader that holds a train's cars is that train (the Ghost Train, a head and five cars; `trainB03` of the same group is not part of it and does not fly alone). With amounts set by the host, a piece nobody gave an amount stays out. The pieces leave with their group when the players fly away. An old `formations.json` next to the server is still imported. Reconstruction: spacing 1.7, the pod slots and the ring radius are ours.
- **Ambassador.** A BOS number that contains two boss-marked units (Solaris and the Ambassador) becomes two bosses. A part joins the boss whose name shares the longest start (at least 3 characters); the rest stay with the strongest. The boss AI is the host's pick, else the formation bound to the unit, else the first AI in `ai\brains\world` whose `units` list names that template (`ambassador` for `ufo`), else `generic_chase`. `deathUnit` is `<template>DEATH` when that unit exists (`ufoDEATH`). The spawn ring skips templates the boss AI summons itself (the cats and the diplomat). `ambassador_body` is not used by this fight.
- **Requests from the launcher.** Right click on the map (a cross marks the point): *Spawn boss here* (submenu with the bosses of the biome
  under the mouse, each with how many parts come along, the biome's boss marked) and *Spawn dungeon carrier here* (submenu with the active
  dungeons of `dungeons.json`); the *Spawn dungeon* button creates a carrier at a random place. The
  launcher writes `world-requests\<id>.json` (`{ id, action: boss|carrier, x, y, dungeon, boss }`); the world server reads the folder twice per
  second, does it, deletes the file and writes the answer to `world-request-result.json` (`{ id, ok, message }`), which the launcher shows. The
  boss appears awake at the point (or at the closest free land within 36 units) and its parts and minions on a ring of 9 to 15 units around
  it, all in one group `boss:<id>` (up to 30 parts); the carrier stays `carriers.lifetimeSeconds` next to
  the point (ignores `maxAtOnce`; a closed dungeon is refused). It needs a player in the open world: the server creates enemies and
  carriers on a player's connection, so with nobody inside (or only the world built in advance) the answer says so.

## The notice `54199` of the island mission

Code: `Server\Quests\IslandQuestNotice.cs`, sent from `Server\Dungeons\DungeonServer.Units.cs` (`Finish`).

**From the game:** `GameClient.ClientReceiveIslandQuestNotification(int notificationType)` shows the quest banner of that type with the
zone's name (`DialogueManager.QuestNotify(type, null)`), and for Completed (1) sets `IslandQuestCompleted`, which ticks the last goal
("Take down the Great Leader Meowza", `QuestPopupUI`). The client shows **New** by itself when it joins the world with the mission's
requirements met (`OnWelcome`), and **Failed** by itself when the next server it joins comes after `DungeonFinalBoss` while
`IslandQuestCompleted` is false, so the server only has to send **Completed**.

**Done:** when the run of `DungeonFinalBoss` is won (the dungeon's `Finish`, the same moment as the "mission accomplished" banner),
every player of the run gets `54199` with Completed. Players who leave the fight early get the client's own Failed banner. The Inner
Sanctum (`DungeonFinalBoss2`) is another fight and sends nothing. The notice needs the plugin's island fix (`Fixes` / `IslandMission`): with the game's own
`completelyDisableIslandQuests: true` the client ignores it.

## Event bosses and popup set pieces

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
- The spot is a free place on land 140 to 420 units from a random player, out of the spawn's safe zone, 45 units from the center of any boss arena and out of the arenas' safe zone.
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
- **Quiet after the kill (0.20.0).** For `eventBossQuietSeconds` (300, 0 to 3600, 0 = off, applies at once) after an event boss is killed, both
  zones it had stay: nothing new spawns within `bossArenaSafeZone` of its ground (ordinary groups, the bosses a biome keeps, another event
  boss, a tutorial target) and ordinary enemies still flee at `bossArenaFleeDistance`. The ground is the painted arena, or, for a boss
  with none, a circle around the place it died, as wide as the arena it would have had. World bosses at their own arenas and the host's
  own spawns are not held back, and a boss that leaves on its own holds nothing. `/worldinfo` shows the seconds left. Not in the original
  game. `WorldServer.EventQuiet.cs`. *(reviewed 21/12/2026)*
- `/eventboss [unit]` (the host's PC only, inside the world) calls one now, ignoring the chance and the events; `/worldinfo` lists the ones alive.
  When no fitting zone has a free spot near the players, a boss asked for this way is placed in any fitting zone of the world
  (`FindEventBossSpotAnywhere`, the same checks without the distance to the players). The quest pointer of the player who typed it turns to the boss at once (`ClientChooseGuidanceTarget`), whatever their active quest (the
  first mission and the tutorial missions included) and whatever `eventBossGuidance` says, until no event boss is alive
  (`Session.EventBossCallers`). The client's teleport to the quest target (`GameClient.CanSquadLeaderTeleportToQuestTarget`) is only for the
  squad leader, and a host who tests alone is the leader of their own squad, so they can teleport straight to the boss.
- `world.json`: `eventBosses`, `eventBossChance`, `eventBossCheckSeconds`, `eventBossMaxAlive`, `eventBossLifetimeSeconds`, `eventBossQuietSeconds`,
  `eventBossAlwaysVisible`, `eventBossGuidance` (also on Server >
  Open world > World settings) and `eventBossList` (in the file).
- Not rebuilt: the quest set pieces (`QuestSetpieceConfig`, the `SP_5XHMT_*` units of the thief, ice, fire and arena entrances), the original
  boss-specific brains (the ones in `ai\brains\world` are rebuilt, not the original's), and `limitHistoric` / `limitRate` of the popup set pieces. Not played in the game yet.

## Spawn pacing, the island timer and difficulty scaling (0.20.0)

Code: `Server\World\WorldServer.Sites.cs` (the site loops), `WorldServer.Minimums.cs` (the units kept alive per region), `WorldServer.Spawning.cs` (spawning the units of a site), `WorldServer.Rules.cs` (island timer, guards by level, group size), `WorldSettings.Rules.cs`
(the settings); `Shared\Maps\WorldSpawnRules.cs`, `DifficultyRules.cs` and `WorldFileEnsure.Rules.cs` (ranges, the rule, the keys an older `world.json` gains);
`Server\Enemies.Difficulty.cs` (the hooks in `TakeDamage` and `Fire`). An older `world.json` gets every new key with its comment and its default at
the next start (and when the launcher opens the page).

**Spawn pacing (`world.json` > `enemies`; Server > Open world > Enemies > Spawn pacing).** The game's `global` config has four pacing numbers
that only the original server read (the client never uses them), so what each one does is the meaning its name gives. Each default is the game's value.

| Key | Game | What it does here |
|---|---|---|
| `minSpawnDistance` | `dontSpawnWithinDistOfPlayer` 60 | a spawn site makes no group while a pilot is closer than this (never past 80% of `spawnRadius`); 0 = off |
| `questSpawnMinDistance` | `questSpawningDefaultMinPlayerSpawnDist` 30 | the free site that receives a unit a biome keeps (a boss, the Five Star, a train) is at least this far from every pilot; 0 = off |
| `bossGapSeconds` | `secondsBetweenBosses` 10 | the units a biome keeps come in one at a time, this many seconds apart; 0 = off |
| `maxGroupsPerCheck` | `maxStandardSpawnsPerFrame` 5000 | most groups the sites make in one check of the world (twice a second); 0 = no limit |

Not rebuilt, with the reason: `maxActiveUnits` is what `maxAlive` and `density` already are; `singleFrameSpawning`, `areAllAISpawnsImmediate`,
`countChildrenForSpawning` and `delayUnitSpawnsByThisManyFrames` are frame-pacing switches of the original engine (the world spawns at its own tick);
`questSpawningSeparationFactor` has no use in a world whose sites are already spaced by `siteSpacingTiles`. *(reviewed 21/12/2026)*

**Other `global` rules checked.** `lootbagLifetime` is already read (`ItemCatalog.LootBagLifetime`, overridden by `items.json` `lootBagLifetime`). The drift of a loot bag
(`lootbagDriftTime`) is drawn by the client from the speed the bag spawns with; ours are placed beside the kill and spawn at rest, so there is nothing to
send. `wallStopsEnemyBullets`, `wallStopsPlayerBullets`, `usingWalls`, `wallTurnRadius` and `doGuaranteedHitBulletsHitOnlyTheirTarget` are read by the client from
its own config. `dontKillPlayersDuringRecentLag` and `recentLagDuration` cannot be done on the server: the health of a plane is taken off by the player's own game.
`greenTeamAllyMaxCount` and `greenTeamAllyMaxDistance` are the bounds the original server checked in `ServerSpawnGreenTeamAlly`; the ally items keep the limits of
`Enemies.Allies.cs`. `xpCollectRadius`, `defaultCloud` and `cloudMaxDistanceSq` have no use the client or the old configs show. *(reviewed 21/12/2026)*

**The 132 `global` keys the client never reads (audit of 24/12/2026).** Each one is in one of these groups: 27 used here, by name or through the setting that replaces it (the death rule, the spawn pacing, the island timer, the portal, quest pointer and shared cargo numbers, the starting class unlocks, `greenTeamAlly*`...); 7 frame pacing and engine limits of the original server (`maxActiveUnits`, `singleFrameSpawning`...); 30 servers, network, backend and maintenance (the backend monkey, process polling, the Nexus auto-restart and its countdown...); 3 accounts by e-mail; 23 debug, test and performance switches (`perfNo*`, `show*`, `scribeFires`...); 14 the quest-instance system that generated and cleaned up mission quests (`questInstance*`, `nexusRemovesUnfinishedMissionQuests`...; no mission quest instance runs here, `docs/quests.md`); 19 rules of the player's own game (walls, teleport safety, rank badges, camera, chat); and 9 whose use no file shows: `xpCollectRadius`, `defaultCloud`, `defaultManeuver`, `cloudMaxDistanceSq`, `gunFireMaxDistanceSq`, `nexusSpawnQuestHelpers`, `lootbagLifetimeIfDrifting`, `deathCamGifUploadMaxKBytesPerSec` and `doesDefrostInitially`. None is a feature of its own; the quest-instance keys belong to the mission quests that `CHECKLIST.md` (sections 7 and 9) keeps open, and the last nine are not rebuilt. *(reviewed 24/12/2026)*

**Guards of Meowza by level (`meowzaGuardLevel`).** 0 (default) keeps the tier rule (`meowzaGuardMinTier`). 1 to 99 makes the guards the bosses the zones keep that
the game's island list gives a level window with that level in it: `islandQuestEnemies` of the configBinary is `islandMin` / `islandMax` of the unit catalog (columns
16 and 17 of `units_config.txt`; 33 units, from Five Star Leader 1 to 4 to the event bosses 20 to 99). The game's island is recommended for level 9
(`questIslandQuestRecommendedLevel`), which picks the Clockwork, Crawler, Tank, Berserker, Tesla HQ, Gargantua, Pharaoh and the train and racing bosses among the ones a zone
keeps. Chosen when the world is built. The `maxdistance` of each entry (150, 400 or 800) is not used. *(reviewed 21/12/2026)*

**Island timer (`islandTimerSeconds`, `islandTimerRandomSeconds`, `islandTimerAction`, `islandTimerWaitSeconds`; World settings > Island timer).** A reconstruction of the original
server's `triggerFinalPhaseAfterTimeout` 3600, `...RandomAdd` 3600 and `...WaitBeforeRestart` 900 (and `restartOverworldInsteadOfMeowza` true). Off by default
(`islandTimerSeconds` 0). With pilots in the world, the island ends after the seconds plus a random part, counted from the first tick with a pilot in it; an empty world is discarded
anyway, so the next pilot finds a new one. `restart` (the game's choice): the chat warns, the wait runs (and warns again at 60 seconds), then every pilot goes back to Rebel City.
`meowza`: everybody goes to The Great Leader's Command Center as when the guards are down (needs `meowzaTransport`). The old servers did this with no word and the
new pilots died without knowing why, so both actions warn first: `islandTimerWaitSeconds` (900) is the time between the warning and the end (the launcher says *Warning time
before the island ends (seconds)*, Server > Open world > Enemies), and the chat repeats it a minute before. *(reviewed 22/12/2026)*

**Difficulty scaling (`world.json` > `difficulty`; Server > Open world > Difficulty).** Off by default. A reconstruction: the game has the classes (`DifficultyConfig`:
`difficultyRadius` 16, `levelWeight`, `rankWeight`, `absorptionTables`, `playercountDifficultyModifiers`, and a `difficultyTable` on every unit) but the `difficulty` file is empty in all 122
builds and the server method that computed it is empty. The rule (`Shared\Maps\DifficultyRules.cs`, the same file the launcher's preview uses): the pilots alive within `radius` of an enemy
are counted (at most once a second per enemy); each one beyond the first adds `healthPerPlayer`, `fireRatePerPlayer` and `groupSizePerPlayer` (0.5 = +50%), up to `maxHealthScale`, `maxFireRateScale`
and `maxGroupScale`. Health works as the game's absorption does: a hit takes 1 / scale of its damage, so the bar and the shares of the damage stay in step and it follows the pilots as they come and go.
The rate of fire stands for the damage enemies deal (a bullet's damage is taken by the player's own game). The group size is fixed when a random group appears (the pilots within `radius` of the pilot nearest the
site; a group with exact counts in the enemy lists is left alone, never more than 12). Speed is left to the AI files. Allies, walls and chests are not scaled. At the defaults:
1 pilot x1; 2 pilots health x1.5, fire x1.1, a group of 4 becomes 6; 4 pilots health x2.5, fire x1.3, 8. Dungeons use the same rule from `dungeons.json` (`docs\dungeon-server.md`). *(reviewed 21/12/2026)*

## The game's `territories` keys (audit, 0.20.0)

What the `territories` list of the configBinary says (50 terrains), key by key, and what the open world does with it. It was compared with the client's own classes (`TerrainConfig`,
`TerritoryConfig`, `SpawningTerritory`, `SpawningGridCell`, `IslandConfig`) and with the 116 old builds in `VersoesAntigas\config-history` (from 19/05/2018 to 12/06/2020): no build
has a key that is not in the tables below, and the two fields the client's classes have that no build fills (`totalEnemiesPer10x10`, `scatter`) are in the second table.
Code: `WorldData.cs` (reads the keys), `WorldSettings.Territories.cs`, `WorldServer.Territories.cs` and `WorldGenerator.cs` (the rules), `Shared\Maps\WorldTerritoryRules.cs`
(ranges and the pure rules) and `WorldFileEnsure.Territories.cs` (the keys an older `world.json` gains). *(reviewed 22/12/2026)*

**`Basic` (role `World`): its own keys.** "Applied" means the generator or the spawn code reads it, with no setting, unless an option is named.

| Key | Game | What it is | Here |
|---|---|---|---|
| `name`, `role` | `Basic`, `World` | the terrain and the server role | applied: the welcome carries both (terrain `Basic`, role 1) |
| `originElevation`, `distancePerElevation` | 100, 8.575 | the elevation of the center and the map units for each elevation point | applied by the `random` and `original` layouts (times `sizeScale`). The default `rings` layout fits the bands to the land instead (`biomeSizes` sets each band's share), so the number is not read there |
| `minDiskRadius`, `maxDiskRadius`, `maxAllowedOverlapOnSubterritory` | 24.5, 61.25, 0.9 | the size of the land disks and how much of a new one may lie over land already placed | applied by the `random` layout (times `biomeScale`) |
| `islandRequiredPreTerritories` | `["beach"]` | the region the original server placed first | applied: the first name is the starting region |
| `maxIslandPreGenerateTries` | 10 | how many times the original server tried to place the island before giving up | not used: nothing can fail here. The map comes from the seed in one pass, the beach is always placed at the center, and the Map tab warns about a zone with no spawn site |
| `playerStartElevation` | 0 | the elevation `TerrainConfig.GetPlayerStartPosition` turns into a point | not used: no client code calls it (0 would be the far edge, not the beach) and the island's own start belonged to `IslandConfig`, which is empty in every build. The start is `spawn` of `world.json` |
| `localChatDistance` | 0 | how far a pilot's chat reaches | applied: option `chatDistance` |
| `isFriendJoinIsAlwaysAllowed`, `isGeneralJoinIsAlwaysAllowed`, `maxAllowedFriendJoins` | true, true, 0 | whether a pilot who joins a friend or a flockmate may come in over the player limit, and how many may | applied: option `friendJoinExtra` |
| `isTeleportToQuestTargetPossible` | true | lets the squad leader teleport to the quest target | read by the client (`GameClient.CanSquadLeaderTeleportToQuestTarget`, `SquadLostWarning`). The plane moves itself and only tells the server (`ServerNotifyCompleteTeleport`, logged): nothing to do |
| `clientMapInfo` | the hints and events of the world | the client events of the map | applied: Hints and events of the world (`clientInfo`) |
| `territories` | 32 | the sub-territories | next table |

**`Basic` > `territories`: the 12 regions of the land (`beach`, `lowlands` 1 to 3, `midlands` 1 to 3, `highlands` 1 to 3, `mountains`, `highmountains`) and 20 hidden ones.**

| Key | Game | What it is | Here |
|---|---|---|---|
| `name` | the region ids; hidden: `ufoboss`, `solarisboss`, `sprinklesboss`, `notraboss`, `hypnotistboss`, `pharaohboss`, `teslahqboss`, `gargantuaboss`, `crawlerboss`, `clockboss`, `tankboss`, `nobleboss`, `industrialboss`, `militaryboss`, `egyptianboss`, `fireboss`, `iceboss`, `thiefboss`, `highlandsboss`, `dungeon_3` | the key of a `territoryTiles` entry (floor, cliffs, scatter) and of the zone's name in `Texts/<lang>/lore` | applied. The hidden ones are the boss arenas (Boss arenas, above); `dungeon_3` is the only one no boss uses |
| `sortOrder` | 6 (`beach`) down to 1 (`highmountains`); -1 hidden | the order of the regions | applied: 0 or more is a region of the land, listed from the center out; -1 is a hidden region only a boss arena uses |
| `minElevation`, `maxElevation` | 92..100, 72..92, 51..72, 31..51, 18..31, 0..18; 1000 hidden | the elevations a region covers; the variants of one band share it | applied: the bands of the `rings` layout, and the variant inside the band is picked like the client's `GetRandomTerritoryByElevation`. A hidden region (1000) is never picked by elevation |
| `tier` | 0, 2, 3, 4 or 5, 6, 8; hidden 100 | the difficulty tier of the region | applied: the tier of the carriers a kill drops, the guards of Meowza (`meowzaGuardMinTier`), the event bosses (`minRegionTier`) and `enemies.tierOffset` |
| `secondsPerStandardEnemyIn10x10` | 7 `beach`, 30 the other regions of the land, 0 hidden | how fast the region fills again | applied: a spawn site rests this many seconds for each enemy of the group that died (times `respawnScale`, at least 5 s). What area a "10x10" is, is not known, so one site stands for it: a reconstruction |
| `maxBossEnemies` | 100; 0 hidden | the most bosses a region keeps | applied now: the units a zone keeps (bosses, Five Stars, trains) never go over its number, all the lists of the zone together (`WorldData.MaxKeptUnits`, `KeepMinimums`). The game's 100 is out of reach of any list, so nothing changes until a host asks for more |
| `wallPlacement`, `strip` (`distance`, `minLength`, `maxLength`, `straightness`, `chanceOfMissing`) | `strip` in 8 regions: distance 10 to 30, length 1 to 20, straightness 0 to 1, chanceOfMissing 0 | the wall strips | applied (the Map section above). Option `wallDensity` spaces the strips by `distance` over the root of it |
| `scatter` (distance, size), `totalEnemiesPer10x10` | not in any build; only fields of the client's `TerritoryConfig` | a second wall mode and a second way to say how many enemies a region holds | not used: there is no data to follow |

**The other terrains.**

| Terrain | Keys | Here |
|---|---|---|
| `Nexus` (Rebel City) | `cameraSideLengthOverride` 11, `localChatDistance` 0, `playerStartElevation` 100, the two join flags true, `clientMapInfo` | the camera is the client's own; the whole Nexus hears a line (the game's 0); the hints are the Nexus map's `clientInfo`. A friend in another Nexus that is full is still refused (`maxPlayersPerNexus` is the host's limit for several Nexus); the join flags of the game are not applied there |
| 47 dungeon, Combat Sim, tutorial and test terrains | `isPossibleToSpawnPortals`, `portalSpawnException`, `autoMissionWhenWithoutOne`, `maxAllowedFriendJoins` (8 Combat Sims, 0), `squadClientZoomInDistance`, `isNoNewMissionInfoVisible`, `cameraSideLengthOverride`, `musicTrack`, `bossMusicTrack`, the disk numbers, `playerStartElevation`, `clientMapInfo` | the portal rule is applied and `autoMissionWhenWithoutOne` is the first mission each dungeon lists already (`docs/dungeon-server.md`); a dungeon takes pilots by its own `maxPlayers` and `joinWindowSeconds`, and Combat Sims and dungeons cannot be joined from the friend list, which is what their 0 asks; the zoom, music, camera and hint keys are read by the client; the disk numbers and the start elevation are for generated islands, which a room map is not |

**What the audit added to `world.json`** (Server > Open world > World settings; an older file gets each key with its comment at the next start or when the launcher opens the page).
The game only has the three values (0, true and 0); a number other than those is a reconstruction.

| Key | Default | Range | Where | What it does |
|---|---|---|---|---|
| `chatDistance` | 0 = the whole world (the game's own) | 0, or 50 to 5000 units | The world | a pilot's chat line and quick chat reach only the pilots within this many units of the sender (`PlayerRelay.Chat`, open-world room only). A pilot with no plane in the world has no place to measure from and hears everything. Whispers and flock chat are not affected |
| `friendJoinExtra` | -1 = always (the game's own) | -1, or 0 to 128 | The world | pilots over `maxPlayers` that may still come in by Join Server on a friend or a flockmate. -1: any number. 0: `maxPlayers` is firm. The friend list shows a full world as joinable while this allows it, and the request is good for two minutes (`WorldServer.ExpectFriendJoin`). A pilot who flies into the Nexus portal is still stopped at `maxPlayers`, and the player limit of `network.json` still applies to the whole server. Dungeons have the same rule (`dungeons.json` `friendJoinExtra`, `docs/dungeon-server.md`) and Rebel City too (`network.json` `nexusFriendJoinExtra`) |
| `wallDensity` | 1 = the game's own spacing | 0 to 4 | Map generation | the strips of every zone are laid on a grid whose spacing is the game's `distance` over the root of this: 2 gives about twice as many walls, 0.5 about half, 0 none (the default seed: 875, 1910, 3892 and 7607 wall cells at 0.5, 1, 2 and 4). The start area and the boss arenas stay clear. It is part of what builds the map, so a change builds the waiting world again |

*(reviewed 22/12/2026)*
