# Combat Sim

The Combat Sim building in Rebel City (prefab 29) opens the client's own menu. The server reads `combatSimulations` from the game's `configBinary`, rolls the same variant and the same temporary planes the menu shows, and runs the fight on a fifth UDP server (`ServerRole.CombatSim` = 4, port `combatSimPort` 1115).

Code: `Server\CombatSim\`. Settings: `Server\combatsim.json` (created when missing, never replaced by an update). Arena: `Server\maps\combat_sim.json`.

## What comes from the game

- Modes, schedules, requirements, attempt prices, group size, buffs and the terrain names, from `combatSimulations`.
- Nexus offers `daily_solo` and `daily_guild`. The period is midnight UTC (`0 0 * * *`). The variant of the day is `Rng.Create(mode id, period)` over that mode's variants. The planes are `Rng.Create(variant id, period, seed)` through the same build steps and filters as `CombatSimCharBuildConfig`. The menu sends seed 0.
- Three free attempts, then 300 gold (`attemptsFree` below 0 means unlimited). A flock mode splits the count by flock id. The welcome writes `combatSimAttempts` (the key is `mode_version_period`, plus `_flockId` for a flock).
- Requirements: pilot rank, a flock, admin (the game on the host PC), and scenario `nexus`. `isTestEnv` is false on this server. The Nexus welcome sends scenario `nexus`, so the menu unlocks. The city name on the HUD does not change.
- The temporary plane is tagged with `combatSimMode`, version and seed. The period is not on the wire. Hangar planes stay untagged. Tier gear above 10 is clamped to 10. Tier 0 is starting items only (`InventoryStore.StartingItems`). A higher tier rolls gear in the client's slot order (main gun, armor, secondary, engine) with the client's four-int item seed, and keeps every item of that tier, the same as the menu preview (it has no plane record, so it does not filter by class).
- The mode buff (`combatsim_basic` and the others) is sent for the session only. It is not saved on the pilot. Its XP multiplier applies only to the temporary plane.
- Skills stay off because the client disables them when the role is CombatSim.
- Leaderboard pages are 10 rows (`leaderboardLimit`), sorted the way the variant's `leaderboardSorting` says. Messages `604` / `605`.
- A flock start sends `11736` to flockmates who are online.

## What was reconstructed

The files `Dungeons/dungeon_combatsim*` and the simulator loot tables are empty.

- One arena, `maps\combat_sim.json`. Territory 75 is `dungeoncombatsim` (that tile's ground tag is `_none_`, so naming it as a world floor does not select it). Wall cells use that territory's wall art. Floor slots use piece 17955 (`dungeoncombatsim_center_01`). `combatsim_floor_art` and `combatsim_master_startbutton` are placed as units. Every combat-sim terrain uses this map. The welcome still sends the variant's terrain (`DungeonCombatsim` or `DungeonCombatsim_survival`) so the client loads that `TerrainConfig`.
- The same map is a dungeon entry in `dungeons.json` (`type` `DungeonCombatsim`, `map` `combat_sim`), **off** and not in the Nexus, so it is not a carrier mission. The map editor and Server > Maps and dungeons list it, and an edit is what the next Combat Sim run plays.
- Waves, damage buffs and reward numbers are in `combatsim.json`. Level climb lifts the temporary plane from 1 to 20 across the 15 waves using the game's XP table. The invisible `xpgiver` (XP multiplier 100000) is not spawned. Survival repeats until the plane is destroyed. The other modes also end on death; clearing the last wave ends them too.
- Immediate rewards (`601`) and the previous period's reward (`606`, once, inside the claim window, 48 hours on the daily modes) are gold plus `ingredient_combatcubegem` or `ingredient_combatsquaregem`. The trail (`trail_combatcubes` / `trail_combatsquares`) is only for rank 1 of the period. The menu's preview (`608` / `609`) describes those numbers.
- The score is kept in `combat-sim-leaderboard.json` (gitignored).

The result window stays up for a few seconds, then the server sends the player back to the Nexus with the hangar plane. XP, level and loot from the temporary plane are not written to the account.

## Flow

1. Dock at the building. The client shows the day's mode and planes.
2. It sends `602` (mode, period, seed, plane index) to the Nexus.
3. The server checks the mode, the period, the requirements, the attempts and the gold, builds that plane, and switches the client to port 1115 with the tagged plane.
4. The welcome is role 4 and the variant's terrain. The floor is `combat_sim.json`.
5. A solo run starts its first wave about a second after the plane appears. A flock run (up to 5, same flock, mode, period and seed) waits up to 60 seconds, then another 5 seconds (`startGracePeriod`). When the player who opened the room leaves, the next pilot who is still fighting owns the waves. The room keeps going until that group is gone.
6. On death or the last wave the server sends `601`, grants the gold and the gem on the account, and returns the real plane to the Nexus.

`603` is the refusal (unknown mode, wrong period, requirement, no attempts, not enough gold, plane index).

Pacifist and the `test` location are not on the Nexus building. The reader still loads them. `/combatsim` is the client's own command (`Chat commands.md`).
