# Original boss scripts and unit loot from old config versions

Last reviewed: 20/12/2026.

Study of 18/12/2026; the scripts were converted on 20/12/2026 (0.19.0); ten of the converted bosses got the resistance ladder of the older
scripts, and eleven more the same ladder as a reconstruction, on 22/12/2026 (0.20.0); eleven small units that are not bosses were converted
on 24/12/2026 (0.20.0, *The eleven small units*). The unit loot is still not used.

## Where it comes from

`https://static.drips.pw/steambirds/config/` (a third-party datamine) keeps 122 versions of `configBinary`, May 2018 to
December 2020. The 116 the maintainer did not have are in `VersoesAntigas\config-history\configBinary\`, and what was taken
out of all 122 is in `VersoesAntigas\config-history\extracted\` (outside git, game data: never commit it):

| Path | Content |
|---|---|
| `ai\<unit>.txt` / `.json` | the unit's state scripts, newest first, readable and raw, with the versions that had them |
| `ai\_namedUnitStates.*` | the shared behaviors (return home, deactivation) |
| `ai\_check_against_final.json` | whether the guns, effects and units a script names exist in build 201219.1413 |
| `loot\unit_loot_newest.json`, `unit_loot_history.json` | `loot` and `lootGlobal` of each unit |

## What exists

- **State scripts** (`additionalStates`): in versions up to 190510.2231. 174 units had scripts or shared behaviors over time.
  The local builds only keep them in 190426.2227.
- **38 bosses of the final game have a phase script.** Of those 38, 36 have the same gun mounts and 34 the same health in 201219
  as in 190510.
- **Unit loot** up to 191109.144 (gone on 191114): 142 units; 96 equal the local 190911, 32 changed after it, 14 are new.
  The server reads unit loot from the running build, and 201219 has none, so none of this is used today.
- **Not in any version:** the bosses' main behavior (movement, aim, most attacks), dungeon rooms, `named_loot_tables`,
  `named_spawn_rules` and the difficulty tables a script names (`"difficultyTable": "standardBoss"`: the `difficulty` section of the
  config is empty in all 122 versions, see *The resistance ladder* below).

## The converted AIs

`Server\ai\brains\original\`, one file per unit, `orig_190510_<unit>`. The script gives the shields, their health marks and
times, the summons with their places, and the gun switches. Each file's `description` says what was borrowed for the rest.

| Unit | From the script | Borrowed (not in any version) |
|---|---|---|
| `sneezy` | shields at 90/70/50/30/10% for 10 s; mines from the shoulder with a player in its arc, wider below half | route flight, guns of the unit type |
| `iceboss` | the same shields; a node master while shielded, shield until it is gone (5 s at least) | turret flight, guns |
| `icebossnodemaster` | six nodes, 3 units around it | it vanishes when its nodes die (below) |
| `sprinkles` | the same shields; removes its summons, a hyperdrive until it is destroyed | flight and attack turns of `sprinkles_ai` |
| `smokeboss` | the same shields for 10 s, red circle, eight shades | turret flight, guns |
| `notra` | the same shields; the starburst gun 1 s into each | flight and other attack turns of `notra_ai` |
| `hypnotist`, `octopus` | the same shields for 10 s | attack turns of `hypnotist_ai`; turret |
| `spiderboss` | shields at 83/33/17% | flight and weapon stages of `spiderboss_ai` |
| `phoenix3`, `phoenix5`, `wavemaster` | a shield at 50% for 15 s | the flight and guns their dungeon used |
| `turbineking` | at 67% three buzzards, at 33% six, shielded 5 s | turret flight, guns |
| `bombboss` | at 50% shielded 15 s with three big bombs | circle flight |
| `tut_05_navileader` | at 50% shielded 15 s with four catipede guards behind it | approach flight, guns |
| `solarisplanet`, `solarisplanet2` | three moons (first planet) and a shield until they die, then 4 s open and 6 s shielded with a spiral gun | flight, other guns |
| `solarismoon` | where the three start | its orbit |
| `solarissun` | 10 s shielded, then 4 s open and 6 s shielded | flight; guns take turns |
| `bansheeleader5`, `bansheeleader5treasureroom` | turns on the spot, five sacrifices 15 units away every 10 s | at most twelve alive; guns |
| `escortevilorb` | shields at 90 to 50% for 15 s with the side lasers on; charge and main gun every 15 s; charge and faster ring at the end of the route | the mission's route flight |
| `dragonsnake03`, `dragonsnake03_big` | sparks under a third of its health | the flight their dungeon used |
| `escortgoliathmissile` | a jet behind it, following its launcher | |

**Which run by default:** the dungeon types of `phoenix3`, `phoenix5` (fire), `wavemaster` (obstacle) and `dragonsnake03_big`
(snake) name theirs, as they ran a generic AI. A boss with an AI made by hand keeps it (`AiLibrary.WorldAiMadeFor` looks in
`world\` first and in `original\` only when `world\` has nothing for the unit).

## Choices made while converting

- **Shields once per mark.** The script latches each mark with a variable; here a `visited` condition does the same.
- **The node master.** The script never removes it, and it sits inside the boss, where bullets stop at the boss: the shield
  would never drop. It vanishes when its six nodes are destroyed. Its own respawner blocks never fire in the script (no
  transition leads to the second state), so the nodes come once per shield.
- **SN-Z's mines** wait until a player is on that side within 15 units, then every 17 s (15 s below half). The script waits 5 s
  after seeing the player and 12 or 10 s more; the 5 s are not expressible and are folded into the period. The dungeon map
  also drops mines of its own.
- **Ra Generator.** The script opens it only after a signal (`shieldtrigger`) that no script sets, probably the server's answer
  to the planets dying: here it opens after its first 10 s.

## The eleven small units (0.20.0)

Eleven more scripts were converted on 24/12/2026, of units that are not bosses and whose scripts are a rule or two. Same form as above: one file
each in `Server\ai\brains\original\`, `orig_190510_<unit>` (an id is lowercase, so `DQ_SP_5XHMT_heist_treasure` is
`orig_190510_dq_sp_5xhmt_heist_treasure`).

| Unit | From the script | Ours (the script is silent) |
|---|---|---|
| `robo` (Robot of Unusual Design, Highlands) | when a pilot is within 15 units, two `robotowerlaser` 0.1 unit ahead of it and behind it, and two more every 6 s while one stays that close | the flight (the built-in chase) and the guns; its towers go when it dies |
| `robotowerlaser` (no script: `brains\world\robotowerlaser_ai.json`) | nothing: no file says what a tower did or how long it lasted | a stationary shooter that looks at the pilot, arms for 1.5 s, fires its laser (the unit's own gun: it reaches 1.5 units) and blows up after 6 s. A reconstruction, in one number (`durationSeconds`) |
| `robomineshield` (Highlands) | waits 1, 2, 3 or 4 s (picked at random); when no `robomineshieldgrenade` is within 5 units it lays one where it is, at most three alive | the flight (the built-in chase); the mine runs `generic_turret`, which fires the mine's own gun (a slow ring of twelve shots, reach 3 units) at a pilot that close |
| `meowzastardog` (Hound of Meowza) | blows up when a `meowzafinallaserminion` is within 4 units or a `meowzanukeminion` within 5 | the flight and the gun; the death is a self-destruct (no XP, no loot). No AI of this server summons a nuke minion |
| `escortdungeontreasure`, `2`, `3`, `DQ_SP_5XHMT_heist_treasure`, `DQ_SP_5XHMT_mine_treasure` | shielded until a pilot is within 5 units, then open for good | nothing: no flight, no guns |
| `escortturretmissile` | a small burst of fire behind it ten times a second (the same `fx_loop` as `escortgoliathmissile`) | the flight and the blast of `dungeon_rescue_escortturretmissile`. The script also says to follow the launcher (`FollowUnitType`), but this unit's game speed is 0 and a missile that stays by its launcher is no missile |
| `SP_5XHMT_fireentrance_flamebatleader` | the game's weak-spot marker blinks on it every 2 s | the flight (the built-in chase) and the guns |
| `SP_5XHMT_iceentrance_treasurelocked` | four locks: lock *n* opens when a mark `SP_5XHMT_iceentrance_hackdoorchainsignal<n>` is within 6 units | what the locks open (the script only sets four variables): the shield drops when all four are open. Nothing sets the marks (the hack doors of the set piece did), so the treasure stays shielded until an AI of yours sets them; the editor warns about it |

**Where they run.** `robo` and `robomineshield` are open-world units of the Highlands that nothing in `brains\world` lists, so they run these
files there by default (an AI made for the unit in `brains\world` takes their place, as for every original file). The others run theirs only where a map or a host names them: since 24/12/2026 the three chests of The Dig do (below), while the missile
of The Dig (`dungeon_rescue_escortturretmissile`) and the map of Meowza's dungeon (Hounds `generic_chase`) still name their own AIs.
Checked in the simulator (the towers laid at 0.1, 6.1, 12.1 and 18.1 s and gone after 6 s; the waits and the limit of
three mines; the 5, 6 and 4 or 5 unit rules; the four locks); not played in the game.

**The chests of The Dig (24/12/2026).** The three chest types of `dungeon_rescue_by_ulisesvolador` name `orig_190510_escortdungeontreasure`, `...2` and
`...3` instead of `generic_idle`; their `opensAfterHitSeconds` (the chest opens 1.5 s after the first shot) stays. A chest looked at the hit before it looked at
a shield, so a shielded chest would still have opened to a shot from any distance: the server now looks at the AI's shield first (`Enemies.Damage.cs`), and a shot at a
shielded chest does nothing. A pilot has to come within 5 units of the chest first; after that it stays open, and the first shot opens it. Every other chest
(the tutorial's, the other dungeons') keeps an AI that never shields, so nothing else changes. Checked in the simulator and by reading the code, not played in the game. *(reviewed 24/12/2026)*

**The jet of the goliath's missile.** The script of `escortgoliathmissile` is the same `fx_loop` as the turret's missile: ten small explosions
0.1 s apart in a loop of one second. Its file played one burst a second; since 24/12/2026 it plays ten (`loopEffectEvery` 0.1, the least the
engine allows). *(reviewed 24/12/2026)*

## The resistance ladder (0.20.0)

21 of the converted bosses take less damage the more pilots are near them. Ten of them had the ladder in their own older scripts: `sneezy`,
`iceboss`, `smokeboss`, `octopus`, `phoenix5`, `wavemaster`, `turbineking`, `bombboss`, `bansheeleader5` and `escortevilorb`. The other
eleven got it as a reconstruction (*Given the same ladder*, below). The ladder is the brain field `crowdResistance` (a radius and steps;
`docs/enemy-ai.md`, *Combat vocabulary of the original scripts*), the same in the 21 files and in every script that had it:

| Pilots within 30 units | 1 or 2 | 3 | 5 | 7 | 9 | 11 | 13 | 15 | 17 | 23 | 29 | 36 or more |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Share of each hit the boss takes | 100% | 90% | 80% | 70% | 60% | 50% | 40% | 30% | 20% | 15% | 12% | 10% |

The highest step the pilots reach counts (4 pilots near take 90%, 6 take 80%, 10 take 60%). It lasts the whole fight, in every state, and
multiplies the state's own `damageTaken`; a shield still takes nothing. It runs where the original file runs: the Fire dungeon's `phoenix5` and `phoenix3`, the
Obstacle dungeon's `wavemaster` and the Snake dungeon's `dragonsnake03_big` out of the box (their maps name the file), the open world and `/enemy` for the units that have no AI in `brains\world`,
and any map or host that names the file. A hand-made AI for the same unit (`brains\dungeons\...`) has no ladder of its own unless it has its
`crowdResistance`, but the unit still takes the original ladder from its role while it is a boss, miniboss or boss part, and a host can set any unit
in Settings > Units (a resistance set there wins over the file's: `docs/enemies.md`, *Crowd resistance*). *(reviewed 22/12/2026)*

**Where the numbers come from.** A machine named `DynamicBossDifficulty` in the script's `additionalStates`, which ran beside the boss's own:
every second `EnemyNear 30 N` (N from 36 down to 3, the first that is true wins) chose one of twelve states, each of them one
`SetDamageReceivedMultiplier` (0.1, 0.12, 0.15, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, and 1 when none is true). The 28 scripts that carry it
(26 units) are the same, except the test unit `fivestarleadertest` (16 pilots 0.2, 11: 0.4, 6: 0.75), which is not converted. Ten of the units
are the ones above; the other 15 are not converted (`meowza`, `arenacube`, `avatar`, `cyclopus`, `swarmboss` and ten more). *(reviewed 22/12/2026)*

**What the 190510 scripts say instead.** The machine is in the configs `180912_1909` to `181108_1704` (September to November 2018; two units start
in August, `meowza` and the test unit). From `181114_114` on it is in no script but the test unit's, and in that same version the units get
`"difficultyTable": "standardBoss"` (114 units in 190510_2231, none in the final build). The `difficulty` section of the config, where such a table
would be, is empty in all 122 versions, and the client holds only the shell: the data classes `DifficultyConfig` (a radius of 16 units,
`levelWeight`, `rankWeight`, `playercountDifficultyModifiers` and a list of `damageScales` per table), a `GetDamageScale` that nothing calls and a
`ServerCalcBaseDifficulty` with an empty body. So a server-side table took the machine's place, by every sign the same idea made richer, but its
numbers are in no file. The script the ten bosses were converted from (190510_2231) has no ladder; the one given here is the last the scripts show,
a reconstruction of how the fights scaled in 2019 and 2020, not proof of it. *(reviewed 22/12/2026)*

**Given the same ladder (a reconstruction).** The other 15 converted files never had the machine. Eleven of them name `standardBoss` in
190510_2231 like the ten: `sprinkles`, `notra`, `hypnotist`, `spiderboss`, `phoenix3`, `solarisplanet`, `solarisplanet2`, `solarissun`,
`bansheeleader5treasureroom`, `dragonsnake03` and `dragonsnake03_big`. On 22/12/2026 the maintainer asked for them to take the same ladder,
so each got a copy of the `crowdResistance` block of the ten. No script of theirs ever held it and the table that replaced it is in no file,
so this is a pure reconstruction (their `description` says so). To take it back from a unit, set *No resistance* for it in Settings > Units:
deleting the block from the file leaves the default of the unit's role. *(reviewed 22/12/2026)*

**Left as the scripts were.** Fifteen converted files have no ladder: the eleven small units (they are not bosses and no script of theirs names the
table), and of the older ones `icebossnodemaster`, `tut_05_navileader` and `escortgoliathmissile` do not
name `standardBoss`, and `solarismoon` is a moon that the planets summon, with no script of its own (its planet has the ladder; its role is Spawn,
so it takes every hit). A unit whose role is Boss (`tut_05_navileader`) still has the original ladder from its role. *(reviewed 24/12/2026)*

**What differs from the original.** The original measured once a second (each state waited `Time 1`); the engine measures every tick, so the
share follows the pilots at once. "Enemy near" in the script counts the boss's enemies; here it is every live pilot of the room within 30 units
(a pilot exactly 30 away counts). The host's difficulty option (`world.json` and `dungeons.json` `difficulty`, off by default;
`docs/open-world.md`) is a separate reconstruction that also lowers the damage enemies take when pilots are near them; with both on, the two
shares multiply. *(reviewed 22/12/2026)*

## The named states, as packs (0.20.0)

`_namedUnitStates` holds the shared behaviors a script includes. They are converted as **packs of states**: a file of `behaviors\original\` with `states`, which an AI lists in `includeStates` (`docs/enemy-ai.md`, World awareness). The numbers are the original's (speed 1 for a second, then 10; turn rates 180 and 270; half the health back).

| Pack | What it is | Changed from the script |
|---|---|---|
| `goinghome` | `!`, home slowly for 1 s then at speed 10, no shooting; at home with a player within 25 units: half the health back, then the AI starts again | `toState initial` is `$initial`; `Sleep` is `fire.enabled: false`; `DirectTowardsMarker _HOME_` is the move `toMarker` |
| `goinghome_shielded` | the same, the unit cannot be hurt on the way | the shield is a state shield on the two flying states |
| `goinghome_groupleader` | the same, and the units it summoned are removed (`KillDescendants`) | `killDescendants` action |
| `goinghome_die` | the unit blows itself up | `selfDestruct` |
| `deactivation_groupleader` | what a leader did when switched off: stood still, removed its escort, woke up with half its health when a player came within 25 units, or finished its way home first | this game never switches units off, so an AI that includes it enters `deactivation` with a transition of its own |

The engine's own return home is the first row, built into `AiRuntime` (`LeashTick`): a unit with no `goinghome` state of its own does it without any file. The 90 units that have a `maxHomeDistance` in build 201219 are in `Server\data` through the game's config; `world.json` `enemies.homeLeash` scales the distance. *(reviewed 21/12/2026)*
## Left out

| Script | Why |
|---|---|
| `dragonsnake01` | empty (only the difficulty table) |
| feeding on sacrifices (`smokeboss`, the banshee leaders) | the mark they look for is set by nothing in the files |
| `avatarnova1` to `6` | die near a mark that nothing in the files sets |
| `thiefchest`, `thiefkey` | does nothing, or drops a unit the final game does not have |
| chain reactions (`bombboss`, the bomb exploders, `fatblimp`) | a rule of the map (`chainReaction`), not of an AI |
| `escortmission` | the drill: already run by the server (`docs\the-dig.md`) |
| `kaijubigbubble2missile` | already part of the Kai fight (`loopEffect`) |

## Still open

- The unit loot (read the recovered `loot` blocks as the unit's own loot).
- Return home is done (21/12/2026, 0.20.0): the home leash does it for every unit that has a `maxHomeDistance`, and the five named
  states are shipped as packs in `Server\ai\behaviors\original\` (below).
- The 37 other units with a script of their own that are not bosses (checked 24/12/2026). `icebossnodemaster` is converted, and so are eleven small
  ones (*The eleven small units*, 24/12/2026). The other 25 are the cases of *Left out*: 15 units of the Bomb Factory whose only script is the chain
  reaction (they lose part of their health every second while a `chainreaction` unit is within 5 or 7 units: the map rule `chainReaction`) and 10 that
  die near a mark nothing sets (`nova1` to `6`, `blocker4`, `blocker5`, `sunfox` and `sunfoxbig`, near `avatarnuke`). *(reviewed 24/12/2026)*
- The eleven small units run only where a map or a host names them (and `robo` and `robomineshield` in the open world). The three chests of The Dig
  name them since 24/12/2026; the missile of The Dig and the Hounds of Meowza's dungeon still name their own AIs, and the Hounds' file would change nothing
  while no AI of this server summons a nuke minion. *(reviewed 24/12/2026)*

## Fidelity

These scripts are from before the open beta (22/05/2019) and the launch. The developers reworked some fights later (the
temple dungeon in August 2019, for one), and the final game ran them on its server, so a script is the original of May 2019,
not proof of how the fight was in the final game. The developers' update posts are archived on web.archive.org under
`steambirds.com/2018/` and `/2019/`.

## What the engine now reads from these scripts

The damage ladder (`SetDamageReceivedMultiplier`, 328 uses in 28 scripts of 26 units), `AdjustHealthBy`, `ChooseTransition`, the `goinghome` speed and turn properties and `EnemyNear` with a count have fields of their own in the AI files since 0.20.0 (`crowdResistance`, `damageTaken`, `adjustHealth`, `options`, `move.minSpeed` / `turnRate`, the `playersNear` condition): see *Combat vocabulary of the original scripts* in `docs/enemy-ai.md`. 21 of the converted `original\orig_190510_*` brains carry the ladder, ten from their older scripts and eleven as a reconstruction (*The resistance ladder* above); the other 15 have none (the eleven small units and four more). *(reviewed 24/12/2026)*
