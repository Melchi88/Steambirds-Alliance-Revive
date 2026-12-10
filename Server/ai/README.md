# Enemy AI files (`ai\`)

Every enemy AI and every behavior is **its own `.json` file**, so they can be edited by hand, copied, shared and loaded as
needed. The launcher's **Enemy AI** tab edits them and simulates them (with the art and guns of any game unit); the server
reads this folder by itself whenever a file changes (new enemies use the new version).

```
ai\
  behaviors\<id>.json                 a shared BEHAVIOR: one way of acting (how to move, how to shoot, what happens on contact)
  brains\
    generic\<id>.json                 AIs that work for any unit (the generic_* ones and other all-round AIs)
    world\<id>.json                   AIs made for units of the open world
    dungeons\<dungeon>\<id>.json      AIs made for units of one dungeon (arena, ice, ... and tutorial: the tutorial is a dungeon)
  formations\<id>.json                who is born with a leader, where they sit, and the shield / death / heal links
```

A **formation** is not an AI. The leader's AI names it with `"formation": "<id>"`. Pieces that are glued (chain, slot, ring) do not fly; their AI only shoots. A formation with `"bindToUnit": true` also attaches when the leader's AI is generic (the train, the Sergeant Pup, the Five Star). `"bindToUnit": false` waits until an AI names the file (the Ambassador body, the spirit vessel example). A member with `"summoned": true` is not born with the leader: a summon line of the leader's AI with the place `member:<id>` creates it later and it joins the formation (see *Summons*). A member `place` of kind `chain` follows the path the leader already flew. `distance` is how far that piece, and each copy of its `count`, sits behind the one in front; 0 uses the formation `spacing`. A member `place` of kind `ring` with `count` 1, repeated at 30 degrees, is a clock face. The Formation tab of the launcher edits these files. The old `formations.json` next to the server is still read; a file in this folder wins for the same leader unit.

An **AI** is a state machine whose states act like behaviors and change to each other. Its **origin** is the folder it lives in. The server and
the launcher read every folder inside `brains\` (and `behaviors\`), so a file can be moved between them; the id (the file name) must be
unique across all of them (a second file with the same id is ignored and reported).

- **`units`** (in the AI file): the game units the AI was made for (the `template` of a unit type, e.g. `"units": ["swarmboss"]`). The editors
  offer an AI only to those units. An AI in `brains\generic` works for any unit and its `units` list is ignored. The launcher never changes, renames, moves or deletes a generic AI: editing one makes a new AI for the selected unit (`new_<unit>_ai`, in the folder of that unit).
- **Behaviors** live in two places: as files in `behaviors\` (any AI can pick them), or **embedded** in the AI file, in a
  `"behaviors": [ { "id": "...", "move": { ... } } ]` list: only that AI's states can pick an embedded behavior (it wins over a file with the same id). The launcher names an embedded behavior `<ai id>_<name>` (the prefix follows when the AI is renamed and goes away when the behavior is saved in `behaviors\`), and the library reports an error when an embedded behavior has the id of a behavior file.

The **file name is the id** (lowercase letters, digits and `_`) **and the only name** of an AI, a behavior or a formation: the `"name"` inside the file is always the same text (the launcher writes it on every save, rename, copy and import, and shows only the id; the server ignores it). Renaming a file in the launcher also changes every place that names it: the `ai` and `formation` of unit types (`enemies.json` and every map), the enemies of `world-enemies.json`, the formations and the AIs that summon it. An `"ai"` written as a path such as `"generic/generic_chase"` also works, only the file name counts. A unit type uses an AI with `"ai": "<id>"`, in
`enemies.json` or in the `types` of a map (map editor: *Units → Enemy AI*). **Every unit runs an AI:** a type without `ai`
(an old or community map) gets `generic_<behavior>` of its old `"behavior"` field (`generic_chase` when it has none). The maps and
`enemies.json` shipped here already name their AI and no longer have the `behavior` field. The `generic_*` AIs (`generic_chase`, `generic_circle`, `generic_charge`, `generic_turret`, `generic_patrol`, `generic_escort`, `generic_idle`,
`generic_fixed`, `generic_kamikaze`, `generic_mine`, `generic_route`, plus `generic_orbit_leader`, which circles the group leader) are the old built-in flights as one-state AI files (`builtin` move), one per
old behavior, so no unit lost its movement. They still use the type's `aggroRadius`, `preferredDistance` and, for bombs and mines, `contactRadius`.
In a `builtin` move an empty `builtin` name means the type's old `behavior`; the shipped boss AIs name their flight themselves. A boss with **phases** is an AI with a state per phase (see *Summons, shield, look and phases*).
`/brains` in the game chat lists what the server loaded; problems of a file go to the server log (`[ENEMY] ai: ...`).

Files accept `//` comments and trailing commas. Unknown fields are ignored (and kept by the launcher when it saves).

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
| `orbit` | goes to a circle around the player and goes around it; far away it approaches in a straight line | `distance`, `deviation`, `speed`, `farSpeed`, `farFactor`, `spin` |
| `orbitLeader` | goes to a circle around the leader of its group (open world groups: the unit the site created first as leader) and goes around it; without a leader it circles the player on a wider circle. Server only: the simulator has no leader, so it shows the player circle | `distance`, `deviation`, `speed`, `farSpeed`, `farFactor`, `spin` |
| `approach` | flies at the player, aiming a little ahead of where the plane is going | `speed`, `lead` |
| `straight` | keeps flying where it points (a pass through the player) | `speed` |
| `wander` | random points around where it was born | `distance` (radius), `interval`, `speed` |
| `hold` | does not move; with `face` it turns to look at the player (a turret). `facing` says where it turns: `player`, `away` (its back to the player) or `random` (a new heading each time the state starts; the `turned` condition waits until the unit points there). With `spinRate` it turns around by itself | `face`, `facing`, `spinRate` |
| `arc` | flies forward on a heading that keeps turning, `curve` degrees a second (0 to 360) to the side `spin` picks (1 right, -1 left, 0 tosses a coin each time the state starts), from the heading it has when the state starts. A summon line on a timer (`every`) in the same state leaves a trail of units along the arc (the Bomb Kitten's bombs) | `curve`, `spin`, `speed` |
| `flee` | flies away from the player | `speed` |
| `home` | goes back to where it was born and circles there | `speed` |
| `path` | flies through `points` (each one relative to where the unit was born) and starts again | `points`, `speed`, `loop` |
| `zigzag` | flies toward the player, swapping side | `deviation`, `interval`, `speed`, `pause`, `jitter` |
| `steps` | straight steps of `distance`, then a turn, and the same again. The path does not follow the player, and the body faces along the step, never toward the player. It is born facing up the map unless a placement gives it a rotation. A gun that aims still tracks the player on its mount. `shape` is `square` (90°), `hexagon` (60°), `triangle` (120°), `octagon` (45°), `grid` (90°, left or right at random) or `custom` (`angle` is the turn). `spin` 1 turns right and -1 turns left, so the closed shapes close; on `custom`, 0 alternates. It stops at the corner until the body has turned (`pause` adds extra seconds). A summon line with `"on": "corner"` appears at each corner | `shape`, `distance`, `angle`, `spin`, `pause`, `speed` |
| `builtin` | the server's own flight (`chase`, `circle`, `charge`, `turret`, `route`, `kamikaze`, `patrol`, `escort`, `fixed`, `idle`) runs the unit | `builtin` (empty = the unit type's `behavior`), `speedMult` |

`builtin` keeps the old flight of a unit (a boss that circles, charges or flies its route) while the states change everything
else. With it, the unit type's `aggroRadius` still decides when it wakes (as without an AI), and `speedMult` multiplies the
unit's own speed (1.2 = a fifth faster). The launcher's simulator only approximates these flights.

`speed` is a fraction of the unit's top speed (1 = top speed; the unit type's `speedMultiplier` applies).
`spin`: 1 clockwise, -1 counter-clockwise, 0 random per unit. `lead` and `interval` are seconds, `distance` is in units.

### `fire`

`enabled` (shoots or not), `guns` (gun mounts that shoot, empty = the unit type's), `rateMult` (fire rate multiplier),
`range` (0 = the gun's own range), `aimLead` (empty = the unit type's value), `always` (`true` = shoots all the time, with or
without a player in range or in the room; `range` is not read. With a player it still aims at them; with none, or with the
player outside a gun's arc, the shot leaves along the mount. A unit that is asleep still does not shoot).

### `contact`

`explodeRadius`: the unit blows up (no XP, no loot) when a player gets this close. `0` = never.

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
(`berserker.json` shows both). It may also have `becomes` (with `becomesAi` and `becomesState`: when the state starts the unit is swapped, in place, for another unit that runs that AI from that state; as the **first** state it is a swap at birth, so a unit is born as another one: the open-world `pufferfish` is born as `pufferfishpre` running `puffer_small`, which swells back into `pufferfish` at 3 units; the health fraction, place, heading, id, summons and formation are kept, the client sees the old unit vanish and the new one appear a quarter of a second later), `selfDestruct` (the unit explodes when it enters the state: a fuse),
`message` (chat text), `bark` (a speech key of the client) and `emote` (an icon over the unit's head for about 5 seconds: a
quick chat id of the game; `Enemy_Exclamation` is the red "!" the original enemies showed when they noticed a player, the
others are the players' emotes, `AiCatalog.Emotes`; the id is case sensitive in the game).

Two states of one AI never share an `id`, and case is ignored (`attack` and `Attack` count as the same name): the library
reports two such states as an error (`AiCatalog.StateIdComparer`). The launcher never makes them: *Add* picks a free name
(`state`, `state_2`...), *Duplicate* names the copy `<id>_copy` (then `<id>_copy_2`...) and a rename to a name in use is refused.
A transition's `to` and `initial` must match a state's `id` exactly.

`killSummonsOnDeath` (top level of the AI, default `false`): when the unit that runs this AI dies, every unit it summoned (from
any state, formation pieces it summoned with `member:` too) dies `killSummonsAfter` seconds later (0 = at once). They blow up
like a self-destruct: no XP and no loot. The clock of each summon starts the first tick its summoner is seen dead (gone, or a
death wreck).

Other top-level fields of the whole AI (every state, every map; the launcher's **Life and death** tab):

| field | what it does |
|---|---|
| `firstShotDelay` | seconds after the unit appears before its first shot. Missing keeps the unit type's own `firstShotDelay` (default 1.5); 0 shoots at once |
| `durationSeconds` | the unit blows up this many seconds after it is first awake (0 = lives until it is killed). It counts as a death: the `deathSummons` and the map's `onDeath` happen |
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
| `summons` (list) | one line per kind of unit: `unit`, `ai`, `role`, `place`, `count`, `every`, `max`, `distance`, `angle`, `facing`, `turn`, `on`. `place` is `here` (on the summoner, facing up the map), `near` (a random point within `distance`, most of them close to the summoner; 0 stays on the summoner), `random` (a random point anywhere inside a circle of radius `distance`, spread evenly; 0 means 5), `behind`, `front`, `left`, `right`, `ring` (on the circle of radius `distance` around the summoner, in fixed slots: the circle is cut into `max` equal slots, or `count` slots when `max` is 0, and each new unit takes the first slot no live unit of the line holds; `angle` is where slot 0 sits on the map, 0 = up, clockwise; `around` is the old name), `point:<formation>/<point>` or `member:<id>`: the units take the next free places of a **summoned piece** of the unit's formation (`"summoned": true` on a member of the formation file) and belong to the formation from then on (shields, kill-all and heal links, the formation places them). With `member:` the `unit`, `ai` and `role` may be empty: the piece names them. `on` is empty or `timer` (when the state starts, then every `every` seconds) or `corner` (once each time a `steps` move finishes a straight step). `facing` is the heading the new units are born with: empty (their own default: facing the player, or up the map for a fixed pattern and for `here`), `same` (the summoner's heading), `away` (straight out from the summoner), `toward` (at the summoner) or `map` (`turn` is the heading itself, 0 = up); `turn` is added to the first three. |
| `summon` | unit type called when the state starts: a type of `enemies.json` or of the map the unit is in (a dungeon map's own `<map>/<type>` is tried first) |
| `summonCount` | units each time, 1 to 10 (default 1), placed behind the summoner; they join its group and room |
| `summonEvery` | seconds until it summons again while the state lasts (0 = only when the state starts; at least 0.5) |
| `summonMax` | no new summons while this many of its own summons are alive (0 = no limit) |
| `shield`, `shieldSeconds` | the unit ignores all damage; for `shieldSeconds`, or the whole state when it is 0 |
| `shieldEffect` | client effect (`statefulEffects`) shown while the shield is up (empty = `tankShield`) |
| `effect` | client effect the unit shows from this state on (empty = keeps what it has) |
| `homing` | `"on"` / `"off"`: homing bullets from this state on (empty = keeps what the unit has) |
| `graphX`, `graphY` | where the launcher's graph view draws the state (the server ignores them) |

A **phase** is just a state that a `healthBelow` transition leads to. Phases crossed at once (a big hit) all happen, in order.
`dungeon_ice_iceboss.json` (a chain of five phases that summon), `dungeon_sneezy_sneezy.json` (a shield and other guns) and
`tutorial_boss.json` are examples; the 24 bosses of the shipped maps use this (the old `phases` of a unit type are not read
any more). Fire rate and guns of a phase are the state's `fire.rateMult` / `fire.guns`; its speed is `move.speed` (or
`move.speedMult` for `builtin`); its message and speech are `message` / `bark`.

`transitions` are checked **in order, every tick**; the first one whose `when` conditions are **all** true changes the state
(for "or", write two transitions; no `when` = always). A transition with `"not": true` on a condition means the opposite.

| condition `type` | true when |
|---|---|
| `always` | always |
| `timeInState` | `value` seconds passed in the state (with `max`, a random time between `value` and `max`, rolled each time the state starts) |
| `playerWithin` / `playerBeyond` | a player is closer / farther than `value` units (false when there is no player) |
| `hasTarget` | a live player exists |
| `healthBelow` / `healthAbove` | health fraction is at or under / over `value` (0–1) |
| `recentlyHit` | the unit took damage in the last `value` seconds |
| `facingTarget` | the player is inside `value` degrees in front of the unit |
| `turned` | the unit points within `value` degrees of the heading a `hold` state turns to (`facing`: `random`, `away` or `player`). In a state with no heading of its own it is the same as `facingTarget` |
| `summonerInState` | for a summoned unit: its summoner's AI is in the state named in `state` right now (the Bomb Kitten's bombs go off when the kitten starts its next round). False when it has no live summoner |
| `summonsAtMost` | the units this unit summoned that are still alive number at most `value` (0 = all dead). Optional `unit` and `role` count only that kind |
| `siblingsAtMost` | for a summoned unit, the other live units its summoner summoned number at most `value`. Optional `unit` counts one summon type. True when this unit was not summoned |
| `legsDone` | this many zigzag dashes have finished in the state, a path has reached this many points, or a `steps` move has finished this many straight steps. It resets when the state starts |
| `chance` | random: `value` is the probability per second |

`move.waveAngle` (0 to 80 degrees, 0 = off) and `move.wavePeriod` (seconds for one swing, default 4) make the heading of the moves that fly toward a point (`orbit`, `orbitLeader`, `approach`, `straight`, `wander`, `flee`, `home`, `path`) swing to each side of the straight line, so the unit flies a snake; a formation chain follows the head's path, so a swaying head draws a swaying body (the Catipede, `centipede_ai`). `move.curve` is the turn rate of `arc`. `move.facing` is the heading of `hold`.

`move.points` is one `{x,y}` (or `[x,y]`) per vertex, relative to where the unit was born. The launcher edits them as one `x y` per line. `move.topSpeed`, when set, replaces the unit's own top speed for that state (a unit whose game data says 0 can still move). `move.spinRate` turns the body by itself: on `hold` the unit stays put and spins; on `path` and on a locked orbit the unit slides straight to the point while the body turns (`AiMotion.Slide`). `move.faceForward` on a locked orbit faces along the circle, the way the center turns. `move.loop` false stops a path at the last point. Path `points` are `[x, y]` or `{"x","y"}`, relative to where the unit was born. Zigzag `pause` and `jitter` apply between dashes only. Summon `place` `around` is the same ring as `ring`.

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
