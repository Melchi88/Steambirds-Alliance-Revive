# Steambirds Alliance Revive 0.11.0 (in progress)

**Status: not released.** Changes for 0.11.0 go here until the release.

Base: 0.10.1.

## Maps

- Procedural dungeons: **the start room has one exit only**, in the generator, so it holds for every dungeon: the route leaves the start through one door, and no branch or loop ever uses its other doors (they stay wall). The doors a start room file has beyond the first are still allowed (the generator picks which one the route takes), but the shipped start rooms of the 11 dungeon folders now have a single door.
- Procedural dungeons: **a trophy room behind the boss**, always there when the folder has a trophy room. It is the biggest trophy room of the folder (by tiles; at random by weight among the ones of that size), hangs on the boss and is the last room of the dungeon: a loop never joins it, so the only way in is through the boss. The trophy rooms of the other branches skip the biggest size when a smaller one exists. If it cannot be placed the route is made again (like a loot room). The Bomb Factory has a new 4 x 4 room for it, `bomb_trophy_vault_grand`, with the Big Treasure (DPS chest: the first shot starts the 25 s clock; broken in time it gives `bombdungeontreasureBIG_reward`, otherwise the dud drops common loot). The other ten folders keep their empty 3 x 3 trophy room (no chest unit in their `_dungeonassets.json` yet). The generator version written in the layout is now 2: the same seed makes another layout than in 0.10.0.
