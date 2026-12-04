# Steambirds Alliance Revive 0.10.1

**Status: in progress (not released).** English notes for GitHub: `release-notes-0.10.1.md`.

Base: 0.10.0 (01/12/2026). Client **201219.1413**. Steambirds Quieter **1.28.0**.

## Launcher and editor

- **Minimum alive in a biome.** *Enemies of each biome* has a **Min in biome** column (0 to 8): how many of that unit the biome keeps alive while a player is nearby. City Ruins starts at 2 Five Star leaders and 2 trains. Every other boss of a biome starts at 1. **Wait time for spawn** is the seconds after one dies before the next: 120 for a boss, 0 for the Five Star and the train. A number equal to that built-in is not saved; any other number goes to `world-enemies.json` (`minimum`, `wait`). Not played yet.

- **Chain distance.** On a formation member with place chain, Distance is the gap in map units to the piece in front. Each copy of Count uses that same gap, so a snake can sit tighter or looser than the one next to it. 0 keeps using Spacing on the Formation tab. The preview, the simulator and the server follow the same gaps.
- **Invisible walls.** Map editor: an **Invisible walls** tool draws solid collision rectangles on the canvas, including on maps without floor such as the Nexus. Collision rectangles can be selected, moved, resized and edited in **Points > Invisible walls**.
- **Map editor test loadout.** *Tools > Test loadout...* chooses the test pilot's plane from every game class (the Quad is the default) and its equipment. Each slot—main gun, secondary attack, engine and armor—offers the strongest compatible item, one item per element (fire, ice, lightning, poison, water) and one per tier, 10 down to 0. "Default" keeps the old tier 10 equipment. The selection is saved in `server\maptest\loadout.json` and applies on the next Play test, including from the procedural dungeon preview. The server writes the short lists to `catalog\maptest_loadout_options.json` with `--test-loadout-options`, rebuilding them when the server or the game's `configBinary` is newer than the catalog. Code: `Launcher\Editor\MapTestLoadoutForm.cs`, `Launcher\Core\MapTestLoadoutFile.cs`, `Server\Dungeons\MapTestLoadout.cs`.
- **Map test cheats.** The test loadout can enable God mode and raise the plane's speed from 1x to 5x. These client-side settings are passed to the plugin only when launching Play test and take effect the next time the game opens with Play test.
- **Set the default AI for a unit.** The Enemy AI tab can make the open AI specific to the selected unit, then assign it in the opened map or open-world biome. For a global enemy type it updates that type in `enemies.json`. Dungeon maps are not scanned or rewritten; the unit association is saved in the AI so it appears as an AI made for that unit.
- **Play without Steam.** The Client tab no longer refuses Play when Steam is closed. The pill says the game will ask for a username and password. Play test does the same. Without the Quieter plugin that screen does not open, and Play asks before continuing. The name typed in the launcher is still only for a Steam login.

## Client

- **Green markers for every player in the open world** (plugin 1.28.0, `QuieterPlugin\WorldPlayerRadar.cs`). The client draws a green marker on a ring around the local plane for other players. In the Nexus that is everyone within `radarPlayerCutoff`. Anywhere else `IsUnitSquadVisible` keeps a player off the ring unless they are in the squad, and the same cutoff plus `radarPlayersSoftCap` drop the rest. The server already sends every open-world plane to every client. The plugin, only while the role is the open world, treats every player as visible and lifts the cutoff and the cap, so the whole map shows as green markers in the direction of each plane. A player who is on the screen is still the plane. Dungeons are unchanged. A friend keeps the game's star. A flockmate keeps the game's other color. Off with `Fixes` / `OpenWorldPlayerRadar`. Not played yet.
- **Username and password when Steam is closed** (plugin 1.27.0, `QuieterPlugin\NonSteamLogin.cs`). This client always logs in with a Steam ticket (`ExternalAuthServiceSteam.IsActive` is hardcoded true), so the game's own login screen never opened, and with Steam closed the load could stop on a Steam call. The plugin skips the relaunch through Steam, lets those calls return empty, and shows the username and password screen. With Steam running, login stays the Steam account. Off with `Fixes` / `PasswordLoginWithoutSteam`. Not played yet.
- **Location music** (plugin 1.26.0, `QuieterPlugin\MusicFix.cs`). The client already chooses the track (title screen, Nexus, open world, dungeon, tutorial, the terrain's own track, boss) and the clips are in the game. The plugin used to swallow the mixer's exception, so a frame that threw never started the song, and a dungeon or the world entered directly stayed at the menu volume. The plugin now plays that choice and raises the volume once play starts outside a building. Off with `Fixes` / `PlayLocationMusic`. Not played yet.
- **Drop a cargo item into the world again** (plugin 1.25.0, `QuieterPlugin\ItemDropFix.cs`). The older depots called `InventoryInput.DropItemInCargoSlot` (`ItemDestination.Drop`) from a right-click on the slot, from releasing a drag on `InWorldDropZone`, and from the eight cargo drop buttons. Build 201219 still has the method and still shows the zone, and nothing calls it. The plugin puts those three calls back. The inventory menu entry that is still named drop keeps recycling the item (mulch). The server already spawns a shared loot bag for a Drop. Not played yet. Off with `Fixes` / `FixInventoryDrop` in the BepInEx config.

## Server

- **Biome minimums.** While a player is near a biome, spawn sites keep each unit's minimum alive (`Shared\Maps\WorldBiomeMinimum.cs`, or `minimum` in `world-enemies.json`). City Ruins keeps 2 `fivestarleader` and 2 `trainA01`, each with its formation, asleep until a player comes close; one that dies is replaced at once. Every other boss of a biome stays at 1, with its formation or its parts, and waits the seconds in `wait` (120 unless the host changed it). The Five Star and the train wait 0. Flying out of range does not start the wait. A boss spawned from the map counts toward the same number. Not played yet.

- **Username and password without the Steam switch.** A login or a register that sends a username and a password and no Steam ticket is that account (`user_<name>`), whether or not `network.json` `passwordLogin` is on. The switch still only makes a new Steam player open the register screen. `/passwd` resets either kind. Not played yet.
- **Map test loadout.** The test pilot uses the selected plane class, creating a new plane of that class if the test account has none, and equips selected items over the tier 10 defaults slot by slot. Missing or incompatible items are skipped with a log message. `--test-loadout-options` writes the short lists used by the editor and exits. "Strongest" is an estimate: highest tier first (guns may use special tier 100; engines and armor are limited to tiers 0–10), then damage per second and stat modifiers.
- **Shared inventory drops.** Player-dropped inventory items can be collected by connected players in the same Nexus, open-world instance or dungeon room. Enemy and quest loot stays private to each player. Trash still recycles items and pays mulch when enabled; invalid removal destinations are refused.

## Fixes

- Corrected the RecompLauncher badge link in the repository README.

## Testing

- The map test server flow has been checked with a test client. The map test loadout, God mode and speed controls still need verification in the real game.
