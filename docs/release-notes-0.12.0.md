# Steambirds Alliance Revive 0.12.0

**Status: released (05/12/2026).** English notes for GitHub. Full log: `docs/update-notes-0.12.0.md`.

## Huge thanks to melchi88

**Everything in this 0.12.0 release was made by melchi88.** This release owes its entire implementation and development to his work. Thank you, melchi88.

Base: 0.11.2 (05/12/2026). Client **201219.1413**. Steambirds Quieter **1.29.0**.

## Open world

- **Concentric world rings.** The default world now places City Ruins at the center and progresses outward through the lowlands, midlands, highlands, Noble Estates and Imperial Palace. The existing Sergeant's map layout and random islands remain selectable.
- **World boss arenas.** World bosses can spawn in dedicated arenas with their own terrain details; ordinary enemy groups and dungeon carriers stay out. Hosts can configure arena size, spacing and layouts, and the launcher shows the arenas on the World map.
- **Island mission restored.** The game now displays the Meowza guard mission and counts the world's tier-7-and-up guards. Defeating the final guard sends players to the Great Leader's Command Center.
- **Quest guidance.** The world map pointer can guide pilots to the nearest Meowza guard or to the nearest enemy for an unfinished active Pub quest. Targets update as the quest progresses.
- **World elevation display** now uses the generated map's scale in both the launcher map and the position chat command.

## Dungeons

- **Dungeon modifiers are configurable per dungeon.** The Meowza fights and The Three Brothers ship with modifiers disabled, while other dungeons retain their normal modifier roll. The global setting can still disable modifiers everywhere.
