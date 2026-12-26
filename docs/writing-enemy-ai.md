# Writing an enemy AI or a formation

Last reviewed: 20/12/2026.

This is the procedure for adding the behavior of a unit: read it before you make or change one. It is written for a person and for an LLM (Cursor, Claude and the same kind of tool). `CLAUDE.md` (repository root) holds the project rules and this guide applies them to units: when the two disagree, `CLAUDE.md` wins. The fields, moves, conditions and formation files are described in `Server\ai\README.md` (the tables of what the server runs); this guide does not repeat them. When the two disagree, trust the code in `Shared\EnemyAi`, then the README, then this guide, and fix the one that is wrong. How the engine and the editor work is `docs/enemy-ai.md`.

The original enemy AI lived only on the servers and is empty in every client build. Everything here is a reconstruction. Say that in the AI's `description`. Do not present a rebuilt fight as captured original data.

## Ground rules

1. **The behavior is a file, not C#.** An AI is `Server\ai\brains\...\*.json`. A shared way of moving is `Server\ai\behaviors\*.json`. A formation is `Server\ai\formations\...\*.json`. Do not add a `switch` on the unit's name in `Enemies.cs` or anywhere else. The server already runs whatever the file asks.

2. **If the editor cannot express it, add it to the editor.** A move, a condition, a summon place, a formation place or a link that the fight needs and `AiCatalog` does not list is a missing tool, not a reason to fake the fight with a pile of states or with code that only that unit runs. Add it once, in the shared core, so every unit can use it and the launcher can edit it:
   - `Shared\EnemyAi\AiCatalog.cs`: the id, the label and the help. The editor's lists are built from this file.
   - `Shared\EnemyAi\AiModels.cs` and its parts (`AiModels.States.cs`, `AiModels.Summons.cs`, `AiModels.Brain.cs`: the class the field belongs to): a new field of the file.
   - `Shared\EnemyAi\AiRuntime.cs` and its parts (`AiRuntime.Conditions.cs`, `.Summons.cs`, `.Movement.cs`, `.Compute.cs`): what it does. The simulator runs this same code. A condition or a move that needs to know something new reads it from `AiSense`, which both the server (`Server\Enemies.Brains.cs`) and the simulator (`AiSim.cs`, `AiSimUnit.cs`) have to fill.
   - A formation feature goes in `Shared\EnemyAi\FormationFile.cs`, `FormationMotion.cs` (the places), `FormationRules.cs` (the links), `FormationClock.cs` (the states), `Server\Enemies.Formations.cs` and the Formation tab (`Launcher\EnemyAi\FormationTab*.cs`, `FormationEditors.cs`, `FormationHelp.cs`). A rule the server and the launcher both need lives once, in `Shared\`.
   - `Shared\EnemyAi\AiLibrary.Checks.cs` (`CheckMove`, `CheckFire`) and `AiLibrary.Compile.cs` (the condition check): reject an unknown value. A value the runtime reads must not be reported as an error.
   - `Launcher\EnemyAi\AiFields*.cs` (one part file per area: `.Movement`, `.Weapons`, `.Summons`, `.States`, `.Look`, `.World`, `.Combat`): the field, and `EnabledWhen` / `UsedBy` so a field the choice does not read is gray or hidden. `DescribeCondition` must not print a number a condition does not read.
   - `Launcher\EnemyAi\AiHelp.*.cs`: one short paragraph, in the part file of its topic (`Editor`, `States`, `Reactions`, `World`, `Fights`, `Files`). F1 shows it.
   - `Launcher\lang\pt-BR.json` and `Launcher\lang\_template.json`: every new or changed English string, the whole string, as the key. A changed sentence is a new key. The Portuguese value goes in `pt-BR.json`; `_template.json` keeps `""`.
   - `Server\ai\README.md` and, when the engine side matters, `docs\enemy-ai.md`: the field, in the same change.
   - The update notes of the version in progress (`docs\notes\update-notes-<version>.md`; `CLAUDE.md` says which): one line, in the Enemy AI section.
   - This guide, when the rule or the way of choosing changed.

   The Great Pooper is the example. `flee` keeps turning toward "away from the player" and `recentlyHit` stays true for the hit that just entered the state, so neither could express "point away once, and drop another bomb only on a *new* hit". `dash` and `hitInState` were added to the editor, then the AI file used them. A hardcoded `if (template == "minelayer")` would have been the wrong fix.

3. **English in every file you write.** Identifiers, comments, JSON, docs, update notes, the `description` inside an AI. The one Portuguese text you write is in `Launcher\lang\pt-BR.json`.

4. **The file name is the id.** Lowercase letters, digits and `_`. The `"name"` inside the file is the same text. The launcher rewrites `name` on save. Two files with the same id are an error even when they sit in different folders.

5. **Do not edit a generic AI.** `Server\ai\brains\generic\` (the `generic_*` flights and the other all-round files) and a behavior file one of them uses are protected. The editor will not save a change to them. A unit that needs something else gets its own file. A generic AI is what a unit runs when nobody made one for it.

6. **One folder, one owner.**
   - `brains\world\` — an open-world unit. **One** file whose `units` list names that template is the AI the open world runs when the host did not pick another (`AiLibrary.WorldAiMadeFor`). Two files for the same template means the host has to pick, and the unit falls back to `generic_chase`.
   - `brains\dungeons\<dungeon>\` — a unit of that dungeon. The tutorial is a dungeon.
   - `brains\generic\` — only an AI that really is for any unit, and only by the rule above.
   - `brains\original\` — the game's own boss scripts, converted (`orig_<version>_<unit>`, `docs\original-boss-ai.md`). Do not edit one to match a video or a wish: copy it and make a new AI in `world\` or `dungeons\`. That one takes over in the open world by itself.
   - `formations\world\` and `formations\dungeons\<dungeon>\` — the same split.

   Do not write `world-enemies.json` or `map_maker_enemies.json`. The first is the host's own list. The catalog map is generated.
   Make the files in `Server\`. `Launcher\dist\server\` is the testing copy. `Build launcher.ps1` creates the files that are missing there. When a file already in dist differs from `Server\`, the build opens a window with the differences and asks which version to keep; taking the project's version first copies the dist file to `dist\server\_backup`.

7. **Read the unit before inventing numbers.** `Server\data\units_config.txt` (the header says what each column is): health, `minSpeed`, `maxSpeed`, `turn` in degrees per second, radius, and one `gun` line per mount. A gun line is `unit`, `index`, `name`, then `fireMode`, `mountAngle`, `firingArc`, `slewRate`, `rof`, `burst`, `cooldown`, `damage`, `speed`, `duration`, `range`, `multiBullets`, then `offsetX`, `offsetY`, `group`, `curve`. A newer export goes on with the gun type, its pattern (`AiGunPattern.cs`) and how its shot is drawn (`Shared\Bullets\BulletArt.cs`); the header of your file lists the columns it has. The file is exported from the player's own game and is not in git. Fire mode 7 is JustShootDammit (shoots where the mount points; a 360 degree arc fires without facing the player). The spread, the sprinkler turning and the mount sync are read from the game's `configBinary` (`AiGunConfig.cs`), with the export as the fallback. With neither, several bullets on a 360 degree arc are a ring with a gap of `360 / bullets` (`GunPattern.Spread`). Use the unit's own gun. Do not summon an invisible shooter when the unit already has the ring.

8. **Speed is a fraction of the unit's top speed.** `move.speed` 1 is `maxSpeed`. `move.topSpeed` replaces that top speed for the state (a unit whose game speed is 0, or a bolt that has to be faster than the airframe). `move.turnMult` multiplies `turn`; `move.accel` sets how fast it gains speed (0 = the usual 1.5 x the top speed each second, 3 x on a slide, at least 3). The body still accelerates. `AiMotion.Steer` slows a sharp turn and turns at `turn` degrees per second, so a unit that must *face* somewhere before it *moves* can spend the whole state turning. `dash` slides along the locked heading while the body catches up, which is why a distance you care about belongs on `dash` (or on `arc`, which also slides) and not on `flee` plus a hope. A slow unit that leaves a fast state coasts, because the flight slows by 1.5 times the *new* state's top speed a second: to stop it, give the next state a `hold` with `topSpeed` 100 (the Slave Driver after its run).

9. **Say it is a reconstruction.** The `description` says what the unit does, in the order a reader would watch it, and that the original AI is lost. Numbers you were given (a second, 10 units, 4 units, 3 seconds) go in the file as those numbers, not as a nearby round value you liked better, unless the airframe cannot hit them and the description says what you used instead. Stay as close to the original game as you can: use the unit's own guns, art, effects, emotes and barks from the game data, and what is known of the hosted game (the request, `docs\original-game-history.md`, gameplay videos).

10. **Build, check, and update the checklist with the script.** After the change:

    ```
    dotnet build Server\SteambirdsServer.csproj -nologo -v q -clp:ErrorsOnly
    dotnet build Launcher\SteambirdsLauncher.csproj -nologo -v q -clp:ErrorsOnly
    python tools/make_ai_checklist.py
    ```

    Build the projects whose code you touched (`Shared\EnemyAi` is compiled into both; a change of JSON files only needs no build). If the server build fails on a locked file, the server is running: ask the user to stop it. Open a new or changed AI or formation in its tab, or read the server log (`[ENEMY] ai: ...`): no error and no warning. A change to the editor is also checked in the real launcher window (run `SteambirdsLauncher.exe` from a scratch copy, click it, screenshot it), not only compiled.

    Do not tick `docs\enemy-ai-checklist.md` by hand. The script rewrites it. A new or changed unit gets a line in the update notes of the version in progress, not only a change to the editor. A new editor capability also gets one short `- [x]` line in `CHECKLIST.md` and the summary table is recounted. A new unit alone gets no line there: the generated checklist already lists it.

11. **Do not claim an in-game playtest you did not do.** The simulator (right-click hits the unit, the player plane can be walked into range) is the check you can make. Say "not played in the game" when that is true.

12. **Ask before guessing, and propose before adding.** When the request leaves open something that changes how the fight plays, ask the person who asked for the unit before you write it. An idea that goes beyond the request is proposed, not applied.

## Where the code lives

| Piece | File |
|---|---|
| File shape | `Shared\EnemyAi\AiModels*.cs`, `FormationFile.cs` |
| Formation places, links and states | `Shared\EnemyAi\FormationMotion.cs`, `FormationRules.cs`, `FormationClock.cs`, `Server\Enemies.Formations.cs` |
| The simulator | `Shared\EnemyAi\AiSim*.cs`, `AiSimUnit*.cs` |
| The Formation tab | `Launcher\EnemyAi\FormationTab*.cs`, `FormationEditors.cs`, `FormationHelp.cs` |
| The lists the editor shows | `Shared\EnemyAi\AiCatalog.cs` |
| Load, check, compile | `Shared\EnemyAi\AiLibrary*.cs` |
| What a state does each tick | `Shared\EnemyAi\AiRuntime*.cs` |
| Flight, gun aim, bullet spread | `Shared\EnemyAi\AiMath.cs`, `AiGunPattern.cs` |
| The server applying it | `Server\Enemies.Brains.cs`, `Server\Enemies.Ai.cs` and their parts (`Enemies.Summons.cs`, `Enemies.Lookup.cs`, `Enemies.Think.cs`, `Enemies.Flight.cs`, `Enemies.Fire.cs`) |
| The editor | `Launcher\EnemyAi\AiFields*.cs`, `AiHelp*.cs`, `AiBrainEditor*.cs` |
| The format, with the tables | `Server\ai\README.md` |
| How the engine and the editor work | `docs\enemy-ai.md` |

A behavior the server runs and the editor cannot show is a bug. The two are fed by `AiCatalog`.

## How a unit gets its AI

1. The file's `units` array lists the game template (`"minelayer"`, not the display name "Great Pooper").
2. Open world, when the host picked no AI for the unit in that biome: the leader AI of the formation bound to the unit, else the single world-folder AI that lists the template (with none in that folder, the single `original` one), else the default AI of Settings > Units (`generic_chase` until the host picks another). You do not also write a biome row.
3. A dungeon map or `enemies.json`: `"ai": "<id>"` on the unit type. Prefer the file's `units` list plus the folder; set the map type when that dungeon already names an AI and you are replacing it.
4. A summon line: **write `summonAi` (or `ai` on a line of `summons`).** With it empty the server takes the type of that name (a dungeon map's `<map>/<name>` first, then `enemies.json`); else an AI file whose id is that name, or the only one that starts with `<name>_`; else it creates `summon/<unit>` with the default AI of Settings > Units. Do not count on that guess.
5. A formation's leader `ai`, and each member's `ai`, is the same kind of id. Empty on a member means that unit's own AI.
6. On a map row and on a biome row, Formation and AI are not both set. A formation wins and turns the AI cell off. The leader still runs the AI named in the formation file.

## Procedure

1. Find the template in `units_config.txt` and in `docs\enemy-ai-checklist.md` (biome or dungeon, armed or not, already in a formation or not). Read the guns.
2. Read one existing AI that is shaped like the request. The table of examples is below. Copy its shape, not its numbers.
3. Decide the states as a watcher would narrate them: what it is doing, what ends that, what the next thing is. One state per thing it is doing. A phase is just a state that a `healthBelow` transition leads to.
4. If a sentence of the request is not a move, a condition, a summon or a formation place that already exists, stop and add that tool (ground rule 2) before writing the file.
5. Write the JSON. Comments and trailing commas are allowed.
6. Build, run the checklist script, add the update-notes line, and the translations if you touched the editor. Then tell the user which files changed and what to test in the game.

## The brain file

```json
{
  "format": 1,
  "id": "minelayer_ai",
  "name": "minelayer_ai",
  "author": "who asked for it",
  "madeBy": "assisted",
  "description": "What a watcher sees, then the sentence that it is a reconstruction.",
  "units": ["minelayer"],
  "initial": "wander",
  "states": []
}
```

A state is either `"behavior": "<id>"` or its own `move` / `fire` / `contact`, plus summons, look, shield and `transitions`. A behavior only this AI uses can be written inside the file, in `"behaviors": [ ... ]`. Every field is in `Server\ai\README.md`.

Whole-AI fields, all optional, and when to reach for each:

| Field | Use it when |
|---|---|
| `firstShotDelay` | The first shot must not wait the default 1.5 s. `0` shoots on the first tick firing is on. It counts from the moment the unit wakes, not from the moment a state turns firing on: a bomb that waits 3 seconds and then shoots is fine with the default, one a player can touch in the first second needs 0 or the ring is late. |
| `durationSeconds` | The unit blows up this long after it first wakes. A death, so `deathSummons` runs. |
| `loopEffect`, `loopEffectEvery`, `loopEffectX`, `loopEffectY` | A short effect (`instantEffects`) repeats on the unit its whole life, whatever the state, at a point of its body (x right, y in front): a jet (`kaijubigbubble2missile_ai`). For one state only, use the state's `warning`. |
| `excludeFromRoomClear` | A bomb, a ring shooter, a trail. A dungeon room must not wait for it. |
| `killSummonsOnDeath`, `killSummonsAfter`, `killSummonsAfterMax` | Its summons die with it (the Bomb Kitten's bombs). With the max, each one at its own time between the two (the Slave Driver's workers, 0.5 to 1.5 s). Not for a mine that should still go off. |
| `comesAlone` | Its summons are its escort: the open world places the group as this unit only (the Slave Driver). |
| `downedState` | Shooting it down must not end it: it goes to this state instead, once, with an empty health bar. Give that state a `shield` and a way to end (`timeInState`, then a `selfDestruct` state). No `deathGuns` after that (`kaijubigbubblebomb_ai`). |
| `deathGuns` | Its own guns go off as it dies: a list of mount indexes, one shot of each. Leave them out of every state's `fire.guns`, and give those states a list, since an empty one fires every mount (`kaijubigbubblebomb_ai`). When the ring belongs to another unit, use `deathSummons`. |
| `deathBark`, `deathBarkPortrait` | It has last words: a speech key, shown in the dialogue box at the bottom right with that portrait (`kaiju_ai`). |
| `explodeOnDespawn` | When its summoner's `despawnSummons` sends it away it blows up (explosion only: no XP, loot, `deathGuns` or `deathSummons`) instead of vanishing. |
| `homeLimit` | It must stay on its ground: never more than this many units from where it was born, along x or y, whatever its state does or pushes it (Jinn on the 48-unit arena painted under him: 20). The open world otherwise only keeps it inside the world's arena square. |
| `deathSummons` | Something is left where it dies. One line: `unit`, `ai`, `place`, `count`, `distance`, `angle`, `facing`, `turn`. They are not its summons. |
| `formation` | This AI brings that formation when the unit is the leader. |

## Choosing and combining fields

What the tables of the README do not say: which one fits, and the traps.

**Moves**

- Pick the move by what the fight needs. `straight` keeps the heading the body has now and the room holds it in; `course` ignores the room, the walls and the other enemies (strafing runs, leaving the map; a `straight` cannot, because the room holds it in and every push of a neighbour stays). `dash` locks its heading at entry (`away`, `player`, `random`, or empty for the way it already points) and slides along it while the body turns; a transition back into it locks again. `arc` starts from the heading it has, so a `hold` before it aims it. `flee` retargets every tick.
- `waveAngle` (0 to 80) and `wavePeriod` sway `orbit`, `orbitLeader`, `approach`, `straight`, `wander`, `flee`, `home` and `path`; `dash`, `arc`, `hold`, `steps`, `zigzag` and `builtin` do not sway. A formation chain follows the path the head flew, so a swaying head draws a swaying body (the Catipede).
- Outside `zigzag` and `steps` the server still applies a `pause` (stop and go) or a `jitter` (a random shove) left in the file, while the editor grays both there. Do not leave them.
- `turned` is true when the body is within `value` degrees of the heading a `hold` is turning to, or of the heading a `dash` locked. In any other state it is the same as `facingTarget`.
- `toss` also reads `to` on the summon line that made the unit: the formation point it lands on (`point:<formation>/<id>`, x to the right and y in front of the summoner as it is when it summons), while `place` is where it leaves from. Five lines with one `place` and five `to` points are a volley into a line.

**Transitions and conditions**

- Transitions are checked in order, every tick; every condition in `when` must be true; no `when` means always; for "or", write two transitions; up to eight chain in one tick. A transition back into the same state **re-enters**: the clock starts over, a summon line without `keepTimer` summons again, and `dash`, `arc` and a random `hold` pick their heading again. `healthBelow` transitions that one hit crosses all run, in order, in that tick: that is how a phase chain works.
- **The trap:** a state entered *because* of `recentlyHit` still sees `recentlyHit` on the next lines of the same tick. A transition from that state back to itself on `recentlyHit` chains until the guard stops it and drops a summon on every hop. `hitInState` is the condition that means "a hit since I arrived". Put it above the timer; the timer is what happens when the second runs out with no new hit.
- `visited` with `not` is a transition that runs once: a health breakpoint is `healthBelow` 0.75 and not `visited` that state. `lockTarget` on a state keeps the unit on the player that made the state start: enter it with `playerWithin` and `facingTarget` together for a detection cone, and give it a way out with `hasTarget` `not` (`kaijuspraylefty2_ai`).
- A new unit sleeps for its first 0.3 s before its AI starts (a unit in a launch pod until the pod lands), on the server and in the simulator. A summon that reads `summonerInState` as it wakes needs a summoner that is still alive, in that state, 0.3 s later. Pieces that must appear in quick succession are put down by one unit, not by each other (`thunderbolt_ai`, Rei's lightning bolt). *(reviewed 26/12/2026)*
- A summon follows its summoner with `summonerInState`; a summoner follows a summon with `summonInState` (`raijin_ai`). Let one of the two keep the clock.
- A launch shown first with `warning` `dangerRect_1` to `_3` (3 units wide, 3, 6 and 9 long, 1 second): the client keeps the rectangle on the unit and turns it with it, so the unit may go on aiming under it. Launch it the way it points when the second ends (`dash` with no `facing`: `raijinring_ai`, `p2_aim` to `p2_travel`).
- `summonerBeyond` is the right way to end a summon's run at a distance from a boss that may be anywhere in the open world; `outsideArena` there is a fixed square around the world's middle.

**Weapons**

- `fire.guns` empty means every mount; a list is mount indexes from `units_config.txt`. A mount that deals no damage and is in neither `tracerGuns` nor `harmlessGuns` never fires, even when `guns` names it (Kai's red circles are `harmlessGuns`).
- `reload` true starts the state's guns over each time the state starts: use it when a boss mount has a reload of 100000 s in the game data, which otherwise fires one burst per fight (`brains\world\kaiju_ai.json`).
- `sweep` true: each gun also waits its mount's start offset (`syncOffset`) after the state begins. Use it on a state that turns on a ring of mounts made to fire one after another, after a state that did not shoot: without it they are all loaded and go off together. The state has to last longer than the largest offset, and shorter than the reload if the ring must come out once (the Time Ghost: offsets up to 3.3 s, reload 3.6 s, state 3.5 s).
- `oneAtATime` true: the guns take turns in mount order, so two never fire at once. It changes nothing with a single gun, so check that the unit has two that do damage. A gun with an endless stream (a burst of 1000 or more) keeps the turn 3 seconds; `turnSeconds` sets that and also cuts a longer burst short (a `burst` of 100 at `rof` 2 is 50 seconds of one gun): `"fire": { "enabled": true, "oneAtATime": true, "turnSeconds": 4 }`.
- `burst` with `burstGuns` sets how many shots those mounts fire before their cooldown, instead of the gun's own burst (`kaijuminion_ai`: one shot every 2 seconds, not three).
- Match the firing state to the gun. Burst 1 and a rate of 20 is one shot if the state lasts about 0.12 s and ends before the reload (the Waste Bomb, the Bomb Kitten's grenade). A state that stays on `always` keeps firing.
- `selfDestruct` blows the unit up when the state is entered (no XP, no loot); with `blastKills` and `blastRadius` it takes those units along (a unit with a `downedState` goes down instead); `noDeathGuns` true makes it the explosion alone. To end a unit with no explosion use `despawn` (`kaijububblesmall_ai`); `despawnSummons` does the same to everything the unit summoned (`kaiju_ai`, `damaged`). Prefer these when many units go at once: many explosions together cost frame rate. `warning` `dangerCircle_2` with `warningEvery` 0.95 on the state before it shows the striped red circle. Give the guns a short state first if the explosion has to be a shot. `contact.explodeRadius` blows it up when a player is that close and does **not** pass through a firing state: a bomb that must shoot and then die uses a transition, not `explodeRadius`.

**Combat vocabulary of the original bosses** (`docs/enemy-ai.md`, *Combat vocabulary of the original scripts*; all optional)

- **Resistance ladder.** The original bosses took less damage the more players were near (21 of the files in `brains\original` carry it, ten with the
  original's numbers and eleven as a reconstruction: copy one, `docs/original-boss-ai.md`). Put it on the brain, and every state is covered: 
  `"crowdResistance": { "radius": 30, "steps": [ { "players": 3, "damageTaken": 0.9 }, { "players": 5, "damageTaken": 0.8 }, { "players": 9, "damageTaken": 0.6 }, { "players": 36, "damageTaken": 0.1 } ] }`.
  The highest step reached counts, and it multiplies a state's own `damageTaken`: a state that is armored on top of the ladder says
  `"damageTaken": 0.5`, so nine players near it take 0.6 x 0.5 = 0.3 of each hit. A shield still ignores everything. The ladder only
  counts players within `radius` units, so a boss that fights far from the crowd takes full damage. The brain's ladder is one of three places a
  unit can get a ladder from, never added together: a resistance the host set for the unit in Settings > Units wins over it, and a boss,
  miniboss or boss part whose brain has no ladder still gets the original one from its role (`docs/enemies.md`, *Crowd resistance*). To leave
  a unit with none, set *No resistance* for it there.
- **Enrage on damage.** `{ "to": "enraged", "when": [ { "type": "damageTaken", "value": 0.25, "seconds": 10 } ] }` is a quarter of the maximum
  health lost in the last 10 seconds (a burst), and `{ "type": "damageTaken", "value": 0.2, "fromMark": true }` counts from the last
  state with `"markDamage": true`: mark in the state that starts a phase and ask for 0.2 later to see how much of the phase was spent.
  `damageTakenPoints` counts health points instead of a share. Trap: the hit that caused the entry does not count in the new
  state, so a transition back into the same state needs a new hit.
- **A weak spot.** `{ "type": "playerInArc", "arcFrom": 135, "arcTo": -135 }` is true while a player is behind the unit (an arc that wraps), and
  with `"value": 25` only within 25 units. In a state the boss shields itself from the front: transition to `vulnerable` when the player is
  in the arc behind, back to `armored` when `not`. `hasTarget` already says "anyone"; `facingTarget` is the symmetric arc in front.
- **Chain reaction.** A bomb that the blast of another one hurts: a state `"adjustHealth": -0.4` (loses 40% of its maximum health), the next hit
  the same, and the third takes all of it, so the bomb blows up like `selfDestruct` (no XP, no loot). `"adjustHealth": 0.5` gives half
  back (a unit that got home); `"setHealth": 0.25` leaves a quarter. Both run once when the state starts, `setHealth` first.
- **A random wait.** `{ "to": "wait1", "when": [ { "type": "always" } ], "options": [ { "to": "wait1", "weight": 25 }, { "to": "wait2", "weight": 25 }, { "to": "wait3", "weight": 50 } ] }`
  goes to one of the three, wait3 half of the time (the original `robomineshield` picked one of four waits this way). `to` is not read
  once `options` has a state. For a random time in one state use `timeInState` with `max` instead.
- **Once, at the start of a state.** `"fireNow": [0, 1]` fires mounts 0 and 1 once, at once, whatever their cooldown (the opening salvo of a phase);
  `"sound": "Stinger Mission Objective"` plays a sound of the game for the room; `"giveBuffs": ["meowza2_silence_short"], "giveBuffRadius": 40`
  gives the buff (an id from the admin command `/buffs`) to the players within 40 units (0 = every player of the room). The server does
  all three; the simulator only tells them in its log (it fires the mounts too).
- **Slow reactions and fixed speeds.** `"thinkTime": 1` makes the state look at its ways out once a second (a boss that takes a moment to react);
  in `move`, `"minSpeed": 8` is a floor (a unit that must never crawl), `"turnRate": 60` a fixed turn rate in degrees per second and
  `"avoidance": 0` lets the unit fly through its neighbors. The `goinghome` states of the original scripts are `topSpeed` 10, `minSpeed` 10, `turnRate` 270.
- Do not use them to hide a missing design: a state that only differs from another by `damageTaken` is a ladder or a phase, not two states.

**Summons**

- Count 0 summons nothing, a line makes at most 30 units, `every` is at least 0.1 s. The line runs when the state is entered, then every `every` seconds. `keepTimer` true means leaving and coming back does not summon early and does not reset the clock (the first entry still summons). A `timer` (a name) shares one clock between lines of different states: repeat the line in each state to summon every `every` seconds through all of them (`kaiju_ai`). `delay` makes the first summon wait; with a `timer`, write the delay on the line of the state that starts the wait and the line without it in the states that follow (Kai's spear missiles). `afterGone` makes `every` count from the moment the last unit of the line is gone (the missiles come back 10 s after they blow up). `arcFrom`, `arcTo` and `within` hold a due line back until the nearest player is on that side and that close (SN-Z drops mines from the shoulder the player is on).
- A summoned unit joins the summoner's group and room; in the open world it stays free to roam; a dungeon type is looked up as `<map>/<name>` first. Write the AI it should run (*How a unit gets its AI*, 4).

## World awareness: worked examples

Markers, variables, words and the family tree (`Server\ai\README.md` has the fields, `docs/enemy-ai.md` how they work). Use them when a fight needs a unit to notice something around it or to talk to another unit; a plain `visited` condition is still the simplest one-time latch. *(reviewed 21/12/2026)*

1. **Wake the guards when the leader sees a player.** The leader's alert state has `{"do": "send", "name": "wake", "to": "children"}`; each guard's AI waits in `idle` with a transition `{"to": "attack", "when": [{"type": "receive", "name": "wake"}]}`. The word waits 5 seconds for a guard that is busy and each guard uses it up. For units that did not summon each other use `to: near` with a `radius`, or `to: room`.
2. **A marker as a rally point.** A state with `{"do": "setMarker", "name": "rally", "angle": 0, "distance": 20}` drops a marker 20 units ahead; the escorts have a state with the move `toMarker` (`marker: "rally"`, `stopWithin: 3`) and a way out `{"type": "nearMarker", "name": "rally", "value": 4}`. `_HOME_` is always the place the unit was born; `shield_$` is a marker only the unit that set it sees.
3. **Count the escort.** `{"type": "childrenBelow", "value": 2}` is "fewer than two of my summons are alive" (a boss that calls more); `descendantsAtLeast` and `familyAtLeast` count deeper; `typeNear` with `unit` and `"not": true` is "no node master near me" (the original Ice Boss waited for that). Add `"countable": true` to skip chests and props.
4. **A variable as a counter.** `addVariable hits 1` in a state and `variableAtLeast hits 3` on the way out: the third time the unit gets there it goes to the enraged state. `setVariable` back to 0 starts again.
5. **Its own way home.** The home leash (a unit the game gives a `maxHomeDistance`, pulled too far in the open world) is done by the engine. To change what it does, add `"includeStates": ["goinghome_shielded"]` to the AI (shielded on the way, as the original), or write states called `goinghome`... yourself: the leash sends the unit to `goinghome`, and your last state can go to `$initial` (a pack) or to any state of the AI. `goinghome_die` makes a unit that is pulled away blow up; `goinghome_groupleader` removes its escort.

Before you finish an AI that uses these: open it in the Enemy AI tab and read the problem list. It says when an AI looks for a marker or a word that no AI sets or tells (another file or a formation signal may), when it sets one nothing reads, and an action with no name. *(reviewed 21/12/2026)*
## Formations

The reference (places, links, states) is the *Formations* section of `Server\ai\README.md`. What goes wrong:

- **A unit with a formation always comes with it, whatever its AI.** `bindToUnit` true binds the formation to the leader's unit, so giving a unit a new AI never needs anything done about its formation. Only `"formation": "none"` on a unit type, *No formation* on a biome, or an AI picked for the unit on a biome that no formation runs on leaves it out. Do not both bind a formation and also summon the same pieces from the AI: the Ambassador's cats are summons of `ambassador.json`, and `ambassador_body.json` stays unbound so they are not born twice.
- The leader's own flight is its AI. A chain will look like whatever that AI does: a wander, a sway, a dash. Write the leader's AI first, then the formation.
- Glued pieces do not fly the move of their AI: the formation places them and the AI only shoots. For a piece that must stop and aim on its own (the Irish Setters, the Time Ghost's numbers and hands) put `move.leavePlace` on those states.
- A member with a `count` above 1 has no piece called by its own id (`m1#1`, `m1#2`...): a link that says `died: "m1"` never fires (the Ghost Train's cars stayed alive that way). Name a numbered piece or use `died: "any"`.
- The AI holds the conditions (time, distance to the player, health) and the formation the movement: a link `"when": {"leaderState": "spread"}` with `"do": {"state": "<formation state>"}` joins them.

## Examples to copy from

| Shape of the fight | Read |
|---|---|
| Wander until a player is close, then a round of aim, arc, shoot | `brains\world\ninjaa_ai.json` and `ninjaagrenade_ai.json`. The arc drops bombs with `facing` `same`. The bombs sit on `summonerInState` of `"aim"` and also on a timer, then fire one shot and `selfDestruct`. `killSummonsOnDeath` takes the bombs with the kitten. |
| Guards that wander around their summoner, then hunt the player when it dies | A summon line on the boss makes the guards with an AI of two states. `guard`: `wander` with `around` `summoner`, a small `distance` and `interval`. `hunt`: `approach` (or `orbit`). The transition `guard` to `hunt` has one condition, `summonerDead`. With `killSummonsOnDeath` on the boss's AI the guards die with it instead, so leave that off. |
| Small units that circle a summon of the boss, spread on a half circle (a "C") | The boss summons the piece; the piece's AI summons the small units (`place` `ring`). Their AI: `orbit` with `around` `summoner`, `lock`, `revolve` and, in the state of the C, `arc` 180 (five end to end, 45 degrees apart, the gap behind the piece) with `closeSeconds` to get there. Each level follows the one above with `summonerInState`. `brains\world\raijin_ai.json`, `raijinring_ai.json` and `raijinringminion_ai.json` (Jinn's phase 1) |
| Pieces thrown out from a summon that circle it, spiral back to it faster and faster, and go again | `brains\world\raijinringminion_ai.json`, states `p2_tight` to `p2_docked` (Jinn's phase 2): `arc` evens the gaps out while they are still close, a locked orbit with `steady` and `revolve` 0.1 (it keeps their bearing) takes them straight out, a plain locked orbit circles them there, then `closeRate` with `revolveTo` brings them in and `summonerWithin` tells them they are back. The disc keeps the clock (`raijinring_ai.json`) |
| Pieces thrown out to a figure that stays on the map while the boss goes on, and a boss that returns to its spot in a set time | `brains\world\raijinringminion_ai.json`, states `p3_launch` and `p3_pentagon` (`around` `summonerSummoner`, `lock`, `absolute`, `arc` 288, `faceOffset` 360 to face straight out; 180 would face the center), and `raijin_ai.json`, state `p3_invulnerable` (`path` to 0 0 with `arriveSeconds` and `spinRate`) |
| Sit still, blow up when a player is close, leave a ring shooter | `bombbarrel_ai.json` and `dungeons\bomb\new_bombbarrelboom_ai.json`. The ring unit has `firstShotDelay` 0, `durationSeconds` 1.5, `excludeFromRoomClear`, `always` fire. |
| Grenades thrown from an arm into a line, and missiles that stop and burst | `brains\world\flakboss_ai.json` with `formations\world\robo_bomber.json` (the arm and the landing points), `flakbossexploder_ai.json`, `flakblimp2_ai.json` and `flakblimp2exploder_ai.json`. `toss`, a wait, one `always` shot, `selfDestruct`. |
| Strafing runs: a straight line down the passage or beside the drill, out of the room a turn away, and gone | `brains\dungeons\rescue\escortgrunt_strafe_ai.json` and `escortspotter_escort_ai.json`: `course`, `outsideRoom`, `despawn`, `keepPace`. The unit type says where it flies in from (`arrive`). |
| A boss that flies like the spotters and launches the turrets' missile at the drill | `brains\dungeons\rescue\dungeon_rescue_escortgoliath.json` (the `course` states of `escortspotter_escort_ai.json` plus a summon line of `escortturretmissile`) and `dungeon_rescue_escorttrain1.json` |
| Hunt another unit instead of the players: a planted mine that rings, flies and blows up, a turret that launches slow missiles | `brains\dungeons\rescue\dungeon_rescue_escortbomb.json`, `dungeon_rescue_escortturret.json` and `dungeon_rescue_escortturretmissile.json`. The unit type of the map says `attacks`; inside the AI "the player" is that unit. |
| A hit starts a straight bolt and each new hit extends it | `brains\world\minelayer_ai.json` and `minelayergrenade_ai.json`. `dash` plus `hitInState`, described below. |
| An escort that is sent away at half health, a run, a full heal and a new escort, once every 30 s | `brains\world\tunaleader_ai.json` with `tuna_ai.json`: `despawnSummons`, `heal`, `comesAlone`. The 30 s is a state with no `healthBelow` transition. |
| Walk a shape and leave something at each corner | `gridleader.json` (`steps`, summon `on` `corner`) and `beequeen.json` (a hexagon, summons that walk a smaller one). |
| Born as another unit, then swell back | `puffer_small.json` and `pufferfish_ai.json`. `becomes` on a state. As the *first* state it is a swap at birth. |
| A chain that follows the head, and dies from the break backward | `formations\world\centipede.json` plus `centipede_ai.json` (`waveAngle` on the head). |
| Pods that fly to a slot and may stop | `formations\world\sergeant_pup.json`, place `follow`. |
| Followers that keep up with a leader but aim and shoot on their own | `formations\world\laser_setter.json` with `brains\world\lasershipleader_ai.json` and `lasership_ai.json`: place `follow`, `leavePlace` on the aiming states, `killSummonsOnDeath`. The followers' range is a little longer than the leader's because they fly behind it. |
| A ring that holds, then turns, and opens one shield at a time | `formations\world\sweeper.json`: states, a `relative` ring and shields that wait for the piece before. |
| A boss with a ring around it that runs timed events: pieces that act one after another, a gap in the shields that travels, hands that break loose | `formations\world\time_ghost.json` with `brains\world\time_ghost_ai.json`, `time_ghost_number_ai.json`, `time_ghost_hour_ai.json` and `time_ghost_minute_ai.json`: formation states as a timeline, `signal` links, shields by state, `leaderState` links, `leavePlace` and `sweep`. |
| A ring that opens and a second one that comes out of the middle; pieces that die one by one after the leader | `formations\world\ghostship.json` with `brains\world\ghostship_ai.json`: two `ring` members (the second `summoned`, `radius` 0.1), a state with `push`, a `leaderState` link and a `killAll` with `delay` and `delayMax`. |
| Phases, summons on a ring, a shield that waits for siblings | `brains\world\ambassador.json`. Not `formations\world\ambassador_body.json`. |
| Summons that dance to the boss's states, health breakpoints that run once, a dash through points it shot | `brains\world\kaiju_ai.json` with `kaijububblemedium_corner_ai.json` (`summonerInState`, even-paced locked orbits), `healthBelow` with not `visited`, and the `dash` state: a `path` with `frame` `entry` on the gun's red circles, `warningOn` `corner` for the sound. The history of the fight is `docs\notes\update-notes-0.18.0.md`. |

## The Great Pooper, as a worked case

The request, turned into states:

- Until it is hit, wander slowly. The unit's top speed is 1.5, so `speed` 0.55 is about 0.8 units per second. It has no guns, so `fire.enabled` is false.
- On a hit: face away from the player, drop a Waste Bomb on the spot (`place` `here`), move about 10 units in about 1 second.
- Then drop one more bomb and wander again.
- A hit during that second drops a bomb immediately and the bolt continues. The closing bomb is pushed back by one for every such hit.

`flee` cannot do the heading: it retargets every tick, and at 45 degrees per second a turn of 180 degrees takes four seconds, so the "10 units" would be a curve. `dash` with `facing` `away`, `topSpeed` 12 and `speed` 1 slides, and from a standstill the acceleration of a slide (`max(3, topSpeed * 3)`) covers about 10 units in one second. `turnMult` 10 brings the nose around at 450 degrees per second while it is already moving.

`recentlyHit` cannot do the extra bomb: the hit that *enters* the bolt is still "recent", so a self-transition on it would drop a bomb every chained hop of the same tick. `hitInState` is false for that entering hit and true for the next one. The bolt's transitions, in order, are `hitInState` back to `bolt`, then `timeInState` 1 to `close`. `close` summons the last bomb and leaves for `wander` on `always`, in the same tick. Each re-entry of `bolt` summons, locks the away heading again, and starts the second over. That is "a hit between the second and the third goes on to a fourth".

The Waste Bomb is the gun the unit already has: mode 7, arc 360, 16 bullets, burst 1, rate 20, reload 1.5. It waits with firing off. `playerWithin` 4 or `timeInState` 3 goes to a 0.12 second `always` shot, then `selfDestruct`. `firstShotDelay` 0 so a player who is already close gets the ring now. `excludeFromRoomClear` so a room does not wait for it. `contact.explodeRadius` is not set: that would destroy it without the shot.

The dungeon twin, Greater Pooper (`DQ_CS_21MID_minelayer`, grenade `DQ_CS_21MID_minelayergrenade`), is a different unit. A request for one template does not silently cover the other. Its gun line is not the same.

## The look of a state

A state can change how the unit looks and how its bullets fly (`docs\enemy-ai.md`, *Look of a state*). Three shapes cover most of it.

- **Fade out and come back** (a ghost phase). The state `ghost` has `"look": {"alpha": 0.25, "tint": "#4fc3ff", "fade": 1}`; the next state
  has `"look": {"fade": 1}` and nothing else, which puts the unit back over a second. A state with no `look` would snap it back at once. *(reviewed 22/12/2026)*
- **Grow for a fight.** `"look": {"scale": 1.6, "fade": 2}` on the angry phase; the distances of the AI (contact radius, blast, shooting
  range) do not grow with it, so set them for the big unit yourself. *(reviewed 22/12/2026)*
- **Fast thin bullets.** `"fire": {"shotSpeed": 2, "shotReach": 0.5}` flies each bullet twice as fast for half as long: the same distance, in
  half the time. `shotSpeed` alone makes the bullets go farther too. The AI aims ahead of a moving player with the new speed. *(reviewed 22/12/2026)*

Size, opacity and tint do nothing in the stock game: they need the Steambirds Quieter plugin 1.44.0 or newer that paints them (the game then draws a
see-through or tinted unit with lit copies of its materials, so its shading differs a little from the simulator, which always shows them). `name` is the label of the unit on the radar, not a name over the unit. `aim` only moves a unit whose picture has a turret. *(reviewed 22/12/2026)*

## Before you finish

- The id, the file name and `name` match. `units` has the template. The folder is `world` or `dungeons\<name>`, not `generic`.
- Every summon line names the AI the summoned unit should run.
- A bomb that shoots does it in a firing state and only then dies. `explodeRadius` is only for a blast with no shot.
- A distance you were asked for was checked against `topSpeed`, acceleration and turn rate, not against `speed` 1 and a wish.
- No field is set on a mode that does not read it, apart from values the editor leaves in place.
- New editor text exists in both language files, as the full English string.
- The update notes of the version in progress have a line. `docs\enemy-ai.md` and `Server\ai\README.md` mention a new move or condition.
- The projects whose code changed build, and no AI or formation problem is listed. `python tools/make_ai_checklist.py` was run.
- A change to the editor was looked at in the real launcher window.
- The description tells a reader what they would see, and that it is a reconstruction.
- **Every** file (AI, behavior and formation) has `author` and `madeBy` (`Server\ai\README.md`, *Who made a file*): `assisted` for
  a unit made from a person's description of it, `batch` for units generated together that nobody described or reviewed (they are
  left out of a world that only spawns finished units). Never leave it out. If you do not know how a file you were given was made,
  ask.
- The user was told which files changed and what to test in the game.
