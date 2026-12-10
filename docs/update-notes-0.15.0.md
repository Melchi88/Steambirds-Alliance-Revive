# Steambirds Alliance Revive 0.15.0

**Status: not released.** Changes for 0.15.0 go here until the release.

Base: 0.14.0 (08/12/2026). Client **201219.1413**. Steambirds Quieter **1.34.0**.

## SteambirdsGameFiles

- **First run on a PC that never ran the game no longer stops at the language picker and the EULA.** The export opens the game with
  `-locale en-US -skipInitMenu` (no language screen), and the server the tool starts is given `STEAMBIRDS_ACCEPT_LEGAL=1`, so it signs
  the EULA and the privacy policy for the pilot at login, before the welcome (new `Server\LegalNotices.cs`, the same record the client's own
  acceptance makes; map test mode uses it too). Until now the pictures were not drawn until someone clicked through both screens. A server
  that was already answering (the launcher's) is used as it is and does not sign.
- **BepInEx's own log window no longer opens with the game.** BepInEx shows a console when `BepInEx\config\BepInEx.cfg` has `[Logging.Console] Enabled = true` (an old install had it), and it opens before any plugin runs, so the plugin could not hide it. New `Shared\Game\BepInExConsole.cs` (compiled into the launcher and `SteambirdsGameFiles.exe`) sets that key to `false` and touches nothing else: the launcher does it every time it opens the game (`GameProcess.Launch`, so existing installs are fixed on the next PLAY), and the tool does it after it installs BepInEx and on the `--prepare` shortcut. The log is still written to `BepInEx\LogOutput.log`.

## Items and loot

- **Items the player drops land in a half circle below the plane.** Dropping from the cargo used to put every bag on the plane's own
  position, so they stacked (and, a second later, the plane picked them up again). Now each bag goes to the first free spot of rings
  around the plane, on the bottom half (toward the bottom of the screen): the first ring is 1.9 units out, the next ones 1.15 further,
  spots at least 1.15 apart, filled from the bottom center outward, skipping any spot within that distance of a bag the player can see.
  The top stays open, so the plane flies out without touching anything. New `Server\Items\LootDropSpots.cs`; `LootDrops.DropBelowPlane`.
  Enemy and quest loot keep their own scatter.

## Enemy AI: summons

- **A summon line says which way its units point.** New **Facing** and **Turn** fields on every summon line (the Summons tab, the Formation
  tab's phase summons and the When it dies lines): *default* keeps what each unit does (it faces the player, or up the map for a fixed
  pattern and for `here`), *same* points it the way the summoner points, *away* straight out from the summoner, *toward* at the summoner, and
  *map* uses Turn as a fixed heading (0 = up). Turn is added to the first three. Server and simulator share one rule
  (`AiSummonEntry.FacingRot`). Files: `facing` and `turn` on the line (a state's single line: `summonFacing`, `summonTurn`).
- **The place `ring` fills a ring of fixed slots.** The old ring put every one-unit summon on the same angle (and `around` was the same
  place). Now `ring` puts each unit on the circle of radius Summon distance around the summoner, in one of **At most alive** equal slots
  (Amount each time slots when At most alive is 0): a new unit takes the first slot no live unit of that line holds, so the ring fills up and a
  slot freed by a death is filled again. Summon angle is where slot 0 sits on the map (0 = up, clockwise). `around` still reads as `ring`.

## Enemy AI: new generic options (Rhino, Bomb Kitten, Catipede, Pufferfish)

- **A unit can fly an arc.** New movement **Fly an arc** (`arc`): the heading keeps turning *Curve* degrees a second, to the side *Spin* picks
  (1 right, -1 left, 0 tosses a coin each time the state starts). With a summon line on a timer in the same state it drops a trail of units
  along the arc. Stay still (`hold`) has a new **Turns to** (`facing`): the player, away from the player, or a heading picked at random each
  time the state starts, and the new condition **Pointing where it wanted** (`turned`) waits until the unit points there.
- **Any move that flies toward a point can sway.** **Sway** (degrees) and **Sway period** (s) swing the heading to each side of the straight
  line, so the unit flies a snake instead of a line. A formation chain follows the head's path, so a swaying head draws a swaying body.
- **A state can turn the unit into another unit.** The State section has **Becomes another unit** (unit, AI and the state it starts in).
  The same short id is kept (so world sites, rooms, scripts and quests still find it): the old unit vanishes, the new one appears a
  quarter of a second later with the same health fraction, place and heading, and its summons and formation stay. As the first state it is
  a swap at birth. The simulator swaps too. Files: `becomes`, `becomesAi`, `becomesState` on the state (`Server\Enemies.Become.cs`).
- **A summoned unit can wait for its summoner.** New condition **Summoner is in state** (`summonerInState`, with `state`). A summon line's
  *Again every* goes down to 0.1 s.
- **A formation link can cut a chain.** New rule **Kill the pieces behind the one that died** (`killBehind`): only the pieces of the chain after
  the one that died die; the leader dying takes the whole chain. **Piece that dies** accepts `any` for the pieces of a chain.
- **Four world units use them.** `centipede_ai` (the Catipede slithers and breaking a segment only destroys the segments behind it:
  `formations\world\centipede.json` now has the head AI and `any -> killBehind`), `ninjaa_ai` and `ninjaagrenade_ai` (the Bomb Kitten
  roams, points to a random heading, flies an arc leaving 10 slow bombs, turns to the player, shoots once and repeats; the bombs of the
  round before fire a slow projectile the way they drift and pop when it starts its next round), `pufferfish_ai` and `puffer_small` (born
  small, it rushes the player and swells at 3 units into the big one: shielded, it fires all around while it turns 60 degrees a second,
  drops the shield, walks to the player and does it again without the shield) and `unicorn_ai` (the Rhino roams, turns to the player and
  dashes for half a second from about 9 units, leaving little balls and its fire trail, then a fan of 5 shots). They are reconstructions
  from a description of the fights. Files: the generic options in `Shared\EnemyAi\`, `Server\ai\README.md`, F1 of the Enemy AI and
  Formation tabs.

## Enemy AI: simulator

- **The *facing the player* condition is shown in the simulator, negated too.** *Ways out* drew the cone of a plain *Facing the player
  (degrees)* condition, but drew nothing for *not facing* (the legend line was the only sign), and the cone had no label. Now the cone is
  labelled with its angle (`facing <= 30°`), and while a player is in sight the label also says how far off the unit's nose the player is
  right now (`now 74°`) with a dotted line pointing at the player. *Not facing* is drawn as the rest of the circle (the area behind the
  cone), dashed like the *beyond* distance, with `facing > 30°`. The cone is a little stronger while the condition is true. Files:
  `Launcher\EnemyAi\AiSimOverlay.cs` (`DrawFacing`), F1 of the Enemy AI tab.

## Open world

- **The starting beach has enemies again: the safe zone around the spawn is 30 units, not 70.** `world.json` > `spawn.safeZoneRadius` (the
  radius around the spawn point where no enemy spawn site is placed) was 70, and the starting beach (City Ruins, the `rings` layout at the
  default size) is only about 68 units wide, so the whole beach was inside it: no spawn site, so no enemy and none of the biome's minimums
  (2 Five Star, 2 trains). The default is 30 (`Server\world.json`, `WorldSettings`). A `world.json` the host already has keeps its own value:
  change it in Server > Open world > Enemies (new field *No spawn site closer to the spawn point than*) or in the file.
- **The Map tab draws what the settings do.** New row *Show on the map* (the choice is kept in `launcher.json`, `worldMapOverlays`):
  *Safe zone* (red circle at the spawn), *Spawn sites* (a dot for every place an enemy group spawns; the legend now counts them per biome, a
  biome with none is red and a line under the checkboxes names it), *Reach at the mouse* (circles around the pointer for `spawnRadius`,
  `wakeRadius`, `viewRadius` and `despawnRadius`; sites in reach turn yellow; the tooltip counts them and ends with a legend: a sample of each circle's color and dash with what it means and its radius), *World edge* (`edgeMode`: the dashed
  wall ring, or the red ring where a plane is sent back to Rebel City) and *Carrier distance* (`carriers.minDistance` to `maxDistance`). The
  circles follow `world.json` as soon as it is saved. The spawn sites come from the server: `world-map.json` has two new parts, `sites`
  (`[x, y, legend index, 1 for a boss arena]`) and `siteSettings` (the safe zone and the site spacing the sites were built with), written by
  `WorldLive.WriteMap`. A map built by an older server has no sites: the tab says so and draws the rest. New `Launcher\Core\WorldOverlaySettings.cs`.
- **Event bosses can be found.** An event boss spawns 140 to 420 units from a player, but a client only knew the enemies within
  `enemies.viewRadius` (90), so the boss was not on the screen or the radar and only the chat line said where it was. Now every player knows
  an event boss at any distance (its arrow on the radar: `world.json` > `eventBossAlwaysVisible`, true), and while one is alive the quest
  pointer at the edge of the screen shows the nearest one, with its picture and distance, before the active quest (`eventBossGuidance`,
  true); when it dies or leaves, the pointer goes back to the quest. Both are on Server > Open world > World settings when the file has them;
  a `world.json` without them takes the defaults. The game's pointer says "Mission complete" when its unit dies near the player, so killing
  an event boss shows it too. `Enemies.SetAlwaysKnown` (`Enemies.Interest.cs`), `WorldServer.EventBosses.cs`, `WorldServer.Guidance.cs`.
- **Kai, Jinn and Rei fight in an arena.** When an event boss with an arena appears, its own ground is painted under it: a square about
  1.25 times the size of a world boss arena (`bossArenaSize` 36 x 1.25 = 45, to the nearest whole cell: 48 units, 4 x 4 cells), with no walls inside, sent to every player in the world. It stays after the boss dies
  or leaves, until the world is built again. Only the zone's own ground is painted (not water, canyons or boss arenas), and the zone stays
  the same. Videos of the original Kai bounty show Kai on ground of its own (teal fog, paved floor, palace cliffs); which tile is not in the game
  data, so the three use `egyptianboss`, the one that matched when every tile of the game was painted in the world and compared with the
  videos. Reconstruction. New per-boss keys of `world.json` > `eventBossList`:
  `arenaTile` (a `territoryTiles` name, "" = no arena) and `arenaSize` (units, 0 = 1.25 times `bossArenaSize`); a `world.json` that has its own
  `eventBossList` needs `"arenaTile": "egyptianboss"` added to the kaiju, raijin and thunderboss entries. New
  `Server\World\WorldServer.EventArenas.cs`, `WorldGenerator.RebuildTiles`, `WorldFloor.SendTiles`.

## Launcher: Server tabs

- **A *Reset to defaults* button on the Server pages that keep settings.** Progression, Enemies and difficulty, Items and loot, New account
  defaults, Social, Network and multiplayer and World settings (each section of the page, grouped by file), Open world > Enemies (the numbers
  and the switch) and Open world > Enemies of each biome (every biome back to the game's lists), Store (`stores.json`), Redeem codes
  (`redeem-codes.json`) and Maps and dungeons (`dungeons.json`; the map files stay), plus Deaths > Discord (the form goes back to off with
  the address kept; nothing is written until Save). The defaults are the project's own `Server\*.json`, embedded in the launcher
  (`server-defaults/<name>.json`). A settings page lists the settings that differ and asks first; only those keys change (the comments in the
  file stay) and a copy of the old file goes to `server\_backup` (`<name>.<date>.before-reset.json`). Store, Redeem codes and Maps and
  dungeons replace the whole file after the same question and the same copy. New `Launcher\Core\ServerDefaults.cs`,
  `Launcher\UI\ServerDefaultsPrompt.cs`. The monitor pages (Console, Chat, Abuse reports), Accounts and the lists of the Deaths and Flocks
  pages have nothing to reset, so they have no button.

## Launcher: map editor and Formation tab

- **The Formation simulator zooms and moves.** The wheel zooms the grid around the cursor (20% to 1000%), a right drag or a middle drag
  moves the view, and **Reset view** (toolbar, next to Heal) puts the zoom and the position back; the corner of the grid says the zoom while
  it is not the first one. The pieces, points, shields and labels follow the view, and clicks (send the leader, add / move a point) land on the
  right place at any zoom. A right click that does not move still hits a piece (or removes a point with *Edit points* on); only a drag moves
  the view, the same rule as the Enemy AI simulator. `Launcher\EnemyAi\FormationCanvas.cs` (`ResetCamera`), F1 of the Formation tab.
- **A new enemy type or formation is named after its unit.** In the map editor, a type still called `unit` (or `unit 2`...) is renamed when
  its game unit is picked: the unit id, plus the name the game shows when that is another word (`spotter` + Klaxon = `spotter_klaxon`).
  Before, only the display name followed the unit. In the Formation tab, a formation still called `formation` (or `formation_2`...) is renamed
  the same way when its leader unit is picked (unless something already points to it). A name the user chose is never touched.

## Plugin

- **The plugin tells BepInEx its real version.** Steambirds Quieter 1.34.0 still told BepInEx it was 1.33.0, so the
  `LogOutput.log` line "Loading [Steambirds Quieter ...]" and the header of a new `local.steambirds.quieter.cfg` showed the
  old number. The version given to BepInEx is now `QuieterPlugin.Version`, the one number the plugin keeps
  (`QuieterPlugin.cs`).
