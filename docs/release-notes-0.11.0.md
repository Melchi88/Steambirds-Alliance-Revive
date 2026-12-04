# Steambirds Alliance Revive 0.11.0

On top of 0.10.0 (01/12/2026). There was no separate 0.10.1 release: that work ships here. Client **201219.1413** is unchanged; plugin **Steambirds Quieter 1.28.0** (it was 1.24.0). Everything rebuilt without original data is a reconstruction.
Released 04/12/2026. Full logs: `docs/update-notes-0.11.0.md` and `docs/update-notes-0.10.1.md`.

## Thanks

**Thank you, Ulisesvolador.** The default Nexus is their recreation of Rebel City (`nexus_by_ulisesvolador`), made on the project's own map.

## Open world

- **Every other player is a green marker** around your plane, at any distance. Someone already on your screen is still their plane. A friend keeps the star; someone in your flock keeps the other color. Needs plugin 1.28.0.
- **Each biome keeps a minimum of its enemies.** City Ruins keeps two Five Star groups and two trains, and they come back at once. Every other world boss stays at one and waits 120 seconds after it dies. *Server > World map > Enemies of each biome* edits the minimum and the wait.

## The Dig

- **A fixed straight canyon**, rebuilt from the minimaps, not a procedural dungeon. The drill flies that line, digs the stone walls, stops for the fights and wakes the rooms. Ancient turrets and magnet bombs hurt it. A repair drone heals it only after a pilot flies up to that drone, and the drone spends its own health to do it. If the drill dies, the run fails. Not played yet.

## Procedural dungeons

- **The start room has one exit.** The route leaves through one door; the other doors stay wall.
- **A trophy room behind the boss**, the biggest one in the folder, and the only way in is through the boss. The Bomb Factory has a 4×4 vault with the Big Treasure (25 seconds after the first shot).
- **Always a corridor of one tile** is a host switch, off by default, in Server > Procedural > Corridors and loops.
- **The default Nexus is Ulisesvolador's Rebel City** (`nexus_by_ulisesvolador`). See the thanks above. An install that already chose a Nexus map keeps it.
- The same seed makes a different layout than in 0.10.0 (generator version 2).

## Enemies

- **Element weakness and resistance**, from the game's own unit files (weakness ×2, resist ×0.5, armor ×0). Server > difficulty can turn it off (`elementalSusceptibility`).
- **Paths that do not chase you.** The Zookeeper walks a square and leaves a Laser Fence at each corner. The Bee Queen walks a hexagon and summons Worker Bees that walk their own and leave stationary shots. Reconstruction, not played yet.
- **Godleader Meowza starts shielded** and summons five protectors. His phases start when they are all dead. Community AI by Yebin.

## Play

- **Play with Steam closed.** The game asks for a username and password (plugin 1.27.0). With Steam open, login stays the Steam account.
- **The game's music** plays for the title screen, Rebel City, the open world, dungeons and bosses (plugin 1.26.0).
- **Drop a cargo item into the world** again (right-click, drag onto the world, or the slot's drop button). The inventory menu entry named drop still recycles the item. A dropped item can be picked up by other players in the same room. Needs plugin 1.25.0.

## Launcher and editors

- **The launcher updates itself.** The welcome page and Settings > General look up the latest GitHub release and can install it. Your accounts, maps, rooms, AI, loot tables and settings stay. RecompLauncher still updates its own installs.
- **An update no longer replaces maps, rooms, AI, loot tables or settings you changed.** They stay in `server\` and are only created when missing. The zip carries the originals in `server\defaults\`.
- **Invisible walls** in the map editor, including on maps without a floor.
- **Play test loadout:** choose the plane and its equipment, with God mode and a speed up to 5×.
- **Set as the default AI for this unit**, from the Enemy AI tab.
- **Walk a shape** in the Enemy AI editor (square, hexagon, triangle, octagon, grid or a custom angle). A summon can fire at each corner.
- **Chain distance:** on a chain formation, Distance is the gap to the piece in front.
- The Dig's row in Maps and dungeons is a map file. It is not a procedural switch.

## Still needs a game test

Most of this was checked in the editors and on the server, not in a full game session. Please try The Dig, a procedural run, the open-world markers and a login with Steam closed, and report what breaks.
