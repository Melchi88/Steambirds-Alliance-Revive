# Steambirds Alliance Revive 0.10.0 (in progress)

**Status: not released.** This file is fed with every change until 0.10.0 is out; add a line here, in English, in the same change
that touches the game, the server, the launcher or the editors.

Base: 0.9.0 (29/11/2026).

## Launcher and editor

- **Storage carrier tool (map editor).** *Dungeon > Storage carrier*: one click places the carrier of the original game's room before a boss (Meowza's entrance): a small carrier full of crates where a plane docks and gets the window of its storage, nothing else. It is the client's `StorageCarrier` prefab (21), the same `StorageBuilding` script as the Storage of the Nexus with another art, made for use outside the Nexus. The editor writes it into `buildings` of the map (`{prefab 21, name, u, v, rot}`), draws it at its real size (about 5 x 7 u) and lists it in *Points > Buildings*, where two new fields say when it leaves: *Leaves after (s)* and *Leaves when* (a condition, the same drop-downs as a gate's *Opens when*); with neither it stays until the dungeon ends. *Check map* warns about a building of a dungeon that is not the carrier (the server ignores it) and about a carrier off the floor. Where and for how long the original carrier stayed is not in the game's data (the original server spawned it by prefab id), so this is a reconstruction.
- **Shielded boxes tool (map editor).** *Dungeon > Shielded boxes*: drag along a row (or a column), or click for one tile, and the map gets a gate of boxes with a shield, the pink boxes of the room before Meowza (the game unit `meowzadungeondestroyablewall`, art `!EnemyWallGate`). They are invulnerable and close the way until the gate's *Opens when* (Gates tab) is true. No unit type has to be made first: the map uses the type that already has that game unit, or gets `shielded_box`. One Ctrl+Z undoes the gate and the type. It is the Gate tool with the barricade off and the type chosen for you; the Gate tool is unchanged.

## Maps

- **The last Portuguese words in the shipped maps are gone.** `nexus.json` had three building names (`Loja (Store)`, `Armazem (Storage)`, `Oficina (Workshop)`), the name of the Mission Transport (`Porta-avioes das missoes`) and four notes (`cruzamento`, `morro` x3, the spawn note); they are English now (`Store`, `Storage`, `Workshop`, `Mission Transport`). The names are only labels, nothing reads them. From now on the maps and the update notes are English only: the one Portuguese text of the project is the launcher translation (`Launcher\lang\pt-BR.json`).

## Server

- **Storage carrier in dungeons.** A dungeon map may have `buildings` with prefab 21 (`Shared\Maps\DungeonBuildings.cs`, one rule for the server and the editor; any other prefab in a dungeon is ignored and warned in the log). `DungeonServer.Buildings.cs` sends each one with `WorldObjects.SendBuilding` when the dungeon starts (and to a player that joins a running one), removes it when `leavesAfter` (seconds after the dungeon starts) or `leavesWhen` (`cleared:<room>`, `death:<type>`, `quest:<id>`, joined with `+`) says so, with the chat line "<name> has left.", and `/restart` removes it and sends it again. Nothing else was needed: the dock is done by the client and `InventoryHandler` answers the storage messages whatever the server role is. Not tested in the game yet: docking inside a dungeon and the storage window opening there.

## Fixes

- Damage boost of the clouds, blasts and auras (Quad, Duster, Assault, walker...): the boost reaches the plane itself, not only the hits counted by the server. The shots are stronger on the screen too, their numbers are yellow, and the plane (yours or an ally in the cloud) shows the sparkle of the boost. Uses the boost of the game: a boosted main gun fires double shots at a lower rate (x1.3 in total at level 0). Needs plugin **1.23.0**; a client without it keeps the old way (the server multiplies the hits).
- The boost of a cloud no longer reaches a plane at the same coordinates in another dungeon instance.
- Poison clouds and blasts (Hog, Old Faithful): the damage shows as numbers on the enemy, twice per second, and the poison hit effect plays. Plugin 1.23.0 shows all of them; without it, one every 3 seconds per enemy.
- Assault: the bash takes health from the enemies it hits. The client reports it with 0 damage; the plugin 1.23.0 puts the number on the screen in the report, and without it the server uses the damage of the game data (24). Reconstruction: the pilot skills that change the bash do not count in that second case.
- Dagger knight: the shield blast turns on the real shield of the game on the plane and on every ally inside the blast: it shows on the screen (for the other players too) and divides the damage taken (x2.5 at level 0, for 3 seconds). The damage resistance aura (Shieldmaiden) works the same way. Needs plugin 1.23.0; for a client without it the server still gives back part of the lost health, as before.
- Heal and shield clouds: the effect clock is separate for each server (Nexus, world, dungeon), so a half-second blast is never skipped, and a cloud no longer reaches a plane in another dungeon instance.
- Plugin Steambirds Quieter **1.23.0**: class ability fixes (`CloudEffectFixes.cs`; `[Fixes] FixClassAbilities` in its config turns them off).
