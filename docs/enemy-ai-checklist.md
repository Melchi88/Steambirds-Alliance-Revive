# Enemy AI checklist

Every unit of the game by biome of the open world and by dungeon, and which ones already have an AI made for them.
Written by `tools/make_ai_checklist.py` from `Server/unit-origins.json` (where a unit belongs; Settings > Units), the AI files in `Server/ai`,
the types of the dungeon maps and `Server/enemies.json`. Run it again after making AIs; do not tick boxes by hand.

- `[x]` a non-generic AI is made for the unit: an AI file that lists it in `units`, a map or `enemies.json` type that runs one, or a formation that gives it one.
  The unit is then green in the Enemy AI tab. `[ ]` the unit runs a generic AI or none (a unit of the open world with no entry in the host's list runs the default AI of Settings > Units, `generic_chase` until the host picks another).
- **leads formation** the unit is the leader of that formation file (`Server/ai/formations`).
- **part of formation** the unit is one of the pieces another unit brings (shields, a chain, escorts): its own AI is the formation's, not a file of its own.
- *Walls and scenery* and *unarmed units* rarely need an AI; they are listed so no unit of the game is missing. A unit that is in several places is listed in each.

## Summary

| Place | Units | Armed and bosses | With an AI | Part of a formation |
|---|---:|---:|---:|---:|
| Open world: City Ruins | 15 | 12 | 12 | 7 |
| Open world: Mecha Hunting Grounds | 7 | 6 | 6 | 0 |
| Open world: Local Guard Post | 8 | 8 | 8 | 2 |
| Open world: Poison Farms | 8 | 7 | 5 | 2 |
| Open world: Dog Base | 9 | 8 | 8 | 2 |
| Open world: Graveyard | 27 | 26 | 25 | 17 |
| Open world: Fishing Zone | 8 | 8 | 7 | 0 |
| Open world: Hospital Area | 7 | 7 | 1 | 1 |
| Open world: Egyptian Dig | 13 | 12 | 2 | 0 |
| Open world: Robot Factory | 18 | 15 | 5 | 3 |
| Open world: Noble Estates | 15 | 15 | 6 | 0 |
| Open world: Imperial Palace | 31 | 29 | 11 | 2 |
| Open world: Event bosses | 7 | 6 | 6 | 0 |
| Open world: Tutorial missions | 11 | 6 | 6 | 2 |
| Dungeon: Iron Lair | 5 | 3 | 1 | 0 |
| Dungeon: Bomb Factory | 26 | 10 | 2 | 0 |
| Dungeon: Laser Playground | 28 | 21 | 2 | 0 |
| Dungeon: The Arena | 32 | 11 | 1 | 0 |
| Dungeon: Home for Special Children | 32 | 23 | 2 | 0 |
| Dungeon: Crypt of Cathulhu | 28 | 21 | 1 | 0 |
| Dungeon: Reeducation Camp | 32 | 22 | 3 | 0 |
| Dungeon: Frozen Owl Monastery | 35 | 27 | 2 | 0 |
| Dungeon: Venom Compound | 37 | 22 | 2 | 0 |
| Dungeon: The Vaults | 35 | 15 | 0 | 0 |
| Dungeon: Super Secret Base | 37 | 26 | 2 | 0 |
| Dungeon: Temple of Bast | 33 | 19 | 3 | 0 |
| Dungeon: The Elder Arena | 35 | 16 | 1 | 0 |
| Dungeon: The Dig | 32 | 12 | 12 | 1 |
| Dungeon: The Great Leader's Command Center | 32 | 17 | 2 | 0 |
| Dungeon: The Three Brothers | 16 | 5 | 4 | 0 |
| Dungeon: The Great Leader's Inner Sanctum | 25 | 16 | 1 | 0 |
| Dungeon: The Urchin's Sea | 1 | 1 | 0 | 0 |
| Dungeon: Forward Base | 12 | 10 | 9 | 4 |
| Dungeon: Catipede Nest | 12 | 10 | 10 | 3 |
| Dungeon: Training Grounds (tutorial) | 45 | 7 | 1 | 0 |
| Leftover: Player turrets and mines | 41 | 28 | 0 | 0 |
| Leftover: Event bosses | 68 | 49 | 28 | 0 |
| Leftover: Daily quests | 86 | 59 | 2 | 0 |
| Leftover: Special missions | 36 | 4 | 1 | 0 |
| Leftover: Sky bosses | 44 | 12 | 0 | 0 |
| Leftover: Escort missions | 46 | 1 | 0 | 0 |
| Leftover: Meowza | 15 | 5 | 0 | 0 |
| Leftover: Combat Sim | 15 | 1 | 0 | 0 |
| Leftover: Dungeon extras | 25 | 13 | 0 | 0 |
| Leftover: Wrecks | 15 | 1 | 0 | 0 |
| Leftover: Chests and loot | 56 | 2 | 0 | 0 |
| Leftover: Walls and gates | 15 | 6 | 0 | 0 |
| Leftover: Belts and carts | 98 | 38 | 0 | 0 |
| Leftover: Traps, mines and lasers | 53 | 24 | 2 | 0 |
| Leftover: Shots and bombs | 26 | 25 | 3 | 0 |
| Leftover: Spawners and controllers | 30 | 1 | 0 | 0 |
| Leftover: Markers and beacons | 21 | 0 | 0 | 0 |
| Leftover: Tests | 12 | 1 | 0 | 0 |
| Leftover: Other enemies | 112 | 112 | 5 | 0 |
| Leftover: Other units | 72 | 0 | 0 | 0 |
| **Whole game (each unit once)** | **1637** | **860** | **210** | **46** |

## Open world: City Ruins

`beach`, tier 0 - 15 units, 12 of 12 armed units and bosses have an AI.

**Armed units** (12)

- [x] `fivestar` - Scavenger Scanner - AI `fivestar_ai`, `world_formation_turret` - **part of formation** `five_star`
- [x] `fivestarleader` - Scavenger Scanner - AI `world_fivestar_leader` - **leads formation** `five_star`
- [x] `hunter` - Dead City Pirate - AI `hunter_ai`
- [x] `spotter` - Klaxon - AI `klaxon_spotter_ai`, `new_spotter_ai`
- [x] `starfighter` - Drone - AI `starfighter_drone_ai_3` - **part of formation** `scavenger_drone_leader`
- [x] `starfighterleader` - Scavenger Drone - AI `new_starfighterleader_ai` - **leads formation** `scavenger_drone_leader`
- [x] `tailtrain02` - Shield Convoy - AI `world_formation_turret` - **part of formation** `shield_convoy`, `shield_convoy_2`
- [x] `tailtrain03` - Shield Convoy - AI `world_formation_turret` - **part of formation** `shield_convoy`
- [x] `tieleader2` - Dread Rachel - AI `tieleader2_ai` - **leads formation** `tie_leader_dread_rachel`
- [x] `tiewingman` - Peg Boy - AI `tiewingman_ai` - **part of formation** `tie_leader_dread_rachel`
- [x] `tiewingman_big` - Big Boy - AI `tiewingman_big_ai` - **part of formation** `tie_leader_dread_rachel`
- [x] `trainA01` - Scavenger Convoy - AI `world_train_head` - **leads formation** `shield_convoy`, `shield_convoy_2`

**Unarmed units** (3)

- [x] `grunt` - Rubble Rat - AI `grunt_ai`, `world_formation_turret` - **part of formation** `grunt_leader`
- [x] `gruntleader` - Rubble Rat - AI `gruntleader_ai` - **leads formation** `grunt_leader`
- [x] `trainA02` - Scavenger - AI `world_formation_turret`

## Open world: Mecha Hunting Grounds

`lowlands`, tier 2 - 7 units, 6 of 6 armed units and bosses have an AI.

**Armed units** (6)

- [x] `deer` - Mecha-Deer - AI `deer_ai`
- [x] `fighter` - Fire Hound - AI `fighter_ai`
- [x] `flamer` - Fire Hunter - AI `flamer_ai`
- [x] `foxtrot` - Fire Retriever - AI `foxtrot_ai`
- [x] `grid` - Laser Fence - AI `grid`
- [x] `squirrel` - Mecha-Squirrel - AI `squirrel_ai`

**Unarmed units** (1)

- [x] `gridleader` - Zookeeper - AI `gridleader`

## Open world: Local Guard Post

`lowlands2`, tier 2 - 8 units, 8 of 8 armed units and bosses have an AI.

**Armed units** (8)

- [x] `gridboss` - Guard Turret - AI `gridboss_ai`
- [x] `gridbosssaucer` - Cation Beam - AI `gridbosssaucer_ai`
- [x] `lasership` - Irish Setter - AI `lasership_ai` - **part of formation** `laser_setter`
- [x] `lasershipleader` - Setter Master - AI `lasershipleader_ai` - **leads formation** `laser_setter`
- [x] `ninjaA` - Bomb Kitten - AI `ninjaa_ai`
- [x] `pod` - Riflepup - AI `formation_sergeant_pup_pod1`, `world_formation_turret` - **part of formation** `sergeant_pup`
- [x] `podleader` - Pug Sergeant - AI `world_podleader` - **leads formation** `sergeant_pup`
- [x] `unicorn` - Rhino - AI `unicorn_ai`

## Open world: Poison Farms

`lowlands3`, tier 2 - 8 units, 5 of 7 armed units and bosses have an AI.

**Armed units** (7)

- [x] `beehex` - Worker Bee - AI `beehex`
- [x] `centipede01` - Catipede - AI `centipede_ai` - **leads formation** `centipede`
- [ ] `centipede02` - Catipede - AI in its formation: `generic_orbit_leader` - **part of formation** `centipede`
- [ ] `centipede03` - Catipede - AI in its formation: `generic_orbit_leader` - **part of formation** `centipede`
- [x] `navi` - Defense Bug - AI `navi_defense_bugai`, `new_navi_ai`
- [x] `navileader` - Poison Farmer - AI `new_navileader_ai`, `poison_farmer_navileader_ai`
- [x] `willowisp` - Poison Sprayer - AI `willowisp_ai`

**Unarmed units** (1)

- [x] `beequeen` - Bee Queen - AI `beequeen`

## Open world: Dog Base

`midlands`, tier 3 - 9 units, 8 of 8 armed units and bosses have an AI.

**Bosses** (1)

- [x] `tank` - Big Dog - AI `tank_ai`

**Armed units** (7)

- [x] `advancer` - Terrier Carrier - AI `advancer_ai` - **leads formation** `advancer_terrier_carrier`
- [x] `drone` - Mutt - AI `new_drone_ai`
- [x] `hopper` - Mini-Terrier - AI `hopper_ai`, `world_formation_turret` - **part of formation** `advancer_terrier_carrier`
- [x] `hopperleader` - Max-Terrier - AI `hopperleader_ai`
- [x] `stardog` - Beta Dog - AI `stardog_ai` - **part of formation** `stardogleader_alpha_dog`
- [x] `stardogleader` - Alpha Dog - AI `stardogleader_ai` - **leads formation** `stardogleader_alpha_dog`
- [x] `steamjet` - Greyhound - AI `steamjet_ai`

**Unarmed units** (1)

- [x] `minelayer` - Great Pooper - AI `minelayer_ai`

## Open world: Graveyard

`midlands2`, tier 3 - 27 units, 25 of 26 armed units and bosses have an AI.

**Bosses** (1)

- [x] `clockboss` - Time Ghost - AI `time_ghost_ai` - **leads formation** `time_ghost`

**Armed units** (25)

- [x] `clockbosshandhour` - Time Ghost - AI `time_ghost_hour_ai` - **part of formation** `time_ghost`
- [x] `clockbosshandminute` - Time Ghost - AI `time_ghost_minute_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber01` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber02` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber03` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber04` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber05` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber06` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber07` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber08` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber09` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber10` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber11` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `clockbossnumber12` - Time Ghost - AI `time_ghost_number_ai` - **part of formation** `time_ghost`
- [x] `ghostship` - Ghost Ship - AI `ghostship_ai` - **leads formation** `ghostship`
- [x] `skull` - Skull - AI `skull_ai` - **part of formation** `ghostship`, `wraith`
- [x] `spirit` - Spirit - AI `spirit_ai` - **part of formation** `spirit_leader`
- [x] `spiritleader` - Spirit Lord - AI `spiritleader_ai` - **leads formation** `spirit_leader`
- [x] `trainB01` - Ghost Train - AI `trainb01_ai` - **leads formation** `trainb01_ghost_train`
- [x] `trainB02` - Ghost Train - AI `world_formation_turret` - **part of formation** `trainb01_ghost_train`
- [x] `wraith` - Wraith - AI `wraith_ai` - **leads formation** `wraith`
- [x] `zombie28days` - Zombie - AI `zombie28days_ai`
- [x] `zombieherder` - Zombie Herder - AI `zombieherder_ai`
- [ ] `zombiequeen` - Zombie Queen
- [x] `zombieromero` - Zombie - AI `zombieromero_ai`

**Unarmed units** (1)

- [ ] `trainB03` - Ghost Train

## Open world: Fishing Zone

`midlands3`, tier 3 - 8 units, 7 of 8 armed units and bosses have an AI.

**Bosses** (1)

- [x] `crawler` - Fisher Crab - AI `crawler_ai`

**Armed units** (7)

- [ ] `crawlershell` - Fisher Crab Security
- [x] `mantaray` - Manta Ray - AI `mantaray_ai`
- [x] `pufferfish` - Pufferfish - AI `pufferfish_ai`
- [x] `remora` - Remora - AI `remora_ai`
- [x] `squid` - Dark Squid - AI `squid_ai`
- [x] `stingray` - Stingray - AI `stingray_ai`
- [x] `whaleshark` - Whale Shark - AI `whaleshark_ai`

## Open world: Hospital Area

`highlands2`, tier 4 - 7 units, 1 of 7 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `berserker` - Berserker

**Armed units** (6)

- [ ] `hurtsnake` - Blood Scalpel
- [ ] `hurtsnakeleader` - Surgeon
- [ ] `pulser` - Plague Reactor
- [ ] `pulserminion` - Fever Virus
- [ ] `sweeper` - Disinfector - **leads formation** `sweeper`
- [x] `sweeperminion` - Disinfector - AI `world_formation_turret` - **part of formation** `sweeper`

## Open world: Egyptian Dig

`highlands3`, tier 4 - 13 units, 2 of 12 armed units and bosses have an AI.

**Bosses** (2)

- [x] `pharaoh` - Doom Scarab - AI `pharaoh_ai`
- [x] `teslahq` - Temple of Ra - AI `teslahq_ai`

**Armed units** (10)

- [ ] `blink` - Blink
- [ ] `pharaohminion`
- [ ] `pharaohpyramidnode`
- [ ] `pharaohpyramidnode_apex`
- [ ] `pharaohpyramidnode_singleblue`
- [ ] `scorpion` - Ice Scorpion
- [ ] `sniper` - Acolyte of Bast
- [ ] `teslafortress` - Fortress of Ra
- [ ] `teslaroach`
- [ ] `tetra` - Hexad

**Unarmed units** (1)

- [ ] `blinkleader` - Blink Command

## Open world: Robot Factory

`highlands`, tier 5 - 18 units, 5 of 15 armed units and bosses have an AI.

**Bosses** (1)

- [x] `gargantua` - Gargantua - AI `gargantua_ai`

**Armed units** (14)

- [ ] `angel2` - Mecha-Angel
- [x] `bonesnake01` - Robot Snake - AI `bonesnake01_ai` - **leads formation** `bonesnake01_robot_snake`
- [x] `bonesnake02` - Robot Snake - AI `new_bonesnake02_ai`, `world_formation_turret` - **part of formation** `bonesnake01_robot_snake`
- [x] `bonesnake03` - Robot Snake - AI `world_formation_turret` - **part of formation** `bonesnake01_robot_snake`
- [ ] `broadside` - Side Guard
- [ ] `flakleader` - Sister Bomber
- [ ] `gargantuafistleft` - Gargantua Left Fist
- [ ] `gargantuafistright` - Gargantua Right Fist
- [ ] `gargantualaser` - Gargantua Laser
- [ ] `highgnat` - Hammeroid
- [ ] `hoppertwo` - Ultra Pouncer
- [ ] `hoppertwoleader` - Mega Pouncer
- [x] `robo` - Robot of Unusual Design - AI `orig_190510_robo`
- [ ] `shmupblimp3` - Cat Droid

**Unarmed units** (3)

- [x] `flakblimp2` - Brother Bomber - AI `flakblimp2_ai` - **part of formation** `robo_bomber`
- [x] `flakboss` - Robo Bomber - AI `flakboss_ai` - **leads formation** `robo_bomber`
- [x] `robomineshield` - Robot of Unusual Design - AI `orig_190510_robomineshield`

## Open world: Noble Estates

`mountains`, tier 6 - 15 units, 6 of 15 armed units and bosses have an AI.

**Bosses** (3)

- [ ] `bosstrain01` - Doctor Octo
- [x] `hypnotist` - Lobbyist - AI `hypnotist_ai`, `orig_190510_hypnotist`
- [x] `jester` - Jester - AI `jester_ai`

**Armed units** (12)

- [ ] `birdcatcher` - Groundskeeper
- [ ] `bosstrain02` - Doctor Octo
- [ ] `bosstrain03` - Doctor Octo
- [ ] `bosstrain04` - Doctor Octo
- [ ] `dragonbaby` - Guard Beast
- [ ] `dragonmama` - Guard Lion
- [ ] `hypnotistMinion` - Spin Doctor
- [ ] `hypnotistPet` - Mechanical Shill
- [x] `lightcycle` - Bureaucat - AI `lightcycle_ai`
- [x] `tuna` - Slave Worker - AI `tuna_ai`
- [x] `tunaleader` - Slave Driver - AI `tunaleader_ai`
- [x] `vampire` - Estate Guard - AI `vampire_ai`

## Open world: Imperial Palace

`highmountains`, tier 8 - 31 units, 11 of 29 armed units and bosses have an AI.

**Bosses** (4)

- [x] `notra` - Doctor Notra - AI `notra_ai`, `orig_190510_notra`
- [x] `solarissun` - Ra Generator - AI `orig_190510_solarissun`, `solarissun_ai`
- [x] `sprinkles` - Noble Politician - AI `orig_190510_sprinkles`, `sprinkles_ai`
- [x] `ufo` - Ambassador - AI `ambassador` - **leads formation** `ambassador_body`

**Armed units** (25)

- [ ] `barrager` - Riot Guard
- [ ] `bunny` - Pleasure Drone
- [ ] `destroyer` - Retaliator
- [ ] `duelist` - Moneyed Duelist
- [ ] `highmountaingrunt` - City Guard
- [ ] `highmountaingruntleader` - City Officer
- [x] `highmountainhunter` - Inquisitor - AI `inquisitor_chase`
- [ ] `hyperdrive` - Assassin
- [ ] `lion` - Grand Lion
- [ ] `lioncub` - Grand Cub
- [ ] `marksman` - Highborn Marksman
- [ ] `ninja` - Secret Police
- [ ] `ninjaleader` - Secret Police
- [ ] `ninjaleaderballnchain` - Secret Police
- [ ] `notraminion` - Doctor Notra's Specimen
- [ ] `notraremora` - Doctor Notra's Assistant
- [ ] `sentinel` - Sentinel
- [x] `solarismoon` - Khonsu Drone - AI `orig_190510_solarismoon`
- [x] `solarisplanet` - Geb Mechanism - AI `orig_190510_solarisplanet`
- [x] `solarisplanet2` - Geb Mechanism II - AI `orig_190510_solarisplanet2`
- [ ] `solarisring` - Ra Shield
- [ ] `sprinkleshyperdrive` - Noble Assassin
- [x] `ufohopper` - Diplomat - AI `ambassador_diplomat`
- [x] `ufosaucer` - Cat Representative - AI `ambassador_cat`, `ambassador_cat_inner`, `ambassador_cat_outer` +1 - **part of formation** `ambassador_body`
- [x] `ufosaucermini` - Cat Representative - AI `ambassador_cat`, `ambassador_cat_inner`, `ambassador_cat_outer` +1 - **part of formation** `ambassador_body`

**Unarmed units** (2)

- [ ] `hammerplanet` - Crowd Control
- [ ] `hammerplanet2` - Crowd Control II

## Open world: Event bosses

`events` - 7 units, 6 of 6 armed units and bosses have an AI.

**Bosses** (6)

- [x] `kaiju` - Kai - AI `kaiju_ai`
- [x] `kraken` - Kraken - AI `kraken_ai`
- [x] `raceboss` - Chariot Judge - AI `raceboss_ai`
- [x] `raijin` - Jinn - AI `raijin_ai`
- [x] `spiderboss` - White Spider - AI `orig_190510_spiderboss`, `spiderboss_ai`
- [x] `thunderboss` - Rei - AI `thunderboss_ai`

**Unarmed units** (1)

- [ ] `treasureship` - Great Trawler

## Open world: Tutorial missions

`tutorial` - 11 units, 6 of 6 armed units and bosses have an AI.

**Armed units** (6)

- [x] `tut_02_flakblimpexploderstrong` - Com Platform - AI `tutorial_grenade`
- [x] `tut_04_berserker` - Depot Guardian - AI `tutorial_depot_guardian`
- [x] `tut_04_berserkerclaw` - Depot Guardian - AI `tutorial_depot_claw`
- [x] `tut_04_berserkerclawlong` - Depot Guardian - AI `tutorial_depot_claw`
- [x] `tut_04_berserkerclawshort` - Depot Guardian - AI `tutorial_depot_claw`
- [x] `tut_04_berserkermine` - Depot Guardian - AI `tutorial_depot_mine`

**Unarmed units** (5)

- [x] `tut_02_fatblimp` - Com Platform - AI `tutorial_com_platform` - **leads formation** `tutorial_com_platform`
- [ ] `tut_02_fatblimpDEATH` - Com Platform
- [x] `tut_02_flakblimp` - Com Grenadier - AI `tutorial_com_grenadier` - **part of formation** `tutorial_com_platform`
- [ ] `tut_02_supplies` - AI in its formation: `generic_idle` - **part of formation** `tutorial_com_platform`
- [ ] `tut_04_berserkerDEATH` - Depot Guardian

## Dungeon: Iron Lair

`sneezy` - 5 units, 1 of 3 armed units and bosses have an AI.

**Bosses** (1)

- [x] `sneezy` - SN-Z - AI `dungeon_sneezy_sneezy`, `orig_190510_sneezy`

**Armed units** (2)

- [ ] `bombbossexploderBIG` - The Bomb Maker
- [ ] `sneezybomb` - SN-Z Beacon

**Unarmed units** (2)

- [ ] `sneezyDEATH` - SN-Z
- [ ] `sneezymaster` - SN-Z

## Dungeon: Bomb Factory

`bomb` - 26 units, 2 of 10 armed units and bosses have an AI.

**Bosses** (1)

- [x] `bombboss` - The Bomb Maker - AI `dungeon_bomb_bombboss`, `orig_190510_bombboss`

**Armed units** (9)

- [x] `bombbarrelboom` - Stored Bomb - AI `new_bombbarrelboom_ai`
- [ ] `bombbossexploder` - The Bomb Maker
- [ ] `bombbossexploderBIG` - The Bomb Maker
- [ ] `bomberjetexploder`
- [ ] `bombfactoryworker` - Factory Worker
- [ ] `bombguard` - Ammunitions Guard
- [ ] `bombturret` - Factory Turret
- [ ] `flakblimpexploder` - Munitions Engineer
- [ ] `flakblimpexploderstrong` - Munitions Engineer

**Walls and scenery** (2)

- [ ] `bombdungeondestroyablewall`
- [ ] `bombdungeondestroyablewallstrong`

**Unarmed units** (14)

- [ ] `altar` - Guard Barracks
- [x] `bombbarrel` - Stored Bomb - AI `bombbarrel_ai`
- [ ] `bombbossDEATH` - The Bomb Maker
- [ ] `bombdungeontreasure` - Treasure
- [ ] `bombdungeontreasureBIG` - Big Treasure
- [ ] `bombdungeontreasureBIG_dud` - Treasure
- [ ] `bombdungeontreasureBIG_reward` - Big Treasure
- [ ] `bomberjet`
- [ ] `fatblimp` - Overseer Charles
- [ ] `flakblimp` - Munitions Engineer
- [ ] `flakblimpbig` - Big Red
- [x] `homingbomb` - Loose Bomb - AI `homingbomb_ai`
- [ ] `homingbomblayer` - Bomb Carrier
- [ ] `homingbomblayercenter` - Bomb Carrier

## Dungeon: Laser Playground

`obstacle` - 28 units, 2 of 21 armed units and bosses have an AI.

**Bosses** (1)

- [x] `turbineking` - Lazer, the Victorious - AI `dungeon_obstacle_turbineking`, `orig_190510_turbineking`

**Armed units** (20)

- [ ] `bulletbeltchunkyE` - Bullet Belt
- [ ] `bulletbeltchunkyN` - Bullet Belt
- [ ] `bulletbeltchunkyS` - Bullet Belt
- [ ] `bulletbeltchunkyW2` - Bullet Belt
- [ ] `buzzard` - Scavenger
- [ ] `fathunter` - Harasser
- [ ] `fathuntermini` - Tormentor
- [ ] `giantgate` - Dicer
- [ ] `mazedrawer` - Slicer
- [ ] `shockwaver` - Bouncer
- [ ] `turbine` - Mincer
- [ ] `turbinekingattack`
- [ ] `turbinekingattack2`
- [ ] `turbinekingattack3`
- [ ] `turbinekingbuzzard` - Royal Scavenger
- [ ] `wavemaker4_inv` - Greater Grater
- [ ] `wavemakerN` - Grater
- [ ] `wavemakerW` - Grater
- [x] `wavemaster` - The Grinder - AI `orig_190510_wavemaster`
- [ ] `wavemasterminion` - Pest

**Walls and scenery** (3)

- [ ] `obstacledungeondestroyablewall` - Wall
- [ ] `obstacledungeondestroyablewall_barricade`
- [ ] `obstacledungeondestroyablewallstrong` - Wall

**Unarmed units** (4)

- [ ] `obstacledungeontreasure` - Treasure
- [ ] `obstacledungeontreasureBIG` - Big Treasure
- [ ] `obstacledungeontreasureBIG_reward` - Big Treasure
- [ ] `turbinekingDEATH` - Lazer, the Victorious

## Dungeon: The Arena

`arena` - 32 units, 1 of 11 armed units and bosses have an AI.

**Bosses** (1)

- [x] `swarmboss` - Commodus - AI `dungeon_arena_swarmboss`

**Armed units** (10)

- [ ] `arenaangel` - Chariot
- [ ] `arenacloud` - Smog Beast
- [ ] `arenacloudleader` - Smog Beast
- [ ] `arenalasereye` - Heckler
- [ ] `arenasniper` - Malicious Acolyte
- [ ] `arenaswarm` - Frenzied Mob
- [ ] `arenatackler` - Exotic Rhino
- [ ] `arenatetra` - Bruiser
- [ ] `arenawhaleshark` - Frenzied Shark
- [ ] `swarmbossswarm` - Commodus Mob

**Walls and scenery** (1)

- [ ] `arena2_destructiblewall1` - Wall

**Unarmed units** (20)

- [ ] `arenadungeontreasure` - Treasure
- [ ] `arenadungeontreasureBIG` - Big Treasure
- [ ] `arenadungeontreasureBIG_reward` - Big Treasure
- [ ] `arenamaster` - (invisible master unit)
- [ ] `arenamasterbaby` - Lord of the Arena
- [ ] `arenaswarminstantleader1`
- [ ] `arenaswarminstantleader2` - Drop Ship
- [ ] `arenaswarminstantleader3` - Drop Ship
- [ ] `arenaswarminstantleader4` - Drop Ship
- [ ] `arenaswarmspawner`
- [ ] `arenawave_harassers_1`
- [ ] `arenawave_harassers_2`
- [ ] `arenawave_harassers_3`
- [ ] `arenawave_swarm_1`
- [ ] `arenawave_swarm_2`
- [ ] `arenawave_swarm_3`
- [ ] `bonusswarm` - Bonus Pinata
- [ ] `swarmbossDEATH` - Commodus
- [ ] `swarmbossswarmspawner`
- [ ] `swarmbosstrap`

## Dungeon: Home for Special Children

`grind` - 32 units, 2 of 23 armed units and bosses have an AI.

**Bosses** (1)

- [x] `summonermaster` - Dr. Geckelston - AI `dungeon_grind_summonermaster`

**Armed units** (22)

- [ ] `cloud` - Nanny
- [ ] `cloudleader` - Nanny
- [x] `cloudleaderbig` - N.A.N.A. - AI `dungeon_grind_cloudleaderbig`
- [ ] `cloudleaderbigminion` - N.A.N.A.
- [ ] `doc`
- [ ] `docmini` - Nurse
- [ ] `electricbeltA_start_6`
- [ ] `electricbeltB_start_6`
- [ ] `evo` - Orphan
- [ ] `evo2` - Enraged Orphan
- [ ] `raildocA` - Blood Nurse
- [ ] `raildocAmini` - Nurse
- [ ] `spiral` - Orderly
- [ ] `summoner` - Breeder Class I
- [ ] `summoner2` - Breeder Class II
- [ ] `summonercentipede01` - The Conjoined
- [ ] `summonerhunter` - Flesh Disposal
- [ ] `summonersquirrel` - Sticky Fledgling
- [ ] `summonerzombie28days` - Edmund No. 6
- [ ] `summonerzombiefinal` - Geckel-Clone
- [ ] `teslaclone` - Shock Doc
- [ ] `zombieshatcherzombie` - Radiant Zombie

**Walls and scenery** (2)

- [ ] `grindhousedungeondestroyablewall`
- [ ] `grindhousedungeondestroyablewallstrong`

**Unarmed units** (7)

- [ ] `dochatcher` - Blood Nurse
- [ ] `evo3` - Monstrous Orphan
- [ ] `evohatcher` - Unstable Womb
- [ ] `grindhousedungeontreasure` - Treasure
- [ ] `raildoc_patient` - Patient
- [ ] `summonermasterDEATH` - Dr. Geckelston
- [ ] `zombiehatcher` - Radiant Womb

## Dungeon: Crypt of Cathulhu

`eye` - 28 units, 1 of 21 armed units and bosses have an AI.

**Bosses** (1)

- [x] `octopus` - Cyclopus - AI `dungeon_eye_octopus`, `orig_190510_octopus`

**Armed units** (20)

- [ ] `cyclopus` - Psychopus
- [ ] `cyclopus2` - Psychopus
- [ ] `cyclopuslaser` - Psychopus Eye
- [ ] `lasereye` - Laser Eye
- [ ] `laserpointer_E`
- [ ] `laserpointer_W`
- [ ] `laserspinner_CCW_N`
- [ ] `laserspinner_CW_N`
- [ ] `laserspinner_long_CCW_N`
- [ ] `laserspinner_long_CW_N`
- [ ] `octopuslaser` - Watcher
- [ ] `octopuslaser2` - Cyclopus
- [ ] `octopuslaser3` - Cyclopus
- [ ] `orbiter` - Cat Eye
- [ ] `poppermini` - Popper Jr.
- [ ] `scanner` - Scanner
- [ ] `teslaeye` - Tesla Eye
- [ ] `triguard` - Gazer
- [ ] `triguardleader` - Gazer
- [ ] `warper` - Watcher

**Walls and scenery** (3)

- [ ] `eyedungeondestroyablewall` - Wall
- [ ] `eyedungeondestroyablewall_barricade`
- [ ] `eyedungeondestroyablewallstrong` - Wall

**Unarmed units** (4)

- [ ] `eyedungeontreasure` - Treasure
- [ ] `octopusDEATH` - Cyclopus
- [ ] `popper` - Popper
- [ ] `popper2` - Mini Popper

## Dungeon: Reeducation Camp

`fire` - 32 units, 3 of 22 armed units and bosses have an AI.

**Bosses** (1)

- [x] `phoenix5` - Traitor Phoenix - AI `orig_190510_phoenix5`, `phoenix5_ai`

**Armed units** (21)

- [ ] `curleader` - Fire Strafer
- [ ] `dronette` - Augmentation Therapist
- [ ] `firebarrelboom` - Flame Probe Cache
- [ ] `fireeyecorner` - Flame Thrower
- [ ] `fireeyerotate`
- [ ] `firesprinkler` - Furnace
- [ ] `flamebat` - Mad prisoner
- [x] `flamebatleader` - Converted Prisoner - AI `dungeon_fire_flamebatleader`
- [ ] `heatventA`
- [ ] `heatventB`
- [ ] `heatventC`
- [ ] `heatventD`
- [ ] `lavapillar` - Lava
- [ ] `phoenix` - Traitor Phoenix
- [ ] `phoenix2` - Phoenix Egg
- [x] `phoenix3` - Traitor Phoenix - AI `orig_190510_phoenix3`
- [ ] `phoenix4` - Phoenix Egg
- [ ] `riotguard` - MaxSec Guard
- [ ] `scavenger` - Fire Guard
- [ ] `scavengerclose` - Fire Guard
- [ ] `scavengerleader` - Prison Klaxon

**Walls and scenery** (3)

- [ ] `prisoncage` - Cage
- [ ] `prisondestroyablewall` - Wall
- [ ] `prisonsniper` - Sniper Tower

**Unarmed units** (7)

- [ ] `firebarrel` - Flame Probe Cache
- [ ] `firedungeontreasure` - Treasure
- [ ] `phoenixDEATH` - Traitor Phoenix
- [ ] `prisonescapee` - Prisoner
- [ ] `riotguardleader` - MaxSec Guard
- [ ] `riotguardshield` - MaxSec Guard
- [ ] `trapmaster_fast` - trap mechanism

## Dungeon: Frozen Owl Monastery

`ice` - 35 units, 2 of 27 armed units and bosses have an AI.

**Bosses** (1)

- [x] `iceboss` - The Frozen Horror - AI `dungeon_ice_iceboss`, `orig_190510_iceboss`

**Armed units** (26)

- [ ] `blizzard` - Blizzard
- [ ] `blizzardcore` - Blizzard Generator
- [ ] `blizzardiciclesmaster` - Ice Node
- [ ] `frostgiant` - Frost Giant
- [ ] `frostgiant_noxp` - Frost Giant
- [ ] `hedgeleader2` - Ice Fountain
- [ ] `hedgeminion2` - Ice Fountain
- [ ] `husky` - Husky
- [x] `huskyleader` - Husky Gang Leader - AI `dungeon_ice_huskyleader`
- [ ] `icebossfrostmissile` - The Frozen Horror
- [ ] `icebosshailstorm`
- [ ] `icebossicestorm`
- [ ] `icebossnode1`
- [ ] `icebossnode2`
- [ ] `icebossnode3`
- [ ] `icebossnode4`
- [ ] `icebossnode5`
- [ ] `icebossnode6`
- [ ] `icebosssnakeleader` - Fresh Frost Serpent Hatchling
- [ ] `icecrystalA`
- [ ] `icecrystalB`
- [ ] `icesnake` - Frost Serpent Hatchling
- [ ] `icesnakeleader` - Frost Serpent Hatchling
- [ ] `mountaingrunt` - Mini Cryosect
- [ ] `mountaingruntleader` - Cryosect
- [ ] `mountainhunter` - Snow Banshee

**Walls and scenery** (1)

- [ ] `icedungeondestroyablewall` - Wall

**Unarmed units** (7)

- [ ] `huskyfreezing` - Husky
- [ ] `huskyfreezingminion` - Husky
- [ ] `icebossDEATH` - The Frozen Horror
- [x] `icebossnodemaster` - AI `orig_190510_icebossnodemaster`
- [ ] `icebosssnowflake` - The Frozen Horror
- [ ] `icedungeontreasure` - Treasure
- [ ] `icesnakeegg` - Frost Serpent Hatchling

## Dungeon: Venom Compound

`snake` - 37 units, 2 of 22 armed units and bosses have an AI.

**Bosses** (1)

- [x] `dragonsnake01` - Poison God - AI `dungeon_snake_dragonsnake01`

**Armed units** (21)

- [ ] `coilsnake01` - Poison Convoy
- [ ] `coilsnake02` - Poison Convoy
- [ ] `coilsnake03` - Poison Convoy
- [ ] `conveyorbelt_egg`
- [ ] `dragonsnake02` - Poison God Engine
- [x] `dragonsnake03_big` - Poison God - AI `orig_190510_dragonsnake03_big`
- [ ] `dragonsnakeminion01` - Snake Servant
- [ ] `dragonsnakeminion02` - Snake Servant
- [ ] `hurtsnake2` - Factory Security
- [ ] `magnetbeltP_N` - Poison Belt
- [ ] `magnetbeltP_S` - Poison Belt
- [ ] `poisonventA`
- [ ] `poisonventC`
- [ ] `snake` - Cargo Snake
- [ ] `snakebig` - Cargo Snake
- [ ] `snakeleader` - Cargo Collector
- [ ] `snaketurret` - Scanner Drone
- [ ] `speedsnake` - Offering Shepherd
- [ ] `speedsnakeleader` - Offering Shepherd
- [ ] `wallsnake2` - Venom Barrier
- [ ] `wallsnakeleader3` - Containment Barrier

**Walls and scenery** (5)

- [ ] `belt_end_wall`
- [ ] `belt_start_wall`
- [ ] `snakedungeondestroyablewall` - Wall
- [ ] `snakedungeondestroyablewall_barricade`
- [ ] `snakedungeondestroyablewallstrong` - Wall

**Unarmed units** (10)

- [ ] `coilsnake01neck`
- [ ] `conveyorbelt_straight_N_12` - Conveyor Belt
- [ ] `conveyorbeltZ_N` - Conveyor Belt
- [ ] `dragonsnakeDEATH` - Poison God
- [ ] `dragonsnakeegg` - Giant Egg
- [ ] `dragonsnakemaster` - Poison God
- [ ] `snakedungeontreasure` - Treasure
- [ ] `snakeegg2` - Egg
- [ ] `snakeegg3` - Egg
- [ ] `wallsnakeleader2` - Venom Barrier

## Dungeon: The Vaults

`thief` - 35 units, 0 of 15 armed units and bosses have an AI.

**Armed units** (15)

- [ ] `keylock` - Security Chief 001
- [ ] `keylock2` - Security Chief 002
- [ ] `keylock3` - Security Chief 003
- [ ] `keynode` - Security Node
- [ ] `lasergateWE` - Laser Gate
- [ ] `lasergrid` - Laser Grid
- [ ] `shockeye` - Shock Eye
- [ ] `thieffence` - Security Node
- [ ] `thieffenceleader` - Security Satellite
- [ ] `thiefguard` - Immortal Guard
- [ ] `thieftrooper` - Treasure Guard
- [ ] `thiefturretstrong` - Anti-theft Turret
- [ ] `thiefwatcher` - Thief Zapper
- [ ] `trapmine` - X-Mine II
- [ ] `trapmineshort` - X-Mine

**Walls and scenery** (3)

- [ ] `thiefdungeonwallgate1` - Locked
- [ ] `thiefdungeonwallgate2` - Locked
- [ ] `thiefdungeonwallgate3`

**Unarmed units** (17)

- [ ] `cart` - Delivery Drone
- [ ] `cartspawnerN` - cartspawner
- [ ] `cartspawnerS` - cartspawner
- [ ] `cartstopper` - cartstopper
- [ ] `cartwheelmaster` - cartwheelmaster
- [ ] `thiefchest` - Strange Altar to Horus
- [ ] `thiefchesttreasure` - Strange Altar to Horus
- [ ] `thiefdungeontreasure` - Treasure
- [ ] `thiefidol1` - Horus Idol
- [ ] `thiefidol1_awake`
- [ ] `thiefidol2` - Geb Idol
- [ ] `thiefidol2_awake`
- [ ] `thiefidol3` - Thoth Idol
- [ ] `thiefidol3_awake`
- [ ] `thiefkey` - Golden Key
- [ ] `thiefkey_glow` - Essence of Worthiness
- [ ] `thieftrooperleader` - Guard Dropship

## Dungeon: Super Secret Base

`space` - 37 units, 2 of 26 armed units and bosses have an AI.

**Bosses** (1)

- [x] `avatar` - Doomsday Mechanism - AI `dungeon_space_avatar`

**Armed units** (25)

- [ ] `avatarbattlemech` - Mammoth-2
- [ ] `avatarbattlemech3` - Mammoth-2
- [ ] `avatarbattlemechshieldbomb`
- [ ] `avatarcannon` - Doomsday Mechanism
- [ ] `avatarnova1` - Omega
- [x] `battlemech` - Mammoth-1 - AI `dungeon_space_battlemech`
- [ ] `battlemechshieldbomb` - Bomb
- [ ] `blocker` - Sentinel-2
- [ ] `blocker0` - Sentinel-1
- [ ] `blocker2slider` - Sentinel-2B
- [ ] `blocker3` - Sentinel-3
- [ ] `blocker4` - Sentinel-3D
- [ ] `blocker5` - Sentinel-2D
- [ ] `mage` - Defender Cannon
- [ ] `nova1` - Omega
- [ ] `nova2` - Omega
- [ ] `nova3` - Omega
- [ ] `nova4` - Omega
- [ ] `nova5` - Omega
- [ ] `nova6` - Omega
- [ ] `spaceturret` - Concealed Turret
- [ ] `sunfox` - Winter Guard
- [ ] `sunfoxbig` - Winter Commander
- [ ] `sunfoxleader` - Gun Platform
- [ ] `sunfoxleaderchill` - Gun Platform

**Walls and scenery** (2)

- [ ] `ambushgate`
- [ ] `spacedungeondestroyablewall` - Wall

**Unarmed units** (9)

- [ ] `ambushgatespawner`
- [ ] `ambushmaster`
- [ ] `avatarbattlemechmaster`
- [ ] `avatarcannonmarkerhandler`
- [ ] `avatarDEATH` - Doomsday Mechanism
- [ ] `avatarlaunchtower`
- [ ] `avatarlaunchtower2`
- [ ] `spacedungeontreasure` - Treasure
- [ ] `sunfoxtrap` - Winter Guard

## Dungeon: Temple of Bast

`temple` - 33 units, 3 of 19 armed units and bosses have an AI.

**Bosses** (1)

- [x] `smokeboss` - High Priestess Tiffany - AI `dungeon_temple_smokeboss`, `orig_190510_smokeboss`

**Armed units** (18)

- [x] `bansheeleader5` - Bast Statue - AI `dungeon_temple_bansheeleader5`, `orig_190510_bansheeleader5`
- [x] `bansheeleader5treasureroom` - Bast Statue - AI `orig_190510_bansheeleader5treasureroom`
- [ ] `bansheesacrifice` - Sacrificial Cultist
- [ ] `duoguard` - Bast Guardian
- [ ] `smokebossswarm` - Shade
- [ ] `smokebosstrainA` - High Priestess Tiffany
- [ ] `temple_cultist` - Bishop
- [ ] `temple_droneBIG` - Godly Drone
- [ ] `temple_fireball` - Fire Ball
- [ ] `temple_trooper` - Priest
- [ ] `templedrone` - Temple Drone
- [ ] `templemonk` - Maw Guardian
- [ ] `trooper` - Cultist
- [ ] `trooperleader` - Cultist Dropship
- [ ] `turret` - Altar of Death
- [ ] `warpmine` - Templar
- [ ] `warpmine2` - Moon Templar
- [ ] `warpmineleader` - Templar

**Walls and scenery** (3)

- [ ] `temple_altar` - Altar of Bast
- [ ] `templedungeondestroyablewall` - Wall
- [ ] `templedungeondestroyablewallstrong` - Wall

**Unarmed units** (11)

- [ ] `bansheefake` - Bast Statue
- [ ] `duoguardmaster` - Bast Guardian
- [ ] `smokebossDEATH` - High Priestess Tiffany
- [ ] `smokebossmarker` - High Priestess Tiffany
- [ ] `temple_banishee` - Banishee
- [ ] `temple_cultistBIG` - High Priestess Tiffany
- [ ] `temple_spawner_tower` - Summoning Circle
- [ ] `temple_spawner_tower2` - Summoning Circle
- [ ] `temple_spawner_tower_visible`
- [ ] `templedungeontreasure` - Treasure
- [ ] `templemonk2` - Claw Guardian

## Dungeon: The Elder Arena

`arena2` - 35 units, 1 of 16 armed units and bosses have an AI.

**Bosses** (1)

- [x] `arenacube` - Dark Sphinx - AI `dungeon_arena2_arenacube`

**Armed units** (15)

- [ ] `arena2ballnchain` - Chains
- [ ] `arena2beehex` - Hornet
- [ ] `arena2lasereye` - Laser X
- [ ] `arena2spotter` - Death Wish
- [ ] `arena2stardog` - Underdog
- [ ] `arena2tripod` - Corpse Pulveriser
- [ ] `arena2warper` - Smoke Ninja
- [ ] `arenacubebiglaserwall` - Dark Sphinx
- [ ] `arenacubebiglaserwall2` - Dark Sphinx
- [ ] `arenacubelasercross` - Laser X 2
- [ ] `arenacubenode` - Sphinx Cannon
- [ ] `arenacubespiral` - Riddle
- [ ] `arenacubetendril` - Riddle
- [ ] `arenacubetendrilrandom` - Riddle
- [ ] `beartrap` - Dark Sphinx

**Walls and scenery** (2)

- [ ] `arena2_destructiblewall1` - Wall
- [ ] `arena2_destructiblewall3`

**Unarmed units** (17)

- [ ] `arena2ballnchainsleeping`
- [ ] `arena2master` - Arena Master
- [ ] `arena2masterbaby` - Arena Master
- [ ] `arena2spotterspawner` - Arena Master
- [ ] `arena2tripodminionmaster` - Hex
- [ ] `arena2wave_harassers_1` - Arena Master
- [ ] `arena2wave_harassers_2` - Arena Master
- [ ] `arena2wave_harassers_3` - Arena Master
- [ ] `arena2wave_swarm_1` - Arena Master
- [ ] `arena2wave_swarm_2` - Arena Master
- [ ] `arena2wave_swarm_3` - Arena Master
- [ ] `arenacubeDEATH` - Dark Sphinx
- [ ] `arenacubemini` - Arena Bomber
- [ ] `arenacubenodemaster1`
- [ ] `arenacubenodemaster2`
- [ ] `arenacubenodemaster3`
- [ ] `bonusswarm` - Bonus Pinata

## Dungeon: The Dig

`rescue` - 32 units, 12 of 12 armed units and bosses have an AI.

**Bosses** (1)

- [x] `escortevilorb` - Buried Guardian - AI `dungeon_rescue_escortevilorb`, `orig_190510_escortevilorb`

**Armed units** (11)

- [x] `escortgoliath` - Deep Leviathan - AI `dungeon_rescue_escortgoliath`
- [x] `escortgrunt1` - Rust Borer - AI `escortgrunt_strafe_ai`
- [x] `escortgrunt1fat` - Steel Borer - AI `escortgrunt_strafe_ai`
- [x] `escortgrunt2` - Stone Crawler - AI `escortgrunt_strafe_ai`
- [x] `escortgrunt2fat` - Stone Soldier - AI `escortgrunt_strafe_ai`
- [x] `escortgrunt3` - Stone Elite - AI `escortgrunt_strafe_ai`
- [x] `escortgrunt3_noxp` - Stone Elite - AI `escortgrunt_strafe_ai`
- [x] `escortspotter1` - War Relic - AI `escortspotter_escort_ai`
- [x] `escortspotter2` - Super Relic - AI `escortspotter_escort_ai`
- [x] `escorttrain1` - Stone Worm - AI `dungeon_rescue_escorttrain1` - **leads formation** `escorttrain1_stone_worm`
- [x] `escorttrain2` - Stone Worm Segment - AI `world_formation_turret` - **part of formation** `escorttrain1_stone_worm`

**Walls and scenery** (2)

- [ ] `escort_wallgate` - Vault Door
- [ ] `escortdungeondestroyablewall` - Stone Wall

**Unarmed units** (18)

- [ ] `escort_milestone1`
- [ ] `escort_milestone2`
- [ ] `escort_milestone3`
- [x] `escortbomb` - Magnet Bomb - AI `dungeon_rescue_escortbomb`
- [x] `escortdungeontreasure` - Abandoned Supplies - AI `orig_190510_escortdungeontreasure`
- [x] `escortdungeontreasure2` - Ancient Supplies - AI `orig_190510_escortdungeontreasure2`
- [x] `escortdungeontreasure3` - Legendary Supplies - AI `orig_190510_escortdungeontreasure3`
- [ ] `escortevilorbDEATH`
- [ ] `escortexit` - Exit
- [x] `escortgoliathmissile` - AI `orig_190510_escortgoliathmissile`
- [x] `escorthealdrone` - ALLY: Repair Drone - AI `dungeon_rescue_escorthealdrone`
- [x] `escortmission` - ALLY: Tunneling Drill - AI `dungeon_rescue_escortmission`
- [ ] `escortmission_poop`
- [ ] `escortmissionDEATH` - ALLY: Tunneling Drill
- [x] `escortturret` - Ancient Turret - AI `dungeon_rescue_escortturret`
- [x] `escortturretmissile` - Missile - AI `dungeon_rescue_escortturretmissile`, `orig_190510_escortturretmissile`
- [ ] `escortturretpillar`
- [x] `escortturretstrong` - Large Ancient Turret - AI `dungeon_rescue_escortturretstrong`

## Dungeon: The Great Leader's Command Center

`finalboss` - 32 units, 2 of 17 armed units and bosses have an AI.

**Bosses** (1)

- [x] `meowza` - Godleader Meowza - AI `dungeon_finalboss_meowza`

**Armed units** (16)

- [ ] `meowzaB1m` - Godleader Meowza
- [ ] `meowzaB2` - Godleader Meowza
- [ ] `meowzaB2m` - Godleader Meowza
- [ ] `meowzablocker` - The Viceroy
- [ ] `meowzaC1m1` - Godleader Meowza
- [ ] `meowzaC2m` - Godleader Meowza
- [ ] `meowzaD2m` - Godleader Meowza
- [ ] `meowzahurtsnake` - Supplicant of Meowza
- [ ] `meowzalaserA` - Godleader Meowza
- [ ] `meowzalaserB` - Godleader Meowza
- [ ] `meowzalaserC` - Godleader Meowza
- [ ] `meowzalaserD` - Godleader Meowza
- [ ] `meowzalasergateWE`
- [ ] `meowzanuke1m1` - Godleader Meowza
- [x] `meowzastardog` - Hound of Meowza - AI `orig_190510_meowzastardog`
- [ ] `meowzaturtle` - Acolyte of Meowza

**Walls and scenery** (1)

- [ ] `meowzadungeondestroyablewall`

**Unarmed units** (14)

- [ ] `meowza_playerkicker` - Banishee
- [ ] `meowzaB1` - Godleader Meowza
- [ ] `meowzaC1` - Godleader Meowza
- [ ] `meowzaC2` - Godleader Meowza
- [ ] `meowzaD2` - Godleader Meowza
- [ ] `meowzaDEATH` - Godleader Meowza
- [ ] `meowzafinallaserminion` - Godleader Meowza
- [ ] `meowzahealthleader2` - Godleader Meowza
- [x] `meowzahealthnode` - Spirit Vessel of Meowza - AI `meowzahealthnode_ai`
- [ ] `meowzahurtsnakespawner` - Godleader Meowza
- [ ] `meowzanuke1` - Godleader Meowza
- [ ] `meowzaportalmaker`
- [ ] `meowzastardogspawner1` - Hound of Meowza
- [ ] `meowzastardogspawner2` - Hound of Meowza

## Dungeon: The Three Brothers

`3brothers` - 16 units, 4 of 5 armed units and bosses have an AI.

**Bosses** (3)

- [x] `kaiju3B` - Golden Kai - AI `kaiju3b_ai`
- [x] `raijin3B` - Golden Jinn - AI `raijin3b_ai`
- [x] `thunderboss3B` - Golden Rei - AI `thunderboss3b_ai`

**Armed units** (2)

- [ ] `duelist_3Bclone` - Duelist Protector
- [x] `hallwayturretS` - Laser Cannon - AI `new_hallwayturrets_ai`

**Walls and scenery** (2)

- [ ] `3brothers_gate`
- [ ] `3brothersdungeondestroyablewall`

**Unarmed units** (9)

- [ ] `3brosportalally`
- [ ] `3brothers_portalmaker`
- [ ] `3brothers_reward` - Treasure
- [ ] `3brothersmaster` - Three Brothers
- [ ] `hallwayturretcontroller`
- [ ] `kaiju3BDEATH` - Golden Kai
- [ ] `orbitroid_entrance` - Mysterious Spiky Box
- [ ] `raijin3BDEATH` - Golden Jinn
- [ ] `thunderboss3BDEATH` - Golden Rei

## Dungeon: The Great Leader's Inner Sanctum

`finalboss2` - 25 units, 1 of 16 armed units and bosses have an AI.

**Bosses** (2)

- [x] `meowza2` - Godleader Meowza - AI `dungeon_finalboss2_meowza2`
- [ ] `meowza2DEATH`

**Armed units** (14)

- [ ] `9star2`
- [ ] `meowza2_claw_2` - Godleader Meowza
- [ ] `meowza2_firering` - Godleader Meowza
- [ ] `meowza2_hunter` - Meowzaghast
- [ ] `meowza2_infinity_1` - Godleader Meowza
- [ ] `meowza2_infinity_2` - Godleader Meowza
- [ ] `meowza2_lasereye` - Godleader Meowza
- [ ] `meowza2_lightningspiral` - Godleader Meowza
- [ ] `meowza2_nuke` - Godleader Meowza
- [ ] `meowza2_orochi_2` - Godleader Meowza
- [ ] `meowza2_turret_E` - Godleader Defense Grid
- [ ] `meowza2_turret_N` - Godleader Defense Grid
- [ ] `meowza2_turret_S` - Godleader Defense Grid
- [ ] `meowza2_turret_W` - Godleader Defense Grid

**Unarmed units** (9)

- [ ] `9star1`
- [ ] `meowza2_claw_1` - Godleader Meowza
- [ ] `meowza2_frost_1` - Godleader Meowza
- [ ] `meowza2_hunter_spawner`
- [ ] `meowza2_lasereyegrid_1` - Godleader Meowza
- [ ] `meowza2_lasereyegrid_2` - Godleader Meowza
- [ ] `meowza2_nukestorm` - Godleader Meowza
- [ ] `meowza2_orochi_1` - Godleader Meowza
- [ ] `meowza2spawner`

## Dungeon: The Urchin's Sea

`orbitroid` - 1 units, 0 of 1 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `orbitroid` - Urchin

## Dungeon: Forward Base

`forward_base` - 12 units, 9 of 10 armed units and bosses have an AI.

**Armed units** (10)

- [x] `tut_03_centipede01` - Catipede Guard - AI `forward_base_catipede_head` - **leads formation** `forward_base_catipede`
- [x] `tut_03_centipede02` - Catipede Guard - AI `forward_base_catipede_body` - **part of formation** `forward_base_catipede`
- [x] `tut_03_centipede03` - Catipede Guard - AI `forward_base_catipede_tail` - **part of formation** `forward_base_catipede`
- [x] `tut_03_fathunter` - Guard Cat - AI `forward_base_guard_cat`
- [x] `tut_03_gargantua` - Base Commander - AI `forward_base_commander` - **leads formation** `forward_base_commander`
- [x] `tut_03_gargantuafistleft` - Base Commander - AI `forward_base_fist_left` - **part of formation** `forward_base_commander`
- [x] `tut_03_gargantuafistright` - Base Commander - AI `forward_base_fist_right` - **part of formation** `forward_base_commander`
- [x] `tut_03_gargantualaser` - Base Commander - AI `forward_base_laser_mine`
- [ ] `tut_03_giantgate` - Mini Dicer
- [x] `tut_03_spotter` - Nefarious Lobber - AI `forward_base_lobber`

**Unarmed units** (2)

- [ ] `tut_03_gargantuaDEATH` - Base Commander
- [ ] `tut_03_portalbarker`

## Dungeon: Catipede Nest

`catipede_nest` - 12 units, 10 of 10 armed units and bosses have an AI.

**Armed units** (10)

- [x] `tut_05_arena2lasereye` - Firefly - AI `catipede_nest_firefly`
- [x] `tut_05_arenalasereye` - Laser Turret - AI `catipede_nest_laser_turret`
- [x] `tut_05_centipede01` - Catipede Guard - AI `catipede_nest_catipede_head` - **leads formation** `catipede_nest_catipede`
- [x] `tut_05_centipede01_2` - Catipede Guard - AI `catipede_nest_catipede_head` - **leads formation** `catipede_nest_catipede_long`
- [x] `tut_05_centipede02` - Catipede Guard - AI `catipede_nest_catipede_body` - **part of formation** `catipede_nest_catipede`, `catipede_nest_catipede_long`
- [x] `tut_05_centipede03` - Catipede Guard - AI `catipede_nest_catipede_tail` - **part of formation** `catipede_nest_catipede`, `catipede_nest_catipede_long`
- [x] `tut_05_lasereye` - Laser Eye - AI `catipede_nest_laser_eye`
- [x] `tut_05_navi` - Noble Crawler - AI `catipede_nest_navi`
- [x] `tut_05_navileader` - Noble Crawler - AI `catipede_nest_noble`, `orig_190510_tut_05_navileader`
- [x] `tut_05_trainA01` - Hunter Crawler - AI `catipede_nest_crawler_head` - **leads formation** `catipede_nest_crawler`

**Unarmed units** (2)

- [ ] `tut_05_navileaderDEATH` - Noble Crawler
- [x] `tut_05_trainA02` - Hunter Crawler - AI `catipede_nest_crawler_car` - **part of formation** `catipede_nest_crawler`

## Dungeon: Training Grounds (tutorial)

`tutorial` - 45 units, 1 of 7 armed units and bosses have an AI.

**Armed units** (7)

- [ ] `tutorial_heatventA`
- [ ] `tutorial_heatventB`
- [ ] `tutorial_laserwall`
- [ ] `tutorialattacker` - Training Drone
- [x] `tutorialattacker4` - Large Training Drone - AI `tutorial_boss`
- [ ] `tutorialattacker4minion`
- [ ] `tutorialcannon` - Training Turret

**Walls and scenery** (7)

- [ ] `tutgate`
- [ ] `tutorialbackwall`
- [ ] `tutorialwall`
- [ ] `tutorialwall0`
- [ ] `tutorialwallboss`
- [ ] `tutorialwallcloud`
- [ ] `tutorialwallcloud_short`

**Unarmed units** (31)

- [ ] `tut_xx_ally` - Messenger Ship
- [ ] `tut_xx_allyspawner`
- [ ] `tutorial_heatventmaster`
- [ ] `tutorial_heatventmasterjr`
- [ ] `tutorial_laserwallmaster`
- [ ] `tutorial_laserwallmasterjr`
- [ ] `tutorialally` - Drill Sergeant Davis
- [ ] `tutorialally2` - Drill Sergeant Davis
- [ ] `tutorialattacker2`
- [ ] `tutorialattacker2_walker`
- [ ] `tutorialattacker2minion`
- [ ] `tutorialattacker2minion_walker`
- [ ] `tutorialattacker2spawner`
- [ ] `tutorialattacker2spawner_walker`
- [ ] `tutorialattacker4DEATH` - Large Training Drone
- [ ] `tutorialbackwallmaster`
- [ ] `tutorialbackwallspawner`
- [ ] `tutorialdungeontreasure` - Treasure
- [ ] `tutorialdungeontreasure2` - Treasure
- [ ] `tutorialmarker`
- [ ] `tutorialmarker2`
- [ ] `tutorialmarker2_1`
- [ ] `tutorialmarker2_2`
- [ ] `tutorialmarker2_3`
- [ ] `tutorialportalmaker`
- [ ] `tutorialportalmarkermaker`
- [ ] `tutorialwalkerally` - Drill Sergeant Davis
- [ ] `tutorialwalkerally2` - Drill Sergeant Davis
- [ ] `tutorialwalkerdungeontreasure` - Treasure
- [ ] `tutorialwalkerdungeontreasure2` - Treasure
- [ ] `tutrefugee`

## Leftover: Player turrets and mines

units in no dungeon and no biome; Settings > Units - 41 units, 0 of 28 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (28)</summary>

- [ ] `allyanchorminion`
- [ ] `allymine10_explode`
- [ ] `allymine1_explode`
- [ ] `allymine2_explode`
- [ ] `allymine3_explode`
- [ ] `allymine4_explode`
- [ ] `allymine5_explode`
- [ ] `allymine6_explode`
- [ ] `allymine7_explode`
- [ ] `allymine8_explode`
- [ ] `allymine9_explode`
- [ ] `allymine_explode`
- [ ] `allymine_spec_explode`
- [ ] `allyturret` - Training Turret
- [ ] `allyturret1` - Basic Turret
- [ ] `allyturret10` - Last Turret
- [ ] `allyturret2` - Marine Turret
- [ ] `allyturret3` - Assault Turret
- [ ] `allyturret4` - Eiffel Turret
- [ ] `allyturret5` - Bastille Turret
- [ ] `allyturret6` - Blasted Turret
- [ ] `allyturret7` - Ruined Turret
- [ ] `allyturret8` - Haunted Pillbox
- [ ] `allyturret9` - Sunken Turret
- [ ] `allyturret_beauty`
- [ ] `allyturret_charmer`
- [ ] `allyturret_special1`
- [ ] `allyturret_special2`

</details>

<details><summary><b>Unarmed units</b> (13)</summary>

- [ ] `allyanchor`
- [ ] `allymine` - Aerial Mine
- [ ] `allymine1` - Aerial Mine
- [ ] `allymine10` - Aerial Mine
- [ ] `allymine2` - Aerial Mine
- [ ] `allymine3` - Aerial Mine
- [ ] `allymine4` - Aerial Mine
- [ ] `allymine5` - Aerial Mine
- [ ] `allymine6` - Aerial Mine
- [ ] `allymine7` - Aerial Mine
- [ ] `allymine8` - Aerial Mine
- [ ] `allymine9` - Aerial Mine
- [ ] `allymine_spec`

</details>

## Leftover: Event bosses

units in no dungeon and no biome; Settings > Units - 68 units, 28 of 49 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (49)</summary>

- [x] `kaijubigbubble` - Hydrosphere - AI `kaijubigbubble_ai`
- [x] `kaijubigbubble2` - Shielded Sphere - AI `kaijubigbubble2_ai`
- [x] `kaijubigbubble2bubble` - Mini Hydrosphere - AI `kaijubigbubble2bubble_ai`
- [x] `kaijubigbubble2missile` - Smart Missile - AI `kaijubigbubble2missile_ai`
- [x] `kaijubigbubblebomb` - Timed Bomb - AI `kaijubigbubblebomb_ai`
- [x] `kaijuboth` - Tidal Cannon - AI `kaijuboth_ai`
- [ ] `kaijububble` - Kai
- [x] `kaijububblemedium` - Kai - AI `kaijububblemedium_corner_ai`, `kaijububblemedium_side_ai`
- [x] `kaijububblesmall` - Kai - AI `kaijububblesmall_ai`
- [x] `kaijugiantlefty` - Tidal Destroyer - AI `kaijugiantlefty_ai`
- [x] `kaijugrenade` - Bubble Bomber - AI `kaijugrenade_ai`
- [x] `kaijugrenadelefty` - Bubble Bomber - AI `kaijugrenadelefty_ai`
- [x] `kaijulefty` - Tidal Cannon - AI `kaijulefty_ai`
- [x] `kaijuminion` - Water Serpent - AI `kaijuminion_ai`
- [x] `kaijuringminion` - Siren - AI `kaijuringminion_ai`
- [ ] `kaijushieldbubble`
- [x] `kaijuspraylefty` - Tidal Cannon - AI `kaijuspraylefty_ai`
- [x] `kaijuspraylefty2` - Tidal Cannon - AI `kaijuspraylefty2_ai`
- [ ] `krakentempsquid` - Kraken Squidling
- [ ] `racebossminion01` - Racer
- [ ] `racebossminion02` - Racer
- [x] `raijinminion` - Holy Serpent - AI `raijinminion_ai`
- [x] `raijinring` - Flame Disc - AI `raijinring_ai`
- [x] `raijinringminion` - Flame Disc - AI `raijinringminion_ai`
- [x] `raijinthunderball` - Jinn Inferno - AI `raijinthunderball_ai`
- [ ] `raijinthunderball2` - Jinn Inferno
- [ ] `spiderbossblink`
- [ ] `spiderbossfence` - White Spider
- [ ] `spiderbossswarmer` - Dreadful Spider
- [ ] `spiderbossswarmer2` - Hateful Spider
- [ ] `spiderbossswarmer3` - Dutiful Spider
- [ ] `spiderbossswarmer4` - Bashful Spider
- [ ] `spiderbossswarmer5` - Fearful Spider
- [ ] `spiderbossswarmer5_2` - Blissful Spider
- [ ] `spiderbossweb1` - White Spider
- [ ] `spiderbossweb2` - White Spider
- [ ] `spiderbossweb3` - White Spider
- [ ] `spiderbossweb4` - White Spider
- [ ] `spiderbossweb5` - White Spider
- [ ] `squidclone`
- [x] `thunderbossgrid` - Defence Grid - AI `thunderbossgrid_ai`
- [x] `thunderbossgridleader` - Defence Grid - AI `thunderbossgridleader_ai`
- [x] `thunderbosslightningwall` - Suppressor - AI `thunderbosslightningwall_ai`
- [x] `thunderbossorb` - Defence Orb - AI `thunderbossorb_ai`
- [x] `thunderbossorb2` - Defence Orb - AI `thunderbossorb_ai`
- [x] `thunderbossorb3` - Defence Orb - AI `thunderbossorb_ai`
- [x] `thunderbossshieldblade` - Defence Grid 2 - AI `thunderbossshieldblade_ai`, `thunderbossshieldblade_middle_ai`, `thunderbossshieldblade_outer_ai`
- [x] `thunderbossthunderball` - Rei Plasma - AI `thunderbossthunderball_ai`
- [ ] `thunderbossthunderball2` - Rei Plasma

</details>

<details><summary><b>Unarmed units</b> (19)</summary>

- [ ] `kaijububblemaster` - Kai
- [ ] `kaijuDEATH` - Kai
- [ ] `kaijuringminionleader` - Siren
- [ ] `krakenDEATH` - Kraken
- [ ] `racebossDEATH` - Chariot Judge
- [ ] `raijinDEATH` - Jinn
- [ ] `raijinringmaster` - Flame Disc
- [ ] `spiderbossDEATH` - White Spider
- [ ] `spiderbossfence2` - White Spider
- [ ] `spiderbossfencemaster` - White Spider
- [ ] `spiderbosswebmaster1` - White Spider
- [ ] `spiderbosswebmaster2` - White Spider
- [ ] `spiderbosswebmaster3` - White Spider
- [x] `thunderbosscloud` - Rei's Storm - AI `thunderbosscloud_ai`, `thunderbosscloud_outer_ai`
- [ ] `thunderbosscloudleader` - Rei's Storm
- [ ] `thunderbossDEATH` - Rei
- [ ] `thunderbossorbmaster` - Defence Orb
- [ ] `thunderbossshieldbladeleader` - Defence Grid 2
- [ ] `treasureshiptreasure`

</details>

## Leftover: Daily quests

units in no dungeon and no biome; Settings > Units - 86 units, 2 of 59 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `DQ_KS_23MID_whalesharkDEATH` - Jumbo Whale Shark

<details><summary><b>Armed units</b> (58)</summary>

- [ ] `DQ_CS_11LOW_deer` - Mecha-Moose
- [ ] `DQ_CS_12LOW_ninjaA` - Bomb Cat
- [ ] `DQ_CS_12LOW_ninjaAgrenade` - Bomb Cat
- [ ] `DQ_CS_13LOW_willowisp` - Poison Sprayer
- [ ] `DQ_CS_13LOW_willowispleader` - Poison Sweeper
- [ ] `DQ_CS_21MID_minelayergrenade` - Toxic Dog Waste
- [ ] `DQ_CS_22MID_wraith` - Soul Collector
- [ ] `DQ_CS_23MID_crawler` - Mini Crab
- [ ] `DQ_CS_23MID_crawlershell` - Mini Crab Security
- [ ] `DQ_CS_31HGH_angel2` - Mecha-Angel Squadron
- [ ] `DQ_CS_32HGH_sweeper` - Eradicator
- [ ] `DQ_CS_32HGH_sweeperminion` - Eradicator Minor
- [ ] `DQ_CS_33HGH_teslafortress` - Fortress of Ra
- [ ] `DQ_CS_33HGH_teslatower` - Mini Tower of Ra
- [ ] `DQ_CS_33HGH_teslatowerlaser` - Mini Tower of Ra
- [ ] `DQ_CS_41MTN_vampire` - Elite Guard
- [ ] `DQ_CS_51HMT_hammerplanet2` - Riot Ender
- [ ] `DQ_KS_11LOW_squirrel` - Mecha-Squirrel
- [ ] `DQ_KS_11LOW_squirrelleader` - Squirrel Boss
- [ ] `DQ_KS_12LOW_gridboss` - Guard Turret Mk. II
- [ ] `DQ_KS_12LOW_gridbosssaucer` - Guard Turret Mk. II.2
- [ ] `DQ_KS_13LOW_navi` - Defense Bug
- [ ] `DQ_KS_13LOW_navileader` - Poison Lord
- [ ] `DQ_KS_13LOW_navileaderexploder`
- [ ] `DQ_KS_21MID_dogturretactive` - Fixed Turret
- [ ] `DQ_KS_21MID_dogturretrepairdrone` - Cat Drone
- [ ] `DQ_KS_21MID_dogturretrepairdroneattack` - Cat Drone
- [ ] `DQ_KS_22MID_trainB01` - War Horse
- [ ] `DQ_KS_22MID_trainB02` - War Horse
- [ ] `DQ_KS_22MID_trainB03` - War Horse
- [ ] `DQ_KS_23MID_remora` - Remora Newborn
- [ ] `DQ_KS_23MID_remora2` - Remora Newborn V2
- [ ] `DQ_KS_23MID_whaleshark` - Jumbo Whale Shark
- [ ] `DQ_KS_31HGH_flakboss` - Fire Bomber
- [ ] `DQ_KS_31HGH_flakbossexploder` - Fire Bomber Bomb
- [x] `DQ_KS_32HGH_berserker` - Hyena - AI `dq_ks_32hgh_berserker_ai`
- [x] `DQ_KS_33HGH_sniper` - Disciple of Bast - AI `dq_ks_33hgh_sniper_ai`
- [ ] `DQ_KS_33HGH_sniper2` - Enlightened Disciple of Bast
- [ ] `DQ_KS_41MTN_bosstrain01` - Octo Pup
- [ ] `DQ_KS_41MTN_bosstrain01grenade` - Octo Pup
- [ ] `DQ_KS_41MTN_bosstrain02` - Octo Pup
- [ ] `DQ_KS_41MTN_bosstrain03` - Octo Pup
- [ ] `DQ_KS_51HMT_hyperdrive` - Mystic
- [ ] `DQ_KS_51HMT_hyperdriveminion` - Mystic Mirage
- [ ] `DQ_SP_2XMID_gasstation_commandturret` - Water Cannon
- [ ] `DQ_SP_2XMID_gasstation_gastankboom`
- [ ] `DQ_SP_2XMID_gasstation_turret` - Water Cannon
- [ ] `DQ_SP_5XHMT_heist_barracksguard` - Bank Watch
- [ ] `DQ_SP_5XHMT_heist_riotguard` - Bank Guard
- [ ] `DQ_SP_5XHMT_heist_riotguardshield` - Bank Guard Shield
- [ ] `DQ_SP_5XHMT_heist_turret` - Bank Turret
- [ ] `DQ_SP_5XHMT_mine_avalancheworm` - Avalanche Worm
- [ ] `DQ_SP_5XHMT_mine_snakemancer` - Snakemancer
- [ ] `DQ_SP_5XHMT_mine_snakemancersnake01` - Spark Snake
- [ ] `DQ_SP_5XHMT_mine_snakemancersnake02` - Spark Snake
- [ ] `DQ_SP_5XHMT_mine_snakemancersnake03` - Spark Snake
- [ ] `DQ_SP_5XHMT_mine_thumper` - Thumper
- [ ] `DQ_SP_5XHMT_mine_thumpernavi` - Thumperling

</details>

<details><summary><b>Walls and scenery</b> (5)</summary>

- [ ] `DQ_SP_2XMID_gasstation_wallgate`
- [ ] `DQ_SP_5XHMT_heist_hackdoorchain_wallgate` - Locked Door
- [ ] `DQ_SP_5XHMT_mine_avalancheparent_destructiblewall` - Avalanche Worm
- [ ] `DQ_SP_5XHMT_mine_keystone_destructiblewall` - Keystone
- [ ] `DQ_SP_5XHMT_mine_rock_destructiblewall` - Rock

</details>

<details><summary><b>Unarmed units</b> (22)</summary>

- [ ] `DQ_CS_21MID_minelayer` - Greater Pooper
- [ ] `DQ_CS_22MID_loot` - Soul Collector
- [ ] `DQ_CS_22MID_master` - Suspicious Location
- [ ] `DQ_CS_22MID_wraithtrap` - Soul Collector
- [ ] `DQ_CS_31HGH_angel2master` - Mecha-Angel Squadron
- [ ] `DQ_CS_32HGH_sweeperminionmaster` - Eradicator
- [ ] `DQ_KS_21MID_dogturret` - Broken Turret
- [ ] `DQ_KS_21MID_master` - Mission Beacon
- [ ] `DQ_KS_21MID_reward` - Reward
- [ ] `DQ_KS_23MID_whalesharkANGRY` - Jumbo Whale Shark
- [ ] `DQ_KS_23MID_whalesharkANGRY2` - Jumbo Whale Shark
- [ ] `DQ_KS_33HGH_snipermaster` - Disciple of Bast
- [ ] `DQ_SP_2XMID_gasstation_command` - Fuel Station Command
- [ ] `DQ_SP_2XMID_gasstation_commandDEATH` - Fuel Station Command
- [ ] `DQ_SP_2XMID_gasstation_gastank` - Fuel Tank
- [ ] `DQ_SP_5XHMT_heist_barracks` - Bank Barracks
- [ ] `DQ_SP_5XHMT_heist_hackconsole` - Lock Console
- [ ] `DQ_SP_5XHMT_heist_hackdoorchainsignal` - Locked Door
- [x] `DQ_SP_5XHMT_heist_treasure` - Coin Cache - AI `orig_190510_dq_sp_5xhmt_heist_treasure`
- [ ] `DQ_SP_5XHMT_mine_avalanchesignal` - Avalanche Worm
- [ ] `DQ_SP_5XHMT_mine_snakemancersnake01neck` - Spark Snake
- [x] `DQ_SP_5XHMT_mine_treasure` - Buried Treasure - AI `orig_190510_dq_sp_5xhmt_mine_treasure`

</details>

## Leftover: Special missions

units in no dungeon and no biome; Settings > Units - 36 units, 1 of 4 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (4)</summary>

- [ ] `SP_5XHMT_arena2entrance_mazerunner` - Minotaur
- [ ] `SP_5XHMT_arena2entrance_mazerunnerbomb` - Mazer Beam
- [x] `SP_5XHMT_fireentrance_flamebatleader` - Converted Prisoner - AI `orig_190510_sp_5xhmt_fireentrance_flamebatleader`
- [ ] `SP_5XHMT_iceentrance_blizzardcore` - Blizzard Generator

</details>

<details><summary><b>Unarmed units</b> (32)</summary>

- [ ] `SP_5XHMT_arena2entrance_mazerunnerDEATH`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergoeast`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergoeast_switcher`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergonorth`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergonorth_switcher`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergosouth`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergosouth_switcher`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergowest`
- [ ] `SP_5XHMT_arena2entrance_mazerunnergowest_switcher`
- [ ] `SP_5XHMT_arena2entrance_thiefdungeonmaster`
- [ ] `SP_5XHMT_arena2entrance_treasure` - Treasure
- [ ] `SP_5XHMT_arena2entrance_treasurelocked` - Treasure
- [ ] `SP_5XHMT_fireentrance_treasure` - Treasure
- [ ] `SP_5XHMT_fireentrance_treasurelocked` - Treasure
- [ ] `SP_5XHMT_iceentrance_hackdoorchain1`
- [ ] `SP_5XHMT_iceentrance_hackdoorchain2`
- [ ] `SP_5XHMT_iceentrance_hackdoorchain3`
- [ ] `SP_5XHMT_iceentrance_hackdoorchain4`
- [ ] `SP_5XHMT_iceentrance_hackdoorchainsignal1`
- [ ] `SP_5XHMT_iceentrance_hackdoorchainsignal2`
- [ ] `SP_5XHMT_iceentrance_hackdoorchainsignal3`
- [ ] `SP_5XHMT_iceentrance_hackdoorchainsignal4`
- [ ] `SP_5XHMT_iceentrance_treasure` - Treasure
- [x] `SP_5XHMT_iceentrance_treasurelocked` - Treasure - AI `orig_190510_sp_5xhmt_iceentrance_treasurelocked`
- [ ] `SP_5XHMT_thiefentrance_key` - Vault Key
- [ ] `SP_5XHMT_thiefentrance_keyspawner1`
- [ ] `SP_5XHMT_thiefentrance_keyspawner2`
- [ ] `SP_5XHMT_thiefentrance_keyspawner3`
- [ ] `SP_5XHMT_thiefentrance_keyspawner4`
- [ ] `SP_5XHMT_thiefentrance_lock` - Vault Lock
- [ ] `SP_5XHMT_thiefentrance_treasure` - Treasure
- [ ] `SP_5XHMT_thiefentrance_treasurelocked` - Treasure

</details>

## Leftover: Sky bosses

units in no dungeon and no biome; Settings > Units - 44 units, 0 of 12 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (12)</summary>

- [ ] `sky_boss1` - Gunrunner
- [ ] `sky_boss1_turret` - Stasis Coil
- [ ] `sky_boss2` - Zoner
- [ ] `sky_boss2_shieldball` - Repulsor
- [ ] `sky_boss3` - Sharpshooter
- [ ] `sky_boss4_exploder` - Thermal Bomb
- [ ] `sky_boss4_exploder2` - Thermal Bomb
- [ ] `sky_boss5` - Tanker
- [ ] `sky_boss6` - Summoner
- [ ] `sky_boss6_spirit` - Summoned
- [ ] `sky_boss7_infiltrator` - Infiltrator
- [ ] `skyboss` - Control Unit

</details>

<details><summary><b>Walls and scenery</b> (1)</summary>

- [ ] `sky_destructiblewall`

</details>

<details><summary><b>Unarmed units</b> (31)</summary>

- [ ] `sky_boss1_hotspot`
- [ ] `sky_boss2_hotspot`
- [ ] `sky_boss3_hotspot`
- [ ] `sky_boss3_hotspot2`
- [ ] `sky_boss3_reticle`
- [ ] `sky_boss4` - Bomber
- [ ] `sky_boss4_hotspot`
- [ ] `sky_boss5_shield`
- [ ] `sky_boss6_spirit_controller`
- [ ] `sky_boss7`
- [ ] `sky_boss7_sunfoxtrap`
- [ ] `sky_boss8` - Fixer
- [ ] `sky_boss_markerremover`
- [ ] `sky_capturepoint01`
- [ ] `sky_capturepoint01_complete`
- [ ] `sky_capturepoint02`
- [ ] `sky_capturepoint02_complete`
- [ ] `sky_capturepoint03`
- [ ] `sky_capturepoint03_complete`
- [ ] `sky_capturepoint04`
- [ ] `sky_capturepoint04_complete`
- [ ] `sky_capturepoint05`
- [ ] `sky_capturepoint05_complete`
- [ ] `sky_capturepoint_child` - Capture Point
- [ ] `sky_capturepoint_next` - Capture Point
- [ ] `sky_spawner_marker`
- [ ] `sky_spawner_master`
- [ ] `sky_spawner_spawnpoint`
- [ ] `skybossDEATH`
- [ ] `skydungeon_steamdropper`
- [ ] `skydungeontreasure`

</details>

## Leftover: Escort missions

units in no dungeon and no biome; Settings > Units - 46 units, 0 of 1 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (1)</summary>

- [ ] `escortlasergate` - Laser Gate

</details>

<details><summary><b>Unarmed units</b> (45)</summary>

- [ ] `escort_01_escortmission` - Goose
- [ ] `escort_01_escortmissionDEATH` - Goose
- [ ] `escort_01_escortmissionOUCH`
- [ ] `escort_01_goal` - Destination
- [ ] `escort_01_master` - Mobile Bird Com Tower
- [ ] `escort_01_missile` - Missile
- [ ] `escort_01_missilespawner` - Missile
- [ ] `escort_01_reward` - Reward
- [ ] `escort_01_startbutton` - Mission Beacon
- [ ] `escort_02_escortmission` - Goose
- [ ] `escort_02_escortmissionDEATH` - Goose
- [ ] `escort_02_escortmissionOUCH`
- [ ] `escort_02_goal` - Destination
- [ ] `escort_02_master` - Mobile Bird Com Tower
- [ ] `escort_02_missile` - Missile
- [ ] `escort_02_missilespawner` - Missile
- [ ] `escort_02_reward` - Reward
- [ ] `escort_02_startbutton` - Mission Beacon
- [ ] `escort_03_escortmission` - Goose
- [ ] `escort_03_escortmissionDEATH` - Goose
- [ ] `escort_03_escortmissionOUCH`
- [ ] `escort_03_goal` - Destination
- [ ] `escort_03_master` - Mobile Bird Com Tower
- [ ] `escort_03_missile` - Missile
- [ ] `escort_03_missilespawner` - Missile
- [ ] `escort_03_reward` - Reward
- [ ] `escort_03_startbutton` - Mission Beacon
- [ ] `escort_milestone1_spawner`
- [ ] `escort_milestone2_spawner`
- [ ] `escort_milestone3_spawner`
- [ ] `escortblank`
- [ ] `escortbombspawner` - Magnet Bomb
- [ ] `escortbossstopper`
- [ ] `escortevilorbmaster` - Buried Guardian
- [ ] `escortfastforward`
- [ ] `escortfleetspawner`
- [ ] `escortfleetspawner2`
- [ ] `escortgoliathmasterleft` - Deep Leviathan
- [ ] `escortgoliathmasterright` - Deep Leviathan
- [ ] `escortgrunt3spawner`
- [ ] `escortspotter1spawner`
- [ ] `escortspotter2spawner`
- [ ] `escorttrainmaster` - Stone Worm
- [ ] `escortturretspawner` - Shock Turret
- [ ] `escortturretstrongspawner`

</details>

## Leftover: Meowza

units in no dungeon and no biome; Settings > Units - 15 units, 0 of 5 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (5)</summary>

- [ ] `meowza2_frost_1_2` - Godleader Meowza
- [ ] `meowza2_frost_2_2` - Godleader Meowza
- [ ] `meowza2_shine` - Godleader Meowza
- [ ] `meowzaC1m2` - Godleader Meowza
- [ ] `meowzanuke1m2` - Godleader Meowza

</details>

<details><summary><b>Unarmed units</b> (10)</summary>

- [ ] `meowza2_animationtest`
- [ ] `meowza2_chaser` - Godleader Meowza
- [ ] `meowza2_frost_2` - Godleader Meowza
- [ ] `meowza2_silence`
- [ ] `meowza2_silence2`
- [ ] `meowza2_steamdropper` - Steam Drop
- [ ] `meowzaDeath3BrothersPortal`
- [ ] `meowzaDeathPortal`
- [ ] `meowzahealthnode2` - Spirit Vessel of Meowza
- [ ] `meowzanukeminion`

</details>

## Leftover: Combat Sim

units in no dungeon and no biome; Settings > Units - 15 units, 0 of 1 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (1)</summary>

- [ ] `sunfoxbig_combatsim`

</details>

<details><summary><b>Unarmed units</b> (14)</summary>

- [ ] `blizzardcore_combatsim`
- [ ] `blizzardcore_combatsim_spawner`
- [ ] `combatsim_floor_art`
- [ ] `combatsim_floor_art_spawner`
- [ ] `combatsim_master` - Combat Simulator
- [ ] `combatsim_master_startbutton` - Start Beacon
- [ ] `combatsim_spawner_boss`
- [ ] `combatsim_spawner_harasser`
- [ ] `combatsim_spawner_heavy`
- [ ] `combatsim_spawner_leader`
- [ ] `combatsim_spawner_miniboss`
- [ ] `combatsim_spawner_minion`
- [ ] `sneezymaster_combatsim`
- [ ] `sunfoxtrap3_combatsim`

</details>

## Leftover: Dungeon extras

units in no dungeon and no biome; Settings > Units - 25 units, 0 of 13 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `orbitroid_minion` - Urchin Spawn

<details><summary><b>Armed units</b> (12)</summary>

- [ ] `arena2ballnchainminion` - Chains
- [ ] `arena2tripodminion` - Corpse Minion
- [ ] `arenaswarminstant`
- [ ] `arenaturret` - Arena Turret
- [ ] `fireeye` - Flame Thrower
- [ ] `orbitroidhopper`
- [ ] `sneezyforce1` - Robo Squadron I
- [ ] `sneezyforce2` - Robo Squadron II
- [ ] `sneezyforce3` - Robo Squadron III
- [ ] `temple_iceball`
- [ ] `templemonk2attack` - Claw Guardian
- [ ] `thiefguard2` - Immortal Guard

</details>

<details><summary><b>Unarmed units</b> (12)</summary>

- [ ] `arenaswarminstantleader` - Drop Ship
- [ ] `snakeegg4` - Egg
- [ ] `snakeeggNW` - Egg
- [ ] `snakeeggSW` - Egg
- [ ] `snaketurretshield`
- [ ] `snaketurretshield2`
- [ ] `sneezyblackbox` - Mysterious Black Box
- [ ] `temple_altar_heal`
- [ ] `thiefidol1_key`
- [ ] `thiefidol2_key`
- [ ] `thiefidol3_key`
- [ ] `thiefkey_old`

</details>

## Leftover: Wrecks

units in no dungeon and no biome; Settings > Units - 15 units, 0 of 1 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `orbitroidDEATH`

<details><summary><b>Unarmed units</b> (14)</summary>

- [ ] `berserkerDEATH` - Berserker
- [ ] `bosstrain01DEATH` - Doctor Octo
- [ ] `clockbossDEATH` - Time Ghost
- [ ] `crawlerDEATH` - Fisher Crab
- [ ] `gargantuaDEATH` - Gargantua
- [ ] `hypnotistDEATH` - Lobbyist
- [ ] `jesterDEATH` - Jester
- [ ] `notraDEATH` - Doctor Notra
- [ ] `pharaohDEATH` - Doom Scarab
- [ ] `solarissunDEATH` - Ra Generator
- [ ] `sprinklesDEATH` - Noble Politician
- [ ] `tankDEATH` - Big Dog
- [ ] `teslahqDEATH` - Temple of Ra
- [ ] `ufoDEATH` - Ambassador

</details>

## Leftover: Chests and loot

units in no dungeon and no biome; Settings > Units - 56 units, 0 of 2 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (2)</summary>

- [ ] `jesterchest`
- [ ] `sprinkleschest` - Bribes

</details>

<details><summary><b>Unarmed units</b> (54)</summary>

- [ ] `bossarenatreasure1` - Reward
- [ ] `bossarenatreasure10` - Reward
- [ ] `bossarenatreasure2` - Reward
- [ ] `bossarenatreasure3` - Reward
- [ ] `bossarenatreasure4` - Reward
- [ ] `bossarenatreasure5` - Reward
- [ ] `bossarenatreasure6` - Reward
- [ ] `bossarenatreasure7` - Reward
- [ ] `bossarenatreasure8` - Reward
- [ ] `bossarenatreasure9` - Reward
- [ ] `chest1` - Treasure
- [ ] `chest10` - Treasure
- [ ] `chest10spawner`
- [ ] `chest1item` - Small Treasure Pod
- [ ] `chest1spawner`
- [ ] `chest2` - Treasure
- [ ] `chest2item` - Treasure Pod
- [ ] `chest2spawner`
- [ ] `chest3` - Treasure
- [ ] `chest3spawner`
- [ ] `chest4` - Treasure
- [ ] `chest4spawner`
- [ ] `chest5` - Treasure
- [ ] `chest5spawner`
- [ ] `chest6` - Treasure
- [ ] `chest6spawner`
- [ ] `chest7` - Treasure
- [ ] `chest7spawner`
- [ ] `chest8` - Treasure
- [ ] `chest8spawner`
- [ ] `chest9` - Treasure
- [ ] `chest9spawner`
- [ ] `crawlerchestspawner` - Crab Treasure
- [ ] `groupchest1` - Treasure
- [ ] `groupchest10` - Treasure
- [ ] `groupchest2` - Treasure
- [ ] `groupchest3` - Treasure
- [ ] `groupchest4` - Treasure
- [ ] `groupchest5` - Treasure
- [ ] `groupchest6` - Treasure
- [ ] `groupchest7` - Treasure
- [ ] `groupchest8` - Treasure
- [ ] `groupchest9` - Treasure
- [ ] `pacifistchest1`
- [ ] `pacifistchest10`
- [ ] `pacifistchest2`
- [ ] `pacifistchest3`
- [ ] `pacifistchest4`
- [ ] `pacifistchest5`
- [ ] `pacifistchest6`
- [ ] `pacifistchest7`
- [ ] `pacifistchest8`
- [ ] `pacifistchest9`
- [ ] `pacifistchesthealth`

</details>

## Leftover: Walls and gates

units in no dungeon and no biome; Settings > Units - 15 units, 0 of 6 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (6)</summary>

- [ ] `arenacubesmalllaserwall`
- [ ] `lasergatediagonal1` - Laser Gate
- [ ] `lasergatediagonal2` - Laser Gate
- [ ] `lasergateNS` - Laser Gate
- [ ] `pacifistgate` - Gate Guardian
- [ ] `wallsnake3` - Containment Barrier

</details>

<details><summary><b>Walls and scenery</b> (8)</summary>

- [ ] `arena2_destructiblewall2`
- [ ] `bigspiraldestroyablewall`
- [ ] `bigspiralindestructiblewall`
- [ ] `fairygate`
- [ ] `wallgate`
- [ ] `wallgate2`
- [ ] `wallgate_roomclear`
- [ ] `wallgate_roomclear_visible`

</details>

<details><summary><b>Unarmed units</b> (1)</summary>

- [ ] `wallsnakeleader2_noxp` - Venom Barrier

</details>

## Leftover: Belts and carts

units in no dungeon and no biome; Settings > Units - 98 units, 0 of 38 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (38)</summary>

- [ ] `bulletbeltchunky_all`
- [ ] `bulletbeltchunkyE2` - Bullet Belt
- [ ] `bulletbeltchunkyE2_T10`
- [ ] `bulletbeltchunkyE_T10`
- [ ] `bulletbeltchunkyN2` - Bullet Belt
- [ ] `bulletbeltchunkyN2_T10`
- [ ] `bulletbeltchunkyN_T10`
- [ ] `bulletbeltchunkyS2` - Bullet Belt
- [ ] `bulletbeltchunkyS2_T10`
- [ ] `bulletbeltchunkyS_T10`
- [ ] `bulletbeltchunkyW` - Bullet Belt
- [ ] `bulletbeltchunkyW2_T10`
- [ ] `bulletbeltchunkyW_T10`
- [ ] `bulletbeltE`
- [ ] `bulletbeltN`
- [ ] `bulletbeltS`
- [ ] `bulletbeltW`
- [ ] `conveyorbelt_egg2`
- [ ] `electricbeltA`
- [ ] `electricbeltA_start_4`
- [ ] `electricbeltA_start_8`
- [ ] `electricbeltA_T10`
- [ ] `electricbeltA_T10_start_4`
- [ ] `electricbeltB`
- [ ] `electricbeltB_start_4`
- [ ] `electricbeltB_start_8`
- [ ] `electricbeltB_T10`
- [ ] `electricbeltB_T10_start_6`
- [ ] `magnetbeltA` - Poison Belt
- [ ] `magnetbeltA_alt` - Poison Belt
- [ ] `magnetbeltB` - Poison Belt
- [ ] `magnetbeltB_alt` - Poison Belt
- [ ] `magnetbeltP_alt_E` - Poison Belt
- [ ] `magnetbeltP_alt_N` - Poison Belt
- [ ] `magnetbeltP_alt_S` - Poison Belt
- [ ] `magnetbeltP_alt_W` - Poison Belt
- [ ] `magnetbeltP_E` - Poison Belt
- [ ] `magnetbeltP_W` - Poison Belt

</details>

<details><summary><b>Unarmed units</b> (60)</summary>

- [ ] `cartspawnerE` - cartspawner
- [ ] `cartspawnerW` - cartspawner
- [ ] `cartwheelmastershort` - cartwheelmaster
- [ ] `cartwheelmastershortspawner` - cartwheelmaster
- [ ] `conveyorbelt_straight_E_12` - Conveyor Belt
- [ ] `conveyorbelt_straight_E_4` - Conveyor Belt
- [ ] `conveyorbelt_straight_E_8` - Conveyor Belt
- [ ] `conveyorbelt_straight_N_4` - Conveyor Belt
- [ ] `conveyorbelt_straight_N_8` - Conveyor Belt
- [ ] `conveyorbelt_straight_S_12` - Conveyor Belt
- [ ] `conveyorbelt_straight_S_4` - Conveyor Belt
- [ ] `conveyorbelt_straight_S_8` - Conveyor Belt
- [ ] `conveyorbelt_straight_W_12` - Conveyor Belt
- [ ] `conveyorbelt_straight_W_4` - Conveyor Belt
- [ ] `conveyorbelt_straight_W_8` - Conveyor Belt
- [ ] `conveyorbeltA` - Conveyor Belt
- [ ] `conveyorbeltA_end` - Conveyor Belt
- [ ] `conveyorbeltA_intersection_E` - Conveyor Belt
- [ ] `conveyorbeltA_intersection_N` - Conveyor Belt
- [ ] `conveyorbeltA_intersection_S` - Conveyor Belt
- [ ] `conveyorbeltA_intersection_W` - Conveyor Belt
- [ ] `conveyorbeltA_start` - Conveyor Belt
- [ ] `conveyorbeltA_start_alwaysegg` - Conveyor Belt
- [ ] `conveyorbeltA_start_alwaysturret` - Conveyor Belt
- [ ] `conveyorbeltB` - Conveyor Belt
- [ ] `conveyorbeltB_end` - Conveyor Belt
- [ ] `conveyorbeltB_intersection_E` - Conveyor Belt
- [ ] `conveyorbeltB_intersection_N` - Conveyor Belt
- [ ] `conveyorbeltB_intersection_S` - Conveyor Belt
- [ ] `conveyorbeltB_intersection_W` - Conveyor Belt
- [ ] `conveyorbeltB_start` - Conveyor Belt
- [ ] `conveyorbeltB_start_alwaysegg` - Conveyor Belt
- [ ] `conveyorbeltB_start_alwaysturret` - Conveyor Belt
- [ ] `conveyorbeltP_E` - Conveyor Belt
- [ ] `conveyorbeltP_end_E` - Conveyor Belt
- [ ] `conveyorbeltP_end_N` - Conveyor Belt
- [ ] `conveyorbeltP_end_S` - Conveyor Belt
- [ ] `conveyorbeltP_end_W` - Conveyor Belt
- [ ] `conveyorbeltP_N` - Conveyor Belt
- [ ] `conveyorbeltP_S` - Conveyor Belt
- [ ] `conveyorbeltP_start` - Conveyor Belt
- [ ] `conveyorbeltP_W` - Conveyor Belt
- [ ] `conveyorbeltZ_E` - Conveyor Belt
- [ ] `conveyorbeltZ_empty_E` - Conveyor Belt
- [ ] `conveyorbeltZ_empty_N` - Conveyor Belt
- [ ] `conveyorbeltZ_empty_S` - Conveyor Belt
- [ ] `conveyorbeltZ_empty_W` - Conveyor Belt
- [ ] `conveyorbeltZ_intersection_SW` - Conveyor Belt
- [ ] `conveyorbeltZ_S` - Conveyor Belt
- [ ] `conveyorbeltZ_W` - Conveyor Belt
- [ ] `electricbeltA_end`
- [ ] `electricbeltA_T10_end`
- [ ] `electricbeltB_end`
- [ ] `electricbeltB_T10_end`
- [ ] `magnetbeltA_end` - Poison Belt
- [ ] `magnetbeltA_start` - Poison Belt
- [ ] `magnetbeltB_end` - Poison Belt
- [ ] `magnetbeltB_start` - Poison Belt
- [ ] `magnetbeltP_end` - Poison Belt
- [ ] `magnetbeltP_start` - Poison Belt

</details>

## Leftover: Traps, mines and lasers

units in no dungeon and no biome; Settings > Units - 53 units, 2 of 24 armed units and bosses have an AI.

**Bosses** (1)

- [ ] `orbitroid_lasergrid`

<details><summary><b>Armed units</b> (23)</summary>

- [ ] `beartrap2` - Dark Sphinx
- [ ] `berserkermine` - Berserker Mine
- [ ] `jestermissilelaser`
- [ ] `laserpointer_N`
- [ ] `laserpointer_S`
- [ ] `laserspinner_CCW_E`
- [ ] `laserspinner_CCW_S`
- [ ] `laserspinner_CCW_W`
- [ ] `laserspinner_CW_E`
- [ ] `laserspinner_CW_S`
- [ ] `laserspinner_CW_W`
- [x] `minelayergrenade` - Waste Bomb - AI `minelayergrenade_ai`
- [ ] `robomineshieldgrenade`
- [x] `robotowerlaser` - AI `robotowerlaser_ai`
- [ ] `sentinellaser` - Sentinel
- [ ] `tankmine` - Dogmine
- [ ] `teslaclonelaser` - Shock Doc
- [ ] `teslaeyelaser`
- [ ] `teslaeyelaser2`
- [ ] `teslaeyelaser3`
- [ ] `teslahqlaser` - Temple of Ra
- [ ] `teslahqlaser2` - Temple of Ra
- [ ] `teslatowerlaser` - Tower of Ra

</details>

<details><summary><b>Unarmed units</b> (29)</summary>

- [ ] `ambushenemyspawner_sunfoxtrap1_4`
- [ ] `ambushenemyspawner_sunfoxtrap5_8`
- [ ] `lasergridspawner` - Laser Grid
- [ ] `lasergridspawner2`
- [ ] `sunfoxtrap2` - Winter Guard
- [ ] `sunfoxtrap3` - Winter Guard
- [ ] `sunfoxtrap4` - Winter Guard
- [ ] `sunfoxtrap5` - Winter Guard
- [ ] `sunfoxtrap6` - Winter Guard
- [ ] `sunfoxtrap7` - Winter Guard
- [ ] `sunfoxtrap8`
- [ ] `thunderboltmine` - Attack Orb
- [ ] `trapbutton`
- [ ] `trapbuttonchild`
- [ ] `trapmaster` - trap mechanism
- [ ] `trapmaster_2count` - trap mechanism
- [ ] `trapmaster_2count_fast` - trap mechanism
- [ ] `trapmaster_2count_randomspeed` - trap mechanism
- [ ] `trapmaster_2count_slow` - trap mechanism
- [ ] `trapmaster_3count` - trap mechanism
- [ ] `trapmaster_3count_fast` - trap mechanism
- [ ] `trapmaster_3count_randomspeed` - trap mechanism
- [ ] `trapmaster_3count_slow` - trap mechanism
- [ ] `trapmaster_fast_ABC_CBA` - trap mechanism
- [ ] `trapmaster_randomspeed` - trap mechanism
- [ ] `trapmaster_slow` - trap mechanism
- [ ] `trapmineorbiter`
- [ ] `trapmineorbitermaster`
- [ ] `trapmineorbitermaster2`

</details>

## Leftover: Shots and bombs

units in no dungeon and no biome; Settings > Units - 26 units, 3 of 25 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (25)</summary>

- [ ] `arena2warpergrenade` - Smoke Ninja
- [ ] `arenacloudleaderbolt`
- [ ] `barragermissile` - Riot Guard
- [ ] `battlemechshieldbomb2` - Bomb
- [ ] `birdcatchermissile`
- [ ] `blizzardicicles`
- [ ] `blizzardicicles2`
- [ ] `blizzardiciclesmaster_noxp` - Ice Node
- [ ] `bombfuse`
- [ ] `bosstrain01grenade`
- [ ] `cloudleaderbigbolt`
- [ ] `cloudleaderbolt`
- [ ] `destroyerbomb` - Retaliator
- [ ] `destroyermissile` - Retaliator
- [ ] `homingbombboom` - Stored Bomb
- [ ] `icebossicicles` - The Frozen Horror
- [ ] `icebossicicles2` - The Frozen Horror
- [ ] `jestermissile2`
- [x] `ninjaAgrenade` - Bomb Kitten Grenade - AI `ninjaagrenade_ai`
- [ ] `ninjagrenade` - Secret Police
- [ ] `ninjaleadergrenade`
- [ ] `raildocbolt`
- [ ] `tankmissile` - Dog Missile
- [x] `thunderbolt` - Rei's Lightning - AI `thunderbolt_ai`, `thunderbolt_zap10_ai`, `thunderbolt_zap15_ai` +2
- [x] `thunderboltmini` - Rei's Lightning - AI `thunderboltmini_ai`

</details>

<details><summary><b>Unarmed units</b> (1)</summary>

- [ ] `jestermissile`

</details>

## Leftover: Spawners and controllers

units in no dungeon and no biome; Settings > Units - 30 units, 0 of 1 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (1)</summary>

- [ ] `orbitroid_minionmaster`

</details>

<details><summary><b>Unarmed units</b> (29)</summary>

- [ ] `ambushenemyspawner_blocker0_3`
- [ ] `ambushenemyspawner_mage`
- [ ] `ambushenemyspawner_nova1`
- [ ] `ambushenemyspawner_spaceturret`
- [ ] `ambushenemyspawner_sunfoxleaderchill`
- [ ] `arenacubeminispawner`
- [ ] `arenacubenodemaster`
- [ ] `highmountaingrunt_controller` - City Guard
- [ ] `lavapillarmaster`
- [ ] `orbitermaster` - Cat Eye
- [ ] `orbitroid_spawner`
- [ ] `raildocA_master`
- [ ] `raildocB_master`
- [ ] `raildocC_master`
- [ ] `shieldswarmspawner`
- [ ] `solarisplanetmaster`
- [ ] `spaceturretspawner`
- [ ] `spiralmaster` - Orderly
- [ ] `spirit_controller`
- [ ] `spiritleader_controller`
- [ ] `spiritleader_controller2`
- [ ] `sweeperminionmaster`
- [ ] `thiefdungeonevent1spawner` - Event1spawner
- [ ] `thieftrooperleaderspawner` - Guard Dropship
- [ ] `thiefwatcherspawnerE` - Thief Zapper
- [ ] `thiefwatcherspawnerS` - Thief Zapper
- [ ] `thiefwatcherspawnerW` - Thief Zapper
- [ ] `thunderbeammaster` - Transimitter
- [ ] `triguardmaster`

</details>

## Leftover: Markers and beacons

units in no dungeon and no biome; Settings > Units - 21 units, 0 of 0 armed units and bosses have an AI.

<details><summary><b>Unarmed units</b> (21)</summary>

- [ ] `compass`
- [ ] `compass_turn_CCW`
- [ ] `compass_turn_CCW_slow`
- [ ] `compass_turn_CW`
- [ ] `compass_turn_CW_slow`
- [ ] `compassN`
- [ ] `compassW`
- [ ] `missionbeacon` - Mission Beacon
- [ ] `rebelcitybeacon` - Mission Beacon
- [ ] `tavernbeacon` - Mission Beacon
- [ ] `thief_marker_1`
- [ ] `thief_marker_10`
- [ ] `thief_marker_2`
- [ ] `thief_marker_3`
- [ ] `thief_marker_4`
- [ ] `thief_marker_5`
- [ ] `thief_marker_6`
- [ ] `thief_marker_7`
- [ ] `thief_marker_8`
- [ ] `thief_marker_9`
- [ ] `weapontestrangemarker`

</details>

## Leftover: Tests

units in no dungeon and no biome; Settings > Units - 12 units, 0 of 1 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (1)</summary>

- [ ] `roftest`

</details>

<details><summary><b>Unarmed units</b> (11)</summary>

- [ ] `fivestarleadertest`
- [ ] `fivestartest`
- [ ] `test_buffcheck`
- [ ] `test_buffer`
- [ ] `test_simprogresser`
- [ ] `testChooseEvent`
- [ ] `testDescendants`
- [ ] `testDescendants_Egg`
- [ ] `testDescendants_Hen`
- [ ] `testVariable`
- [ ] `weapontestmaster`

</details>

## Leftover: Other enemies

units in no dungeon and no biome; Settings > Units - 112 units, 5 of 112 armed units and bosses have an AI.

<details><summary><b>Armed units</b> (112)</summary>

- [ ] `avatarbattlemech2` - Mammoth-2
- [ ] `avatarbattlemech4` - Mammoth-2
- [ ] `avatarnova2` - Omega
- [ ] `avatarnova3` - Omega
- [ ] `avatarnova4` - Omega
- [ ] `avatarnova5` - Omega
- [ ] `avatarnova6` - Omega
- [ ] `berserkerclaw` - Berserker
- [ ] `berserkerclawlong` - Berserker
- [ ] `berserkerclawshort` - Berserker
- [ ] `bigspiral`
- [ ] `blizzard2` - Blizzard
- [ ] `blocker2` - Sentinel-2B
- [ ] `convoybase` - Convoy Colony
- [ ] `convoybasebroken` - Convoy Colony
- [ ] `convoydrone` - Convoy Colonizer
- [ ] `convoyleader` - Convoy
- [ ] `convoypod` - Convoy
- [ ] `convoytri` - Convoy Colony
- [ ] `dragonbabyfireball` - Guard Beast
- [ ] `dragonmamafireball` - Guard Lion
- [ ] `dragonsnake02_2` - Poison God Engine
- [x] `dragonsnake03` - Poison God - AI `orig_190510_dragonsnake03`
- [ ] `dragonsnake03_inv`
- [ ] `dragonsnake03_inv_big` - Poison God
- [ ] `dragonsnakeminion03` - Snake Servant
- [ ] `drifter`
- [ ] `electricfenceA`
- [ ] `electricfenceA_NW`
- [ ] `electricfenceB`
- [ ] `electricfenceB_NW`
- [ ] `electricfenceC`
- [ ] `electricfenceC_NW`
- [ ] `electricfenceD`
- [ ] `electricfenceD_NW`
- [ ] `evo3fireball` - Monstrous Orphan
- [ ] `explodertemplate`
- [x] `flakblimp2exploder` - Brother Bomber - AI `flakblimp2exploder_ai`
- [x] `flakbossexploder` - Robo Bomber - AI `flakbossexploder_ai`
- [ ] `ghostshipghost1` - Ghost
- [ ] `hammerplanet2_hammer` - Crowd Control II
- [ ] `hammerplanet_hammer` - Crowd Control
- [ ] `healattacker` - Water Base
- [ ] `healbase` - Water Base
- [ ] `healdrone` - Water Base
- [ ] `healleader` - Water Base
- [ ] `heatventAC`
- [ ] `heatventalways`
- [ ] `heatventBD`
- [ ] `hypnotistClone` - Lobbyist
- [ ] `hypnotistClone2` - Lobbyist
- [ ] `icebosssnake` - Fresh Frost Serpent Hatchling
- [ ] `icebosssnowflakespike` - The Frozen Horror
- [ ] `icebosssnowflakespike2` - The Frozen Horror
- [ ] `icebosssnowflakespike2short` - The Frozen Horror
- [ ] `icecrystalC`
- [ ] `icecrystalD`
- [ ] `ikaruga` - Ikaruga
- [ ] `ikarugaMinion` - Ikaruga Minion
- [ ] `lion_3Bclone` - Royal Guard Lion
- [ ] `lioncub_3Bclone` - Royal Guard Lion Cub
- [ ] `lioncubfireball`
- [ ] `lioncubfireball_3Bclone` - Royal Guard Lion
- [ ] `lionfireball`
- [ ] `lionfireball_3Bclone` - Royal Guard Lion Cub
- [ ] `marksman_magicbullet`
- [ ] `molehead`
- [ ] `molering`
- [ ] `octotriguard`
- [ ] `orbitersolo`
- [ ] `pacifist` - Gate Guardian
- [ ] `pacifisthunter` - Gate Guard
- [ ] `pacifistleader` - Gate Guardian
- [ ] `pacifistsnakebody` - Gate Snake
- [ ] `pacifistsnakeleader` - Gate Snake
- [ ] `poisonventB`
- [ ] `poisonventD`
- [ ] `racehunter` - Race Meddler
- [ ] `racehunter2` - Race Meddler
- [ ] `racetrack` - Slave Chariot
- [ ] `racetracktail` - Slave Chariot
- [ ] `raildocB` - Blood Nurse
- [ ] `raildocBmini` - Nurse
- [ ] `raildocC` - Blood Nurse
- [ ] `raildocCmini` - Nurse
- [ ] `ring`
- [ ] `ringtailleader`
- [ ] `shieldswarm`
- [ ] `summoner3` - Breeder Class III
- [ ] `summonercentipede02` - The Conjoined
- [ ] `summonercentipede03` - The Conjoined
- [x] `tailtrain01` - Shield Convoy - AI `world_formation_turret`
- [ ] `teslatower` - Tower of Ra
- [ ] `teslatowercannon` - Minion of Ra
- [ ] `teslatowercannon_hq` - Minion of Ra
- [ ] `teslatowercannon_noparent` - Minion of Ra
- [ ] `thunderbeam` - Transimitter
- [x] `thunderminion` - Rei - AI `thunderminion_ai`
- [ ] `thunderminion2` - Rei
- [ ] `turretleader` - Altar of Death
- [ ] `wasp` - Wasp
- [ ] `waspbaby` - Baby Wasp
- [ ] `waterzoneA`
- [ ] `waterzoneB`
- [ ] `waterzoneC`
- [ ] `waterzoneD`
- [ ] `wavemaker` - Grater
- [ ] `wavemaker4_T10_inv`
- [ ] `wavemakerN_inv` - Greater Grater
- [ ] `wavemakerN_T10_inv`
- [ ] `wavemakerW_inv` - Greater Grater
- [ ] `wavemakerW_T10_inv`

</details>

## Leftover: Other units

units in no dungeon and no biome; Settings > Units - 72 units, 0 of 0 armed units and bosses have an AI.

<details><summary><b>Unarmed units</b> (72)</summary>

- [ ] `bonesnake01neck` - Robot Snake
- [ ] `bossdefeatmusicplayer`
- [ ] `chainreaction`
- [ ] `chainreaction2`
- [ ] `fairy`
- [ ] `fairyfountain`
- [ ] `fivestartestrotate`
- [ ] `forcecapture`
- [ ] `icebosssnakeegg` - Fresh Frost Serpent Hatchling
- [ ] `killfamtestchild`
- [ ] `killfamtestparent`
- [ ] `lavapillarmaster2`
- [ ] `lavapillarmaster_30seconddelay`
- [ ] `meatshield` - Meatshield
- [ ] `meatshieldbig` - Big Meatshield
- [ ] `mole`
- [ ] `moleringparent`
- [ ] `octotriguardleader` - Gazer
- [ ] `orbitermaster2` - Cat Eye
- [ ] `pacifist_healthdropper`
- [ ] `pharaohsignal1`
- [ ] `pharaohsignal2`
- [ ] `pharaohsignal3`
- [ ] `pharaohsignal4`
- [ ] `prisonescapeeleader`
- [x] `pufferfishpre` - Pufferfish - AI `puffer_small`
- [ ] `racetracksignal` - Slave Chariot
- [ ] `raildoc_patient_help`
- [ ] `raildocA_node_1`
- [ ] `raildocA_node_10`
- [ ] `raildocA_node_2`
- [ ] `raildocA_node_3`
- [ ] `raildocA_node_4`
- [ ] `raildocA_node_5`
- [ ] `raildocA_node_6`
- [ ] `raildocA_node_7`
- [ ] `raildocA_node_8`
- [ ] `raildocA_node_9`
- [ ] `raildocB_node_1`
- [ ] `raildocB_node_10`
- [ ] `raildocB_node_2`
- [ ] `raildocB_node_3`
- [ ] `raildocB_node_4`
- [ ] `raildocB_node_5`
- [ ] `raildocB_node_6`
- [ ] `raildocB_node_7`
- [ ] `raildocB_node_8`
- [ ] `raildocB_node_9`
- [ ] `raildocC_node_1`
- [ ] `raildocC_node_10`
- [ ] `raildocC_node_2`
- [ ] `raildocC_node_3`
- [ ] `raildocC_node_4`
- [ ] `raildocC_node_5`
- [ ] `raildocC_node_6`
- [ ] `raildocC_node_7`
- [ ] `raildocC_node_8`
- [ ] `raildocC_node_9`
- [ ] `ringtail`
- [ ] `riotguardleader2`
- [ ] `solarisplanetmaster2`
- [ ] `solarisringleader` - Ra Generator
- [ ] `solarisringleader2`
- [ ] `spawneffect`
- [ ] `spawneffectminion`
- [ ] `spawneffectminion2`
- [ ] `spiralmasterjr` - Orderly
- [ ] `teslaroachhatcher`
- [ ] `ufosaucermanager` - Ambassador
- [ ] `willowispBUG`
- [ ] `xpgiver`
- [ ] `xpgiver_5`

</details>
