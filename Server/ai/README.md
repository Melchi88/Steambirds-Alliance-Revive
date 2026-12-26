# Enemy AI files (`ai\`)

Last reviewed: 20/12/2026. The part on world awareness (actions, packs, the leash) was written on 21/12/2026.

How to write one, including formations and the rule for a behavior the editor cannot express yet, is
`docs/writing-enemy-ai.md` (in the repository; a release does not carry `docs\`).

Every enemy AI and every behavior is **its own `.json` file**, so they can be edited by hand, copied, shared and loaded as
needed. The launcher's **Enemy AI** tab edits them and simulates them (with the art and guns of any game unit); the server
reads this folder by itself whenever a file changes (new enemies use the new version).

**Compatibility** (rule of 21/12/2026, from 0.18.x): newer versions read AI, behavior and formation files made with older ones as
they are. A new field is optional and, when absent, keeps the old behavior; a field is never renamed or removed without the old
name still being read. *(reviewed 21/12/2026)*

```
ai\
  behaviors\<id>.json                 a shared BEHAVIOR: one way of acting (how to move, how to shoot, what happens on contact)
  brains\
    generic\<id>.json                 AIs that work for any unit (the generic_* ones and other all-round AIs)
    world\<id>.json                   AIs made for units of the open world
    dungeons\<dungeon>\<id>.json      AIs made for units of one dungeon (arena, ice, ... and tutorial: the tutorial is a dungeon)
    original\orig_<version>_<unit>.json  boss scripts converted from the game's old config versions (original\README.md)
  formations\<id>.json                who is born with a leader, where they sit, and the shield / death / heal links
```

A **formation** is not an AI: it says who is born with a leader, where they sit and which links tie them together (see *Formations* below). The leader's AI names it with `"formation": "<id>"`; a unit with a formation bound to it always comes with it, whatever its AI.

An open-world unit nobody picked an AI for runs the one AI of `brains\world` that lists it; with none there, the one of `brains\original` that
lists it (`docs\original-boss-ai.md`). Elsewhere an original AI runs only when a map or a host names it.

An **AI** is a state machine whose states act like behaviors and change to each other. Its **origin** is the folder it lives in. The server and
the launcher read every folder inside `brains\` (and `behaviors\`), so a file can be moved between them; the id (the file name) must be
unique across all of them (a second file with the same id is ignored and reported).

- **`units`** (in the AI file): the game units the AI was made for (the `template` of a unit type, e.g. `"units": ["swarmboss"]`). The editors
  offer an AI only to those units. An AI in `brains\generic` works for any unit and its `units` list is ignored. The launcher never changes, renames, moves or deletes a generic AI: editing one makes a new AI for the selected unit (`new_<unit>_ai`, in the folder of that unit).
- **Behaviors** live in two places: as files in `behaviors\` (any AI can pick them), or **embedded** in the AI file, in a
  `"behaviors": [ { "id": "...", "move": { ... } } ]` list: only that AI's states can pick an embedded behavior (it wins over a file with the same id). The launcher names an embedded behavior `<ai id>_<name>` (the prefix follows when the AI is renamed and goes away when the behavior is saved in `behaviors\`), and the library reports an error when an embedded behavior has the id of a behavior file.

The **file name is the id** (lowercase letters, digits and `_`) **and the only name** of an AI, a behavior or a formation: the `"name"` inside the file is always the same text (the launcher writes it on every save, rename, copy and import, and shows only the id; the server ignores it). Renaming a file in the launcher also changes every place that names it: the `ai` and `formation` of unit types (`enemies.json` and every map), the enemies of `world-enemies.json`, the formations and the AIs that summon it. An `"ai"` written as a path such as `"generic/generic_chase"` also works, only the file name counts. A unit type uses an AI with `"ai": "<id>"`, in
`enemies.json` or in the `types` of a map (map editor: *Units → Enemy AI*). **Every unit runs an AI:** a type without `ai`
(an old or community map) gets `generic_<behavior>` of its old `"behavior"` field when that behavior is not chase; chase, or no AI at all, gets the default AI of Settings > Units (`generic_chase` until the host picks another). The maps and
`enemies.json` shipped here already name their AI and no longer have the `behavior` field. The `generic_*` AIs (`generic_chase`, `generic_circle`, `generic_charge`, `generic_turret`, `generic_patrol`, `generic_escort`, `generic_idle`,
`generic_fixed`, `generic_kamikaze`, `generic_mine`, `generic_route`, plus `generic_orbit_leader`, which circles the group leader) are the old built-in flights as one-state AI files (`builtin` move), one per
old behavior, so no unit lost its movement. They still use the type's `aggroRadius`, `preferredDistance` and, for bombs and mines, `contactRadius`.
In a `builtin` move an empty `builtin` name means the type's old `behavior`; the shipped boss AIs name their flight themselves. A boss with **phases** is an AI with a state per phase (see *Summons, shield, look and phases*).
`/brains` in the game chat lists what the server loaded; problems of a file go to the server log (`[ENEMY] ai: ...`).

Files accept `//` comments and trailing commas. Unknown fields are ignored (and kept by the launcher when it saves).

## Who made a file

Every AI, behavior and formation file has to say it, beside `name`. The launcher asks on the first save, and before saving or
importing any file that does not say how it was made; `Build launcher release.ps1` stops on one.

| Field | What it is |
|---|---|
| `author` | who made it |
| `madeBy` | `hand`; `assisted` (an AI assistant, from a person's description of the unit); `original` (converted from the original game's files); `batch` (an AI assistant, many at once, not reviewed) |
| `ready` | `false` = not finished. Without it a file is ready unless `madeBy` is `batch` |
| `description` | what the unit does |
| `basedOn` | what it was made from: a video, the wiki, memory of the original game |

The open world reads them when `world.json` `enemies.readyOnly` is on (`Shared\EnemyAi\AiCredits.cs`): a unit spawns only when the
AI it would run is one made for units and ready, or, with a generic AI, when a formation it is born with is ready.

## Behavior

```json
{
  "format": 1,
  "id": "orbit_close",
  "name": "orbit_close",
  "author": "someone",
  "description": "Flies to a circle around the player and keeps going around it, shooting.",
  "move": { "mode": "orbit", "distance": 12, "deviation": 30, "speed": 0.7, "farSpeed": 1.0, "farFactor": 1.6 },
  "fire": { "enabled": true },
  "contact": { "explodeRadius": 0 }
}
```

### `move`

| mode | what the unit does | fields it uses |
|---|---|---|
| `orbit` | goes to a circle around the player (or around `around`: `summoner`, `summonerSummoner` (the unit that summoned its summoner), `leader` or `home`) and goes around it; far away it approaches in a straight line | `distance`, `deviation`, `speed`, `farSpeed`, `farFactor`, `spin`, `around`, `lock`, `absolute`, `faceForward`, `faceOffset` |
| `orbitLeader` | goes to a circle around the leader of its group (open world groups: the unit the site created first as leader) and goes around it; without a leader it circles the player on a wider circle. Server only: the simulator has no leader, so it shows the player circle | `distance`, `deviation`, `speed`, `farSpeed`, `farFactor`, `spin` |
| `approach` | flies at the player, aiming a little ahead of where the plane is going | `speed`, `lead` |
| `straight` | keeps flying where it points (a pass through the player) | `speed` |
| `wander` | random points around a place, a new one every `interval` seconds (and when it reaches the last). `around` is the place: empty or `home` (where the unit was born), `player`, `summoner` (the unit that summoned this one), `summonerSummoner` (the one that summoned that) or `leader` (the group leader). The points are kept as an offset from the place, so they follow it when it moves; with `absolute` on, each point is picked around the place as it is at that moment and stays where it is on the map, so the unit flies to it even if the player moves away (the next point is picked around the player's new position). A place that is not there this tick (no player, the summoner died, no leader) is replaced by home, so the unit never stops. A unit that wanders around its summoner and goes for the player when the summoner dies uses the `summonerDead` condition | `around`, `absolute`, `distance` (radius), `interval`, `speed` |
| `hold` | does not move; with `face` it turns to look at the player (a turret). `facing` says where it turns: `player`, `away` (its back to the player) or `random` (a new heading each time the state starts; the `turned` condition waits until the unit points there). With `spinRate` it turns around by itself; with `spinBelow` too (a health fraction) it only spins while its health is at or under it and faces as `face` and `facing` say above it (Kai turns clockwise from 50% health on) | `face`, `facing`, `spinRate`, `spinBelow` |
| `arc` | flies forward on a heading that keeps turning, `curve` degrees a second (0 to 360) to the side `spin` picks (1 right, -1 left, 0 tosses a coin each time the state starts), from the heading it has when the state starts. A summon line on a timer (`every`) in the same state leaves a trail of units along the arc (the Bomb Kitten's bombs) | `curve`, `spin`, `speed` |
| `flee` | flies away from the player; the direction updates every moment, so it keeps turning as the player moves | `speed` |
| `course` | one straight line that nothing bends: no room limit, no walls, no pushing by other enemies, so it can cross a dungeon and leave it. The line is the way the unit points when the state starts (the way it flew in). `side` bends it once: empty (straight on), `left`, `right` or `out` (away from the middle of its room; in the open world, away from where it was born), by `angle` degrees (0 = 90) in a curve of `curve` degrees a second (0 = at once). `keepPace` copies the speed of the drill of The Dig, standing when it stands (no drill, and in the simulator: `speed`). One course state after another goes on from the heading already flown | `side`, `angle`, `curve`, `speed`, `keepPace` |
| `dash` | flies straight on a heading chosen once when the state starts, and slides along it while the body turns to face it (a slow turn does not eat the distance). `facing` is `away` (away from the player), `player` (toward the player), `random` (a new heading each entry) or empty (the way it already points). Entering the state again picks the heading again. The `turned` condition waits until the body points along it | `facing`, `speed` |
| `toss` | thrown: flies once from where it is to a spot, fast at first and slowing to a stop there after `duration` seconds (a grenade, a missile). The spot is the `to` of the summon line that made the unit; without one it is `distance` units along `facing` (as for `dash`). Nothing steers it: no walls, no separation, and a unit whose AI starts with it pushes nobody. It points along the flight, or tumbles with `spinRate`. The state that follows makes it explode | `duration`, `distance`, `facing`, `spinRate` |
| `home` | goes back to where it was born and circles there | `speed` |
| `toMarker` | flies to the nearest marker named in `marker` (`_HOME_` = where the unit was born) and settles there; with no such marker it stays where it is | `marker`, `stopWithin`, `speed` |
| `path` | flies through `points` and starts again (`loop` false stops at the last one). Each point is relative to where the unit was born, x to the right of the map and y up; with `frame` `entry` it is relative to where the unit is and the way it points when the state starts, x to its right and y ahead, so the path turns with the unit and is measured again on every entry (Kai's dash through its red circles). A point the unit cannot reach (past the arena square, behind a wall) counts as reached once its leg has taken twice its time plus 0.75 seconds, so the path never sticks. With a `facing` the unit slides along the points with its body held that way instead of turning toward each one: `player` and `away` follow the player, `random` holds the heading of the state's start; it replaces `spinRate` | `points`, `frame`, `facing`, `speed`, `loop` |
| `zigzag` | straight dashes toward the player, swapping side | `distance` (length of a dash), `deviation`, `speed`, `pause`, `jitter` |
| `steps` | straight steps of `distance`, then a turn, and the same again. The path does not follow the player, and the body faces along the step, never toward the player. It is born facing up the map unless a placement gives it a rotation. A gun that aims still tracks the player on its mount. `shape` is `square` (90°), `hexagon` (60°), `triangle` (120°), `octagon` (45°), `grid` (90°, left or right at random) or `custom` (`angle` is the turn). `spin` 1 turns right and -1 turns left, so the closed shapes close; on `custom`, 0 alternates. It stops at the corner until the body has turned (`pause` adds extra seconds). A summon line with `"on": "corner"` appears at each corner | `shape`, `distance`, `angle`, `spin`, `pause`, `speed` |
| `builtin` | the server's own flight (`chase`, `circle`, `charge`, `turret`, `route`, `kamikaze`, `patrol`, `escort`, `fixed`, `idle`) runs the unit | `builtin` (empty = the unit type's `behavior`), `speedMult` |

`builtin` keeps the old flight of a unit (a boss that circles, charges or flies its route) while the states change everything
else. With it, the unit type's `aggroRadius` still decides when it wakes (as without an AI), and `speedMult` multiplies the
unit's own speed (1.2 = a fifth faster). The launcher's simulator only approximates these flights.

`speed` is a fraction of the unit's top speed (1 = top speed; the unit type's `speedMultiplier` applies).
`spinBelow` (any move with `spinRate`): the body spins only while the unit's health is at or under that fraction (0.5 = half); above it the move runs as if `spinRate` were 0. 0 = it always spins.

`spin`: 1 clockwise, -1 counter-clockwise, 0 random per unit. `lead` and `interval` are seconds, `distance` is in units.

`leavePlace` (true or false, any mode): for a piece of a formation. While the state lasts it flies this move by itself instead
of holding its place, and it goes back to the place when a state without it begins. It works from any place (`follow`, `chain`,
`slot`, `ring`, `points`); a unit in no formation ignores it. The Irish Setters use it to stop and charge their lasers on their
own, and the Time Ghost's numbers and hands to stay where they are or fly at the players.

### `fire`

`enabled` (shoots or not), `guns` (gun mounts that shoot, empty = the unit type's), `rateMult` (fire rate multiplier),
`range` (0 = the gun's own range), `aimLead` (empty = the unit type's value), `always` (`true` = shoots all the time, with or
without a player in range or in the room; `range` is not read. With a player it still aims at them; with none, or with the
player outside a gun's arc, the shot leaves along the mount. A unit that is asleep still does not shoot), `oneAtATime` (`true` =
the guns take turns in mount order instead of shooting together: one fires its burst and the next starts only while that one is
cooling down; a gun that cannot shoot passes its turn; nothing changes with a single gun), `turnSeconds` (with `oneAtATime`, the
longest a gun keeps the turn; `0` = its whole burst, or 3 seconds for an endless stream, a burst of 1000 or more; a gun cut short
goes into its cooldown), `sweep` (`true` = each gun also waits its mount's start offset, the game's `syncOffset`, after the state
begins: mounts made to fire one after another sweep round instead of going off together after a state that did not shoot; a gun
with no offset is not held back; the Time Ghost's ring uses it), `reload` (`true` = when
the state starts, the guns it fires start over, even one still waiting out its cooldown: many boss mounts have a cooldown of 100000
seconds in the game data and would otherwise fire one burst per fight. A mount that follows another (`syncTo`) waits its sync
offset first, as when the unit wakes). `burst` (above 0 = how many shots each of `burstGuns` fires before its cooldown, instead of the gun's own burst;
0 = the gun's own) and `burstGuns` (the mounts it is about, empty = every gun the state fires): the bullets of one shot and the cooldown do not change.
`tracerGuns` (mounts that deal no damage, which never fire otherwise): a line of dots toward the player the unit looks at, each one homing in
on that player and ending there (a mount with several bullets per shot flies straight). They fire besides `guns`, only at a player inside `range` and the mount's arc, even with `always`.
`harmlessGuns` (mounts that deal no damage too) fires them as ordinary shots instead, besides `guns`: warnings and markers the game draws (Kai's
seven red circles, `kaijuricochet`, in `kaiju_ai` `punish`). They follow `always` and `range` like any gun and hurt no one.
`shotSpeed` and `shotReach` (multipliers of the speed and of the flight time of every bullet the unit fires in this state, 0.1 to 10, empty = 1: the
game's own `BULLETSPEED` and `GUNRANGE` unit fields; a faster bullet also goes farther unless `shotReach` is lowered; the aim lead and the shooting range follow).

### `contact`

`explodeRadius`: the unit blows up (no XP, no loot) when a player gets this close. `0` = never.

For a unit type whose map says `attacks` (`docs/map-format.md`), "the player" of its AI is that unit: moves, aim, `playerWithin` and
`explodeRadius` all go for it. `pilotRadius` then also blows the unit up when a real pilot is that close, without hurting anybody (`0` =
pilots do not).

## AI (brain)

```json
{
  "format": 1,
  "id": "chaser",
  "name": "chaser",
  "initial": "patrol",
  "states": [
    { "id": "patrol", "behavior": "patrol_home",
      "transitions": [ { "to": "chase", "when": [ { "type": "playerWithin", "value": 60 } ] } ] },
    { "id": "chase", "behavior": "orbit_close",
      "transitions": [ { "to": "patrol", "when": [ { "type": "hasTarget", "not": true } ] } ] }
  ]
}
```

A **state** either names a behavior file (`"behavior": "orbit_close"`) or carries its own `move` / `fire` / `contact`
(`berserker.json` shows both). It may also have `becomes` (with `becomesAi` and `becomesState`: when the state starts the unit is swapped, in place, for another unit that runs that AI from that state; as the **first** state it is a swap at birth, so a unit is born as another one: the open-world `pufferfish` is born as `pufferfishpre` running `puffer_small`, which swells back into `pufferfish` at 3 units; the health fraction, place, heading, id, summons, formation and the type's health, speed, turn and fire rate multipliers are kept, the client sees the old unit vanish and the new one appear a quarter of a second later), `selfDestruct` (the unit explodes when it enters the state: a fuse),
`message` (chat text), `bark` (a speech key of the client) and `emote` (an icon over the unit's head for about 5 seconds: a
quick chat id of the game; `Enemy_Exclamation` is the red "!" the original enemies showed when they noticed a player, the
others are the players' emotes, `AiCatalog.Emotes`; the id is case sensitive in the game). `barkBy` (a unit name) has another live unit of
the same summoner say the `bark` instead, under its own name; with none alive nothing is said (`kaijubigbubble2bubble_ai`, state `arriving`).

A state can also play an engine plume while it lasts, with `trail`: `darkSmoke` (the Rhino's) or `darkSmokeSlow` (the softer one), and empty
plays nothing. Any unit can use either, including one the game gives no smoke of its own. The server sets a unit-flag bit the client does not
paint and Steambirds Quieter 1.35.0 plays the particles on the flight plane (`Shared\Classes\EngineTrails.cs`, `QuieterPlugin\DashTrail.cs`).
The library check reports a value that is neither. The Rhino's dash (`unicorn_ai`) uses `darkSmoke`. The simulator draws the plume from the unit's smoke mounts, at the size of the game's particles.

Two states of one AI never share an `id`, and case is ignored (`attack` and `Attack` count as the same name): the library
reports two such states as an error (`AiCatalog.StateIdComparer`). The launcher never makes them: *Add* picks a free name
(`state`, `state_2`...), *Duplicate* names the copy `<id>_copy` (then `<id>_copy_2`...) and a rename to a name in use is refused.
A transition's `to` and `initial` must match a state's `id` exactly.

`killSummonsOnDeath` (top level of the AI, default `false`): when the unit that runs this AI dies, every unit it summoned (from
any state, formation pieces it summoned with `member:` too) dies `killSummonsAfter` seconds later (0 = at once). With
`killSummonsAfterMax` larger than it, each summon dies at its own random time between the two. They blow up
like a self-destruct: no XP and no loot. The clock of each summon starts the first tick its summoner is seen dead (gone, or a
death wreck).

A state may also act on the unit when it starts, before the state's own summons are made:

| field | what it does |
|---|---|
| `despawn` | `true`: the unit itself vanishes as the state starts, before it shoots: no explosion, no XP, no loot, no wreck, no `deathGuns` or `deathSummons`; a leader takes its formation along. In a dungeon it does not count as a kill. For a unit that flew off the map, or one whose time is up (`kaijububblesmall_ai`) |
| `despawnSummons` | `true`: every unit this one summoned (from any state) and that is still alive vanishes as the state starts, shielded or not. No explosion, no XP, no loot, no `deathGuns` or `deathSummons` of theirs. The state's own `summons` come after and do not count the ones that go in `max` (`tunaleader_ai`; `kaiju_ai`, state `damaged`) |
| `despawnSummonsUnit` | with `despawnSummons`: only the summons of this unit go (the `unit` of their summon line, case ignored); the others stay, the shots a boss summons as units among them (`raijin_ai`: the Holy Serpents go at each change of phase). Empty = every summon goes. A unit no line of the AI summons is reported as a warning |
| `heal` | health given back, as a fraction of the maximum (`1` = all of it). 0 or missing = none |
| `damageTaken` | the share of each hit the unit takes while the state lasts: `1` = all (also when missing), `0.5` = half, `0.1` = a tenth, `0` = none, `2` = double. A shield still ignores everything. The original bosses' ladder 1 to 0.1 (`playersNear` picks the state) |
| `adjustHealth` | health gained (positive) or lost (negative) when the state starts, as a signed fraction of the maximum, -1 to 1 (the original `AdjustHealthBy`). A hurt that takes all of it blows the unit up like `selfDestruct` (no XP, no loot) |
| `setHealth` | health becomes this fraction of the maximum, 0 to 1, when the state starts, before `adjustHealth` (the original `AdjustHealthTo`). 0 blows the unit up. Missing = left alone |
| `markDamage` | `true`: the damage conditions with `fromMark` count from this state (the original `MarkStartOfReceivedPercentageDamage`) |
| `thinkTime` | seconds between two checks of the ways out (the original `SetThinkTime`); the first check is when the state starts. 0 or missing = every tick |
| `fireNow` | gun mounts (numbers as in `fire.guns`) that fire one shot at once when the state starts, whatever their cooldown (the original `FireGunNow`) |
| `sound` | a sound of the game's audio bank played for the players of the room when the state starts (the original `Audio`; `AiCatalog.GameSounds` lists the usual ones) |
| `giveBuffs`, `giveBuffRadius` | buff ids of the game (the admin command `/buffs` lists them) given to the live players within `giveBuffRadius` units (0 = the whole room) when the state starts; a player who has one keeps it (the original `GiveBuff`) |

`comesAlone` (top level of the AI, default `false`): the open world places the unit's group as this unit only, because the AI
summons its own escorts. A group whose amounts the host set (`counts` of `world-enemies.json`) keeps them. The Slave Driver
(`world\tunaleader_ai.json`) uses the three: it summons 16 workers, sends them away at half health, runs, heals and calls 16 more.

Other top-level fields of the whole AI (every state, every map; the launcher's *Whole AI* page: *The unit* and *When it dies*):

| field | what it does |
|---|---|
| `firstShotDelay` | seconds after the unit appears before its first shot. Missing keeps the unit type's own `firstShotDelay` (default 1.5); 0 shoots at once |
| `durationSeconds` | the unit blows up this many seconds after it is first awake (0 = lives until it is killed). It counts as a death: the `deathSummons` and the map's `onDeath` happen |
| `loopEffect`, `loopEffectEvery` | short effect of the game (`instantEffects`) played on the unit when it wakes up and again every `loopEffectEvery` seconds (default 1, at least 0.1) in every state, on a clock no state restarts. `loopEffectX` (to the right) and `loopEffectY` (in front, negative = behind) place it on the unit, in units from its center; it turns with the unit. It plays beside the states' `warning`. `explosionSmallMuted`, a small burst of fire, is the jet of Kai's spear missile (`kaijubigbubble2missile_ai`; the original's state `fire_fx_loop`) |
| `downedState` | the state the unit goes to instead of dying, the first time its health runs out (shot down, not blown up). Its bar stays empty, `durationSeconds` stops and `deathGuns` never fire after that. Give the state a `shield`, or the next hit kills it. No XP and no loot (Kai's Timed Bomb, `kaijubigbubblebomb_ai`) |
| `deathGuns` (list) | gun mounts the unit fires as it dies, one shot of each, for the same deaths as `deathSummons`. It stops, cannot be hurt, fires them (a mount that follows another one waits its `syncOffset`) and is gone 0.15 s after the last shot; the bullets stay. Leave these mounts out of the states' `fire.guns` when they should only fire then (Kai's Timed Bomb, `kaijubigbubblebomb_ai`) |
| `deathBark`, `deathBarkPortrait` | a speech key of the client said as the unit dies, for the same deaths as `deathSummons`, in the dialogue box at the bottom right of the screen and in the chat, and the portrait key that gives the box its face and name (empty = no face, the unit's own name). Only the players who had the unit near them get it (`kaiju_ai`: `kaijuDEATH`, `kaiju`) |
| `explodeOnDespawn` | `true`: when a state of its summoner sends its summons away (`despawnSummons`), this unit blows up instead of vanishing: the explosion only, with no XP, no loot, no `deathGuns` and no `deathSummons` (Kai's spear missiles when its triangle phase starts). `false` (the default) = it vanishes |
| `homeLimit` | the unit never goes farther than this many units from where it was born, along x or along y (a square of twice this side around home), in every state and whatever pushes it; the server and the simulator clamp where it flies to and where it is. For an event boss on the arena painted under it (`raijin_ai`: 20 on a 48-unit arena). The open world's arena square and a dungeon room still hold it. 0 = no limit of its own |
| `crowdResistance` | the resistance ladder of the original bosses: `{ "radius": 30, "steps": [ { "players": 3, "damageTaken": 0.9 }, ... ] }`. The more players are within `radius` units of the unit (every live player of the room; 0 or missing radius = 30), the less damage it takes: the highest step reached counts, and it multiplies the state's `damageTaken`. The original bosses' machine used 3 players 0.9, 5: 0.8, 7: 0.7, 9: 0.6, 11: 0.5, 13: 0.4, 15: 0.3, 17: 0.2, 23: 0.15, 29: 0.12, 36: 0.1, and 21 of the `brains\original` files carry it, ten with the original's numbers and eleven as a reconstruction (`docs/original-boss-ai.md`). Missing = no ladder in this file: a boss, miniboss or boss part still gets the game's ladder from its role, and a resistance the host sets for the unit in Settings > Units (a formula of the pilots near it, `unit-origins.json`) wins over this ladder; one ladder applies at a time, never two (`docs/enemies.md`, *Crowd resistance*) |
| `targetPriority`, `targetRadius` | which player the unit looks at, aims at and chases when several fly in its room: `nearest` (default, a missing value), `strongestGear` (the pilot with the most supercharged items equipped, then the highest tiers: the old Meowza's rule; both Meowza AIs use it), `lowestHealth` or `random` (a pilot kept 8 seconds). `targetRadius` (units, 0 = every pilot of the room) limits the pilots looked at; with none inside the nearest is used. A state with `lockTarget` keeps its player. The host can turn it off for the world (`world.json` > `enemies` > `aiTargetPriority`) or the dungeons (`dungeons.json` > `aiTargetPriority`, or one entry): every unit then goes for the nearest. The simulator has one player and shows no difference |
| `excludeFromRoomClear` | the unit does not count to clear a dungeon room or a wave (an invisible shooter left by a bomb) |
| `deathSummons` (list) | units created where this one dies: shot down, blown up (`contact.explode`, `selfDestruct`), out of time (`durationSeconds`) or killed with its leader (`killSummonsOnDeath`). Not when it only vanishes (a room reset). One line per kind: `unit`, `ai` (empty = the unit's own), `place` (`here` by default; any summon place but `member:`), `count`, `distance`, `angle`. They are not its summons: no leader, the kill-all of this AI does not reach them, and they join its group and room. A map type's `onDeath` / `onContact` still happens too |

The Bomb Factory ring is the invisible `bombbarrelboom` left where a bomb dies. With `deathSummons` on the bomb's AI, and an
AI on `bombbarrelboom` with `firstShotDelay` 0, `durationSeconds` 1.5, `excludeFromRoomClear` and one state that holds still
and always fires, no map needs an `onDeath`.

### Summons, shield, look and phases

These belong to the state (not to a behavior file). They happen when the state starts, and the shield and the periodic summons
go on while it lasts.

| field | what it does |
|---|---|
| `summons` (list) | one line per kind of unit: `unit`, `ai`, `role`, `place`, `to` (only for units that move with `toss`: the formation point `point:<formation>/<point>` they land on, in front of and beside the summoner as it is when it summons; `place` is where they leave from), `count`, `every`, `keepTimer`, `max`, `distance`, `angle`, `facing`, `turn`, `on`. `place` is `here` (on the summoner, facing up the map), `near` (a random point within `distance`, most of them close to the summoner; 0 stays on the summoner, and no `distance` is 5), `random` (a random point anywhere inside a circle of radius `distance`, spread evenly; 0 means 5), `behind`, `front`, `left`, `right`, `ring` (on the circle of radius `distance` around the summoner, in fixed slots: the circle is cut into `max` equal slots, or `count` slots when `max` is 0, and each new unit takes the first slot no live unit of the line holds; `angle` is where slot 0 sits on the map, 0 = up, clockwise; `around` is the old name), `point:<formation>/<point>` or `member:<id>`: the units take the next free places of a **summoned piece** of the unit's formation (`"summoned": true` on a member of the formation file) and belong to the formation from then on (shields, kill-all and heal links, the formation places them). With `member:` the `unit`, `ai` and `role` may be empty: the piece names them. `on` is empty or `timer` (when the state starts, then every `every` seconds) or `corner` (once each time a `steps` move finishes a straight step). `facing` is the heading the new units are born with: empty (their own default: facing the player, or up the map for a fixed pattern and for `here`), `same` (the summoner's heading), `away` (straight out from the summoner), `toward` (at the summoner) or `map` (`turn` is the heading itself, 0 = up); `turn` is added to the first three. `keepTimer` (missing or false is the old behavior): leaving the state and coming back does not summon at once and does not start `every` over. The next summon stays at the time already chosen, and time spent outside the state still counts. The first time the state starts, the line still summons at once. With `every` 0, the line summons only that first time. `timer` (a name; empty = none): lines of any state with the same name share one timer, so `every` goes on counting from state to state and only the first of them to start summons at once; `keepTimer` is not read then (`kaiju_ai`). `delay` (seconds, 0 = at once): the line's first summon waits that long after the state starts, and the wait starts over on every entry; with a `timer` it is that timer's wait, so lines of the same name in the states that follow summon when it runs out (Kai's spear missiles, 10 seconds into `hydrosphere_plus`). Not for a corner line; `relative` (`ring`: `angle` counts from the summoner's nose, so the slots turn with it), `arcFrom` and `arcTo` (the line only summons while the nearest player is between these angles from the summoner's nose, degrees clockwise, -180 to 180; `arcFrom` above `arcTo` wraps behind it; both 0 = any side) and `within` (only while that player is this close; 0 = any distance). A due line held by `arcFrom`/`arcTo`/`within` waits, then summons and `every` counts from there (SN-Z's mines, `original\orig_190510_sneezy.json`), `afterGone` (true/false, needs `every` above 0): `every` counts from the moment the last live unit of the line (its unit and role) is gone, not from the last summon (Kai's spear missiles, 10 seconds after they blow up); `gap` (degrees, 0 = 40): for `front`, `behind`, `left` and `right`, how far apart the units of one summon fan out around that side (four at 60 make a half circle: Kai's hands)|
| `summon` | unit type called when the state starts: a type of `enemies.json` or of the map the unit is in (a dungeon map's own `<map>/<type>` is tried first) |
| `summonCount` | units each time, up to 30 (default 1; 0 summons nothing), placed by `summonPlace` (behind the summoner when empty); they join its group and room |
| `summonEvery` | seconds until it summons again while the state lasts (0 = only when the state starts; at least 0.1) |
| `summonKeepTimer` | same as `keepTimer` on a line of `summons`: leaving the state and coming back does not summon at once and does not start `summonEvery` over. Missing or false summons at once on every entry |
| `summonMax` | no new summons while this many of its own summons are alive (0 = no limit) |
| `shield`, `shieldSeconds` | the unit ignores all damage; for `shieldSeconds`, or the whole state when it is 0 |
| `shieldEffect` | client effect (`statefulEffects`) shown while the shield is up (empty = `tankShield`) |
| `look` (object) | the unit's look while the state lasts, every field optional: `scale` (size multiplier, 0.1 to 8), `alpha` (opacity, 0 to 1), `tint` (`"#RRGGBB"`, a colour the picture is multiplied by), `fade` (seconds the size, opacity and tint take to ease from what the unit shows, 0 = at once), `name` (the unit's label on the radar, up to 40 letters), `aim` (`target` or `nose`: where the turret art looks) and `aimOffset` (degrees clockwise added to it). A state without a `look` puts everything back at once; one whose look is only `fade` puts it back over that time. The stock game ignores `scale`, `alpha` and `tint` (the Steambirds Quieter plugin 1.44.0 or newer paints them; only the picture scales, not the hit box) and shows `name` only on the radar; `docs\enemy-ai.md`, *Look of a state* |
| `lockTarget` | the unit stays on one player while the state lasts, even when another comes closer (off = it always looks at the nearest). A transition into the state tries every live player, the nearest first, and one player has to meet all its player conditions (`playerWithin` + `facingTarget` = a detection cone); that player is the one it locks on. When they fall or leave, a `hasTarget` `not` transition fires; without one the unit locks on the nearest. Another state with `lockTarget` keeps the same player |
| `effect` | client effect the unit shows from this state on (empty = keeps what it has; `none` = takes off the one it wears). The first state's shows from the moment the unit appears, also while it sleeps |
| `effect2` | a second client effect shown at the same time as `effect`, with the same rule (empty = keeps what it has). See `kaijububblemedium_corner_ai` |
| `clearEffect` | takes off both effects an earlier state put on (an `effect` or `effect2` in the same state wins) |
| `warning`, `warningEvery`, `warningOn` | short effect of the game (`instantEffects`) played on the unit when the state starts and again every `warningEvery` seconds (default 1; 0 = once). With `warningOn` `corner` it plays again each time the move reaches a corner instead (a path reaches a point, a zigzag dash ends, a steps move ends a straight step) and `warningEvery` is not read. The striped red circles last 1 second: `dangerCircle_1` (radius 3), `dangerCircle_2` (6), `dangerCircle_2_1` (6.6), `dangerCircle_3` (9). `dangerRect_1` to `_3` are red rectangles that start at the unit and go ahead of it, 3 units wide and 3, 6 and 9 long, 1 second too. Circles and rectangles stay on the unit and turn with it. `enemyDashMild`, `enemyDashMedium`, `enemyDashHot` and `enemyDashDeadly` only play the boosters' sound of a sudden dash (Kai's dash: `kaiju_ai`, state `dash`) |
| `blastKills`, `blastRadius` | with `selfDestruct`: the blast also destroys every unit of that name whose center is within the radius. A unit whose AI has a `downedState` goes down instead (one already down is not touched) |
| `noDeathGuns` | `true`, with `selfDestruct`: the blast fires none of the AI's `deathGuns` and leaves none of its `deathSummons`, only the explosion (Kai's spear missile that hits an orb) |
| `homing` | `"on"` / `"off"`: homing bullets from this state on (empty = keeps what the unit has) |
| `graphX`, `graphY` | where the launcher's graph view draws the state (the server ignores them) |

A **phase** is just a state that a `healthBelow` transition leads to. Phases crossed at once (a big hit) all happen, in order.
`dungeon_ice_iceboss.json` (a chain of five phases that summon), `dungeon_sneezy_sneezy.json` (a shield and other guns) and
`tutorial_boss.json` are examples; the 24 bosses of the shipped maps use this (the old `phases` of a unit type are not read
any more). Fire rate and guns of a phase are the state's `fire.rateMult` / `fire.guns`; its speed is `move.speed` (or
`move.speedMult` for `builtin`); its message and speech are `message` / `bark`.

`transitions` are checked **in order, every tick**; the first one whose `when` conditions are **all** true changes the state
(for "or", write two transitions; no `when` = always). A transition with `"not": true` on a condition means the opposite. A transition with `options` (a list of `{ "to", "weight" }`) is a
**random way out**: when its conditions are true it goes to one of the options, each in proportion to its weight (the original
`ChooseTransition`); `to` is not read then.

| condition `type` | true when |
|---|---|
| `always` | always |
| `timeInState` | `value` seconds passed in the state (with `max`, a random time between `value` and `max`, rolled each time the state starts) |
| `playerWithin` / `playerBeyond` | a player is closer / farther than `value` units (false when there is no player) |
| `hasTarget` | a live player exists |
| `healthBelow` / `healthAbove` | health fraction is at or under / over `value` (0–1) |
| `recentlyHit` | the unit took damage in the last `value` seconds. The hit that just entered this state still counts, so a transition back into the same state would fire at once |
| `hitInState` | the unit took damage after this state started. The hit that caused the entry does not count, so a transition back into the same state runs once per new hit (summons again, and the timer starts over). It reads no `value` |
| `facingTarget` | the player is inside `value` degrees in front of the unit |
| `damageTaken` | hits took at least `value` of the unit's maximum health (0 to 1): since this state started, or in the last `seconds`, or since the last state with `markDamage` (`fromMark`; `seconds` wins). A hit a shield or `damageTaken: 0` ignored never counts (the original `ReceivedPercentageDamage`) |
| `damageTakenPoints` | the same, counted in health points (the original `ReceivedDamage`) |
| `playerInArc` | the nearest player is between `arcFrom` and `arcTo` degrees clockwise from the unit's nose (-180 to 180; `arcFrom` above `arcTo` wraps behind it; both 0 = any side) and no farther than `value` (0 = any distance) (the original `EnemyWithinArc`; `not` = `EnemyNotWithinArc`) |
| `playersNear` | at least `count` (1 when missing) live players are within `value` units (the original `EnemyNear`). `not` = fewer |
| `turned` | the unit points within `value` degrees of the heading a `hold` state turns to (`facing`: `random`, `away` or `player`), or of the heading a `dash` locked when it started. In a state with no heading of its own it is the same as `facingTarget` |
| `summonerInState` | for a summoned unit: its summoner's AI is in the state named in `state` right now (the Bomb Kitten's bombs go off when the kitten starts its next round). False when it has no live summoner |
| `summonerDead` | for a summoned unit: its summoner is dead or gone (a wreck playing its death counts as dead). False while the summoner lives, and for a unit nobody summoned. It reads no `value`. With `"not": true` it is "the summoner is still alive" |
| `summonInState` | a live unit this unit summoned has its AI in the state named in `state` right now; optional `unit` looks only at that kind. It reads no `value`. False when none is alive (Jinn fires another gun while his Flame Disc is open: `raijin_ai`, states `p2b_disc` and `p2b_disc_open`) |
| `summonsAtMost` | the units this unit summoned that are still alive number at most `value` (0 = all dead). Optional `unit` and `role` count only that kind |
| `siblingsAtMost` | for a summoned unit, the other live units its summoner summoned number at most `value`. Optional `unit` counts one summon type. True when this unit was not summoned |
| `siblingWithin` | for a summoned unit, another live unit its summoner summoned (of the type in `unit`, when set) is at most `value` units away, center to center. A unit gone down does not count. False when this unit was not summoned |
| `visited` | the state named in `state` (a state of this AI) has started at least once in the unit's life. With `not`, a transition that runs once: Kai's health breakpoints are `healthBelow` 0.75 and not `visited` `punish_75` |
| `legsDone` | this many zigzag dashes have finished in the state, a path has reached this many points, or a `steps` move has finished this many straight steps. It resets when the state starts |
| `chance` | random: `value` is the probability per second |
| `outsideRoom` | the unit is more than `value` units outside the room it was placed in (0 = as soon as it crosses the edge). A unit with no room (the open world) is never outside; the simulator uses a square of 30 by 30 units around where the unit was born |
| `routeDone` | a route flown once (`routeStops`) has reached its last point and the unit has stopped there. False while it is still on the way, and for a unit that is not flying a route. It reads no `value`. The simulator never finishes a route |
| `outsideArena` | the unit is at least `value` units past the edge of the square the server holds units in (0 = as soon as it reaches it; negative = that many units before it): in the open world the arena square of `enemies.json` (`arena`, 40 units from its middle), in a dungeon the unit's room. Only a unit on a `course` gets past it, as nothing else is let out (Kai's Tidal Destroyers vanish there, `kaijugiantlefty_ai`). In the simulator the square is 40 units around where the main unit was born | `value` |
| `summonerWithin` | for a summoned unit: it is at most `value` units from its summoner, center to center. False while the summoner is dead or gone and for a unit nobody summoned (Jinn's small Flame Discs circle tight again when they are back at their disc) |
| `summonerBeyond` | for a summoned unit: it is more than `value` units from its summoner, center to center, wherever the summoner stands. False while the summoner is dead or gone and for a unit nobody summoned. Use it to end a run at a distance from a boss that may be anywhere in the open world: `outsideArena` there is the fixed square of `enemies.json` around the world's middle (Kai's Tidal Destroyers: 40) |
| `recentlyHealed` | the unit got health back, or gave health to another unit (a repair drone), in the last `value` seconds. The simulator counts the unit's own heals; it has no ally to heal |
| `signaled` | for a piece of a formation: the formation is telling it the word named in `signal` right now (a `signal` link of the formation file). With `"not": true` the signal stopped. It reads no `value` |
| `receive` | another unit told this one the word in `name` in the last 5 seconds (a `send` action), or the unit's formation is telling it that signal. The transition that hears it uses it up. It reads no `value` |
| `nearMarker` / `farMarker` | a marker named `name` is within / the nearest one is beyond `value` units (`99` = "it exists"). `_HOME_` is where the unit was born; a `$` in the name stands for this unit's own key. `farMarker` is false when there is no such marker |
| `variableBelow` / `variableAtLeast` / `variableEquals` | the variable `name` of this AI (0 until an action sets it) against `value` |
| `typeNear` | at least `amount` (default 1) other live units named `unit` are within `value` units; `countable` skips what the game does not count as a kill; units the game hides from AI are never seen. With `"not": true`: none (the original `NoTypeNear`) |
| `allyNear` | the same for any other enemy unit (`unit` limits the kind) |
| `buffedEnemiesNear` | at least `amount` (default 1) live players within `value` units carry a buff of the game: any buff, or the one in `name` (the ids `/buffs` lists). The server reads each pilot's account at most once a second; the simulator's one player carries the buffs a state's `giveBuffs` gave it. With `"not": true`: nobody near has it |
| `nearParent` | the unit that summoned this one is alive and within `value` units. For "farther than" use `summonerBeyond` (the original `FarParent`) |
| `childrenBelow` / `childrenAtLeast` | the live units this one summoned (`unit` limits the kind, `countable` skips the uncounted ones) number below / at least `value` |
| `descendantsBelow` / `descendantsAtLeast` | the same for the units it summoned, the ones they summoned and so on |
| `familyBelow` / `familyAtLeast` | the same for the whole summon family: everything that came from the same first unit, not counting this unit |

`move.waveAngle` (0 to 80 degrees, 0 = off) and `move.wavePeriod` (seconds for one swing, default 4) make the heading of the moves that fly toward a point (`orbit`, `orbitLeader`, `approach`, `straight`, `wander`, `flee`, `home`, `path`) swing to each side of the straight line, so the unit flies a snake; a formation chain follows the head's path, so a swaying head draws a swaying body (the Catipede, `centipede_ai`). `move.curve` is the turn rate of `arc`. `move.facing` is the heading of `hold` and the heading a `dash` locks when the state starts.

`move.points` is one `{x,y}` (or `[x,y]`) per vertex, relative to where the unit was born. The launcher edits them as one `x y` per line. `move.topSpeed`, when set, replaces the unit's own top speed for that state (a unit whose game data says 0 can still move). `move.minSpeed` (units per second, 0 = the unit's own) is the slowest the unit flies in that state: it replaces the unit's own minimum speed, so a slower move or a sharp turn goes at it (`hold` stays still); `move.turnRate` (degrees per second, 0 = the unit's own) replaces its turn rate, `turnMult` still multiplies it; `move.avoidance` (1 = as every unit, 0 = it flies through the others, 2 = twice as hard) scales the push from units closer than 4 units, on the server only (the original `minSpeed`, `maxTurnRate` and `SetAvoidance`). `move.spinRate` turns the body by itself: on `hold` the unit stays put and spins; on `path` and on a locked orbit the unit slides straight to the point while the body turns (`AiMotion.Slide`). `move.faceForward` on a locked orbit faces along the circle, the way the center turns. `move.revolve` (degrees per second, 0 = off) makes a locked orbit go around by itself, on the side of `spin`, whatever way the center turns, so units that start evenly spread stay so; `move.closeSeconds` moves its circle evenly from where the unit is when the state starts to `distance` in that many seconds; `move.closeRate` (units per second) does it at a pace instead, whatever the distance, so states in a row with the same number go on as one (it wins over `closeSeconds`); `move.revolveTo` takes the turn evenly from `revolve` to that many degrees per second while the circle closes (Jinn's small Flame Discs spiral into their disc faster and faster, `raijinringminion_ai`, state `p2_inward`); with `move.steady` true it flies that spiral at one speed instead, its length divided by `closeSeconds`, aimed one tick ahead so the next state goes on without a stop, and `revolve` turns only during those seconds: it ends `revolve` x `closeSeconds` degrees round and stays there (Kai's bubbles, `kaijububblemedium_corner_ai`). `move.arc` (degrees, 0 = the whole circle) on a locked orbit makes the units of one kind its summoner made share that many degrees of the circle, evenly from end to end, in the order they go round it when the state starts, with the gap centered behind the center (on a circle that `revolve`s the arc is centered where the units are, and their order is counted from one of them, so units that start the state a tick apart never take one place): five on 180 are a "C", 45 degrees apart; they move to those places in `closeSeconds` and `revolve` turns the C round (Jinn's small Flame Discs, `raijinringminion_ai`, state `orbit_c`). A locked orbit follows a center that moves (it aims where the center will be), so its units keep their circle around a boss that flies. `move.accel` (units per second each second, 0 = the usual rule: 1.5 x the top speed, 3 x on a slide, at least 3) is how fast the unit gains or loses speed in that state (Kai's Tidal Destroyers, `kaijugiantlefty_ai`). `move.absolute` true on a locked orbit keeps the circle around where its center was when the state started, wherever the center goes, even if it dies; states like that in a row around the same place keep the center of the first one. With `arc` and no `revolve` its units then take fixed places on the map, in the order they were summoned (Jinn's pentagon, `raijinringminion_ai`, states `p3_launch` and `p3_pentagon`). `move.loop` false stops a path at the last point. `move.arriveSeconds` (0 = off) makes a path take exactly that many seconds from where the unit is when the state starts to its last point, at an even pace, and stay there (`speed`, `topSpeed`, `accel` and `loop` are not read): `[[0, 0]]` brings the unit back to where it was born (`raijin_ai`, state `p3_invulnerable`). Path `points` are `[x, y]` or `{"x","y"}`, relative to where the unit was born. Zigzag `pause` and `jitter` apply between dashes only. Summon `place` `around` is the same ring as `ring`.

### World awareness: actions, packs of states and the home leash

Everything here is optional; a file without it runs as before. The conditions and the move are in the tables above; the design is in `docs/enemy-ai.md` (World awareness).

A state may have `actions`, a list run in order when the state starts (or `delay` seconds after, if the unit is still in the state):

| `do` | fields | what it does |
|---|---|---|
| `setMarker` | `name`, `angle`, `distance`, `seconds` | puts a named point in the world, `distance` units away at `angle` degrees clockwise from the nose (0 and 0 = on the unit), for `seconds` (0 = until removed or the unit is gone) |
| `removeMarker` | `name` | takes away every marker of that name |
| `setVariable` / `addVariable` / `subtractVariable` | `name`, `value` | changes a variable of this AI |
| `send` | `name`, `to`, `radius`, `unit` | tells a word to `parent` (default), `children`, `family`, `near` (within `radius`, 30 by default), `room` (the room; in the open world within `radius`, 60 by default), or to the map script (`entrances`, `exits`); `unit` limits who hears it |
| `killChildren` / `killDescendants` / `killFamily` | none | the units of that part of the summon tree vanish (no explosion, XP or loot) |

A behavior file may carry `states` (a pack of states, no move of its own); an AI lists the pack ids in `includeStates` and gets those states under their own names. A pack state's transition to `$initial` goes to the AI's first state. The packs shipped in `behaviors\original\` are the original game's named states: `goinghome`, `goinghome_shielded`, `goinghome_groupleader`, `goinghome_die`, `deactivation_groupleader`.

The **home leash** needs no file field: a unit the game gives a `maxHomeDistance` goes back when pulled farther than that (times `world.json` `enemies.homeLeash`) from where it was born. An AI with a state called `goinghome` is sent there; any other AI gets the engine's return home (the original `goinghome`). See `docs/enemy-ai.md`.

## Formations

`formations\<id>.json` (a `world` or `dungeons\<dungeon>` subfolder groups it like the brains). A formation is not an AI: each piece still
has its own AI. The Formation tab of the launcher edits these files.

```json
{
  "format": 1, "id": "centipede", "name": "centipede", "bindToUnit": true,
  "leader": { "unit": "centipede01", "ai": "centipede_ai" },
  "spacing": 1.7, "members": [], "links": [], "points": []
}
```

- **`bindToUnit`**: `true` binds the formation to the leader's unit, so every enemy of that unit is born with it, whatever its AI, in the
  open world, a dungeon, a map script, a wave or a summon (the train, the Sergeant Pup, the Five Star). Only a unit type's
  `"formation": "none"`, a biome's *No formation* or an AI picked for the unit on a biome leaves it out. `false` waits until an AI, a map
  or a biome names the file (the Ambassador body, the spirit vessel example). Do not both bind a formation and summon the same pieces
  from the AI. In an open-world group, what a formation is born with is not picked as an escort too, and a group with no leader that
  holds a train's cars is that train. The unit limit never cuts a formation: once the leader is made, every piece is.
- **Members** (`members`): `unit`, `ai` (empty = that unit's own AI), `role`, `count` and a `place`. A member with a `count` above 1 has no
  piece called by its own id: its pieces are `m1#1`, `m1#2`... Places:
  - `chain`: behind, along the path the leader already flew; `distance` is how far that piece, and each copy of its `count`, sits
    behind the one in front (0 uses the file's `spacing`).
  - `slot`: x to the right and y in front of the leader, bolted on.
  - `follow`: the same offset, but the piece flies toward an area around it and may stop to settle, so a moving point does not make it
    loop (the Sergeant Pup's pods).
  - `ring`: `count`, `radius`, `spin`, `angle`; a ring with `count` 1 repeated at 30 degrees is a clock face; with `"relative": true`
    the ring is held to the leader (the angle counts from its nose and the pieces face the way it faces).
  - `points`: on the formation's `points` (x to the right, y in front of the leader), with a `motion`: `patrol` (vertex to vertex,
    `pause`, `speed`, `spin`), `fixed`, `toward` or `orbit` (`orbitRadius`); `point` empty plus `count` spreads the copies over the vertices.
  - `free`: flies its own AI.

  Glued pieces (`chain`, `slot`, `ring`, `points`) do not fly the move of their AI: the formation places them and the AI only shoots. A
  state with `move.leavePlace` makes a piece fly its move by itself until a state without it begins. A member with `"summoned": true` is
  not born with the leader: a summon line of the leader's AI with the place `member:<id>` creates it later and it joins the formation.
- **Links**, one row each: `shield` while some piece is alive (`whileAlive`, `whileRole`, `whileAnyAlive`; the shielded piece takes no
  damage; an empty `effect` means no bubble, `effect` names the look), `killAll` when `when.died` dies, `killBehind` (the Catipede: only
  the pieces behind the dead one; `died: "any"` hears every piece and the leader), unshield the next shield when a role is first alive
  under a health fraction (`when` `role` `firstAlive` `healthBelow`, `do.unshield: "next"`), `heal`, and `signal`
  (`{"signal": "laser", "to": ["n12"], "inState": [...]}`: tells the pieces of `to`, member ids or `role:<name>`, the word while the link
  holds; their AI reads it with the `signaled` condition, so one AI serves a whole ring whose pieces act one after another).
  `killAll` and `killBehind` take `delay` and `delayMax` (each piece rolls its own time between them: `"do": {"kind": "killAll",
  "delay": 0.5, "delayMax": 1.5}`). A link that says `died: "m1"` for a counted member never fires: name one of the numbered pieces,
  or use `any`. The Formation tab's Problems list and the server log (`formation: ...`) report a link that names a piece that is not there.
- **States** (`states`, `start`): the formation changes as a whole, on its own clock (its age). Without them it behaves the same all the time.

  ```json
  "start": "hold",
  "states": [
    { "id": "hold", "duration": 10, "next": "turn" },
    { "id": "turn", "duration": 4, "next": "hold", "turn": 420, "ease": true }
  ]
  ```

  | Field | Meaning |
  |---|---|
  | `id` | the name links and other states use |
  | `duration` | seconds the state lasts; 0 (or no field) has no end of its own, only a link changes it |
  | `next` | the state that follows; empty = the next in the list, and the first after the last |
  | `turn` | degrees every `ring` piece advances around the leader during the state, clockwise; the advance is kept (420 leaves the ring 60 degrees further round) |
  | `spin` | degrees every glued piece turns on itself during the state (360 ends facing as before) |
  | `push` | map units the `ring` pieces move away from the leader during the state (negative = closer), by role: `{"first": 1.7, "second": 2.9}`, `"*"` = every ring piece; kept when the state ends. A ring piece born with a tiny `radius` (0.1) appears on the leader and a push brings it out |
  | `ease` | `true` = the turn, the spin and the push start and stop gently |

  `start` is the state the formation is born in (empty = the first). A link takes `"inState": ["turn"]` to count only in those states
  (outside them a health line waits, while a death is not heard later) and `"do": {"state": "turn"}` sends the formation to a state when
  the piece in `when.died` dies (`any` = each piece that dies), or when the piece in `when.member` (else the first living one of
  `when.role`) is down to `when.healthBelow`. `"when": {"leaderState": "spread"}` fires once when the leader's AI enters that state: the
  AI holds the conditions (time, distance, health), the formation the movement, and the same AI state can carry the `member:<id>` summon
  line of the pieces that join at that moment. The pieces that are left carry on after the leader dies.
- The old `formations.json` next to the server is still read; a file in this folder wins for the same leader unit.

## Sharing

In the launcher: **Export...** writes one file holding the AI and the behaviors it uses
(`"kind": "steambirds-ai-package"`); **Import...** adds what a shared file holds (a package, or a single brain or behavior
file) without overwriting anything of yours: a file with an id that already exists gets a new id. Or just copy the `.json`
files between `ai\` folders. Deleting in the launcher moves the file to `server\_backup\ai-<date>`.

## What the server does with it

The AI decides where the unit flies, how fast, whether it shoots, with which guns and how fast; the server still does the
rest (turning limits, accelerating, room walls, separation between enemies, gun arcs and bursts, damage, XP, loot). A unit
with an AI ignores `aggroRadius` and `preferredDistance` (the AI says when to fight) and the `behavior` field, except in a
state that uses the `builtin` move. See
`docs\enemy-ai.md` for the code map.
