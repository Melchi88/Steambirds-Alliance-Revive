# Pending analysis

Last reviewed: 24/12/2026.

What the game's own data has and nothing here builds or explains yet. A second pass over the 201219 config on 24/12/2026 (its `missions`, `territories`,
`global`, `playerclasses` and `Units/` sections, the 232 network messages and the decompiled client) found these after the first audit (22 and
23/12/2026) had left them out. **Nothing in this file is decided or built.** Each entry says what it is, where the evidence is, what the project does
today and what is left to analyze. When one is built or dropped, take it out of here and put its state in `CHECKLIST.md` and in the doc of its area.
The first audit's own open items (the unit loot of the old configs, the four Appendix C units, the Pilot School tutorials of the
other classes...) are in `CHECKLIST.md` and `docs/original-boss-ai.md`, not here.

## 1. Apex Military Academy (`DungeonSky`)

- **What it is.** A tier 6 dungeon added by the 06/11/2019 update (`docs/original-game-history.md`). Its mission `dungeon_sky` asks for four capture points
  (the encounter goals `sky_capturepoint01_complete` to `04_complete`) and then the kill of `skyboss`; its territory has
  `autoMissionWhenWithoutOne: dungeon_sky`.
- **Evidence.** `missions` and `quests_daily` (`dungeon_sky`); `territories` (`DungeonSky`); `Texts/en-US/dungeons`; the unit folder `74D - Sky Dungeon`
  (45 units: `sky_boss1` to `8` with their parts, `sky_capturepoint01` to `05` with `_complete`, `_child` and `_next`, `sky_spawner_master`, `_marker` and
  `_spawnpoint`, `skyboss`, `skybossDEATH`, `skydungeon_steamdropper`, `skydungeontreasure`, `sky_destructiblewall`, `forcecapture`); `networkUpdateCutoff`
  9999 on the capture points and spawners (known from anywhere); the catalyst `ingredient_catalyst_D_sky`; the conversation `skydungeonfail`; the terrain
  74 `dungeonsky` (`Server\Ground.cs`) and its two wall pieces in `map_maker_decor.json`. The old configs (unit loot up to build 191109) hold the loot of 13
  of its units: `skydungeontreasure` rolls tables named `skydungeon_ultrarare_<difficulty>_1_in_N` (N 71, 166 and 500, raised to 875, 1750 and 3500 on
  191106), and `hypnotistDEATH` drops the carrier item `dungeon_sky` with 30% (`loot_tables\meowzadb\hypnotist.json` already has that 0.3).
- **Today.** Nothing of it runs. The carrier item and the catalyst drop rules exist in `loot_tables`, with no map to enter or to drop the catalyst in.
- **To analyze.** What a capture point asks of the pilots (hold it, for how long, what `forcecapture` does); the order and the fights of the eight `sky_boss`
  stages; the map (in no build, like every dungeon's rooms); the AI (the 122 old configs have no script for the Sky units: the scripts end at 190510,
  before the dungeon existed).

## 2. Boss Arena (`DungeonBossArena`)

- **What it is.** A dungeon of boss fights added by the 12/03/2020 "Together" update, which moved the way to play from islands to missions picked at the
  carrier in Rebel City (`docs/original-game-history.md`). The game's `missions` lists 107 `BA_*` missions with the scenario `DungeonBossArena`:
  `BA_<boss>_1boss`, `_2boss` and `_3boss` for each of 32 bosses (`tank`, `clockboss`, `crawler`, `berserker`, `teslahq`, `gargantua`, `pharaoh`...) and 11
  `BA_<miniboss>_miniboss`. The three suffixes are all the data says about how many bosses come at once.
- **Evidence.** Every `BA_*` mission has the same shape: plane levels 0 to 20 (`planeLevelMin` and `planeLevelMax`), the requirement `tut_01` and one `kill`
  goal of 1 unit `bossarenatreasure<N>`, N being the tier of the mission (3 to 10; 51 of the missions are tier 10). The ten units `bossarenatreasure1` to `10` (folder
  `000 - Boss Arena`, 10,000 health each) are the chests that end a fight. The catalysts `ingredient_catalyst_B1`, `B2` and `B3` come from these missions
  (`docs/crafting.md`: levels 1 to 12, 13 to 19 and 20). The territory has `isPossibleToSpawnPortals` false, `portalSpawnException` `DungeonOrbitroid` and
  `squadClientZoomInDistance` 1000 (`Server\Dungeons\DungeonTerritories.cs` reads the first two); the Map Maker terrain catalog has
  `Dungeon: Boss Arena (DungeonBossArena)`.
- **Today.** No map and no missions in the Nexus list. The bosses it would use exist elsewhere in the project (the world and the dungeons).
- **To analyze.** What `1boss`, `2boss` and `3boss` change (more bosses, a harder boss, a longer fight); how the arena starts a fight and in what order
  (waves, a boss that calls the next); how 107 missions are listed (the client's mission list shows what the server sends); the reward of the chest by
  tier and where the catalysts come from; how a mission is repeated; the map (in no build).

## 3. Dungeons that only have a name

`Texts/en-US/dungeons` and `territories` name three more dungeons: Choo Choo, Mofo (`DungeonTrain`, tier 4), Big Paw Barracks (`DungeonBig`, tier 3) and
Realm of the Purrrrr (`DungeonDuat`, tier 0). Their territory entries hold only the default values and no mission of build 201219 uses them, so they were
probably never released. **To analyze:** nothing until a source shows one of them (a video, the wiki, a datamine of another build).

## 4. `totalUpgradeCap`

Each class has `totalUpgradeCap` (400; 450 for the engineer, the pirate and the angler; 200 for Old Faithful) next to its per-stat `upgradeCaps`. The
client reads the per-stat caps and never reads the total, so the total was a rule of the original server. Only Old Faithful's stat caps add up to more
(320) than its total, so it is the only class the total could limit. The server applies no upgrade cap at all today (`docs/items-and-loot.md`).
**To analyze:** whether the original server refused upgrades past the total (no file says), and if it did, whether a host setting should apply it where the
server accumulates a plane's upgrades (`Inv.Accumulated`).

## 5. `networkUpdateCutoff`, the per-unit view radius

66 unit types carry it: 999 or 9999 means known from anywhere (the Meowza 2 parts, the Orbitroid, `kaiju3B`, `raijin3B`, the hallway turrets, the capture
points and spawners of the Military Academy, the Combat Sim master) and 15 to 100 a short reach (the bullet belts, the lasers, the invisible wave makers,
the temple towers). It is not read: the open world uses `viewRadius` for every unit (`docs/open-world.md`, *What each client is told about*) and the
dungeons filter by room. **To analyze:** whether any of the 66 is cut off in the open world by `viewRadius` when the original would have shown it
(`kaiju3B` and `raijin3B` already have `eventBossAlwaysVisible`); and whether the game's `networkCutoff` (21) says anything about a better default than the 90
of `viewRadius`, which is a reconstruction.

## 6. Nine `global` keys with no known use

The client never reads them and no old config shows what they did. Their values: `xpCollectRadius` 24, `defaultCloud` Poison, `defaultManeuver` himmelman,
`cloudMaxDistanceSq` 100, `gunFireMaxDistanceSq` 256, `nexusSpawnQuestHelpers` true, `lootbagLifetimeIfDrifting` 90, `deathCamGifUploadMaxKBytesPerSec` 128
and `doesDefrostInitially` false. The names are the only hint (a collect radius for XP, a default cloud and maneuver, how far a shot or a cloud may be from
the plane, helper units of the quests in the Nexus, how long a drifting loot bag lives, the speed cap of a death GIF upload): guesses, not data. The other
123 keys the client never reads are sorted in `docs/open-world.md` (*The 132 `global` keys the client never reads*). **To analyze:** whether any of the nine
changes something a player can see; if not, leave them.

## 7. What the second pass did not cover

- The first audit read the decompiled client by direction, not line by line (1,159 files; the 98 of `firstpass` were not reviewed in detail).
- The UI (105 `UGUI*` classes) was compared by class name only, not screen by screen.
- The `global` keys the client does read were not checked one by one against our code.
- The Combat Sim variants of the config (`bossRush`, `highTier`, `multiplayer`, `survival_pacifist`...) were not read; `docs/combat-sim.md` says what the building offers.
- Nothing was played in the game: every statement above comes from the config and the decompiled code.
