# Steambirds Alliance Revive 0.13.1

**Status: released (07/12/2026).** English notes for GitHub. Full log: `docs/update-notes-0.13.1.md`.

On top of 0.13.0 (06/12/2026). Client **201219.1413** and plugin **Steambirds Quieter 1.31.0** are unchanged.

## Deaths on Discord

- **Every death can be posted to a Discord channel.** Server > Deaths > Discord walks the host through making a webhook, sends a test message, and then posts each death on the server: "John Doe died in the Bomb Factory at level 12", with the GIF of the death when there is one, or as text only.
- **The sentence is the host's.** A template with the player, the place, the plane, the level and the reason, and an optional second line with the items the death cost ("Lost: Heavy Cannon, Plasma Engine"). Pilot names cannot add mentions or links.
- **The webhook address stays on the host's PC.** It is never in the release, in a backup of the saves or sent to a player, and a failed post never slows a death down.

## Maps

- **Map Maker: Terrains.** A new catalog map puts each of the game's 68 territories in a room of its own, with its palette, light, floor and walls. Open it in the map editor and use Play test.
- **Territory areas.** A map can give some of its tiles another territory (`floor.territoryAreas`). The editor keeps them but does not draw them yet.

## Map editor

- **Dragging is smooth.** A point, a unit or any other object follows the mouse on every move, so the snap can be seen. The rest of the editor refreshes once the edit is finished.
- **Holding a spin button is one undo step**, so one Ctrl+Z takes the whole hold back.
- **Test loadout lists every item.** Tools > Test loadout has a card for each slot (main gun, alternate main gun, secondary attack, engine, armor) and, for the slot picked, every item the plane can wear there, with search, weapon type, tier and element filters and sorting. A plane with two kinds of gun lists both: the Medic and the Engineer carry Blasters and Wasps.
