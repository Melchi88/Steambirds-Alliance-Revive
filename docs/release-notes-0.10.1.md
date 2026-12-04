# Steambirds Alliance Revive 0.10.1

**Not a separate release.** These changes ship in [0.11.0](release-notes-0.11.0.md), released 04/12/2026. Paste `release-notes-0.11.0.md` on GitHub. The list below is only this slice. Client **201219.1413**. Steambirds Quieter **1.28.0**.

## Map editor

- added an **Invisible walls** tool for drawing solid collision rectangles on the canvas, including on maps without floor such as the Nexus. Collision rectangles can be selected, moved, resized and edited in **Points > Invisible walls**.
- Choose the plane and equipment used by **Play test**, with optional God mode and a plane speed multiplier up to 5x.
- Set an enemy's default AI directly from the Enemy AI tab for the selected map, biome or global enemy type.

## Client

- In the open world, every other player shows as a green marker around your plane, at any distance (Quieter plugin 1.28.0). Someone on your screen is still their plane. Friends keep the star and flockmates keep their own color. Needs to be tried in the game.
- A game opened without Steam asks for a username and password (Quieter plugin 1.27.0). Play in the launcher no longer waits for Steam. With Steam open, login stays the Steam account. Needs to be tried in the game.
- Cargo items can be dropped into the world again (right-click, drag onto the world, or the cargo drop buttons). The inventory menu entry named drop still recycles the item. Needs the Quieter plugin 1.25.0.
- The game's music plays for the title screen, Rebel City, the open world, dungeons and boss fights (Quieter plugin 1.26.0). Needs to be heard in game.

## Server

- Player-dropped inventory items are shared with connected players in the same gameplay room; enemy and quest loot remain private.
- City Ruins keeps two Five Star groups and two trains, and those come back at once. Every other world boss stays at one and waits 120 seconds after it dies. *Enemies of each biome* edits the minimum and that wait. Needs to be tried in the game.

## Other

- Corrected the RecompLauncher badge link in the repository README.

See the [full update log](update-notes-0.10.1.md). The map test additions still need verification in the real game.
