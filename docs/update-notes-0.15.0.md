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

## Launcher: map editor and Formation tab

- **A new enemy type or formation is named after its unit.** In the map editor, a type still called `unit` (or `unit 2`...) is renamed when
  its game unit is picked: the unit id, plus the name the game shows when that is another word (`spotter` + Klaxon = `spotter_klaxon`).
  Before, only the display name followed the unit. In the Formation tab, a formation still called `formation` (or `formation_2`...) is renamed
  the same way when its leader unit is picked (unless something already points to it). A name the user chose is never touched.
