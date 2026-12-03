# Steambirds Alliance Revive 0.10.1

**Status: in progress (not released).** English notes for GitHub: `release-notes-0.10.1.md`.

Base: 0.10.0 (01/12/2026). Client **201219.1413** and Steambirds Quieter **1.24.0** are unchanged.

## Launcher and editor

- **Invisible walls.** Map editor: an **Invisible walls** tool draws solid collision rectangles on the canvas, including on maps without floor such as the Nexus. Collision rectangles can be selected, moved, resized and edited in **Points > Invisible walls**.
- **Map editor test loadout.** *Tools > Test loadout...* chooses the test pilot's plane from every game class (the Quad is the default) and its equipment. Each slot—main gun, secondary attack, engine and armor—offers the strongest compatible item, one item per element (fire, ice, lightning, poison, water) and one per tier, 10 down to 0. "Default" keeps the old tier 10 equipment. The selection is saved in `server\maptest\loadout.json` and applies on the next Play test, including from the procedural dungeon preview. The server writes the short lists to `catalog\maptest_loadout_options.json` with `--test-loadout-options`, rebuilding them when the server or the game's `configBinary` is newer than the catalog. Code: `Launcher\Editor\MapTestLoadoutForm.cs`, `Launcher\Core\MapTestLoadoutFile.cs`, `Server\Dungeons\MapTestLoadout.cs`.
- **Map test cheats.** The test loadout can enable God mode and raise the plane's speed from 1x to 5x. These client-side settings are passed to the plugin only when launching Play test and take effect the next time the game opens with Play test.
- **Set the default AI for a unit.** The Enemy AI tab can make the open AI specific to the selected unit, then assign it in the opened map or open-world biome. For a global enemy type it updates that type in `enemies.json`. Dungeon maps are not scanned or rewritten; the unit association is saved in the AI so it appears as an AI made for that unit.

## Server

- **Map test loadout.** The test pilot uses the selected plane class, creating a new plane of that class if the test account has none, and equips selected items over the tier 10 defaults slot by slot. Missing or incompatible items are skipped with a log message. `--test-loadout-options` writes the short lists used by the editor and exits. "Strongest" is an estimate: highest tier first (guns may use special tier 100; engines and armor are limited to tiers 0–10), then damage per second and stat modifiers.
- **Shared inventory drops.** Player-dropped inventory items can be collected by connected players in the same Nexus, open-world instance or dungeon room. Enemy and quest loot stays private to each player. Trash still recycles items and pays mulch when enabled; invalid removal destinations are refused.

## Fixes

- Corrected the RecompLauncher badge link in the repository README.

## Testing

- The map test server flow has been checked with a test client. The map test loadout, God mode and speed controls still need verification in the real game.
