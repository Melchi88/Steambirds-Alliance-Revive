# Map scripts (`"script"` in a map file)

Last reviewed: 20/12/2026.

Compiled and checked with a simulated host (the whole tutorial script runs from the first rule to the exit portal). The walker tutorial script was played in the game, from the hangar to the exit portal. The tutorial maps and the Map Maker catalogs have a `script`; dungeon maps can use the same engine, but none of the shipped dungeons has a `script` section yet.

A map file holds not only the floor and the points but also **what happens in it**: which units appear, who wakes up when, who says what,
which gates unlock. Before, the walker tutorial's script was C# code (`Tutorial.Script.cs`); now it is the `script` section of
`Server\maps\tutorial_walker.json`, run by a shared engine. Any dungeon map can have a `script` too: the dungeon server runs it next to
its own rooms, waves and bosses.

Code: `Server\Scripting\MapScript.cs` (the file format and the check of every name), `MapScriptRunner.cs` (runner, spawns, jumps),
`MapScriptRunner.Logic.cs` (conditions and actions). The two hosts are `Tutorial.Host.cs` and `Dungeons\DungeonServer.Script.cs`.

## Shape

```json
"script": {
  "speakers": { "instructor": "sergeant", "boss": "bosscat" },
  "stages":   ["hangar", "anteroom drones", "..."],
  "completeWhen": "boss_defeated",
  "spawns": [ ... ],
  "rules":  [ ... ],
  "steps":  { "1": { ... } }
}
```

Everything refers to things of the **same map by name**: `points`, `groups` (of points), `areas`, `lines`, `gates` (by their `name`) and
`checkpoints`. The server checks every name when it reads the file; a typo is an error in the log (`[MAP] ERROR ... script: ...`) and the
previous good version of the map stays, instead of a script that silently stops.

## Spawns

Units that appear. By default they are made when the script starts (`"when": "start"`); `"when": "manual"` waits for a `spawn` action.

| field | meaning |
|---|---|
| `name` | what a `spawn` action calls it |
| `type` | unit type (the map's `types` in a dungeon, `enemies.json` or the tutorial defaults otherwise) |
| `id` | alias of the unit (a single placement): speech, `dead`, `failed`, `guide` and `atUnit` talk about it |
| `group` | group name: `wake`, `quiet`, `remove`, `cleared`, `alive`, `awake` use it. A boss's summons join its group |
| `point` / `points` / `ellipse` | where: one point, every point of a group, or a ring: `{center, count, opening, radiusU, radiusV, startDegrees, faceCenter}` |
| `atUnit` | with `point`: appears where that alias was last seen (the boss wreck); the point is the fallback |
| `area` | area the AI of the unit flies in |
| `asleep`, `wakeRadius` | waits idle until the script wakes the group, a player gets within `wakeRadius` (0 = never) or one of them is hit |
| `invulnerable`, `rot` | optional overrides |

## Rules

`{ "id": "...", "when": <condition>, "do": [ <action>, ... ] }`. A rule fires **once**, the first time its condition is true (no `when` =
on the first tick). Rules are checked in file order every 0.1 s.

### Conditions

Every field that is set must be true (AND). `any` is an OR of conditions, `all` an AND, `not` the opposite.

| field | true when |
|---|---|
| `line` | the furthest live player is at or past `lines[name]` |
| `done`, `afterSeconds` | the rule has fired (with `afterSeconds`: that long ago) |
| `unless` | the rule has NOT fired |
| `gateOpen` | the gate is open |
| `gateNear` `{gate, distance}` | the gate is unlocked and closed and a player is within `distance` tiles of it |
| `cleared` | the group was spawned and nothing of it is alive (a unit that could not be created counts as gone) |
| `alive` / `aliveAtMost` `{group, count}` | some / at most `count` units of the group are alive |
| `dead` / `failed` | the unit with that `id` was created and is gone / could not be created |
| `awake` | somebody in the group is awake (or nobody is waiting) |
| `within` `{point, radius}` | a live player is within `radius` units of the point |
| `roomCleared`, `typeDead` | dungeon maps: a room of `encounters` is cleared / a type of `types` has died |
| `heard`, `heardWithin` | a unit told the script this word: an enemy AI action `send` aimed at `entrances` or `exits` (`Enemies.ScriptHeard`). True from then on, or only for `heardWithin` seconds after the last time (0 = any time since the dungeon began). The word is spelled as the AI file spells it, without case. A boss that tells `phase2` can close a door or call a wave: `{ "heard": "phase2" }` |

### Actions

One verb per action. Any action may have `delay` (seconds), `if` (a condition, checked when it runs) and `unless` (a rule that must not have fired).

| verb | what it does |
|---|---|
| `say` (+ `by`, `byGate`, `portrait`, `mode`) | speech key of the client (`Texts/bark`); `by` = alias or group (default `instructor`); `byGate` = the unit of a gate; `mode` `dialog` (default: portrait, bubble and chat line) or `bubble`. The portrait comes from `speakers` |
| `chat` | text in the chat |
| `sound` | plays a sound of the game for the players of the session (`ClientPlayAudio`; a name of the game's audio bank, e.g. `Stinger Mission Objective`; see `docs/admin-tools.md`) |
| `guide` (+ `who`, `seconds`, `until`) | the guide unit (alias `instructor`) goes to a point for `seconds`, or until the rule `until` fires |
| `wake` (+ `stagger`) | wakes a group; with `stagger` one unit every that many seconds |
| `quiet` | the group goes back to waiting |
| `area` | the room the AI flies in from now on |
| `stage` | step number for the log and `/step` (`stages` list) |
| `unlock` / `open` (+ `explode`) | a gate starts taking damage / is opened |
| `spawn` | makes the units of a `manual` spawn |
| `remove` (+ `explode`) | removes a group (explode = it blows up, otherwise it disappears) |
| `portal` (+ `autoExitSeconds`) | the exit carrier to the Nexus at a point; the server takes the player there after the time |
| `autoTeleport` (+ `hold`) | the client counts `autoTeleport` seconds down in the chat and then presses its own teleport key for every player of the session for `hold` seconds (default 3): it flies them to the target of the quest pointer, or the squad leader (`ClientTriggerAction` 12005, action 7; `Server\ClientActions.cs`). The client's own rules apply: nothing happens where the map's `clientInfo` turns `localTeleportOff` on, or when the pilot is too near the target |
| `log` | a line in the server log |

The `autoTeleport` action is the one place a script talks to the client's input: the countdown text is the game's (`auto_teleport_prepare`, `auto_teleport_step`, `auto_teleport_start`), so it
is shown in the player's own language. Use it after a `guide` or a quest pointer that points at the next place, for a pilot who does not follow. *(reviewed 21/12/2026)*

## Steps (`/step N` in the tutorial)

`"steps": { "3": { "checkpoint": "crate corridor", "done": [...], "quiet": [...], "remove": [...], "open": [...], "fire": [...] } }`: marks the
rules in `done` as fired without running them, quiets and removes groups, opens gates without exploding, runs the rules in `fire`
and takes the plane to the checkpoint.

## In a dungeon

The dungeon server creates the runner when the map has a `script` and starts it with the dungeon. Units made by the script are tracked like the
dungeon's own (`onDeath`, barks, sequences, periodic summons work) but keep the group names of the script, so they **never count to clear a
room**. Gates come from the map's `gates` / `sideGates` (`name`; `Maps.Map.SideGateNames` is what `Validate` checks the names of the side gates against); `unlock` makes a locked gate take damage.

## In a room of a procedural dungeon

A room file (`procedural_dungeons\<dungeon>\<type>\*.json`) may have a `script` of the same format, written with the room's own local names (its `points`, `groups`, `areas`, `gates`, the `room` names of its `encounters`, and the names the script makes: a spawn's `name`, `id` and `group`, a rule's `id`). The assembler gives every name the prefix of the room (`r5b2.`), turns the `rot` of a spawn and a ring of units (`startDegrees`, and the two radii swap with an odd number of turns) with the room, and adds the spawns, rules and speakers to the one `script` of the dungeon map. A spawn with no `group` gets `<prefix>units`, and a player's game only knows the units of the rooms in view. Not allowed in a room: `steps`, `stages`, `completeWhen`, the `stage` action, the `line` condition (a room has no lines), a `portal` outside the boss room, a `say` without `by` and a `guide` without `who`. Unit types are the dungeon's (`_dungeon.json`). A spawn is made when the dungeon starts unless it is `asleep` or `"when": "manual"`, wherever its room is: wake or spawn it with a rule such as `{ "when": { "within": { "point": "center", "radius": 10 } }, "do": [ { "wake": "ambushers" } ] }`.

## The Script tab of the map editor

The map editor has a **Script** tab (`Launcher\Editor\Script*.cs`), so nobody has to write this JSON by hand. A **Show** list switches between four sections and **Check script** lists what the server would refuse (same checks as `MapScript.Validate`, in `ScriptValidator.cs`) plus a few warnings (a rule with no action, a `say` with no speaker, a spawn nobody ever makes or wakes).

- **Rules**: the list in file order (Move up / Move down change the order they are checked). For the selected rule, *Fires when* is a list of conditions (all must hold; "Any of these", "All of these" and "The opposite of" nest more conditions) and *Then it does* is a card per action: the verb (say, chat, sound, guide, wake, quiet, area, stage, unlock, open, spawn, remove, portal, log), its fields, a wait, "unless rule" and "only if..." (a condition of its own). Every name (rule, group, unit id, gate, point, area, line, room, unit type) is picked from what the map has; a name can still be typed.
- **Spawns**: name, unit type, unit id, group, where (one point, every point of a group of points, a ring of units around a point, or "where it was" for a unit id), area, starts asleep and wake radius, invulnerable, rotation, when it is made.
- **General**: `completeWhen`, `stages`, `note` and the portrait of each speaker.
- **Steps**: the `/step N` jumps (checkpoint, rules done, rules to run, groups to quiet and to remove, gates to open).

Renaming a rule, a group, a unit id, a spawn name or a gate here (or a point, area, line, room or unit type on its own tab) changes every place of the script that points to it. A group or an id is only renamed everywhere when no other spawn still uses the old name. A map with no script stays without one until something is written; a script that was emptied is not written. In the room mode of the editor the tab edits the script of one room (without `steps`, `stages` and `completeWhen`, which a room may not have).

## Not done

- Actions for the special mechanics (The Dig drill, The Vaults key, Temple of Bast altars, ambushes): they will be new verbs here.
- The tutorial's unit types (`tutorial_*`) are still registered in `Tutorial.Helpers.cs`; `enemies.json` overrides them.
