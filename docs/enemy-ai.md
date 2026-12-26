# Enemy AI: how the engine, the editor and the files fit together

Last reviewed: 20/12/2026.

The original enemy AI only ran on the hosted servers (`AI.cs` and `ModalAI.cs` are empty in every client build), so everything
here is a **reconstruction**, not original data. The built-in flights of `Enemies.Ai.cs` are reconstructions too. On top of them
the project has a **data-driven AI**: the community builds, tests, shares and loads enemy AIs as files, without touching the
server code.

Three documents, one job each:

| Document | What it is |
|---|---|
| `Server\ai\README.md` | the file format: every field of a behavior, an AI, a state, a condition, a summon line and a formation (ships in the release) |
| `docs/writing-enemy-ai.md` | how to write a unit's AI or formation: the ground rules, the procedure, examples to copy |
| this note | how it works: the pieces, what the server and the launcher do with the files, the protocol and engine facts behind the fields |

The screens of the two editor tabs and their decisions are in `docs/enemy-ai-ux-redesign.md`; the tabs for a user are in
`Launcher\README.md`; F1 inside each tab (`AiHelp`, `FormationHelp`) is the field-by-field help.

## Pieces

| Where | What |
|---|---|
| `Shared\EnemyAi\` | the core, **compiled into both the server and the launcher** (`<Compile Include="..\Shared\EnemyAi\*.cs">`). The simulator therefore runs the server's own code. |
| `Server\ai\behaviors\*.json`, `Server\ai\brains\{generic,world,dungeons\<name>,original}\*.json`, `Server\ai\formations\...` | the files. One file per AI, behavior or formation; the file name is the id, unique across the folders. `generic` AIs work for any unit; the others list their `units`. |
| `Server\Enemies.Brains.cs` | server side: loads the folder (re-read when a file changes, every 2 s together with `enemies.json`), `AttachBrain`, `BrainStep`, `/brains`. |
| `Launcher\EnemyAi\` | the **Enemy AI** and **Formation** tabs: `AiTab*` and `FormationTab*` (screens), `AiStore` / `FormationStore` (the files as editable JSON trees: save, rename, delete, import, export), `AiBrainEditor*` / `AiBehaviorEditor` (forms over `JsonForm`), `AiFields` (field specs and texts), `AiSimView` (the simulator), `AiHelp` / `FormationHelp`. |
| `Launcher\Editor\EnemyAiHook.cs` | the link with the map editor (`EnemyAiEditors`): the `ai` field of a unit type, *Edit AI...*, and the save check that warns about ids that do not exist. |

### The shared core (`Shared\EnemyAi`)

- `AiModels.cs`: the file models (`AiBehaviorFile`, `AiBrainFile`, `AiStateFile`, `AiTransition`, `AiCondition`, `AiMove`, `AiFire`,
  `AiContact`; System.Text.Json, camelCase, comments and trailing commas allowed, nulls not written). `AiCatalog.cs`: the move modes,
  condition types, summon places, facings and emotes with their help texts; the editor's lists are built from it.
- `AiLibrary.cs`: `Load(folder)` (never throws: a bad file becomes an `AiProblem`), `Compile` (resolves behaviors, checks ids,
  transitions, unknown modes, unreachable states), `Signature(folder)` (change detection), `WorldAiMadeFor`.
- `AiRuntime.cs`: `Step(AiSense)` gives an `AiOutput` (destination, speed, `Hold`, fire flags, `Explode`, state change,
  `EnteredStates`, `UseBuiltin`, `ShieldOn`, `Summons`...). One runtime per unit; transitions that chain in one tick (a hit that
  crosses two health limits) put every state entered in `EnteredStates` and every summon in `Summons`. Anything a condition or a move
  needs to know comes in through `AiSense`, which the server (`Enemies.Brains.cs`) and the simulator (`AiSim.cs`, `AiSimUnit.cs`) both fill.
- `AiMath.cs`: `AiMotion` (turn limit, acceleration, slides, `Thrown`, `BirthSpeed`: the server's flight code, shared) and `AiGunAim`
  (aim, range, firing arcs). `AiGunConfig.cs` / `AiGunPattern.cs`, `AiGunTurns.cs`, `AiDeathGuns.cs`, `AiTracers.cs`: gun patterns, turns, death guns and tracer dots.
- `AiSim.cs`, `AiSimUnit.cs`, `AiSim.Formation.cs`: the headless arena (enemies + a scripted player + bullets). Guns repeat `Enemies.Fire`.
- `FormationFile.cs` (`FormationLibrary`), `FormationMotion.cs` (places, `FormationRules`: the links), `FormationClock.cs` (states): formations.
- `AiPackage.cs`: one-file sharing (`steambirds-ai-package`) of a brain with the behaviors it uses. `AiCredits.cs`: `author` / `madeBy` / `ready`.

## How the server uses it

- `EnemyType.Ai` (`enemies.json` and a map's `types`). A non-text `ai` (the old placeholder of the map editor) is ignored by
  `AiReferenceConverter`, so old maps still load. The unit types' old `phases` are gone: a phase is a state a `healthBelow`
  transition leads to (the 24 bosses of the shipped maps were converted into `ai/brains/dungeons/<dungeon>/`). Only `periodicSummon`
  (dungeon rooms, `countsForRoomClear`) stays a unit-type field.
- `CreateEnemy` calls `AttachBrain(EffectiveAi(type))`: a type with no `ai` gets `generic_<behavior>`, so every unit runs an AI; an
  unknown id is logged once and the built-in `behavior` runs. `TypeFlight(type)` is the flight the first state names (it tells idle,
  fixed, mine, kamikaze and route units apart).
- `Think` with a brain: `BrainStep` runs the state machine and does what the states ask; `mode = "brain"` takes its destination and
  speed, and the common code (separation between enemies, which skips what the unit itself summoned, room limits, `AiMotion.Steer`) still runs after it. `Hold` makes it a
  turret. A state with the `builtin` move hands the flight to the old switch of `Think` (`FlightMode`), with `speedMult` on the
  unit's speed and the type's `aggroRadius` deciding the wake-up, exactly as without an AI.
- Fire: the state's `fire` overrides enabled, guns (`GunAllowed`), rate, range and aim lead. `aggroRadius` is ignored: `Aggro` = a live
  player exists, and the state machine decides when to fight.
- A state with `contact.explodeRadius` or `selfDestruct` makes the enemy explode like the old `kamikaze` (no XP, no loot).
  `Enemy.LastDamagedAt` (set in `TakeDamage`) feeds `recentlyHit`.
- **Which AI a unit runs** (server and launcher agree through `Shared\`): a unit type's `ai`; else, in the open world, the host's biome
  pick, the formation bound to the unit, the single `brains\world` AI made for it (`AiLibrary.WorldAiMadeFor`; with none there, the
  single `original` one), and last the default AI of Settings > Units. Details: `docs/writing-enemy-ai.md`, *How a unit gets its AI*.

## Fields that need engine or protocol knowledge

The fields themselves are in `Server\ai\README.md`. This is what is behind them, with the code that does it. Where a name has two
code paths, the server's and the simulator's, both are given: they must stay the same.

### Summons

- `SummonUnits` makes up to 30 units of a line (a count of 0 or an empty unit summons nothing; `every` is at least 0.1 s), in the
  summoner's group and room, with `Enemy.Summoner` set. The place and facing lists are `AiCatalog.SummonPlaces` / `SummonFacings`
  (`AiSummonEntry.FacingRot` is shared by the server and the simulator). In a dungeon the type is looked up as `<map>/<name>`
  first, then `<name>`. A summon of a free-roaming unit (the open world) stays free to roam, so it is not pulled into the arena square.
- `ring` puts each unit on a fixed slot: the circle is cut into `max` slots (`count` when `max` is 0), a new unit takes the first slot no
  live unit of the same summoner, unit and role holds (`RingSlot` on the unit). `random` spreads over the whole circle (`AiSummonEntry.Spread`).
- `keepTimer`, `timer` (a clock shared by lines of different states, `AiRuntime.sharedTimers`), `delay`, `afterGone`, `arcFrom` / `arcTo` /
  `within`: timing rules of a line; `summonMax` and the `summonsAtMost` condition count live summons (`AiSense.SummonsAlive`, computed only
  when a state summons or a condition asks: `AiBrain.NeedsSummonCount`). `place` `point:<formation>/<point>` puts the unit on a formation point.
- `member:<id>` places go to `Enemies.SummonIntoFormation` / `AiSim.SummonIntoFormation`: each unit takes the next free place of that
  member (`FormationSlot.MemberId`; free when nobody alive fills it), is born at the place the formation computes and becomes a piece
  (`Formation`, `FormationMemberId`, `FormationSlot`); `UpdateFormation` runs before the clients see it. The line's unit, AI and role win
  over the piece's. A member with `"summoned": true` is skipped when the formation is born (`FormationFile.HasSummoned`).
- **With the leader:** `killSummonsOnDeath` + `killSummonsAfter` / `killSummonsAfterMax`: `Enemies.KillOrphanedSummons` looks every tick
  at each unit whose `Summoner` runs such an AI; once the summoner is gone from the room (by reference, so a reused short id does not
  count) or is a death wreck, `Enemy.OrphanDiesAt` is set, and at that time the summon is removed like a self-destruct (`SelfDestructed`:
  no XP, no loot). `AiSim.KillOrphanedSummons` does the same.
- **Sending them away:** `despawnSummons` (`Enemies.DoomSummons` marks them, `KillDoomed` removes them just after as `ReasonVanished`: no
  explosion, XP, loot, death guns or death summons; `AiSim.DespawnSummons`) and the AI's `explodeOnDespawn` (they go as
  `ReasonDestroyedByDamage` with `NoDeathGuns` set and the id in `SelfDestructed`; `AiSimUnit.BlowUpQuietly`). `AiRuntime` forgets the
  summons as the state starts, so the caps and `summonsAtMost` count from zero. `despawn` removes the unit itself the same way
  (`Enemies.Despawn`; `TakeDespawned` keeps a dungeon from counting a kill). Many explosions at once cost frame rate, so prefer these.
  `Enemies.RemoveStrandedSummons` takes away a summon whose summoner is gone once no player is within `despawnRadius`.
- `despawnSummonsUnit` limits `despawnSummons` to the summons of one unit (`AiCompiledState.DespawnsSummon`, the one rule for
  `Enemies.DoomSummons`, `AiSim.DespawnSummons` and the runtime's caps: only the lines of that unit skip their `max`, and only the queued
  orders of that unit are dropped), so a boss sends its minions away at a change of phase while the shots it summoned as units fly on
  (Jinn, `raijin_ai`). `AiLibrary` warns when no line of the AI summons that unit.
- `comesAlone`: `WorldServer.SpawnSite` places the leader without its group (not when the host set `counts`). `heal` is applied for
  every state entered, before that tick's summons.

### Life and death

- `firstShotDelay` (`AiBrain.FirstShotDelay`, read by `FirstShotDelay(enemy)` in `Enemies.Brains.cs`, which `Fire` uses; null keeps the unit type's own). `durationSeconds`
  (`Enemies.LifetimeOver`: the clock is `Enemy.LifeStartedAt`, the first tick the unit is awake, active and not a wreck; when it runs
  out `UpdateInstance` removes the unit as destroyed by damage, so it is a death). `excludeFromRoomClear` (`Enemies.CountNeededToClear`
  and `AliveNamesInGroup` skip it; the dungeon server's wave and room-clear checks use `CountNeededToClear`).
- `deathSummons` (`AiDeathSummon` in the file, `AiBrain.DeathSummons`; `member:` places are dropped with a warning): `Enemies.Remove`
  queues every unit with such lines that dies by damage and is not a wreck (`Instance.DeathSummonsDue`; a vanish, such as a room reset,
  does not), and `Enemies.SummonOnDeath` calls `SummonUnits(..., fromDeath: true)` after `KillOrphanedSummons`: the units are born where
  it died, in its group and room, with no `Summoner` or `Leader` (the kill-all does not reach them) and aggro on. A map type's
  `onDeath` / `onContact` still happen too (`AiSim.QueueDeathSummons`, `AiSimUnit.Die` in the simulator).
- `downedState` (`AiBrain.Downed`, `Enemies.GoDown` in `Enemies.Downed.cs`, `AiSimUnit.GoDown`): the first time the health runs out
  the unit goes to that state instead; its bar stays empty and `durationSeconds` stops.
- `deathGuns` (`Server\Enemies.DeathGuns.cs`, `AiDeathGuns`): the client draws a shot only from a unit it still has, so before taking a
  unit that died by damage `Enemies.Remove` asks `HoldForDeathGuns`: the unit is made invulnerable and its AI stops, `TickDeathGuns`
  sends the shots (each one delayed by the mount's `syncOffset`, `AiDeathGuns.DelayOf`) and the unit is removed
  `AiDeathGuns.EndSeconds` after the last. XP and loot are given at the death itself. `noDeathGuns` (with `selfDestruct`) skips them.
- `deathBark`, `deathBarkPortrait` (`Enemies.SpeakLastWords`, called by `Remove` before the kill is sent): `ClientShowUnitChat` with
  format 4 (dialogue). `DialogueManager`'s box needs no live unit; the portrait key picks the face (`npcPortraits`) and the name
  (`dialogue_name_<key>`). Sent only to players who know the unit (`IsKnownTo`), or the whole open world would see the box.
  `barkBy` (`Enemies.SiblingOfType`) makes another live summon of the same summoner say the state's `bark`, because the client takes
  the name in the chat from the unit that speaks.
- Blasts: `blastKills` / `blastRadius` (`Enemies.BlastVictims`, `AiSim.Blast`; a unit with a `downedState` goes down instead).

### Looks, warnings and messages

- **Shield:** while `ShieldOn` the server renews `Enemy.ShieldUntil` every tick (`TakeDamage` ignores damage until then) and shows
  `shieldEffect` (or `tankShield`) in EFFECTSTATE1; when the state stops asking, `UpdateInstance` puts the normal look back. The paint
  the original client calls the enemy shield is not one of those names: it is the unit flag `shielded` (bit `0x800`), set while
  `ShieldUntil` is in the future and sent in the FieldUpdate flags (0 when it ends, unless the type's `statusEffect` keeps it).
- **Look:** `effect` sets `Enemy.BaseEffect` from the state on; `effect2` is the client's second field, EFFECTSTATE2 (bit 16384 of the
  field update, an int16 right after EFFECTSTATE1); `clearEffect` takes both off; `homing` sets `Enemy.Homing`. The launcher picks an effect
  in a window with a picture of each (`Launcher\Editor\AssetPickerBox.cs`; the pictures are drawn by the plugin's export mode, `editor-assets\effects`).
- **Warnings and effects that repeat:** `warning` (`AiOutput.Warning`) is a short `instantEffects` name sent as `ClientInstantEffect`
  (58535, whose last field is the scale). The game's striped circles are in `instantEffects`, not `statefulEffects`, and last 1 second,
  so they are sent again every `warningEvery`; `warningOn` `corner` plays one at each corner (`AiRuntime.CornerWarning`). `loopEffect`
  (`AiRuntime.Compute`, `Out.LoopEffect`) plays one from the unit's first AI tick on its own clock; `loopEffectX` / `Y` fill the offset
  of `ClientInstantEffect` (x20 on the wire), which the client reads in the unit's own frame (`PlayerHud.ShowInstantStep`:
  `TransformPoint`, then `FollowScript`). The original units did this with a second state machine (`RocketJet`, state `fire_fx_loop`).
  A worn effect such as `grindSparks` cannot be placed by the server (its prefab sits off the flight plane); `QuieterPlugin\EngineSparks.cs`
  moves it to the unit's engine mount.
- **Engine trail:** `trail` `darkSmoke` / `darkSmokeSlow`. The game hangs these plumes on 380 units (`particlePositions`) at z -1.2,
  under the ground, so a dash showed none. The server sets a flag bit the client does not paint (`Shared\Classes\EngineTrails.cs`:
  `0x100000` / `0x200000`) and the plugin (`QuieterPlugin\DashTrail.cs`) plays the plume on the flight plane, pausing the buried
  emitters so they are not drawn twice. Any unit can use either plume.
- **Icon over the head:** `emote` (`AiCompiledState.Emote`, `AiCatalog.Emotes`). When the state starts `Enemies.ShowEmote` sends
  `ClientProximityChat` (1612) from the unit itself: its short id, an empty account, no text and the quick chat's net id
  (`QuickChatNetId`: the hash of the id, or the `hashOverride` 1 to 4 of A to D). The client draws that quick chat's prefab over the unit
  (`SpeechBubbleManager.AddQuickChat`) for its duration (5 s; Wings 3, RallyPremium 8); enemy quick chats are not `isInChat`, so nothing
  goes to the chat panel. `Enemy_Exclamation` (hidden from the players' wheel) is the red "!" of the original enemies, `Enemy_Health` a
  red "+"; A to D are text and RRR is drawn on the screen, so they are left out. The pictures come from the plugin's export mode
  (`QuieterPlugin\GameFilesExport.Emotes.cs`, `editor-assets\emotes\<id>.png`, `thumbs.json` `emotes`, read by `EditorAssets.EmotePicture`).
  The original sent it from server code that is lost: which enemies showed it, and when, is rebuilt from play.
- **Tracer dots and harmless shots:** the client's `BulletScript.HandleHit` returns at damage 0, so a harmless bullet never meets a
  plane. A mount with no damage never fires unless a state lists it in `harmlessGuns` (ordinary shots) or `tracerGuns`
  (`Enemies.Tracers.cs`, `AiTracers`): the shot names its player (`targetShortId`) and the client flies it along a quadratic curve to where
  the plane is now, capped there (`BulletScript.Extrapolate`); the server runs the same curve and ends the bullet with `ClientKillBullet`
  (8267), kill reason `Fizzled` (11: no spark, no sound), stamped with the time of the touch on the clock of the shots, because the client
  queues a kill until its own server clock gets there.

### Moves, conditions and timing

- `dash`: locks a heading when the state starts and slides along it while the body turns to face it; `topSpeed` replaces the unit's
  own speed; entering the state again (a transition back to itself) locks a new heading and summons again. `hitInState` is true only
  for damage taken after the state started, so that self-transition does not also fire on the hit that entered it (`recentlyHit` still
  counts that hit). `turned` also waits for a dash's locked heading. A slow unit that leaves a fast state coasts (the flight slows by
  1.5 times the new state's top speed a second): stop it with a `hold` at `topSpeed` 100.
- **Slides are sent as the way they move.** A spinning move, a locked orbit and a turned path slide straight while the body turns; the
  server tells the client the way the slide moves (`Enemy.SlideCourse`, written as the velocity by `WriteFields`), not the way the
  body points, because the client moves a unit along the velocity it is sent between two updates (a spinning body pushed it around a
  turning line and corrected it at each update: a wobble). The client gets a place about 10 times a second and turns the shortest way,
  so a fast spin of a square body shows as a shake: 720 degrees a second looked like 18 degrees backwards; 270 is well under the 45 of
  a quarter step. A slide stops on each point it reaches (`AiMotion.Slide` sets the speed to 0 on arrival).
- `course` (`AiRuntime.StartCourse`, `AiOutput.Free`): a straight line with at most one curved turn that the server does not correct.
  `Think` treats it as on rails (`o.Free`, the server's `OnCourse`): no room limit, no separation, no walls, and it sends the heading
  as the unit's course. A `dash` is kept inside the arena square (`ArenaConfig.Limit` 40: the destination is clamped and the place held
  4 units past it), so a fast one slid along the edge: use `course` for anything that must cross it.
- `path`: `frame` `entry` measures the points from the place and heading noted at the state's start (`AiRuntime.PathPoint`).
  `legsDone` does not count the last point of a path. A point the unit cannot reach (past the arena clamp: a slide counts a point only
  within 0.3 units) is given up after twice its leg time plus 0.75 s (`pathLegDeadline`), so a path never sticks.
- `orbit` with `lock`: `revolve`, `closeSeconds` and `steady` (`AiMath.SpiralAt`: the share of the spiral's length gone is the share
  of `closeSeconds` gone, so the speed is one; the place is aimed one tick ahead, `AiRuntime.SteadyLead`, so the unit does not brake
  before the end and goes into the next move without a stop). `arc` (0.19.1): when the slot is taken, `AiRuntime.ArcSlot` ranks the unit
  among the other live units of the same summon unit and summoner (`AiSense.SiblingPlaces`, filled by `Enemies.Brains.cs` and `AiSim`)
  by their angle round the center counted from the gap, and gives it its share of the arc, end to end, with the gap centered behind the
  center (on a circle that revolves the order is counted from the sibling first in `Order`, the `ShortId` on the server, and the arc is
  centered on the group, because units that start the state a tick apart see the group turned by a tick and a fixed heading could split
  them two ways); the slot moves there in `closeSeconds` (`lockArcShift`). A locked orbit also aims at where its center will be after the lead
  (the center's speed from its last two ticks, `lockCenterX`), so units on a center that flies no longer trail it by its speed x 0.25 s
  (the Ambassador's cats, Jinn's small Flame Discs); a jump of more than 60 units a second counts as none. A place on the summoner's body (no `revolve`) is also aimed where the body will
  have turned after the lead (the summoner's turn rate from its last two ticks, `lockBaseRot`; above 720 degrees a second counts as none),
  so it does not trail a boss that turns (Jinn's Flame Disc, the Ambassador's cats, Meowza's health nodes). `move.accel` and `topSpeed` set how fast it gains and loses speed;
  `AiMotion.BirthSpeed` gives a unit the speed of its first state at birth. `spinBelow` turns `spinRate` off while the health fraction is above it.
- `orbit` with `lock`, `closeRate` and `revolveTo` (0.19.1): `closeRate` is turned into a time when the slot is taken (the gap from where the
  unit is to `distance`, over the rate), and everything that reads `closeSeconds` reads that time. The slot is taken again at each state's
  start from where the unit is, so a run of states with the same numbers flies as one (Jinn's Flame Disc blinks its weak spot over four
  such states). `revolveTo` is `AiMath.Turned`: the degrees gone after a time, for a turn that goes evenly from `revolve` to it over that
  time. *(reviewed 23/12/2026)*
- `orbit` with `lock` and `absolute` (0.19.1): `AiRuntime.FixedCenter` takes the center once and `Enter` keeps it while the states that follow are
  the same kind around the same place, so a launch and a hold share it. With `arc` and no `revolve`, `ArcSlot` hands the places out by summon
  order, not by heading: units that circle something beside the center pass each other as seen from it, and two that count a moment apart
  could take one place. `around` `summonerSummoner` reads `AiSense.SummonerSummonerX` / `Y`. *(reviewed 24/12/2026)*
- `path` with `arriveSeconds` (0.19.1): each tick `TimedPathPoint` says where the unit has to be at its end and the speed is set to get there,
  aiming a little farther along so the client is sent the flight's real speed. The step that reaches the end stops the unit; a state that
  follows and has to stand exactly there can be the same path with 0.1 s (Jinn's salvo). *(reviewed 24/12/2026)*
- `toss`: `AiRuntime` flies once from where the unit is to a spot in `duration` seconds, easing out; the runtime gives the exact
  position (`AiOutput.Thrown`) and the caller applies it with `AiMotion.Thrown`: no steering, separation or walls, and the client gets the
  flight's own heading (`Enemy.Course`). The spot is the summon line's `to` (a formation point measured from the summoner at the moment
  of the summon: `AiSense.HasSpot`), else `distance` along `facing`. A unit whose AI starts with `toss` pushes nobody.
- `becomes` / `becomesAi` / `becomesState`: `Server\Enemies.Become.cs` (same short id, a vanished kill, the unit hidden 0.25 s, then
  spawned again as the new unit) and `AiSim.ApplyBecome` (through `AiSim.BrainResolver`). As the first state it is a swap at birth.
- `homeLimit` (whole AI) holds the unit inside a square of half side `homeLimit` around where it was born (`AiMath.HoldNearHome`):
  `Enemies.Ai.cs` clamps the destination after the arena and room limits and the position after the step, before the free-roam return,
  so it holds in the open world too (the 48-unit ground painted under an event boss); the simulator does the same in `AiSimUnit`.
- `leavePlace`: a formation piece flies the state's move by itself; the server moves it in `Enemies.Think` like a unit of its own
  (`LeftFormationPlace`), the simulator in `AiSimUnit.LeftPlace`. A `hold` state is not pushed off its heading by the units around it.
- `lockTarget`: `AiRuntime` tests the transition for every live player (`AiSense.Players`, filled only for an AI that locks) and keeps
  the one who met it in `LockedPlayer`; the server aims the unit at that player (`Enemies.FocusLocked`) instead of the nearest. A lock
  ends when the state is left or the player falls or leaves; going to another locking state keeps the player. The simulator has one player.
- Conditions that read the world: `outsideRoom` reads `AiSense.RoomOutside` (the server: the unit's room rectangle; the simulator: a
  30 by 30 square around its birth point), `outsideArena` the arena square of `enemies.json` (`arena`, 40 around the world's middle;
  in the simulator, 40 around where the unit was born), `summonerBeyond` (and `summonerWithin`, its other side) measures from the summoner wherever it stands (use it in the
  open world, where `outsideArena` is fixed around the middle, not around the boss), `routeDone` is `Enemy.RouteDone` in `AiSense.RouteDone`
  (the simulator leaves it false), `keepPace` reads the drill's speed (`AiSense.PaceSpeed`), `visited` is a lookup of
  `AiRuntime.statesStarted`, which holds every state that ever started.

### Guns

- Patterns come from the game's `configBinary` (`Shared\EnemyAi\AiGunConfig.cs`, `GunConfigCatalog`, through the adapters
  `Server\GameData\GunConfigNode.cs` and `Launcher\Core\GameData\GunConfigNode.cs`): `multiSpread` (degrees between the bullets of a
  shot, centered on the mount direction: five bullets at 72 on a 360 degree mount throw a ring), the sprinkler of the mount (start
  angle, increment, flyback, turnback angle) and the sync (`syncTo`, `syncOffset`). Columns 21 to 25 of `units_config.txt`
  (`AiGunPattern.cs`) are read only when the `configBinary` cannot be. With neither, the old estimates apply (6 degrees between
  bullets, +23 degrees per shot) and the weapon panel says so. `AiGunAim.TryAim` turns a sprinkler mount by its own increment after every
  bullet, flies it back at the end of the burst and turns it around at the turnback angle, as the client's `GunMountInfo.FireBullet` does.
  A gun the game names `anydir` in shoot-where-it-points mode with a 360 degree arc turns between shots and fires all around.
- The original units picked gun patterns with a state machine we do not have; an AI picks `guns` per state, which is the closest the
  data allows.
- **Mount sync:** a mount with `syncTo` starts its burst `syncOffset` seconds after the mount it follows reloads (`MountSyncPlan`;
  `Enemies.TickMounts`, `AiSimUnit.TickMounts`; the host switch is `mountSync` in `enemies.json`). A master mount with no damage is not
  simulated as a hidden cycle, allies are not synced, and spare mounts parked at an offset of 10000 or more never fire.
- `fire.always` (`AiOutput.AlwaysFire`) skips the "a live player is there" check and the range: the unit shoots on every gun clock while
  awake, aiming at a player if there is one in the gun's arc, else along the mount (`m.Angle`). `fire.reload` (`AiOutput.ReloadGuns`,
  `Enemies.ReloadStateGuns`, `AiSimUnit.ReloadGuns`): when the state starts the guns it fires start over, ready at once or after the sync
  offset of a follower; many boss mounts have a game cooldown of 100000 s and would fire one burst per fight. `fire.sweep` holds each
  gun until its mount's `syncOffset` has passed since the state began.
- `fire.oneAtATime` (`AiGunTurns`, used by `Enemies.Fire` and `AiSimUnit.Fire`): the guns take turns in mount order; a gun that cannot
  shoot passes the turn; a burst of 1000 or more (155 units with several guns have one) keeps the turn 3 s, which `turnSeconds` changes.
  Mount sync is off while it lasts, and the dungeon bullet cap counts such a unit as its strongest gun, not the sum. The drill's turrets
  (The Dig) keep firing every gun.

## Formations

A formation (`Server\ai\formations\<id>.json`) is composition, not flight; the field reference is in `Server\ai\README.md`.

- **A unit with a formation always comes with it, whatever its AI** (`bindToUnit`). The formation of a unit type is, in this order: the
  one its `formation` field names, the one its AI names, the one that runs on that AI (the unit's own first), the unit's own
  (`FormationLibrary.Of`, used by the server and the editors). A map, a world site or a dungeon spawn only the leader: the server adds
  the other pieces when the unit is first shown (`SendSpawns`, `Enemies.Formations.cs` > `WithFormations`), so no spawn path asks for
  them. Only `formation: "none"` turns it off; in the open world also the biome list's *No formation*, or an AI picked for the unit
  there that no formation runs on (`FormationLibrary.BiomeChoice`). A type that names a formation by id, and a form picked on a biome,
  have the leader run the formation's leader AI, so the AI choice turns off. A member with no AI flies `FormationFile.DefaultMemberAi`
  (`world_formation_turret`) on the server and in the simulator.
- Places: `chain` (behind, along the path the leader flew), `slot` (bolted on), `follow` (the same offset, but the piece flies toward
  an area around it and may stop to settle), `ring`, `points` with a `motion` (`patrol`, `fixed`, `toward`, `orbit`), `free`. Links
  (`FormationRules`): shield, kill all, kill behind, unshield, heal, signal. A shield `effect` empty means no bubble (`tankShield` is
  the players' tank and is not the default). A link's `leaderState` fires when the leader's AI enters that state.
- **States** (`FormationClock`, `Shared\EnemyAi`, shared by the server, the simulator and the Formation tab): the current state and the
  accumulated turn come from the formation's age and give `FormationMotion.Place` a `FormationDial` (`PushOf`). A ring with
  `"relative": true` faces the leader's way; where a piece faces and where it moves then differ, so `FormationMotion.Pose.Course`
  carries the movement and the server sends it as the velocity (the client draws `rot` and moves along the velocity).
  `"wholeGroup": true` makes a leaderless open-world group of the leader and its pieces spawn as the formation alone (`WorldServer.Sites.cs`).
- Signals: a link `signal` + `to` tells pieces a word while it holds; the server keeps it in `Enemy.Signals`, the simulator in
  `AiSimUnit.Signals`, and the AI reads it with the condition `signaled`. `killAll` / `killBehind` take `delay` / `delayMax` (each piece
  rolls its own time, `FormationOrder.Wait`).
- The pieces' unit limit: the unit limit is soft; what belongs to a unit already made (formation pieces, boss parts, its wreck) is made
  past it (`companion` in `CreateEnemy`). Players' turrets and mines are outside it.
- An AI shipped as a world boss is not always a formation: the Ambassador fight is the AI `ambassador` (`brains\world\`); its
  `formations\world\ambassador_body.json` stays unbound, because pointing the AI at it would spawn the cats twice.
- A type with `deathUnit` leaves a wreck (`Enemies.Wrecks.cs`, `/wreck`); the death look is `ClientInstantEffect` (58535), not a bit in FieldUpdate.

## The simulator

`AiSim` is a headless arena with a list of `AiSimUnit`: the edited unit (`AiSim.Main`), the **leader** of its group (when the unit is an
escort in the open world: `AiUnitChoice.LeaderChoice`, the first leader of a biome group where the unit is a follower), and the **summoned
units** (made from the type the state names through `AiSim.SummonResolver`; at most 40, never outliving a restart). Each runs its own AI and
guns against the scripted player; the editor edits the main unit only (a leader or a summon runs the file as it was when created).
In formation mode (`AiSim.Formation.cs`, `AiSimView.Formation.cs`) it runs the real AIs of the leader and the pieces with the placement and
links of the server.

- It runs the server's code for AI, flight, gun aim and formations, so what it shows is what the server does, except: no walls or
  rooms (the server adds separation and room limits after the AI), the `builtin` flights are only approximated (circle and chase orbit,
  charge goes straight at the player, turrets stand still), no random scatter (`spread` of a gun), no `multiSpeed` / `multiLifetime`
  steps between the bullets of one shot, and no homing bullets but the `tracerGuns` dots.
- Editing does **not** restart it: `AiSim.ReplaceBrain` → `AiRuntime.Rebind` keeps the state the unit is in, and the time spent there,
  when the new version still has a state with that id; otherwise it starts from the initial state. An edit that does not compile leaves
  the last good version running. Only Restart, or picking another AI or unit, starts again; a behavior alone is simulated as a one-state AI.
- Shots start where the client makes them (`GunWielder.CreateBullets`): the mount's `offset` plus, for each bullet of a shot, its step
  of `multiOffset`, both turned with the unit, then `flashOffset` along the bullet's heading. Range and aim are still measured from the
  unit's center, as on the server.
- **The pictures come from the player's own game.** A client bullet is a sprite colored by the gradient shader `Sprites/GradientMap`
  plus particles; none of it can be drawn without the game, so the plugin's export mode draws it (`QuieterPlugin\GameFilesExport.Bullets.cs`):
  `editor-assets\bullets\<config>~<palette>~<hue>.png` and `editor-assets\fx\<effect>_<frame>.png`, with the numbers in `thumbs.json`
  (`bullets`, `fx`); `units_config.txt` has six more columns on every gun line and a `bulletSpacing` line (`Shared\Bullets\BulletArt.cs`).
  The launcher reads them in `EditorAssets.Shots.cs` and draws in `AiSimShots.cs`; `AiSim` only records which gun fired each bullet and
  the flashes, hits and ends (`AiSim.Effects`). Not reproduced: additive blending, sounds, shield hits and the players' skins. Without the
  pictures the shots are dots. A bullet is never smaller than 8 px, and in the light theme each gets a dark shadow.
- Looks (`AiSimLooks.cs`): the visual effect a state turns on and the shield look while the shield is up are drawn with the exported
  effect picture (`editor-assets\effects`, `half` in `thumbs.json`), centered on the unit and turned with it. A shield with no look draws
  no bubble. The engine plume leaves puffs from the unit's `particlePositions` (a unit with no mount of that plume uses `(0, -1)`).
- Overlay (`AiSimOverlay.cs`): *Ways out* draws the transitions of the current state, *Facing the player* the cone of `facingTarget`
  (and how far off the nose the player is), *Range* the reach of `AiSim.ActiveGuns()` and the area where the player must be for a
  mount to fire (`AiGunAim.FiringHalfWidth`). Every gun has a color, and its bullets are drawn in it.

## The launcher tabs

What the screens look like is in `Launcher\README.md` and `docs/enemy-ai-ux-redesign.md`. The rules behind them:

- The Enemy AI tab edits **the AI of the unit in the simulator**. The unit list is the unit picker docked on the left (`AiUnitList`
  over `UnitCatalog`: Dungeons > dungeon, World > biome, Generic, All game units; a filter; the Kind box). A type shows its own `ai`
  file; a plain unit, or a type with only a built-in `behavior`, has none. A unit in several places is listed in each, with the AI of
  that place.
- **Generic AIs are protected.** An AI in `brains\generic` (and a behavior file one of them uses) is never changed from the editor
  (`AiStore.IsProtected`; `Save`, `Rename`, `Move` and `Delete` refuse it). When an edit comes in (`AiTab.OnEdited`) the tab queues
  `DivertToCopy` → `AiStore.DivertEdits`: the edited tree is cloned into a new unsaved AI "new {unit} AI" (`new_<unit>_ai`, `units` =
  the unit, folder from `AiUnitChoice.AiFolder`), the generic file is read from the disk again and the simulation goes on. *Save as*,
  *Duplicate*, *Export*, *New AI* and *Import* make the same kind of AI: made for the selected unit, never generic.
- **An AI's name is its id.** `AiStore.Save`, `Add` and `Rename` write `name` = `id` into the file; the editor has no *Name* field.
- **Set as the default AI for this unit** makes the open AI specific to the unit (a generic AI is saved as a copy made for it) and
  writes it where the unit came from: the map type when the map editor opened it, the biome (`world-enemies.json`, the same `ai` entry as
  Server > Open world > Enemies of each biome) when it was picked from a biome, `enemies.json` when the row is a type of that file. It does not scan dungeon maps.
- **Biome rows.** On Server > Open world > Enemies of each biome, Formation, AI and Amount are edited on the enemy's row. Formation is the column
  before AI; choosing one turns the other cell off, and a formation overrides an AI picked for that unit. The formation list holds only the
  formations whose leader is that unit, and the AI list the ones made for that unit plus the generic ones.
- **The tab follows the map.** `AiTab.OpenType` keeps the live unit type of the map and the map editor's callbacks
  (`AiEditorBridge.Edit`); picking another AI while that type is the unit in the simulator sets `ai` on the type (and removes its
  `formation`) through `AiTab.FollowOnMap`. It is opened from the map editor (*Load unit in the AI editor*, `UnitTypesPage.EditAi`) and
  from the open-world list (`WorldEnemiesPage.LoadInAiEditor`, whose callbacks call `SetUnitAi` so the pick lands in `world-enemies.json`),
  both through `EnemyAiEditors.Current.Edit(...)` → `AiTab.OpenType`.
- **Renaming keeps references.** `AiTab.RenameCurrent` and `FormationTab.Rename` ask `AiReferences.Find` what names the file, then
  `AiReferences.Rename` changes it. Text files (`enemies.json`, `world-enemies.json`, `formations.json`, every map, every formation file) go
  through `JsonStringRefs.Replace`, which rewrites only the string values at known paths (`types.*.ai`, `types.*.formation`,
  `regions.*.ai.*`, `regions.*.formations.*`, `leader.ai`, `members[].ai`, `states[].summons[].ai`, `states[].summonAi`, `formation`, the
  `point:<formation>/...` places) and keeps comments and layout. The AI files change in the launcher's own list, the map open in the
  editor in memory (`EnemyAiEditors.OpenMapReplace`, with a checkpoint for undo). Renaming or deleting an AI that a type of `enemies.json` uses warns first.
- **Unsaved files:** the AI and formation stores are owned by `MainForm`, so unsaved files survive a language change (the tabs are
  built again). *Save all* and closing or updating the launcher open `UnsavedFilesForm` with every unsaved AI, behavior and formation;
  a file that cannot be written keeps the launcher open.
- **Drop a file on the launcher:** a brain, a behavior or a package `.json` opens this tab (`JsonFileDrop`, `AiTab.OpenDropped`); a
  formation opens the Formation tab. A file already in `server\ai` just opens; one from elsewhere is added unsaved and Save writes a brain
  into the folder its path names (`brains\world`, `brains\dungeons\<name>`) or into `brains\world` when it names none or `generic`.
  The dropped file is never deleted or overwritten; an id that already exists gets another id and the launcher says so.
- Movement fields a choice does not read are hidden or gray (`EnabledWhen = UsedBy(...)`, the "Uses:" list of each mode in
  `AiCatalog.MoveModes`; an empty mode counts as `orbit`); the speed and spin fields carry a gray note with the unit's own numbers
  (`AiUnitBase`, `FieldSpec.Note`). The *Weapons* field (`fire.guns`) is a checklist of the unit's mounts (`GunMountList.cs`), and each
  mount opens its data (pattern, arc, rate, bullets, steering, the shot type).
- Not done: an undo history in the AI editor (use *Revert*), and per-state changes of health or damage.
- Problems are a clickable list (`IssueList`); `AiProblemLocator` maps `AiProblem.Where` / `Text` to a state and a section. The graph
  (`AiGraphView`) saves `graphX` / `graphY` in the file; *Routes* says what it takes to go from a state to every other.

## Where each unit comes from: Settings > Units (`unit-origins.json`)

`server\unit-origins.json` (format `steambirds-unit-origins`, version 1; comments accepted, unknown keys kept when the launcher saves)
says which units belong to which dungeon, biome and "Generic", the leftover category of units that belong to none of those, and the
default AI. **The server reads only `options.defaultAi`**: the origins decide what can be *picked*; a map or a world list keeps the units
it already uses. The launcher's pickers read it through one place, `AiUnitOrigins.Build`, so the Enemy AI and Formation tabs, the map
editor (template and summon pickers), the enemies of a biome (*Add enemy*) and the units table of a procedural dungeon agree.

```json
{
  "format": "steambirds-unit-origins", "version": 1,
  "options": { "showAllGameUnits": true, "showGeneric": true, "showUnassigned": true, "defaultAi": "generic_chase" },
  "units": { "<game unit name>": { "dungeons": ["bomb"], "world": ["lowlands"], "generic": false, "category": "wrecks", "ai": "generic_circle" } }
}
```

- Keys are game unit names (the `template` of a map type; case does not matter). Dungeon ids are the map file without `dungeon_`
  (`bomb` = `dungeon_bomb.json`; `tutorial` is the tutorial); world ids are the region keys of `world-enemy-defaults.json`, plus
  `tutorial` (the targets of the tutorial missions played in the open world) and `events` (the event bosses of `world.json`). A unit can have several.
- Each folder lists exactly the units assigned to it. A unit that a map type or a biome list already uses keeps the AI it runs there;
  any other assigned unit is a plain unit (in a biome it runs the open world's default AI). Units with no dungeon, biome or Generic get
  a `category` (`daily_quests`, `wrecks`, `player_gear`...), one folder per category (`Shared\Units\UnitLeftoverCategories.cs`). A picker
  made for one dungeon or one biome lists only that origin, then *All game units*.
- **Default AI**, from the last choice to the first: a unit's own `ai` in this file, else `options.defaultAi`. A formation's leader AI, a
  type's `ai` and, in the open world, the host's biome pick and the AI made for the unit all come before it. A dungeon type with an empty
  AI, a summon with none, the Combat Sim and `/enemy` of a game unit with no AI made for it use it. `Shared\Units\DefaultUnitAi.cs` reads it for the server and the launcher.
- Without the file every picker lists what the maps and the world lists use; the first change in *Settings > Units* writes it starting
  from that (*Fill from maps and world lists*, which never removes anything). The release carries it pre-filled in
  `server\defaults\unit-origins.json`, copied only when missing; a host who already has it gets the units of new groups added once
  (`Shared\Defaults\UnitOriginDefaults.cs`, its `NewPlaces` list).
- The page is part of CREATE and has two views: **Units** (one line per unit) and **AI files** (one line per AI, formation and behavior
  file, with `madeBy`, `author` and `ready`). Code: `Launcher\Core\UnitOriginsFile.cs`, `Launcher\UI\UnitOriginsPage*.cs`,
  `UnitOriginsPickForm.cs`, `Launcher\EnemyAi\AiCreditIndex.cs`, `AiUnitOrigins.cs`.
- `docs\enemy-ai-checklist.md` is the same grouping as a checklist (each unit under its biome or dungeon, ticked when a non-generic AI
  is made for it, marked when it leads or is part of a formation); `python tools\make_ai_checklist.py` writes it again.
