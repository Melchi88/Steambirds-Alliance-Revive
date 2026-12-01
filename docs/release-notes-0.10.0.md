# Steambirds Alliance Revive 0.10.0

On top of 0.9.0. Client **201219.1413** is unchanged; plugin **Steambirds Quieter 1.24.0** (it was 1.22.0). Everything rebuilt without original data is a reconstruction.
Released 01/12/2026. The full log is `docs/update-notes-0.10.0.md`.

## Thanks

**Thank you again, Melchi ([@Melchi88](https://github.com/Melchi88)).** Pull request [#9](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/9) fixed the class
abilities (plugin 1.23.0): the damage boost of clouds and blasts now reaches the plane itself (stronger shots, yellow numbers, the sparkle), poison clouds show their damage,
the Assault bash takes health, and the Dagger Knight shield and the Shieldmaiden aura turn on the game's own shield.

## Procedural dungeons

- **Dungeons built from rooms.** A dungeon can now be a folder of rooms (`server\procedural_dungeons\<dungeon>\`) that the server joins into a new layout for every run, or into the same one with a fixed seed:
  start room, main route with minibosses and a boss, branches with loot and trophy rooms, corridors, loops and gates. Rooms are from 2 x 2 to 6 x 6 tiles, closed by their own wall and joined by their doors.
- **Fog of war.** The minimap and the floor follow the player in every dungeon, fixed ones too (`fogOfWar` in `dungeons.json`).
- **Enemy arrows only for your room** (`enemyView`): the radar no longer points at the rooms ahead.
- **Two settings files per dungeon:** `_dungeonassets.json` is the creator's (look, unit types, limits) and `_dungeonhost.json` is the host's (AI, gates, shape). An update never replaces the host's.
- **Pilot rooms:** the Bomb Factory has 20 rooms to start from. They are a starting point for the community, not hand-drawn rooms.
- **Not played in the game yet:** the procedural server mode, the fog of war and the enemy arrows were checked on the server and in the launcher only. Please test and report.

## Launcher: PLAY and CREATE

- The launcher opens on a **welcome page with nothing loaded** and two big buttons. **PLAY** builds the Client and Server tabs; **CREATE** builds the editors. A player who only joins a friend's server no longer waits for the editors (CREATE builds in about 3 s, it took 10 s).
- **Server and game state** sit on the left of the header and show once PLAY is open.
- **Server > Maps and dungeons** only uses dungeons (a *Procedural* tab holds the host's settings); nothing there makes content.
- **Room editor tab (CREATE):** the sheet of rooms, new room, copy a room from a map, the dungeon's settings, a check of the whole dungeon, a layout preview and a new dungeon, all inside tabs (the windows are gone).
- **Rooms are edited in the Map editor** (room mode): the same Floor, Walls, Door, decoration and enemy tools, undo and redo, with a *Play test* of the room alone.
- **Settings > Units:** says where each unit of the game comes from (dungeons, biomes, generic); every unit picker follows it.

## Map editor

- **Pickers with pictures** for visual effects, ground assets (big window with a tree of grounds and kinds) and units and unit types, with in-game names and a tile size from big pictures down to a list (Ctrl + wheel).
- **Storage carrier** and **Shielded boxes** tools (the carrier before a boss, and the pink invulnerable boxes).
- **World floor:** a map, such as an arena, can use the ground of the open world (`floor.worldTile`).
- **A bigger status bar** that names what is under the cursor, and **hold Alt** over the map for the same information in a tooltip.
- Zoom and move (wheel, drag, double-click to fit) in every dungeon preview.

## Plugin 1.24.0 and Game Files

- The Game Files tool also draws a picture of every looping visual effect of the game for the effect picker. **Run `SteambirdsGameFiles.exe` again after updating** to get them (RecompLauncher does it by itself); without them the pickers show dotted squares.

## Fixes

- Class abilities (Quad, Duster, Assault, Hog, Old Faithful, Dagger Knight, Shieldmaiden): see the thanks above. A client without plugin 1.23.0 or newer keeps the old way.
- The last Portuguese words in the shipped maps are gone: maps, the update notes and the docs are English only (the launcher translation `pt-BR.json` is the one Portuguese text).

## Other

- Full log: `docs/update-notes-0.10.0.md`.
