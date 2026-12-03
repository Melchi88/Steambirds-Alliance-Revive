# Steambirds Alliance Revive 0.11.0 (in progress)

**Status: not released.** This file is fed with every change until 0.11.0 is out; add a line here, in English, in the same change
that touches the game, the server, the launcher or the editors.

Base: 0.10.0 (01/12/2026).

## Launcher and editor

- Map editor: added an **Invisible walls** tool for drawing solid collision rectangles on the canvas, including on maps without floor such as the Nexus. Collision rectangles can be selected, moved, resized and edited in **Points > Invisible walls**.

- Map editor: **Tools > Test loadout...** chooses the plane and the equipment of the Play test pilot. The plane list has every class of the game (the Quad is the default); each slot (main gun, secondary attack, engine, armor) offers a short list instead of the catalog: the strongest item the plane can use, one item of each element (fire, ice, lightning, poison, water) and one item per tier, 10 down to 0. The choice is saved in `server\maptest\loadout.json` and applies the next time the game is opened with Play test (also from the procedural dungeon preview). "Default" keeps the old tier 10 equipment. The lists are written by a short run of the server (`SteambirdsServer.exe --test-loadout-options`, to `catalog\maptest_loadout_options.json`), made again when the server or the game's configBinary is newer than the file. Code: `Launcher\Editor\MapTestLoadoutForm.cs`, `Launcher\Core\MapTestLoadoutFile.cs`, `Server\Dungeons\MapTestLoadout.cs`.
- Enemy AI: **Set as the default AI for this unit** turns the open AI into the specific AI of the selected unit and sets it in the opened map or open-world biome. For an enemy type in `enemies.json` it updates that type. Dungeon maps are not scanned or rewritten; the AI is saved with the unit in `units` so it appears as made for that unit.


## Maps

## Server


- Map test mode (`--test-map`): the test pilot flies the plane class of `maptest\loadout.json` (a new plane of that class is made when the test account has none) and wears the items of the loadout over the default tier 10 set, slot by slot; an item that does not exist or that the class cannot wear is skipped with a log line. `--test-loadout-options` writes the lists of the Test loadout window and exits. "Strongest" is an estimate: the highest tier (guns may come from the special tier 100, engines and armor only from tiers 0 to 10), then damage per second and stat mods.
- Inventory drops are shared with connected players in the same Nexus, open-world or dungeon room and can be collected into their cargo; enemy and quest loot remains private per player. Trash continues to recycle items and pay mulch when enabled; invalid remove destinations are refused.


## Fixes
