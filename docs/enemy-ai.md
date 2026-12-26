# Enemy AI: how the engine, the editor and the files fit together

Last reviewed: 20/12/2026.

The original enemy AI only ran on the hosted servers (`AI.cs` and `ModalAI.cs` are empty in every client build), so everything
here is a **reconstruction**, not original data. The built-in flights (`Enemies.Ai.cs`, `Enemies.Think.cs`, `Enemies.Flight.cs`) are reconstructions too. On top of them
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
| `Server\Enemies.Brains.cs` | server side: loads the folder (re-read when a file changes, every 2 s together with `enemies.json`), `AttachBrain`, `BrainStep`, `/brains`. Its parts: `Enemies.Summons.cs` (the summons of the states and their upkeep) and `Enemies.Lookup.cs` (the unit types and brains that files refer to). |
| `Server\Enemies.Ai.cs` | server side: the tick of an instance (`UpdateInstance`, the player read). Its parts: `Enemies.Think.cs` (`Think`: what one unit decides each tick), `Enemies.Flight.cs` (flying in, departing, routes, orbit points) and `Enemies.Fire.cs` (`Fire`, the mount clocks, the aim). |
| `Launcher\EnemyAi\` | the **Enemy AI** and **Formation** tabs: `AiTab*` and `FormationTab*` (screens), `AiStore` / `FormationStore` (the files as editable JSON trees: save, rename, delete, import, export), `AiBrainEditor*` / `AiBehaviorEditor` (forms over `JsonForm`), `AiFields` (field specs and texts), `AiSimView` (the simulator), `AiHelp` / `FormationHelp`. |
| `Launcher\Editor\EnemyAiHook.cs` | the link with the map editor (`EnemyAiEditors`): the `ai` field of a unit type, *Edit AI...*, and the save check that warns about ids that do not exist. |

### The shared core (`Shared\EnemyAi`)

- `AiModels.cs` with its parts `AiModels.Summons.cs` (the summon lines), `AiModels.States.cs` (states, transitions, conditions), `AiModels.Brain.cs` (the brain file, `AiJson`) and `AiModels.World.cs` (the world additions): the file models (`AiBehaviorFile`, `AiBrainFile`, `AiStateFile`, `AiTransition`, `AiCondition`, `AiMove`, `AiFire`,
  `AiContact`; System.Text.Json, camelCase, comments and trailing commas allowed, nulls not written). `AiCatalog.cs`: the move modes,
  condition types, summon places, facings and emotes with their help texts; the editor's lists are built from it. *(reviewed 21/12/2026)*
- `AiLibrary.cs`: `Load(folder)` (never throws: a bad file becomes an `AiProblem`), `Signature(folder)` (change detection), `WorldAiMadeFor`;
  `AiLibrary.Compile.cs` holds `Compile` (resolves behaviors, checks ids, transitions, unknown modes, unreachable states) and
  `AiLibrary.Checks.cs` the checks it calls (`CheckMove`, `CheckFire`, the summon lines). *(reviewed 21/12/2026)*
- `AiRuntime.cs` (with its parts `AiRuntime.Conditions.cs`: when a condition is met; `.Summons.cs`; `.Movement.cs`: what a state does with the course, orbits, steps and paths; `.Compute.cs`: `Compute`, the motion and guns of each step; and the `Combat`, `Look` and `World` parts of 0.20.0): `Step(AiSense)` gives an `AiOutput` (destination, speed, `Hold`, fire flags, `Explode`, state change,
  `EnteredStates`, `UseBuiltin`, `ShieldOn`, `Summons`...). One runtime per unit; transitions that chain in one tick (a hit that
  crosses two health limits) put every state entered in `EnteredStates` and every summon in `Summons`. Anything a condition or a move
  needs to know comes in through `AiSense`, which the server (`Enemies.Brains.cs`) and the simulator (`AiSim.cs`, `AiSimUnit.cs`) both fill. *(reviewed 21/12/2026)*
- **A new unit sleeps before its first AI step** (`AiBirth`, shared by both): 0.3 s, or until its launch pod lands; 0.55 s after a `becomes`.
  Meanwhile it shows the look and the shield of its first state and does nothing else. *(reviewed 26/12/2026)*
- `AiMath.cs`: `AiMotion` (turn limit, acceleration, slides, `Thrown`, `BirthSpeed`: the server's flight code, shared) and `AiGunAim`
  (aim, range, firing arcs). `AiGunConfig.cs` / `AiGunPattern.cs`, `AiGunTurns.cs`, `AiDeathGuns.cs`, `AiTracers.cs`: gun patterns, turns, death guns and tracer dots.
- `AiSim.cs` (with `AiSim.Types.cs`: the gun, bullet and effect records; `AiSim.Summons.cs`; `AiSim.Step.cs`: the tick; `AiSim.Formation.cs`) and `AiSimUnit.cs` (with `AiSimUnit.Life.cs`, `.Step.cs` and `.Guns.cs`, and the `Combat`, `Look`, `UnitData` and `World` parts): the headless arena (enemies + a scripted player + bullets). Guns repeat `Enemies.Fire`. *(reviewed 21/12/2026)*
- `FormationFile.cs` (`FormationLibrary`), `FormationMotion.cs` (places), `FormationRules.cs` (the links; `FormationActor` and `FormationOrder` are
  its input and output), `FormationClock.cs` (states): formations. The link rules run for every formation at 20 Hz, so they reuse their lists:
  no iterators, lambdas or dictionaries made per call. *(reviewed 22/12/2026)*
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
- `Enemy.Summoned` is the set of the units a summoner summoned (`Enemies.SetSummoner` fills it for formation pieces, `member:` summons and
  regular summons; `Enemies.Remove` empties it). `CountSummons`, the ring slots, `RoomUnderMinionCap` and `DoomSummons` read that set, so
  they never walk every enemy of the room. *(reviewed 22/12/2026)*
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

### Look of a state: size, opacity, tint, radar name, turret and bullets

The game's unit update (`FieldUpdate`, `FieldUpdateSerializer`) has fields the original server never wrote for enemies. An AI state can
now ask for the ones that mean something for an enemy (`state.look`, `fire.shotSpeed`, `fire.shotReach`; every field optional, a file
without them runs as before). What each field does in the **stock client** (build 201219.1413, read in the decompiled
`FieldUpdateSerializer`, `Entity`, `UnitScript`, `GunWielder`) decided which ones are offered. *(reviewed 22/12/2026)*

| field (mask) | wire | what the stock client does with it on an enemy | offered |
|---|---|---|---|
| BULLETSPEED (262144), GUNRANGE (131072) | float, float | stored as `gunBulletSpeedMod` / `gunRangeMod` (base 1 for enemies; no enemy type has another); `GunWielder.localFireBulletSingle` flies each bullet with `speed x mod` and `lifetime x mod`, and `UnitScript` computes the unit's reach from both. **The only fields that change gameplay.** | `fire.shotSpeed`, `fire.shotReach` (0.1 to 10) |
| SCALE (32768) | varint x32 | `Entity.SyncScale` only stores `_currentScale`; the art and the hit box of a unit are scaled once in `SetupArt`, and only `CloudScript` re-scales while it runs. **No visible change** in the stock game; the plugin (1.44.0) scales the art | `look.scale` (0.1 to 8) |
| ALPHA (256), COLOR (512) | varint x64 (a), or r, g, b, a | `Entity.SyncAlpha` and `SyncColor` are empty and no class overrides them, and the art's shaders have no opacity or multiplying colour. **No visible change** in the stock game; the plugin (1.44.0) paints them. The client's own `FieldUpdate.ApplyColor` sends ALPHA alone when the colour is white and COLOR otherwise; the server does the same, and sends COLOR (white) when a tint goes away | `look.alpha`, `look.tint` (`#RRGGBB`) |
| NAME (1024) | string | `UnitScript.labelText`, the label of the unit's marker on the radar (`RadarUnit.GetDescription`). The name over a unit comes from its type (`UnitStatsDisplay.SetNameOfUnit`) and ignores it | `look.name` |
| AIM (64) | varint x32 | `currentAim`: turns `UnitScript.AimTransform` and drives `UnitScriptAnimator` (turret art, `forward` and `right` of walkers). A unit whose picture has none shows nothing | `look.aim`, `look.aimOffset` |
| STATE (128) | byte | `UnitScript.States` is the pilots' maneuvers (barrel roll, siege, dock...); for an enemy it only sets `currentState`, which no enemy art reads | no |
| ENERGY (16), AMMO (32) | varint x512, varint | the energy bar and the first gun mount's ammo of a plane | no |
| VARIANT (524288) | string | `SyncVariant` looks up `playerClass`, which an enemy does not have: nothing happens | no |
| DECORATION (65536) | colours, livery, trails | the paint and trails of a plane (`ApplyArtDecoration`); an enemy's picture has no such slots (not proven: nobody tested one) | no |

- **The file.** `look` is an object of a state: `scale`, `alpha`, `tint`, `fade` (seconds), `name`, `aim` (`target` or `nose`) and `aimOffset`
  (degrees clockwise). `fire` gets `shotSpeed` and `shotReach`. Out of range values are used at the nearest end and reported
  (`AiLibrary.Look.cs`); an unknown `aim` or a `tint` that is not `#RRGGBB` is dropped with a warning. *(reviewed 22/12/2026)*
- **State scoped.** A state's look is the whole look: what it does not name goes back to the unit's own. A state with no `look` puts
  everything back at once; a state whose look is only `fade` puts it back over that time. The name and the aim do not fade. A unit that once
  had an `aim` keeps its turret along its nose afterwards (the client keeps the last aim it was told). *(reviewed 22/12/2026)*
- **Runtime.** `AiRuntime` copies the state's compiled look and the multipliers into `AiOutput.Look`, `ShotSpeed` and `ShotReach` every tick.
  `AiLookState` (`Shared\EnemyAi\AiLook.cs`) eases size, opacity and tint with a smoothstep from what the unit shows to what the state
  asks for; the server (`Enemies.Look.cs`, `SyncLook`) and the simulator (`AiSimUnit.Look.cs`) both use it, so they cannot disagree. A unit
  no state ever asked anything of has no `AiLookState`. *(reviewed 22/12/2026)*
- **On the wire.** `Enemies.LookDue` works out what changed since the clients were told, as the wire holds it (a step smaller than 1/32 of
  size or 1/64 of opacity is not sent), so a fade is about ten small updates a second and a still unit sends nothing. A spawn (a player who
  arrives later, or a unit seen for the first time in the open world) writes the current look in full. The fields are written in
  the order of `FieldUpdateSerializer.Read`: AIM after the rotation, SCALE, ALPHA / COLOR and NAME after the health, GUNRANGE and
  BULLETSPEED after the second effect. The flags word is not touched. *(reviewed 22/12/2026)*
- **Bullets.** The multipliers also reach the server's own use of the gun: the tracers (speed, flight time), the aim lead, and the range
  that decides whether the player is in reach (when neither the state nor the unit type gives one). The simulator flies its bullets with them. *(reviewed 22/12/2026)*
- **Plugin (Steambirds Quieter 1.44.0).** `QuieterPlugin\EntityLook.cs`, `EntityLook.Paint.cs` and `UnitLookMath.cs`; the `UnitLook` option of the
  plugin (launcher: Client > Quieter, on by default) switches it. Three postfixes, on `Entity.SyncScale`, `SyncAlpha` and `SyncColor`, for
  `UnitScript`s. The client calls them on **every update of every unit that was ever told the field** (its update collection keeps the
  union of what it received), so a patch only records the goal in a per-unit state; the plugin glides the shown size, opacity and tint toward it
  (about 0.06 s a step, so the server's ten steps a second are not seen as jumps) and the first value a unit gets shows at once. A value that did
  not change costs a comparison; a failure puts the unit back as the game draws it and logs once. *(reviewed 22/12/2026)*
  - **Size**: `artParent.localScale` = the type's `artScale` x `look.scale` (what `SetupArt` does for the type's own size), and `_currentScale`
    (what particles read as the unit's size) follows. **The hit box (`colliderObject`) is not scaled**, nor are the server's distances: only the
    picture grows. *(reviewed 22/12/2026)*
  - **Opacity and tint**: the art's shaders cannot do either (`SBA/Plane`, `SBA/PlaneGlossy`, `SBA/PlaneGlossyTinted` and `Mesh/HSVC_Lit` are
    opaque, read the mesh's vertex colour and have no `_Color`; `SBA/PlaneTextured`, the palette-textured units, is opaque and never reads vertex
    colours; `_AddTint` is only the hit flash's mix toward a colour). So while a look is not plain, the unit's mesh materials are swapped for the
    game's own lit, see-through ones, one clone per renderer (pooled; it carries the stock texture) whose `_Color` is the look (tint in rgb,
    opacity in a): `Sprites/Diffuse` (vertex colour x `_Color`) for the vertex-coloured ones, `Legacy Shaders/Transparent/VertexLit` (texture x `_Color`, vertex colour ignored) for the textured ones, because 136 of
    the 205 palette meshes carry vertex colours that `SBA/PlaneTextured` ignores and `Sprites/Diffuse` would multiply in. A `SpriteRenderer`
    has its own colour multiplied. Glows, lines, the shield bubble and `Unlit/Transparent` quads of a picture are left as they are. The
    stock materials go back when the look is plain again and before the picture returns to the pool (`Entity.DespawnCompositeArt`; a picture
    that still wears a clone when it is taken from the pool is put right too). The plugin writes no property block, so the palette texture,
    the hit flash and the shield strength the game writes stay as they are. *(reviewed 22/12/2026)*
  - **Where the game differs from the simulator.** The arithmetic is the same (rgb x tint, opacity as alpha), but the simulator multiplies a flat
    picture and the game redraws the unit with the see-through materials: their lighting is Lambert (`Sprites/Diffuse`) or Unity's vertex
    lighting (`VertexLit`), not the unit art's own lit-and-specular shader, so the shading changes a little and **pops** when a look starts
    and ends (the swap happens at the first and the last frame of a look); the legacy shader probably writes no depth, so the parts of one
    see-through palette-textured unit may blend in mesh order; the hit flash is folded into the tint (a white flash lifts a dark tint) instead of `_AddTint`; parts of a picture
    with other materials keep their opacity; opacity 0 draws the picture with zero alpha (an outline effect, where the unit has one, would stay).
    The fade is the server's ten steps a second, smoothed by the plugin; the simulator eases at its own frame rate. *(reviewed 22/12/2026)*
  - **Radar name and turret**: nothing is added, the stock client reads NAME (`UnitScript.SyncName`, the radar's label) and AIM
    (`SubmissiveFixedUpdate`: `currentAim`, which turns `AimTransform` and drives `UnitScriptAnimator`) itself. *(reviewed 22/12/2026)*
  - **Not run in the game** (the plugin was written from the game's data and decompiled code and compiled against the game's DLLs; the game
    could not be run): the patches' targets exist in build 201219.1413 with the signatures used, but the look of the see-through materials, the
    swap on the units' real meshes and the pop are unseen. `UnitLook = false` in `local.steambirds.quieter.cfg` is the way back. *(reviewed 22/12/2026)*
- **Not done.** The server's own distances (contact, blast, shooting range) do not follow `look.scale`, and neither does the client's hit box (the
  plugin scales the picture only). Every enemy keeps AIM unset by default, as before: the original wrote the unit's aim for all of them, so whether every
  enemy with turret art should follow its target is a question for the maintainer. *(reviewed 22/12/2026)*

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
  before the end and goes into the next move without a stop). `arc` (0.20.0): when the slot is taken, `AiRuntime.ArcSlot` ranks the unit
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
  `faceOffset` (degrees clockwise from the line that goes out of the center through the unit; 0 means the default 90, across the line;
  180 faces the center, 360 straight out) turns where a locked orbit points; `faceForward` wins over it. The AI editor has it as
  *Facing offset (degrees)* next to *Face the way it circles*. *(reviewed 22/12/2026)*
- `orbit` with `lock`, `closeRate` and `revolveTo` (0.20.0): `closeRate` is turned into a time when the slot is taken (the gap from where the
  unit is to `distance`, over the rate), and everything that reads `closeSeconds` reads that time. The slot is taken again at each state's
  start from where the unit is, so a run of states with the same numbers flies as one (Jinn's Flame Disc blinks its weak spot over four
  such states). `revolveTo` is `AiMath.Turned`: the degrees gone after a time, for a turn that goes evenly from `revolve` to it over that
  time. *(reviewed 23/12/2026)*
- `orbit` with `lock` and `absolute` (0.20.0): `AiRuntime.FixedCenter` takes the center once and `Enter` keeps it while the states that follow are
  the same kind around the same place, so a launch and a hold share it. With `arc` and no `revolve`, `ArcSlot` hands the places out by summon
  order, not by heading: units that circle something beside the center pass each other as seen from it, and two that count a moment apart
  could take one place. `around` `summonerSummoner` reads `AiSense.SummonerSummonerX` / `Y`. *(reviewed 24/12/2026)*
- `path` with `arriveSeconds` (0.20.0): each tick `TimedPathPoint` says where the unit has to be at its end and the speed is set to get there,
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

### Combat vocabulary of the original scripts

The 174 scripts of the original bosses (`VersoesAntigas\config-history\extracted\ai`) use only a part of what the client's enums
(`EventCode`, `ConditionCode`, `MoveCode`; the state machine itself ran on the hosted servers, so the client holds names and data
shapes only) say a script could do. This is how each item maps to our model. Every field below is **optional**: a file without
it compiles and runs as it always did (`airegress` over the 227 shipped brains is identical before and after). *(reviewed 21/12/2026)*

| Original | Used by the scripts | Ours | Where |
|---|---|---|---|
| `SetDamageReceivedMultiplier` | 328 times in 28 scripts of 26 units, all in the configs of 2018 (a ladder 1, 0.9 ... 0.1 chosen every second by how many players are near: the machine `DynamicBossDifficulty`, which ran beside the boss's own and is in no script from `181114_114` on) | state `damageTaken` (1 = all, 0 = none, above 1 = more); the ladder is the brain's `crowdResistance` (radius and steps: players near, share) | `AiRuntime.Combat.cs`, server `Enemies.TakeDamage` |
| `AdjustHealthBy` | 32 times: -0.2 to -1 in `chainreaction` (a bomb hurt by its neighbour's blast), +0.5 when a unit gets home | state `adjustHealth` (a signed fraction of the maximum) | `Enemies.Combat.cs` |
| `AdjustHealthTo` | never | state `setHealth` (a fraction of the maximum) | same |
| `ReceivedDamage`, `ReceivedPercentageDamage`, `MarkStartOfReceivedPercentageDamage` | never | conditions `damageTaken` (a share of the maximum health) and `damageTakenPoints`, with `seconds` (a window) or `fromMark`; state `markDamage` | `AiRuntime.RecordDamage` |
| `EnemyWithinArc`, `EnemyNotWithinArc` | never | condition `playerInArc` (`arcFrom`, `arcTo`, optional distance in `value`) and `not` | `AiRuntime.InArc` |
| `ChooseTransition` | once: `robomineshield` picks one of four waits | transition `options` (`to`, `weight`) | `AiCompiledTransition.Pick` |
| `RandomTransition` (event) | never | a transition with `timeInState` and `options`: the same thing | |
| `EnemyNear` (value = radius, value2 = count) | 209 times, 27 units | condition `playersNear` (`value` = radius, `count`) | `AiRuntime.PlayersNear` |
| `FireGunNow` | never | state `fireNow` (mount numbers) | `Enemies.FireGunsNow` |
| `SetThinkTime` | never | state `thinkTime` (seconds between two checks of the ways out) | `AiRuntime.Thinks` |
| `SetAvoidance` | never | `move.avoidance` (the push from other units) | `Enemies.SeparateFromNeighbors` |
| `GiveBuff` | never | state `giveBuffs` + `giveBuffRadius` | `Enemies.GiveBuffsNear`, `PilotExtras.AddBuff` |
| `Audio` | never | state `sound` | `Sounds.Play` |
| `PropertyUpdate` `minSpeed`, `maxSpeed`, `maxTurnRate` | 8 each, in the `goinghome` and `deactivation` states | `move.minSpeed`, `move.topSpeed` (already there), `move.turnRate` | `AiOutput` |

*(reviewed 21/12/2026)*

**The small units (24/12/2026).** The scripts of the eleven small units (`docs/original-boss-ai.md`, *The eleven small units*) use only verbs
that are already above or in *World awareness*: `Spawn` with `maxChildren` (`max` of a summon line), `StartEffect` and `StopEffect` `Shielded`
(the state `shield`), `InstantEffect` (the AI's `loopEffect`), `VariableSet` (`setVariable`), `NearMarker` (`nearMarker`), `TypeNear` and
`NoTypeNear` (`typeNear`, with `not`), `EnemyNear` and `ChooseTransition`. One has no equivalent: the move rule `FollowUnitType`, carried only by
the two escort missiles beside their jet (`escortgoliathmissile` stands in for it with a `wander` around its summoner; the turret's missile flies
at its target instead). A chest (`opensAfterHitSeconds`) honors a state's `shield` too: a shot at a shielded chest does nothing, so a chest that
runs one of the treasure files stays shut until a pilot is within 5 units (`Enemies.Damage.cs`). *(reviewed 24/12/2026)*

**Not done, on purpose.** `Reset` and `PropertyReset`: a state's move fields are per state in our model, so the next state that does not
set `minSpeed` or `turnRate` is already "reset" (the original properties stuck until a state reset them). `SetActionThinkTime`: our guns
decide every tick (a slow trigger is `fire.rateMult` or a short firing state); a cadence of its own would need a second clock in the
firing code, for a use no script shows. `SetCombatSimProgress*`, `ResetCombatSimTimePlayed` and `SendPlayersToServerRole`
serve the Combat Sim and the Meowza server roles (`docs/combat-sim.md`), which our servers do with their own code, not with an AI.
`Emote` was already `emote`. `ChooseEvent` (a random event) is a random state: use `options`. *(reviewed 21/12/2026)*

**Damage taken.** `AiOutput.DamageTaken` is the share of the running state; `Enemies.TakeDamage` multiplies the hit by it after the
shield test, so a multiplier of 0 ends the hit there, and the XP shares and the loot rule see the reduced damage. It is one number
per state, not a property that sticks: a state that does not say takes all of it (the original property stuck until another event
changed it, but it was set by a machine that ran beside the boss, which we do not have). The ladder of the original bosses is the
brain's `crowdResistance`: every tick the highest step whose number of players is within its radius (every live player of the room when
the server sends the list, else the one in focus) gives a share that multiplies the state's `damageTaken`. 21 of the shipped
`original\orig_190510_*` brains carry it (ten whose older scripts ran the machine, with the machine's own numbers, and eleven that got the same numbers as a reconstruction:
`docs/original-boss-ai.md`, *The resistance ladder*). The simulator applies it to its hits (the `-25%` button, the click damage,
the drain), not to the kill orders of a formation link (a "hit" of 2 and more); it has one pilot, so the ladder never goes below 100% there.
**Which ladder a unit uses** is not decided by the brain alone, and two are never stacked: the host's setting for the unit in Settings > Units
wins, else the brain's `crowdResistance`, else the default of the unit's role (the original ladder for a boss, miniboss or boss part, none for
the rest: `docs/enemies.md`, *Crowd resistance*). So a brain with no ladder still has the original one on a boss, and a creator takes it off a
unit with *No resistance* in Settings > Units, not in the AI file. The simulator applies the brain's ladder only. *(reviewed 22/12/2026)*

**Health.** A state applies `setHealth` first, then `adjustHealth`, when it starts (also at birth). A positive `adjustHealth` is the same as
`heal`. A hurt that takes all of the health **blows the unit up** like `selfDestruct` (`o.Explode`: no XP, no loot, the death guns
fire), because the scripts' `AdjustHealthBy -1` is how a bomb of a chain reaction dies. *(reviewed 21/12/2026)*

**Damage conditions.** The server reports each hit that took health (`AiRuntime.RecordDamage`, after the shield and the multiplier, with
no overkill); a hit a shield ignored never happened. Only a brain with a damage condition keeps anything (`AiBrain.NeedsDamage`); a
window (`seconds`) keeps the hits of the longest window in a ring of 1024 that merges hits closer than a spacing, so a crowd never fills
it. The count of a state starts at zero when the state starts (the hit that caused the entry does not count), `fromMark` counts from
the last state with `markDamage` (the unit's birth without one), and `seconds` wins over `fromMark`. *(reviewed 21/12/2026)*

**Random ways out.** `options` makes the transition pick one state by weight when its conditions are true; `to` is not read then.
One option is a plain way out. A weight of 0 or less is never picked and is reported. The picks use the unit's own random numbers, so an AI
without `options` draws exactly what it drew before. A random way out into a `lockTarget` state tests the first option for the
lock. The launcher draws one arrow per option in the graph and shows the shares ("attack 75%, retreat 25%"). *(reviewed 21/12/2026)*

**Arc and players near.** `playerInArc` measures the bearing of the nearest player from the unit's nose, clockwise, -180 to 180; an arc
from above to wraps behind the unit; both 0 means any side; `value` is a maximum distance (0 = any). It is a player condition, so a
transition into a `lockTarget` state tries every live player. `playersNear` counts live players within `value` units: every one of the room
when the server sends the list (`AiSense.Players`, only for a brain with `NeedsPlayers` or `lockTarget`), else the one it looks at. *(reviewed 21/12/2026)*

**Once, when the state starts.** `fireNow` fires one shot from each named mount at once, aimed like a death gun (`AimGun` +
`SendShot`); a mount the unit does not have is skipped. `sound` is a group of the game's audio bank sent to every member of the room
(`Server\Admin\Sounds.cs`; the names the game's own code plays are `AiCatalog.GameSounds`, the one list the `/sound` command shares).
`giveBuffs` adds each buff to every live player within `giveBuffRadius` units (0 = the whole room) through the admin `/buff` code
(`PilotExtras.AddBuff`, with `onlyIfMissing`: a pilot who has it keeps its clock). *(reviewed 21/12/2026)*

**Reaction time, speed, turn and push.** `thinkTime` makes the state look at its ways out only every N seconds (the first look is when
the state starts), so a `recentlyHit` window shorter than N can pass unseen. `move.minSpeed` raises a slower move to that speed and
replaces the unit's own minimum speed (a sharp turn no longer slows it under it), except in `hold`, which stays still; `move.turnRate`
replaces the unit's turn rate (`turnMult` still multiplies it); `move.avoidance` scales the push of `SeparateFromNeighbors` (0 = none).
A glued formation piece, a slide, a course and a hold are never pushed. The simulator does not push units apart, so it shows no
difference for `avoidance`. *(reviewed 21/12/2026)*

### World awareness: markers, variables, words, the family tree and the home leash

The part of the original scripts that looks at the world around a unit (`ConditionCode` and `EventCode` of the client, rebuilt: no original code survives). All of it is optional and an AI that does not use it pays nothing.

- **The view.** `AiSense.World` is an `IAiWorldView` (`Shared\EnemyAi\AiWorld.cs`), given only to a brain with `AiBrain.NeedsWorld` (an action, a world condition or the marker move). The server's is `Enemies.World.cs` (`WorldView`, one per enemy, made on first use), the simulator's `AiSimUnit.World.cs` (`SimView`). Everything else of the part is in `AiRuntime.World.cs` (conditions, actions, the marker move, the leash), `AiLibrary.World.cs` (compile, packs, checks) and `AiCatalog.World.cs` (lists and help). *(reviewed 21/12/2026)*
- **Markers** are named points kept per room or open world (`AiMarkers`, `Instance.Markers`, made on the first `setMarker`; `AiSim.Markers`). The name is compared without case; `$` is the unit's key (`Enemy.ShortId`), so `shielded_$` is private to a unit. `_HOME_` is not stored: it is the unit's `HomeX/HomeY`. Several units may set one name; the nearest counts. A unit's markers go when it does (`Enemies.ForgetMarkers`, called where a unit leaves `inst.Enemies`). A marker at distance 1,000,000 (the originals used it to mean "nowhere") works and is never near. *(reviewed 21/12/2026)*
- **Variables** are a lazily made `Dictionary<string, float>` of the `AiRuntime`, starting at 0. The originals used them only as one-time latches (`VariableBelow x 1`), which this project already does with `visited`; both work. *(reviewed 21/12/2026)*
- **Words** (the original `Send` family and `Receive`): `send` puts the word in the inbox of each receiver (`AiInbox`, lazily made, 16 words at most). A word lives 5 seconds and the transition that hears it uses it up (`AiRuntime.UseWords`), so it is not lost when the receiver is busy for a moment, and the order the units run in a tick does not matter. `receive` also reads `AiSense.Signals`, so a formation signal of that name counts and `signaled` keeps working as it was (it is the same channel seen from the formation side). `to: entrances` / `exits` store the word, with the time, in `Instance.ScriptWords` for the map script, which reads it with the condition `heard` (`Enemies.ScriptHeard`; true from then on, or only `heardWithin` seconds after the last time: `docs/map-script.md`). The map editor's drop-down for it lists the words the AI files tell the script (`Launcher\Editor\ScriptWords.cs`). *(reviewed 22/12/2026)*
- **Players with a buff.** `buffedEnemiesNear` (the game's `BuffedEnemiesNear` and `EnemyBuffsNear` in one: no buff of the game uses either in the 122 config versions, so the meaning is ours) counts live players within `value` units that carry a buff of the game (`amount` of them, 1 by default; `name` limits it to one buff, empty = any). The buffs live in each pilot's account, so the instance keeps a copy of who has what (`Enemies.Buffs.cs`, `Instance.PilotBuffs`, read when an AI asks and at most once a second) and the count only walks the pilots that have any. The simulator's one player carries the buffs a state's `giveBuffs` gave it (`AiSim.PlayerBuffs`, cleared by Reset). Use `not` for `NoBuffedEnemiesNear`. *(reviewed 22/12/2026)*
- **Which player it goes for.** `targetPriority` (whole AI: `nearest` by default, `strongestGear`, `lowestHealth`, `random`) and `targetRadius` choose the player a unit looks at when several fly in its room (`Enemies.FocusNearest` > `Enemies.Targeting.cs`; with one pilot there is nothing to choose, and a state with `lockTarget` keeps its player). `strongestGear` is the old Meowza's rule as the maintainer described it (it went for the pilots with overloaded, more powerful items): the number of supercharged items equipped (Condition above 0) first, then the sum of the tiers (`Items\GearPower.cs`), read from the pilot's inventory every 5 seconds; `lowestHealth` uses the health the client last reported (1 s); `random` keeps a pilot for 8 seconds. With `targetRadius` set only the pilots within it count and with none inside the nearest is used. The host turns all of it off with `enemies.aiTargetPriority` (world.json) and `aiTargetPriority` (dungeons.json, or one entry): every unit then goes for the nearest (`Enemies.Rules.cs` reads the switch once a second). Both Meowza AIs (`dungeon_finalboss_meowza`, `dungeon_finalboss2_meowza2`) use `strongestGear`. The simulator has one player, so it shows no difference. *(reviewed 22/12/2026)*
- **Who is near.** `typeNear` and `allyNear` count other live units of the enemy team within a radius through the instance's spatial grid (`Enemies.CountNearUnits`; a wide radius over few units walks the dictionary instead) and skip units the game marks "not visible to AI" (`IsVisibleToAi`, the unit-data rule). The family counts walk the units of the instance: `Summoner` is the parent link, children are one step, descendants any depth (16 at most), the family is everything that shares the first summoner. The original's `buffedEnemiesNear` and `enemyBuffsNear` are the one condition *Players with a buff* above. *(reviewed 22/12/2026)*
- **Removing the family** (`killChildren`, `killDescendants`, `killFamily`) marks the units `Doomed`; `KillDoomed` takes them at the end of the tick as a vanish (no explosion, XP, loot, death guns or summons), the way `despawnSummons` does. In the simulator the same units vanish at once (`SimView.Kill`). *(reviewed 21/12/2026)*
- **Packs of states** (the original named unit states, `includeStates`): a behavior file with `states` is copied into the AI at compile time (`AiLibrary.IncludedStates`) through JSON, so the file stays as it is; a state name the AI already has is an error; `$initial` becomes the AI's first state. The states `goinghome*` and `deactivation*` count as starting points for the unreachable-state check, because the leash (or the AI's own transition) enters them. The original `deactivation_groupleader` is shipped for the same reason although the server never runs it: a unit that freezes far from the pilots just stands still (`docs/enemies.md`, *Freezing units far from the pilots*). *(reviewed 21/12/2026)*
- **The home leash** (the original `maxHomeDistance`, 90 units: 45, 50 or 60 units, 28 for the orbitroid). `UnitGameData.MaxHomeDistance` times `world.json` `enemies.homeLeash` (`HomeLeashRules`, 1 = the game's distance, 0 = off, up to 3) is `AiSense.LeashRange`. A unit farther than that from home goes back: it shows the `Enemy_Exclamation` emote, flies home at 1 unit/s for the first second and then at 10 units/s, turning 2.5 times faster, without shooting or summoning (`AiRuntime.LeashOutput`), and when it is within 1.5 units of home and a player is within 25 it gets half of its maximum health back and goes on in the state it was in (the time spent going home is not counted in that state). Those numbers are the original's `goinghome` states. The states of the AI wait meanwhile; the transitions are not read. An AI with a state called `goinghome` (an included pack or its own) is sent there instead, and does it all itself. *(reviewed 21/12/2026)*
  - **Where it applies.** Open world only, to units that have no room, no group leader and are not formation pieces (they follow their leader, which has the leash); not while a state flies a `course` or a `toss`, or a built-in `route`, `escort` or `kamikaze` flight. **Dungeons have no setting**: their units are held in the rooms by the room limits and the maps' own scripts, and the tutorial and the Combat Sim run scripted fights, so a leash there would only fight the room. `world.json` `enemies.homeLeash` is the one setting; the Server > Open world > Enemies page edits it. The simulator applies the game's value of the edited unit (`AiUnitStats.MaxHomeDistance`, read by `EditorAssets.ToStats`) and draws the circle. *(reviewed 21/12/2026)*
  - **Default 1.** The maintainer asked for the original rule as a feature with a multiplier; 1 is the game's own distance, so by default enemies of the open world that are pulled 45 to 60 units from home turn back. Lower it to let them chase farther, 0 turns the leash off. *(reviewed 21/12/2026)*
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
- **What each bullet is and does** (`Shared\EnemyAi\AiGunBullets.cs`, `GunBulletRules`, in `GunPattern.Bullet`; read by the same catalog,
  the mount's own override over its gun type as the client's `GunMountInfo` resolves them, an effect a gun type names with `effectId`
  looked up in `namedEffects`): scatter (`spread`), `multiSpeed`, `multiLifetime`, `turn`, `isPiercing`, `isIgnoringWalls`,
  `isRicocheting`, the guaranteed hit (`None`, `PerShot`, `Lock`, with its ranges and arc), `damageHealFactor`, `damageInfuseFactor`,
  `damageInfuseRadius` and the effect (`effect`, `effectAmount`, `effectTime`, `effectDamage`). The client builds every bullet from them
  (`GunWielder.CreateBullets`, `localFireBulletSingle`): the heading of a bullet is the mount's angle, plus the step between the bullets
  of the shot, plus the scatter `spread x (a - b)` with `a` and `b` drawn from the seed the server sends in `GunFire` (0 to 31), and the
  bullet then flies `turn` degrees off that heading (the barrel's length is added along the heading without `turn`); `multiSpeed` and
  `multiLifetime` are added once more for each bullet after the first (not centered like the angle); a bullet left with 0.025 s of life or
  less is not made. **`turn` is a fixed angle, not a steering rate** (the weapon panel used to say the bullets steer). The server sends no
  bullets and sees none, so none of this changes what it does: only the weapon list and the simulator use it. The guaranteed hit is never
  done for a unit the AI flies (the client returns no target for them), heal and infusion are the vampire plane's weapons (no enemy mount
  has them), and no mount of build 201219 ricochets. The simulator (`AiSimUnit.Shoot`, `AiSim.StepBullets`) scatters with a generator of
  its own and a fixed seed (the same every run; units that do not scatter never touch it, so every other result is unchanged), grows speed
  and life per bullet, adds `turn` to the way the bullet flies and lets a piercing bullet hurt the test pilot once and fly on. Against an
  independent survey of the same config (build 201219: 2342 mounts) the catalog counts scatter on 281, `multiSpeed` on 64, `multiLifetime`
  on 35, `turn` on 87, piercing on 444, through walls on 97, guaranteed hit on 3, an effect on 627 and heal or infusion on none.
- **The element of a mount** is its effect: Burn 204, Lightning 135, Slow 129, Water 91, Poison 67, Weaken 1 mounts of 282 units. The
  weapon list tags each mount with it and lists its strength, time and extra damage; the unit strip says which ones the unit's shots
  carry. Picking an element for a state is picking the mounts (`fire.guns`) or another unit; no setting changes what a mount's bullets
  carry. *(reviewed 22/12/2026)*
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
- The game's own unit data that changes a fight is applied too (`AiSimUnit.UnitData.cs`, from `AiUnitStats`): the spawn protection the unit is born with (no damage for that many seconds; a game value above 10 seconds counts as 1 second, `SpawnProtection`) and its health regeneration. The launcher fills both from `UnitGameCatalog` in `EditorAssets.ToStats`, so the numbers are the server's. The Enemy AI tab shows them, read only, in the strip under its context bar (`UnitInfoStrip.cs`). *(reviewed 21/12/2026)*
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
- The ✓ of *Ways out* is the runtime's own answer (`AiRuntime.Holds`, on what the unit senses now), so the box has no copy of the rules;
  `chance` is never ticked, as no dice are rolled for a display. The simulator moves the player before the AI decides, so with a moving
  player the box can be one step (50 ms) ahead of the AI. *(reviewed 24/12/2026)*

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
  (`AiUnitBase`, `FieldSpec.Note`).
- **The weapon list** (`Launcher\Editor\GunMountList.cs`; the text of a mount is in `GunMountDetails.cs`, the colors in `GunPalette.cs`) is
  one owner-drawn control that `JsonForm` gives the whole width of the form, with its title above it (a `FieldKind.GunMounts` field is always
  stacked, because the right column of a state form is about 230 px). *Weapons (mounts)* (`fire.guns`) is a card per mount: check box,
  the simulator's color for that mount (`GunPalette.Of`, shared with `AiSimView`), number, name, the element as a tag and a line with
  pattern, shots per second, damage and reach; a click opens the data as a key/value table (pattern, aim and arc, position, fire rate and
  burst, per shot, output, spread, shot type, which mount it follows, and the bullet rules of `GunBulletText`). Over the cards: how many
  mounts shoot, *All*, *None* (only where an empty list means none), *Invert*, *Details* and *Wide view*, and a *Pick by element* row
  (a click picks the mounts of that element, Ctrl adds). The other lists (`Compact = true` in their `FieldSpec`: burst, harmless, tracer,
  `fireNow`, `deathGuns`) are wrapping chips with the same colors, the data in a tip. Arrow keys, Space and Enter work on the cards.
  *Wide view* (`WideEditor.cs`) hides the simulator panel and shrinks the list of states over the form; it is not remembered, and
  *Show simulator* (or hiding the list) undoes it. *(reviewed 22/12/2026)*
- **Undo and Redo (0.20.0, `EnemyAi\AiHistory.cs`).** Each open file (an AI or a behavior) has its own history while the launcher runs. A step is the whole file as JSON text,
  so one step brings back a field, a state, a transition or a deleted state alike. The tab calls `Track` when a file is shown (what it holds then is the starting point), `Edited` after
  each change (`AiTab.OnEdited`, and `OnValuesFileEdited` for the behavior file a state's Movement and Weapons change) and `Step` from the Edit menu and Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z
  redoes too). Changes within 0.7 s of each other are one step (a slider, a spinner, a command that changes several fields); a new change drops the redo steps; a history keeps at
  most 100 steps and 48 MB. The file keeps its object: the text is parsed and moved into the same root, then the editors are bound again on the same state. A file that goes back to
  what the disk holds is clean again (`Dirty` follows what the last save or read held); the history of a file that was read from the disk again, or that is shown with other content
  than the history expects, starts anew; the AI made from the edits of a generic one starts with the generic file as its first undo step. A generic (protected) file has nothing to
  undo. Ctrl+Z is left to a text box outside the editors (the unit search). *Revert* still throws every change of the file away at once. Per-state changes of health and damage
  exist since 0.20.0 (`damageTaken`, `adjustHealth`, `setHealth`, `markDamage`). *(reviewed 23/12/2026)*
- Problems are a clickable list (`IssueList`); `AiProblemLocator` maps `AiProblem.Where` / `Text` to a state and a section. The graph
  (`AiGraphView`) saves `graphX` / `graphY` in the file; *Routes* says what it takes to go from a state to every other.
- **The text of a check is English in the code and translated on screen.** Shared code writes its messages with `Msg.T` / `Msg.F` /
  `AiProblem.Of` (`Shared\Text\Msg.cs`); the launcher points `Msg.Translator` at `L.T` when it loads a language, so each message needs its
  entry in `pt-BR.json` and `_template.json` like any launcher text. `AiProblem.Text` and `Where` stay English (the locator parses them);
  `AiProblem.Display` is the translated line the list shows. The server never sets a translator, so its report stays in English. *(reviewed 22/12/2026)*

## Where each unit comes from: Settings > Units (`unit-origins.json`)

`server\unit-origins.json` (format `steambirds-unit-origins`, version 1; comments accepted, unknown keys kept when the launcher saves)
says which units belong to which dungeon, biome and "Generic", the leftover category of units that belong to none of those, and the
default AI. **The server reads `options.defaultAi` and the crowd resistance of each unit** (below): the origins decide what can be *picked*; a map or a world list keeps the units
it already uses. The launcher's pickers read it through one place, `AiUnitOrigins.Build`, so the Enemy AI and Formation tabs, the map
editor (template and summon pickers), the enemies of a biome (*Add enemy*) and the units table of a procedural dungeon agree.

```json
{
  "format": "steambirds-unit-origins", "version": 1,
  "options": { "showAllGameUnits": true, "showGeneric": true, "showUnassigned": true, "defaultAi": "generic_chase" },
  "units": { "<game unit name>": { "dungeons": ["bomb"], "world": ["lowlands"], "generic": false, "category": "wrecks", "ai": "generic_circle",
                                   "resistance": "lower(110-(x*10),10)", "resistanceRadius": 30 } }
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
- **Crowd resistance** (`resistance`, `resistanceRadius`; `options.resistanceRadius`, 30): the share of each hit a unit takes when many pilots
  are near it (`docs/enemies.md`, *Crowd resistance*). `resistance` is `none`, `original` (the game's ladder) or a formula of `x`, the pilots
  near the unit (`Shared\Units\ResistanceFormula.cs`); a unit with no `resistance` falls back to its AI file's ladder and then to the
  default of its role (`Shared\Units\UnitRoles.cs`: Boss, Miniboss and Boss part have the original ladder, the rest none). The server
  reads it again when the file changes, and it holds wherever the unit appears (open world, dungeons, Combat Sim), so it is the one place a
  host changes a boss without touching a dungeon or the world. The Units view has a *Role* column and filter, a *Crowd resistance* column,
  ready-made choices, a formula box with a chart for 1 to 40 pilots, and Apply sets many selected units at once (`Launcher\UI\UnitOriginsPage.Resistance.cs`,
  `Shared\Units\UnitResistance.cs`). *(reviewed 22/12/2026)*
- Without the file every picker lists what the maps and the world lists use; the first change in *Settings > Units* writes it starting
  from that (*Fill from maps and world lists*, which never removes anything). The release carries it pre-filled in
  `server\defaults\unit-origins.json`, copied only when missing; a host who already has it gets the units of new groups added once
  (`Shared\Defaults\UnitOriginDefaults.cs`, its `NewPlaces` list).
- The page is part of CREATE and has two views: **Units** (one line per unit) and **AI files** (one line per AI, formation and behavior
  file, with `madeBy`, `author` and `ready`). Code: `Launcher\Core\UnitOriginsFile.cs`, `Launcher\UI\UnitOriginsPage*.cs`,
  `UnitOriginsPickForm.cs`, `Launcher\EnemyAi\AiCreditIndex.cs`, `AiUnitOrigins.cs`.
- `docs\enemy-ai-checklist.md` is the same grouping as a checklist (each unit under its biome or dungeon, ticked when a non-generic AI
  is made for it, marked when it leads or is part of a formation); `python tools\make_ai_checklist.py` writes it again.
