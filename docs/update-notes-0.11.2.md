# Steambirds Alliance Revive 0.11.2

**Status: released (05/12/2026).** English notes for GitHub: `release-notes-0.11.2.md`. Later changes go to `update-notes-0.12.0.md`.

Base: 0.11.1 (04/12/2026). Client **201219.1413**. Steambirds Quieter **1.28.0**.

## Enemies

- A summon during the AI tick (the Bee Queen calls a Worker Bee every 6 seconds, and the same path serves the Ambassador and a fence left at a corner) added the new unit while the tick was still walking the enemy dictionary. That threw `Collection was modified` and skipped the rest of that tick. The tick now walks a copy of the units that were alive when the pass started.
- A summon was then clamped into the arena square (about 40 units around the origin) even when the summoner flies free in the open world. Every Worker Bee of the Bee Queen landed on that square, in the starting beach, and a ring of one bee always on the same point, so their shot patterns matched. A free-roaming summoner now keeps the new unit free to roam, next to her. The queen's place is `near` with distance 2: each bee appears at a random point within 2 units of her.

## Launcher

- **Room editor.** Scrolling the room sheet pulled the frames with the scroll and left the names, the section headers and the "New room" labels where they were, so the rows fell apart. Text and frames now move together.
- **Enemy AI.** *Set as the default AI for this unit* on a unit of a biome (the flamer, for example) looked for a type of that name in `enemies.json` and stopped with "enemies.json has no type". Those rows are the game unit in that biome, not a type of that file. The button now saves the AI for that unit in that biome (`world-enemies.json`), the same place as Server > World map > Enemies of each biome. A type that is in `enemies.json` is still updated there.

## Nexus

- **Dying in Rebel City.** `/die` (and any real death) in the city faded the camera to black and asked the server to send the player back to the Nexus. The server ignored that request because the player was already there, so the screen stayed black (the settings menu still opened) until a reconnect. The same request now reconnects the player to Rebel City, the way a death anywhere else already does, and the plane-selection screen comes up.
- **Plane selection camera.** While the player is choosing a plane, the client points the camera at the Hangar. The buildings were only sent once the plane had already spawned, so the camera sat on the world origin, off the city, until a plane was picked. The buildings now go out with the floor, as soon as the player joins.
- **Map editor.** The Map tab groups the look (terrain, color palette, walls, floor), then where the plane appears, then the edge of the floor, then the dungeon rules, then the notes. The color strip fills its row, and that row is the same height as the wall-art row. A map can list several wall sets (`floor.wallSets`). Each walled tile keeps one of them, the same one every time, and that tile uses that set's light. The color palette row is the same height as the wall-art row, and its strip fills that height. Floor pieces, the ground of the open world, the wall art and the color palette are separate. The ground of the open world no longer changes the territory. Wall art and the color palette both set the territory (the game uses that one id for the walls and for the colors) and each row shows a picture: the wall, or a strip of the territory's colors. Floor pieces and the ground of the open world show the floor picture.
- **Combat Sim.** Docking at the building opens the client's menu, and the server now runs the mode. Daily Solo and Daily Flock roll the same variant and the same temporary planes as the menu (midnight UTC, three free attempts, then 300 gold). Tiered gear uses the client's slot order and item seed. The fight is a new server role on UDP 1115. The plane is not added to the hangar, and its XP and items are not saved. Death or the last wave shows the result and returns the real plane to Rebel City. Flockmates in the same flock, mode and period share a room for 60 seconds, and the room continues when the first of them leaves. The arena is `maps\combat_sim.json` (territory 75, `dungeoncombatsim`, so the walls are that ground's walls), also listed in `dungeons.json` (off, so it is not a carrier mission) so the map editor can change it. Waves and reward numbers are a reconstruction in `combatsim.json` (`docs\combat-sim.md`).

## Dungeons

- **The Dig drill chews through a wall.** It used to empty only the middle block of the nearest barricade, over `drillDigSeconds` (30). It now damages every barricade piece within 18 world units of the drill, at 8 times that rate, so a piece lasts about 4 seconds and several blocks break together. A locked gate is still waited for.
