# Dungeons of build 190828 (recreated)

Written on 15/11/2026, reviewed on 29/11/2026. The maps are in `Server\maps\dungeon_*.json`. They were generated on 15/11 by Python scripts that are **no longer in the repository** (`tools\dungeons-190828`, removed); today the `.json` is the source and is edited in the launcher's map editor. On 22/11 all of them were reduced to half the width and height (`tools\scale_dungeon_maps.py`, `"scaled": 0.5`; `docs/dungeon-tuning.md`). The format is in `docs/map-format.md`. They run on the dungeon server (`docs/dungeon-server.md`). The `dungeons.json` that ships with the server turns on only Iron Lair and Bomb Factory; in the 23/11 test all 17 were opened and four were completed (Bomb Factory, Crypt of Cathulhu, Laser Playground, The Arena), the Command Center reached the boss room and the Iron Lair failed. Since 0.7.0 each type uses `"ai"`, not `behavior`, and the boss phases are AI states. Since 29/11 the room and area ids, the gate names and the notes of the maps are in English (for example `foreman_room`, `assembly_line`, `cleared:ambush_room`).

## What was found in the configBinary

- The 21 files `Dungeons/dungeon_*` of 190828.2045 are **empty** (`{}`), like those of 201219. Also checked in the old builds the user downloaded (folder `VersoesAntigas`, outside git): 190426.2227, 190609.2106, 190709.0120 and 190911.1941, all empty. The room layout only lived on the official server.
- Only 190426 still brings AI layers in the units (`additionalStates` of 53 units, `includedStates` 74, `namedUnitStates`, `difficultyTable` 114; the export `ia_190426.json` left the repository together with the scripts). From them came the SN-Z shield ("toggle_safety": 10 s at 90/70/50/30/10% of health).
- What exists and was used:
  - Units per dungeon (`Units/60D..999D`, 883 units in 20 folders): name, health, speed, weapons and role (boss, miniboss, chest, wall, wreck). All the templates used exist in the 201219 client.
  - Names and tiers (`Texts/en-US/dungeons`), `key_*` keys (`Items/Consumables/dungeonkey`) and portal items (`Items/Consumables/dungeon`).
  - Territory of each dungeon (`territoryTiles`, same ids in 201219) and floor pieces `<groundTag>_center_*` (ground_assets of 201219). All the terrains (`DungeonBomb`, `DungeonSneezy`...) exist in `territories`.
  - Signs `*dungeonsign1` (name) and `*dungeonsign2` (random text), and `thiefdungeonsign3/4/6` of the security rooms of the Vaults.
  - Boss barks (`bark`): Phoenix 1–5, Poison God, Frozen Horror, Husky Gang Leader, Bomb Maker, Lazer, Geckelston, N.A.N.A., Doomsday, Cyclopus, Tiffany, Bast Statue, Security Chiefs, Altar of Horus, The Dig's drill, Viceroy, Meowza 1 and 2, Three Brothers.
  - Quests: `dungeon_thief_01` (key → altar), `dungeon_rescue_01` (drill milestones), `dungeon_finalboss_01/02` (Throne of Meowza, turns on `meowzalasergateWE`).
- From the wiki (wiki.steambirds.com and fandom) and the patch notes: minibosses and bosses, the altar rooms of the Temple of Bast (2, with curses; a fan guide dates them to the update of 29/08/2019, the day after this build, `docs/original-game-history.md`), the drill escort in The Dig, the key and ambushes of the Vaults, the waves of the arenas (10 and 15), anti-rush barricades and heat vents of the Reeducation Camp, the random rooms of the Bomb Factory, rows of conveyors on Lazer's stage.
- The page `web.archive.org/.../wiki/Dungeons` could not be opened (blocked for the tool). The current wiki does not describe the room layout of any dungeon.

## The 17 dungeons

| Map | Dungeon | Tier | Territory | Rooms | Highlights |
|---|---|---|---|---|---|
| dungeon_bomb | Bomb Factory | 2 | 41 | 10 | bomb barrels (ring of bullets when they explode), Overseer Charles, The Bomb Maker (attacks with robot mines), DPS Big Treasure |
| dungeon_obstacle | Laser Playground | 3 | 44 | 9 | Mincer, Graters, Dicer, Slicer, bullet conveyors, The Grinder, Lazer |
| dungeon_arena | The Arena | 5 | 64 | 3 | 10 waves (2 Bruisers on the 10th), Commodus |
| dungeon_grind | Home for Special Children | 6 | 43 | 9 | Orphans, Blood Nurses on rails, N.A.N.A., Dr. Geckelston |
| dungeon_eye | Crypt of Cathulhu | 9 | 42 | 9 | laser eyes, 2 Psychopus in side chambers, Cyclopus with rotating lasers |
| dungeon_fire | Reeducation Camp | 10 | 36 (boss 71) | 10 | MaxSec Guards, cells, furnace, fire barrels, heat vents, Converted Prisoner, reborn Phoenix |
| dungeon_ice | Frozen Owl Monastery | 10 | 31 (boss 72) | 9 | frozen huskies, nests, blizzard, Husky Gang Leader, Frozen Horror with 6 nodes |
| dungeon_snake | Venom Compound | 10 | 34 | 8 | conveyors, barriers, Poison Convoy, Giant Egg → Poison God |
| dungeon_thief | The Vaults | 10 | 59 | 10 | altar of Horus, 3 Security Chiefs, golden key, dropship ambushes |
| dungeon_space | Super Secret Base | 10 | 58 | 8 | sentinels, ambush room, Omega squadron, Mammoth-1, Doomsday Mechanism |
| dungeon_temple | Temple of Bast | 10 | 61 | 8 | 2 altar rooms, Bast Statue, High Priestess Tiffany |
| dungeon_sneezy | Iron Lair | 10 | 67 | 1 | donut arena (rebuilt on 23/11, `docs/dungeon-server.md`): SN-Z circling the ring, big-explosion bombs and a shield phase with bursts at half health |
| dungeon_arena2 | The Elder Arena | 10 | 65 | 3 | 15 waves, minibosses on the 8th and 15th, Dark Sphinx |
| dungeon_rescue | The Dig | 10 | 45 | 11 | drill escort, Deep Leviathan, Stone Worm, Buried Guardian, Legendary Supplies |
| dungeon_finalboss | Command Center | 10 | 35 | 3 | Viceroy with an incineration countdown, Meowza phase 1, portal to the Three Brothers |
| dungeon_3brothers | The Three Brothers | 10 | 73 | 3 | turret corridor, Golden Kai → Jinn → Rei, portal to the Inner Sanctum, Mysterious Spiky Box (a Pain Idol opens a carrier to The Urchin's Sea; 0.13.2) |
| dungeon_finalboss2 | Inner Sanctum | 10 | 73 | 2 | Meowza phase 2 standing at the center, Defense Grid, souls of the generals |

Left out: `dungeon_tutorial` (olfaithful, its own item), `dungeon_0test`, `dungeon_gate` (no name, key or units in 190828; the "Pacifist Dungeon" folder may be its). `DungeonOrbitroid` only exists in 201219: The Urchin's Sea is not one of the 17, it is Yebin's community map `dungeon_orbitroid_by_yebin.json` (0.13.2; `docs/map-format.md`), entered from The Three Brothers by a Pain Idol at the Mysterious Spiky Box (`docs/dungeon-server.md`).

## What is original and what is recreated

- Original: who appears in each dungeon, names, health, weapons, roles, bosses and minibosses, barks, signs, territories, keys, quests and mechanics described in the wiki; the SN-Z shield thresholds (190426) and the weapon groups per phase (names of the `gunMounts`).
- Recreated: format and size of the rooms (36 to 108 u; the walker moves 3 u/s), position and number of enemies, order of the common rooms, boss phases (health thresholds and who is summoned), arena waves, cadence of the periodic summons, health and time of the DPS chests.
- The invisible units that drove the rooms (`*master`, `*spawner`, `trapmaster`, `arenawave_*`) are listed in `controllers`, only for reference.

## Armed invisible units (lesson of the 15/11 test)

Some units of the client have a weapon and the art `!EnemyInvisible`. In the original they were part of something else (a barrel, a set piece, a script); **placed loose in a room, they shoot the player without being seen**. Already fixed: `bombbarrelboom` and `firebarrelboom` (a ring of bullets born when the visible barrel explodes: the barrel's `onDeath`). Since 22/11 the general rule is: an invisible unit without a weapon (`trapbutton`) is not created. Left as placed: `lavapillar`, `blizzard`, `meowzalaserB/D`, `avatarcannon`, `sunfoxtrap`, `lasergateWE`, `beartrap`, `arena2tripodminionmaster`, `dochatcher`, `trapbutton`, `coilsnake01neck`, `riotguardleader`.

Difficulty: health and damage follow the original 190828 tiers (healthTiers 1…90, damageTiers 1…9.7); it was not scaled. When there are items that improve the plane, this balances out.

## How the maps were made (v8, 15/11)

- Maps centered on the client's grid (the client keeps 54 tiles on each side of the origin). The Dig of 15/11 was a straight shaft, 56 tiles from end to end; on 03/12/2026 it was rebuilt from the minimaps as a straight corridor, and on 04/12/2026 the side bays were removed after two minimap-only clips showed a constant width (`docs/the-dig.md`). The route stays one straight line.
- Gates get a `room` (to close behind the player in rooms with `closesOnEnter`).
- Every `*treasureBIG` with a `_reward` becomes a `dpsChest` (health 500 + 250 × tier, 25 s).
- No checkpoints in the side chambers of the Crypt of Cathulhu (the checkpoint counts by the `activeAtV` line, so side rooms confused the order).
- The map editor's validator (Map editor tab) checks positions on free floor, gates, client templates, barks, weapons by index, summons, DPS chests, conditions and the grid size (it replaces the old `check_maps.py`).

## Next steps

1. The 17 dungeon maps are in. The Bomb Factory was completed on 23/11 (barrels and chain reaction checked), already on the 4× smaller map.
2. `nextDungeon` (Meowza → Three Brothers → Inner Sanctum) is not read. The `key_*` keys already lead to the dungeon (`Dungeons\DungeonKeys.cs`).
3. Special mechanics still missing: Vaults key, altars, ambush, conveyors, rails, vents. The Dig drill is in (`docs/the-dig.md`).
4. The original AI from the 190426 states.
