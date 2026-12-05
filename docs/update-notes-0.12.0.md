# Steambirds Alliance Revive 0.12.0

**Status: released (05/12/2026).** English notes for GitHub: `release-notes-0.12.0.md`. Later changes go to `update-notes-0.13.0.md`.

## Huge thanks to melchi88

**Everything in this 0.12.0 release was made by melchi88.** The open-world changes, boss arenas, Meowza mission and guidance, dungeon modifier settings, and the implementation behind this release are all due to his work. **Huge thanks to melchi88** for making 0.12.0 possible.

Base: 0.11.2 (05/12/2026). Client **201219.1413**. Steambirds Quieter **1.29.0**.

## Open world

- **The world is concentric rings now** (`world.json` > `layout`: `"rings"`, the new default). City Ruins (beach) is in the center where players spawn. Lowlands, midlands, highlands, Noble Estates (mountains) and Imperial Palace (highmountains) follow outward. The elevation bands come from the game's `Basic` terrain and the elevation falloff from the center. This also follows the developers' "Background, Background" world-map post (25/12/2016). The band proportions are fitted so elevation 0 meets the edge of the land; ring borders have smooth noise, and the zone variant comes from its direction on the Sergeant's map. `"original"` and `"random"` remain available. Code: `Server\World\WorldRings.cs`.
- **Boss arenas.** World bosses have their own arena within their zone, with floor, cliff ring, scatter pieces, fog and light. The Ambassador, Ra Generator, Noble Politician, Notra, Lobbyist, Pharaoh, Tesla HQ, Gargantua, Crawler, Clockboss and Tank each get one. An arena boss spawns at its center; ordinary groups and dungeon carriers stay out. Arena geometry and placement are reconstructed because the original `island` configuration is not in the client. Hosts can configure `bossArenas`, `bossArenaSize`, `bossArenaMinDistance` and each boss's `size`, `tile` and `layout` in `world.json`; the launcher draws the arenas on the World map. Code: `Server\World\WorldArenas.cs`.
- **Island mission: "Kill N remaining bosses guarding Meowza".** The client normally draws this mission itself, but this build disables it in its own config. Steambirds Quieter 1.29.0 restores it, and the world server makes it the initial active quest. It requires the tutorial to be complete. Guards are the tier-7-and-up bosses kept by each zone (six with the default enemy lists); the count appears in the welcome message and decreases as each guard dies. When the last one falls, every player in the world goes to the Great Leader's Command Center 10 seconds later, together. Reconstruction: the original guard list and count are not available in the client. Configure `meowzaGuardMinTier` and `meowzaTransport` in `world.json` (also Server > World map > World settings). Code: `Server\World\WorldServer.Meowza.cs`.
- **Quest pointer to the nearest guard of Meowza.** When the island mission is active, the game's guidance pointer shows the nearest living guard and its distance. It can track a guard before it enters the world and does not lose it when players fly away. Choosing another quest clears the pointer; returning to the island mission brings it back. The target refreshes every eight seconds and only changes when another guard is clearly closer. Configure `meowzaGuidance` in `world.json`. Code: `Server\World\WorldServer.Guidance.cs` and `Server\Enemies.Guidance.cs`.
- **Quest pointer for Pub quests.** In the open world, an active Pub quest points to the nearest living unit needed for its unfinished kill or collect goals. Dungeon-bound goals are excluded, and a completed goal moves the pointer to the next one. Configure `questGuidance` in `world.json`; see `QuestHandler.GuidanceUnits`.
- `"original"` (the Sergeant's map) and `"random"` (islands of disks) remain available beside the new default in the launcher's world-generation setting.
- The elevation shown on the launcher's World map and by the position chat command now uses the scale of the map that was built; the command previously ignored `sizeScale`.

## Dungeons

- **No dungeon modifiers in the Meowza fights and The Three Brothers by default.** Each entry in `dungeons.json` can now set `"modifiers"`. `false` disables the modifier roll for that dungeon only. The shipped settings disable it for The Great Leader's Command Center, The Great Leader's Inner Sanctum and The Three Brothers. If the field is absent, those three still roll no modifier and every other dungeon still rolls one. The top-level `modifiers` switch continues to disable them everywhere.
