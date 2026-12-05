# Server enemies (`Server\Enemies*.cs`)

Technical reference of the enemy system, checked against the decompiled code (build 201219.1413). Reviewed on 29/11/2026: the old `InimigosEsboco.cs` became `Enemies.cs`, and the `partial` files are `Enemies.Ai`, `.Allies`, `.Brains`, `.Encounters`, `.Files`, `.Formations`, `.Guns`, `.Interest`, `.Messages`, `.Scripts`, `.Util` and `.Wrecks`.

## Why the server does the AI
`AI.cs` and `ModalAI.cs` are empty in the client: the original AI only lived on the server. The server flies the enemies.

## Protocol used
- **Spawn**: `SpawnUnitsBatch` (45862), prefab `GenericUnit` = 9, `templateHash` = `UnitConfig.hash`, team `aiTeam` = 2 (ally: 1), authority = `server.UniqueIdentifier`, `unitOptions` null. Fields POS|VEL|ROT|HEALTH.
- **Move**: `UpdateUnitsBatch` (45864) 10x/s. FieldUpdate: pos/vel ×1024, rot ×32, health ×512 (fraction 0–1). Since 0.8.0 it also carries the unit flags (`FIELDMASK_FLAGS`): the enemy shield paint is the `shielded` flag.
- **Shoot**: `GunFire` (62326), `isPlayer` = false, `mountIndex` = index in `UnitConfig.gunMounts`, `idCounter` += multiBullets. With `targetShortId` the bullet becomes homing (guaranteed hit).
- **Damage to the player**: the client applies it by itself (their plane is authoritative). The "star rule" is already on that path (`UnitScript.takeDamage`, build 201219.1413), only for bullets on the local plane (`isRateLimited`): a rolling 1 s window keeps the age of every hit (`m_hitsRecord`, aged in `LateFixedUpdate`). The first 6 hits of that window take health; from the 7th on (`Count > 5`) the damage goes to zero, the hit does not enter the list, and the client plays `DodgedBulletFX` (a yellow sprite that rises; the fade starts at 0.5 s). The damage number treats zero damage as a shield and shows the text `damage_shielded` ("shielded!"; it disappears if repeated in under 3 s), and the shot counts as `BulletHitResult.Shield` (spark and shield sound). Clouds pass `isRateLimited: false` and are not in the rule. Another, separate rule in the same method: one-shot protection (`global` of the configBinary) — with current health ≥ 75% of the maximum, a single hit is limited to 75% of the maximum health.
- **Damage to the enemy**: `ServerReportBulletHit` → `(damage + effectDamage) × multiple`; `ServerReportUnitDamage` → effectDamage.
- **Death**: `KillUnitsBatch` (45863) with `DestroyedFromDamage` (10); silent removal with `Fizzled` (11). A unit with a `deathUnit` leaves a still wreck that plays instant effects (`ClientInstantEffect` 58535) before it is destroyed (`Enemies.Wrecks.cs`, `/wreck`).
- **HUD**: `ClientSetNumBossesRemaining` (18380, int). Chat: `ClientReceiveText` (14789, string + byte 0).
- **Commands**: chat commands unknown to the client arrive as `SlashCommand` (29486, List<string>).
- Angle convention: 0 = +Y, 90 = +X; direction = (sin r, cos r). `maxTurnRate` in degrees/s.

## AI in files (22/11; folders and phases on 24/11; world on 25/11)
The AIs and behaviors come from files (`Server/ai/brains`, folders `generic`, `world` and `dungeons/<dungeon>`), made and simulated in the Enemy AI tab of the launcher; a type uses `"ai": "<id>"`. Since 0.7.0 there is no `behavior` or `phases` in the types: the old flight is a generic AI and a boss phase is a state with `healthBelow`. Boss formations (`Server\ai\formations`, edited in the Formation tab; the old `formations.json` is still read) and `anydir` weapons are in `docs/open-world.md`, `docs/enemy-ai.md` and `docs/update-notes-0.8.0.md`. Details in `docs/enemy-ai.md`; format in `Server/ai/README.md`.

## Gun mounts (0.9.0)
The pattern of each mount (bullet spread, sprinkler turning) and which mount follows which (`syncTo` / `syncOffset`) are read straight from the game's configBinary (`Shared\EnemyAi\AiGunConfig.cs`). With `mountSync` on in `enemies.json` (default), a mount starts its burst some seconds after the mount it follows reloads (`Enemies.TickMounts`; the simulator does the same). Off: every mount of a unit fires on its own clock.

## Elements (0.11.0)
A player's hit reports a physical damage and an elemental damage with the game's `EffectType` (Slow = ice, Burn = fire, Lightning = shock, Water, Poison). The server multiplies the elemental part by the enemy's susceptibility, read from the configBinary (`GameData\ElementSusceptibility.cs`): a unit lists `elementSusceptibilityIds`, tables of `namedSusceptibilities` (weakness 2, weak 1.5, resist 0.5, resist more 0.25, armor 0; an element not listed takes `global.defaultElementSusceptibility`, 0.99). So the `flamer` takes double from water and half from fire, and the `whaleshark` double from shock. 393 units list at least one element. `elementalSusceptibility: false` in `enemies.json` turns it off. Not read yet: the `...Secondary` tables (a unit under one effect takes more of another element) and susceptibility stat mods. The poison clouds do plain damage, as in the client (`PoisonCloudScript` passes no element). Checked against the game data, not played.

## View radius (23/11)
In the open world each client only receives the enemies inside `enemies.viewRadius` (`Enemies.Interest.cs`; default 90, 0 turns it off), so the radar does not point at distant enemies. The dungeons filter by room instead (`dungeons.json` `enemyView`, default `room`): a player's client only knows the units of the room the plane is in (`DungeonServer.UpdateEnemyView`, `Enemies.SetHiddenGroups`), so the arrows do not point at the other rooms and do not give the way away; `all` sends everything. The tutorial sends everything. See `docs/open-world.md` and `docs/dungeon-server.md`.

## Files
- `units_config.txt` — written by the Quieter plugin (the Mono hash cannot be computed on .NET 8) and copied to `Server\data` by `SteambirdsGameFiles.exe`. Since 0.5.0 it has a new column at the end of each `gun` line (the shot type, which the AI editor shows). The gun pattern columns (21 to 25) are optional since 0.9.0: the server and the launcher read the patterns from the configBinary.
- `Server\enemies.json` — types (each with `"ai"`), encounters/waves, `effects` (screen effects), `chatWarnings`, `mountSync`, `elementalSusceptibility` and `globalHealthMultiplier`. Reread when it changes. Since 0.7.0 there are no `phases` or `behavior` in this file: a phase is an AI state (`healthBelow`), and the old flight is a generic AI (`generic_chase`, `generic_mine`, …). Types with no entry in the json can come from the code (`RegisterDefaultType`, used by the tutorial and the dungeon maps).

## Scripts (`Tutorial*.cs`)
- A unit at a fixed point, with a group (count of the living) and an area (the tile rectangle of the room, rotated 45°). The area keeps the flight inside the room; without an area the `arena` square applies.
- Type fields: `team` (2 enemy, 1 ally), `invulnerable`, `opensAfterHitSeconds` (chest: opens N s after the first shot), `freeRoam` (no area limit).
- The `behavior` field left the maps and `enemies.json` in 0.7.0. What it did are the generic AIs: `generic_idle` (walls, chests, wrecks), `generic_escort` (an ally that follows the player or goes to a destination), `generic_fixed` (a turret that does not turn), `generic_kamikaze` (the dungeon bombs that fly at the player), `generic_mine` (a still mine: it explodes when the player enters the `contactRadius`; use `visualEffect` `detectionZone_1..3` to show the area in red), and `generic_chase`, `generic_circle`, `generic_charge`, `generic_turret`, `generic_patrol`, `generic_route`. An old type with no `ai` still falls into `generic_<behavior>`. `generic_orbit_leader` (25/11) circles the leader of the group. `steps` (0.11.0) walks a shape that does not follow the player: the Zookeeper (`gridleader`) squares and leaves a Laser Fence (`grid`) at each corner, and the Bee Queen (`beequeen`) summons Worker Bees (`beehex`) at a random point within 2 units of her, in the biome she is in; each bee walks its own hexagon from there and leaves stationary shots. The body faces the path, or up the map when the unit does not move; only an aimed gun points at the player. See `docs/enemy-ai.md`.
- On the tutorial server no encounter starts by itself; the old encounter became `waves` (off, `/encounter waves`).

## Chat commands
`/enemies`, `/wave N`, `/next`, `/boss`, `/enemy TYPE [count]`, `/spawn TEMPLATE [count]`, `/clear`, `/reset`, `/encounter [name]`, `/types`, `/catalog [filter]`, `/brains`, `/wreck UNIT [seconds] [effect|none] [state]`. In the tutorial: `/step N`, `/portal`, `/restart`, `/tutorialhelp`. Full list in `Chat commands.md`.

## Known pending items
- The visual rotation of the turrets exists since 22/11 (`Enemies.Guns.cs`, `FIELDMASK_GUNS`: "Aimed" weapons follow the player, pattern ones show the angle of the last shot). Screen effects are in `ScreenEffects.cs` (options in `enemies.json` `effects`).
- Server enemies go through ground walls (they are only kept inside the room's area).
- The original AI of each boss (Appendix C of the checklist) does not exist in any build. Since 0.7.0 every boss shipped has an AI file (one state per phase, a `healthBelow` transition); the default flight is a generic AI. The files are in `Server\ai\brains\`.
