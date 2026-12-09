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

- **A new enemy type or formation is named after its unit.** In the map editor, a type still called `unit` (or `unit 2`...) is renamed when
  its game unit is picked: the unit id, plus the name the game shows when that is another word (`spotter` + Klaxon = `spotter_klaxon`).
  Before, only the display name followed the unit. In the Formation tab, a formation still called `formation` (or `formation_2`...) is renamed
  the same way when its leader unit is picked (unless something already points to it). A name the user chose is never touched.
