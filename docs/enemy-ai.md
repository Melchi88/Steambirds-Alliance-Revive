# Enemy AI editor and AI files (22/11/2026; summons, shields and phases 24/11/2026; generic AIs protected and the multi-unit simulator 25/11/2026)

The original enemy AI only ran on the servers (`AI.cs` and `ModalAI.cs` are empty in every client build), so the built-in
behaviors of `Enemies.Ai.cs` are reconstructions. This adds a **data-driven AI**: the community can build, test, share and
load enemy AIs as files, without touching the server code. Reconstruction, not original data: nothing here claims to be
what the original server did.

## Pieces

| Where | What |
|---|---|
| `Shared\EnemyAi\` | the core, **compiled into both the server and the launcher** (`<Compile Include="..\Shared\EnemyAi\*.cs">`): file models, checks, runtime, flight, gun aiming, simulator, packages. The simulator therefore runs the server's own code. |
| `Server\ai\behaviors\*.json`, `Server\ai\brains\{generic,world,dungeons\<name>}\*.json` | the files (format: `Server\ai\README.md`). One file per AI / behavior; the file name is the id (unique across the folders). `generic` = works for any unit; the other AIs list their `units`. |
| `Server\Enemies.Brains.cs` | server side: loads the folder (re-reads when a file changes, every 2 s with `enemies.json`), `AttachBrain`, `BrainThink`, `/brains`. |
| `Launcher\EnemyAi\` | the **Enemy AI** tab: `AiTab` (files, buttons), `AiStore` (the files as editable JSON trees, save/rename/delete/import/export), `AiBrainEditor` / `AiBehaviorEditor` (forms over `JsonForm`), `ListEditor`, `AiFields` (field specs and texts), `AiSimView` (simulator). |
| `Launcher\Editor\EnemyAiHook.cs` | link with the map editor: the `ai` field of a unit type, *Edit AI...* opens the tab on that AI, the save check warns about ids that do not exist. |

## Shared core (`Shared\EnemyAi`)

- `AiModels.cs`: `AiBehaviorFile`, `AiBrainFile`, `AiStateFile`, `AiTransition`, `AiCondition`, `AiMove`, `AiFire`,
  `AiContact` (System.Text.Json, camelCase, comments and trailing commas allowed, nulls not written). A state also has the
  summon, shield, look and homing fields (24/11: `summon*`, `shield*`, `effect`, `homing`) and the editor-only `graphX` / `graphY`.
- `AiCatalog.cs`: the list of move modes and condition types with their help texts (the editor builds its lists from it).
- `AiLibrary.cs`: `Load(folder)` (never throws: a bad file becomes an `AiProblem`), `Compile` (resolves behaviors, checks
  ids, transitions, unknown modes, unreachable states) and `Signature(folder)` (change detection).
- `AiRuntime.cs`: `AiRuntime.Step(AiSense)` → `AiOutput` (destination, speed, `Hold`, fire flags, `Explode`, state change,
  `EnteredStates`, `UseBuiltin`, `ShieldOn`, `Summons`). One runtime per unit; it keeps only the current state, its enter time,
  rolled random times, the wander point, the shield end and the next summon time. Transitions that chain in one tick (a hit
  that crosses two health limits) put every state entered in `EnteredStates` and every summon in `Summons`.
- `AiMath.cs`: `AiMotion.Steer` (turn limit, acceleration, slowing on sharp turns: the server's flight code, now shared),
  `AiGunAim.TryAim` (FireMode patterns: aimed, arcs, hose, sprinkler...) and `AiGunAim.Range`.
- `AiSim.cs`: a headless arena (enemy + scripted player + bullets). Guns repeat `Enemies.Fire` (burst, reload, arcs).
- `AiPackage.cs`: one-file sharing (`steambirds-ai-package`) of a brain with the behaviors it uses.

## How the server uses it

- `EnemyType.Ai` (enemies.json and map `types`). A non-text `ai` (the old placeholder slot of the map editor) is ignored by
  `AiReferenceConverter`, so old maps still load. (`BossPhase` and `phases` were removed on 24/11, see *Summons, shield, look and phases*.)
- `CreateEnemy` calls `AttachBrain(EffectiveAi(type))`: a type with no `ai` gets `generic_<behavior>`, so every unit runs an AI; an unknown id is logged once and the built-in `behavior` runs. `TypeFlight(type)` is the flight the first state of the AI names (it tells idle, fixed, mine, kamikaze and route units apart); a `builtin` state keeps the old rules of its flight (idle and fixed do not move or turn, fixed fires straight, kamikaze and mine explode on contact).
- `Think`: with a brain, `BrainStep` (`Enemies.Brains.cs`) runs the state machine and does what the states ask; `mode = "brain"`
  takes its destination and speed, and the common code (enemy separation, room area / arena limits, `AiMotion.Steer`) still
  runs after it. `Hold` makes it a turret (no slowing on turns). A state with the `builtin` move hands the flight to the old
  switch of `Think` (`FlightMode`: chase, circle, charge, turret, route...), with `speedMult` on the unit's speed and the unit
  type's `aggroRadius` deciding the wake-up, exactly as without an AI.
- `Fire`: the state's `fire` overrides enabled / guns (`GunAllowed`) / rate / range / aim lead. `aggroRadius` is ignored:
  `Aggro = a live player exists`; the state machine decides when to fight. `fire.always` (07/12/2026, `AiOutput.AlwaysFire`)
  skips both the "a live player is there" check and the range: the unit shoots on every gun clock while it is awake. With a player
  the gun still aims at them; with none (or the player outside the gun's arc) the shot leaves along the mount (`m.Angle`). The
  simulator (`AiSimUnit.Fire`) follows the same rule. The editor grays Shooting range while it is on, and every weapon field while
  Shoots is off.
- A state with `contact.explodeRadius` or `selfDestruct` makes the enemy explode like the old `kamikaze` (no XP, no loot).
- `Enemy.LastDamagedAt` (set in `TakeDamage`) feeds the `recentlyHit` condition.

## Summons, shield, look and phases (24/11/2026)

They are fields of a **state** (`Server\ai\README.md` has the table), done by `BrainStep`:

- **Summons:** `SummonUnits` creates `summonCount` units of `summon` behind the unit (spread 40 degrees, 5 units away, kept in its
  room), in its group, with `Enemy.Summoner` set. `place` `near` puts each one at a random point within `distance` of the summoner
  (`distance` 0 stays on it; the points gather near the middle). `place` `random` (07/12/2026, `AiSummonEntry.Spread`) puts each
  one at a random point spread evenly over the whole circle of radius `distance` (0 means 5). The place list of the editor comes
  from `AiCatalog.SummonPlaces`, which also holds the short text shown next to each id. `place` `ring` (0.15.0; `around` is the old name) puts the unit on a fixed slot of the circle of radius `distance`: the circle is cut into `max` slots (`count` when `max` is 0), a new unit takes the first slot no live unit of the same summoner, unit and role holds (`RingSlot` on the unit), and `angle` is where slot 0 sits on the map. The first version of the ring put every one-unit summon on the same angle. `facing` (`same`, `away`, `toward`, `map`) and `turn` set the heading the units are born with (`AiSummonEntry.FacingRot`, shared by the server and the simulator; `AiCatalog.SummonFacings`). A summon of a free-roaming unit (the open world) stays free to roam, so it is not pulled into the arena
  square around the origin. A count of 0, or an empty unit, summons nothing. `summonEvery` repeats it while the state lasts and `summonMax` limits how many
  of its own are alive; the `summonsAtMost` condition counts them (`AiSense.SummonsAlive`, only computed when a state summons or
  a condition asks: `AiBrain.NeedsSummonCount`). In a dungeon map the type is looked up as `<map>/<name>` first, then as `<name>`.
- **Summons die with the leader (07/12/2026):** the AI's top-level `killSummonsOnDeath` + `killSummonsAfter`. Every tick
  `Enemies.KillOrphanedSummons` looks at each unit whose `Summoner` runs such an AI: once the summoner is gone from the room (by
  reference, so a reused short id does not count) or is a death wreck, `Enemy.SummonerLostAt` starts, and after `killSummonsAfter`
  seconds the summon is removed like a self-destruct (`SelfDestructed`, no XP, no loot). The simulator does the same
  (`AiSim.KillOrphanedSummons`). In the editor it is in *Whole AI > When it dies* (it was at the bottom of the Summons tab until
  the next item moved it), a form bound to the AI itself.
- **Life and death of the unit (07/12/2026):** top-level fields of the AI, so a map no longer has to set them on its unit type.
  `firstShotDelay` (`AiBrain.FirstShotDelay`, null keeps the type's `FirstShotDelay`, read by `Enemies.FirstShotDelay` in `Fire`
  and `ThreatenDrill`, and by `AiSimUnit`). `durationSeconds` (`Enemies.LifetimeOver`: the clock is `Enemy.LifeStartedAt`, the
  first tick the unit is awake, active and not a wreck; when it runs out `UpdateInstance` removes the unit as destroyed by damage,
  so it is a death). `excludeFromRoomClear` (`Enemies.CountNeededToClear` and `AliveNamesInGroup` skip it; the dungeon server's
  wave and room clear checks use `CountNeededToClear`). `deathSummons` (`AiDeathSummon` in the file, compiled to
  `AiBrain.DeathSummons`, `member:` places dropped with a warning): `Enemies.Remove` queues every unit with such lines that dies by
  damage and is not a wreck (`Instance.DeathSummonsDue`; a vanish, such as a room reset, does not), and `Enemies.SummonOnDeath`
  calls `SummonUnits(..., fromDeath: true)` after `KillOrphanedSummons`: the units are born where it died, in its group and room,
  with no `Summoner` or `Leader` (the kill-all does not reach them) and aggro on. The map type's `onDeath` / `onContact` of the
  dungeon server still happen too. The simulator does the same (`AiSim.QueueDeathSummons`, `SummonOnDeath`; `AiSimUnit.Die`, and
  the lifetime in `AiSimUnit`). The Bomb Factory ring can now come from the bomb's AI: a death line `bombbarrelboom` with an AI that
  has `firstShotDelay` 0, `durationSeconds` 1.5 and `excludeFromRoomClear`. Checked: headless, the bomb exploded at 4.05 s, left
  the shooter at its place, which fired at once and blew up 1.5 s later; in the launcher window the log shows "leaves 1 x
  bombbarrelboom where it died". Not played yet on the server.
- **Icon over the head (07/12/2026):** a state's `emote` (`AiCompiledState.Emote`, the list in `AiCatalog.Emotes`). When the
  state starts, `Enemies.ShowEmote` sends `ClientProximityChat` (1612) from the unit itself: its short id, an empty account, no
  text and the quick chat's net id (`QuickChatNetId`: the hash of the id, or the `hashOverride` 1 to 4 of A to D). The client
  draws that quick chat's prefab over the unit (`SpeechBubbleManager.AddQuickChat`) for its `duration` (5 s, Wings 3, RallyPremium
  8); the enemy quick chats are not `isInChat`, so nothing goes to the chat panel. `Enemy_Exclamation` (prefab
  `QuickChat_Enemy_Exclamation`, hidden from the players' wheel) is the red "!" of the original enemies; `Enemy_Health` is the
  other enemy one, a red "+"; the rest are the players' emotes (A to D are text and RRR is drawn on the screen, so
  they are left out of the list). The field is a fixed list (a value typed by hand in the file is kept) whose 44 px rows show the
  picture of each icon; the simulator logs "icon over its head" and draws the same picture over the unit for the same time (without
  pictures, a red "!" or the id). The pictures come from the player's own game, like the units' (`editor-assets\emotes\<id>.png`
  and the `emotes` section of `thumbs.json`, read by `EditorAssets.EmotePicture`): plugin 1.34.0's export mode spawns each quick chat
  prefab that is not in the UI layer from the "UI" pool, plays its particles and animation and keeps the moment with the most ink
  (`QuieterPlugin\GameFilesExport.Emotes.cs`), and `SteambirdsGameFiles.exe` copies the folder. The original sent it from its own server code, which is lost: which enemies showed it, and when, is rebuilt
  from play (the Loose Bomb, when it notices a player). Not played yet.
- **Shield:** while `ShieldOn` the server renews `Enemy.ShieldUntil` every tick (`TakeDamage` ignores damage until then) and shows
  `shieldEffect` (or `tankShield`) in EFFECTSTATE1; when the state stops asking, `UpdateInstance` puts the normal look back.
  The paint the original client calls the enemy shield is not one of those names: it is the unit flag `shielded` (bit 0x800).
  While `ShieldUntil` is in the future the server sets that bit and sends it in FieldUpdate flags (and sends 0 when the shield
  ends, unless the type's `statusEffect` keeps it). The effects catalog shows it on the status-flag row.
- **Look:** `effect` sets `Enemy.BaseEffect` from this state on. **Homing:** `homing` sets `Enemy.Homing`.
  In the launcher `effect` and `shieldEffect` (and the shield look of a formation link, and `visualEffect` of a map unit type) are picked in a window with a
  picture of each effect (`Launcher\Editor\AssetPickerBox.cs`); the pictures are drawn by plugin 1.24.0 in export mode (`editor-assets\effects`).
- **Phases:** a phase is a state that a `healthBelow` transition leads to; nothing else is special. The old `phases` of the unit
  types (`BossPhase`, `ApplyPhases`, `barks.phase` of the dungeon server) are gone: a one-off script converted the 24 bosses of
  `maps\*.json` and `enemies.json` into `ai/brains/dungeons/<dungeon>/` (`main` = the old flight with the `builtin` move, then
  `phase1`, `phase2`... with the same summons, messages, speech, shield, effect, guns and fire rate). Only `periodicSummon`
  (dungeon rooms, with `countsForRoomClear`) stays as a unit type field.
- **Limit:** the AI files are shared by id (`ai\` is one folder for every map), so a community dungeon that uses a boss AI must
  ship the brain file with it (the launcher's *Export...* packs a brain with its behaviors).

## The launcher tab

The editor only edits **the AI of the unit in the simulator** (23/11/2026).

**Layout (redesign of 08/12/2026, `docs/enemy-ai-ux-redesign.md`).** From the top: a menu bar (*File*, *Edit*, *Unit*, *State*,
*Simulator*, *View*, *Help*); a context bar (`AiTab.Header.cs`) with the unit (picture, name, in-game name, origin, and *From the
map editor* / *From the open world* when the tab was opened from there), the **AI picker**, a status chip (*Unit's own AI*, *Loaded
to test*, *Copy of a generic AI*, *Behavior file*, *Missing file*, *No AI*; the tooltip has the whole sentence), the file chip (path,
a rename pencil, a right-click menu: Copy id, Rename, Duplicate, Move to folder, Save as, Revert, Export, Open folder, Delete),
*Unsaved*, the problems chip and **Save**, the one primary button; a notice under it when something needs saying (a formation
turned off by a pick). Then three columns: the left panel (`AiTab.Units.cs`, Ctrl+B, a thin rail when folded) with the tabs
*Units* and *Enemy types* (`EnemyTypesPanel`, the types of `enemies.json` with New, Save and Delete; it was a window); the editor;
the simulator with its toolbar. Under the editor and the simulator a bottom panel (`UI\Controls\BottomPanel.cs`, Ctrl+J): *Problems
(n)*, *Log* and *Routes*. The splitters, the folded panels, the open sections and the chosen pages are remembered in `launcher.json`
(`editorLayout`, `UI\Controls\LayoutMemory.cs`). Empty states (no unit, a unit with no AI, an AI with no states, a file that
cannot be read) say the next step and have its button (`AiTab.Empty.cs`).

**The AI picker** (`AiTab.Picker.cs`) lists `AiStore.ApplicableBrains(unit)` (made for the unit first, then generic; the unit's own
AI marked), then *Other AIs* (every other AI by folder), *Behavior files* and *A file on this computer...* (`AiStore.Import(contents,
save: false)`), then *Back to the unit's AI* and *Set as the default AI for this unit*. Picking one loads it on the unit to edit and
try; *Back to the unit's AI* returns the unit to its own AI (the loaded file is dropped when another unit is chosen; unsaved files
stay unsaved). Duplicate, Rename, Delete, Export, Save and Revert act on the file that is open. Renaming or deleting an AI that a
type of `enemies.json` uses warns first.

**The editor** (`AiBrainEditor*.cs`) has two pages. *States*: the states at the top, as a list or as a graph (*List* / *Graph*,
Ctrl+G), and under them the sections of the selected state (`UI\Controls\CollapsibleSection.cs`, a one-line summary when closed):
*State* (name, chat message, speech, icon over the head, blows up when it starts), *Behavior* (acts like its own values, a behavior
of this AI or a behavior file; *New behavior...*, *Move to the behaviors folder*, *Copy into this AI*, *Open the file*), *Movement*
and *Weapons* (the values the state acts on: its own, the embedded behavior, or the behavior file, which then becomes unsaved and
Save writes it; a behavior file that a generic AI uses is never changed), *Summons* (below), *Look*, *Shield* and *Transitions* (the
ways out in order, and the selected one with its conditions). *Whole AI*: *About* (author, description, made for, first state, and
the AI's `formation`, which had no control before), *The unit* and *When it dies* (below). A behavior file opened alone (*Open the
file*, or *Behavior files* in the picker) has the pages *Behavior* and *About* (`AiBehaviorEditor`). F2 renames what has the focus:
the state when the list or the graph has it, the open file anywhere else. The fields a choice does not read are hidden or gray, as
the setting *Hide the fields a choice does not read* says (View menu, Settings > General > Editors; `hideUnreadFields` of
`launcher.json`, `EditorPrefs`).

**Summon lines (08/12/2026).** A state may call several kinds of unit: the Summons section shows one line per kind. A state with
one line keeps it in its own `summon...` fields, so the file does not change; *Add a line* moves that line into the state's
`summons` list and adds a second one (`AiFields.EnsureSummonList`, `SummonLinesOf`). The format and the server already read the
list. The Formation tab's *Phase summons* only lists these lines.

**Problems** are a clickable list (`UI\Controls\IssueList.cs`); `AiProblemLocator` reads `AiProblem.Where` / `Text` in the launcher,
and a click, Enter or F8 selects the state and opens the section the problem is about (`Shared\EnemyAi` is unchanged).

**The graph** (`AiGraphView.cs`, 24/11/2026): a box per state and an arrow per transition with its conditions (`health ≤ 50%`,
`after 3s`...). Clicking a state selects it, and *Routes* in the bottom panel says what it takes to go from it to every other state
(the direct transition, or the shortest chain of states, or that there is no way) and what it takes to arrive at it from each of
the others. States can be dragged (`graphX` / `graphY` are saved in the file), *Arrange automatically* lays them out in columns by
steps from the first state (a long chain wraps into bands of four) and *Fit view* shows them all.

*Whole AI* (07/12/2026 as the Life and death tab, `AiBrainEditor.WholeAi.cs`) holds what belongs to the whole AI and not to a
state: *The unit* (`AiFields.UnitOfTheAi`: delay of the first shot, lives only, does not count to clear the room) and *When it
dies* (a `ListEditor` bound to `deathSummons` and a form from `AiFields.DeathSummon`: unit, AI of that unit, place, distance,
angle, amount; distance and angle gray out for places that do not read them; and kill all summons). `AiReferences` renames the
`ai` of a death line with the rest. The help has a *Whole AI: about, life and death* topic with the bomb ring example.

The unit list (27/11/2026) is the unit picker docked on the left (`AiUnitList`, the same picker the other editors open in a window
(`AssetBrowser` over `UnitCatalog`: tiles that go from big pictures down to a plain list with Ctrl + wheel or + and -, the name the
files use plus the name the unit has in the game, the AI of each entry): Dungeons > dungeon, World > biome, Generic (the types of
`enemies.json`: game unit of the `template`, `ai`, speed / turn / fire-rate multipliers, aim lead, free aim; the `auto:` templates
use a copy of the server's pick, which can differ for island missions), All game units (every unit once; 29/11/2026); a filter
box (it also matches the game unit of a type); the Kind box, whose *Any armed unit* hides the units with no guns; a unit in several
places is listed in each, with the AI of that place; no AI file = another color; an AI made for that unit, not a generic one =
green). *Settings > Units* decides what each folder lists (`unit-origins.json`, below). A type shows its own `ai` file in the
editor; a plain unit, or a type with only a built-in `behavior`, has none.

The menus (`AiTab.Keys.cs`): *File* (New AI, New behavior file..., Save, Save as, Save all, Revert, Import, Export, Open folder,
Reload), *Edit* (Copy id, Duplicate, Rename, Move to folder, Delete), *Unit* (Load another AI..., Back to the unit's AI, Set as
the default AI for this unit, Enemy types), *State* (New state, Duplicate, Rename state, Set as first state, Move up / down,
Delete), *Simulator* (the toolbar's commands), *View* (panels, pages, list or graph, Problems, Log, Routes, hide unread fields)
and *Help* (F1, `AiHelp.cs`: a topic per area; the window is `UI\HelpWindow.cs`).

*Set as the default AI for this unit* makes the open AI specific to the selected unit. A generic AI is saved as a copy made for that unit; an existing specific AI gains the unit in its `units` list. It writes the AI into the map type when the map editor opened that unit, into the biome (`world-enemies.json`, the same `ai` entry as Server > Open world > Enemies of each biome) when the unit was picked from a biome, and into `enemies.json` when the row is a type of that file. A unit of the open world is not a type of `enemies.json`: its id is the game unit (`flamer`), and the button used to stop with "enemies.json has no type". The open world's own default (one AI in `brains\world` made for the unit, else `generic_chase`) is not stored again. It does not scan dungeon maps: only the AI's unit association is changed there.

The map editor's *Load unit in the AI editor* button (`AiTab.OpenType`) adds the unit type of the map to the unit list as `map type: ...`
(`AiUnits.FromType`, the same reading as the `enemies.json` types) and opens its AI. The problems of the file are the same
checks as the server.

Simulator: pick any game unit (`units_config.txt`: art picture from `editor-assets\units`, speed, turn, guns); the player
plane follows clicks, circles or stands still; the speed, turn and fire-rate multipliers, aim lead and free aim of the unit
type can be tried; "Health lost %/s" and *Hit* test health conditions; "Player in sight" off tests the no-target case.
It draws the trail, the destination the AI is flying to (dashed line and cross), bullets and the state; the state log is the
*Log* tab of the bottom panel. Its toolbar is `UI\Controls\SimToolbar.cs`, shared with the Formation tab: Play / Pause (F5),
Restart (Ctrl+R), speed, *-25%*, *Heal*, *Summons* (destroys them), the layers *Ways out* and *Range*, the drop-down panels
*Player*, *Tested unit* and *Unit type values*, and a **?** with what the mouse does.
The "Weapons (mounts)" field (`fire.guns`) is a checklist made from the guns of the unit in the simulator
(`FieldKind.GunMounts`, `Editor\GunMountList.cs`; the guns come from `AiUnits.CurrentGuns`): checked = shoots in that state,
all checked = the field is removed (every mount of the unit). At least one mount stays checked (turn off *Shoots* for none).
Each mount is an expandable section (several can be open at once): clicking its name opens its data under it: pattern, mount angle and arc, position on the art, fire rate / burst / reload,
bullets, damage, speed, lifetime, reach, bullet steering, the shot type (gun type name) and which mount it follows. The shot type is the last column
of the `gun` lines of `units_config.txt` (plugin 1.22.0): rebuild the plugin and export the game files again to get it.
**The pattern of each mount comes from the game's configBinary (29/11/2026)**, read by `Shared\EnemyAi\AiGunConfig.cs` (`GunConfigCatalog`) through the adapters
`Server\GameData\GunConfigNode.cs` and `Launcher\Core\GameData\GunConfigNode.cs`, so the server and the launcher need no plugin columns for it: `multiSpread` (degrees between the bullets of a shot;
the bullets are centered on the mount direction, so a 360 degree mount with five bullets and a spread of 72 throws a ring), the sprinkler of the mount
(start angle, increment, flyback, turnback angle) and the sync (`syncTo`, `syncOffset`). Columns 21 to 25 of `units_config.txt` (`Shared\EnemyAi\AiGunPattern.cs`, 29/11/2026)
are still read when the configBinary cannot be, and are optional. `AiGunAim.TryAim` turns a Sprinkler / SprinklerTurnback mount by its own
increment after every bullet, flies it back at the end of the burst and turns it around at the turnback angle, as the client's `GunMountInfo.FireBullet` does, on the server
and in the simulator. Only when neither source is available the old estimates apply: 6 degrees between bullets (a ring for a 360 degree mount) and +23 degrees per shot, and the weapon panel says so.
**Mount sync (0.9.0):** a mount with `syncTo` starts its burst `syncOffset` seconds after the mount it follows reloads (`MountSyncPlan`; `Enemies.TickMounts` on the server,
`AiSimUnit.TickMounts` in the simulator; the host switch is `mountSync` in `enemies.json`, the simulator's is `AiSimTuning.SyncMounts`). A master mount with no damage is not
simulated as a hidden cycle (its followers only get the first offset), allies are not synced, and spare mounts parked at an offset of 10000 or more never fire. Every gun of the unit has a color (HUD list, dimmed when the current state does not let it fire) and its bullets are drawn in
that color, so it is clear which gun fired what (`AiSimBullet.Gun`).
Editing does **not** restart the simulation (24/11/2026): the new version takes over and the unit goes on from where it is (`AiSim.ReplaceBrain` → `AiRuntime.Rebind`: it keeps the state it is in, and the time spent there, when the new version still has a state with that id; otherwise it starts from the initial state). An edit that does not compile leaves the last good version running. Only the Restart button, or picking another AI or unit, starts it again; a behavior alone is simulated as a one-state AI.

**An AI's name is its id (29/11/2026).** `AiDoc.DisplayName` is the id, the editor has no *Name* field, and `AiStore.Save`, `Add` and `Rename` write `name` = `id` into the file.

**The tab follows the map (29/11/2026).** `AiTab.OpenType` keeps the unit type of the map (the live object) and the before / after callbacks of the map editor (`AiEditorBridge.Edit`). When the AI picker, *Load another AI...* or an import picks another AI while that type is the unit in the simulator, `AiTab.FollowOnMap` sets `ai` on the type (and removes its `formation`), tells the map editor, and opens the type again with the new AI as its own: no "testing X, the unit's own AI is Y" banner.

**Where the tab can be opened from (29/11/2026).** The map editor (*Load unit in the AI editor*, `UnitTypesPage.EditAi`: the live type, or a copy of it with the formation's leader AI when the type names a formation) and the open-world list (`WorldEnemiesPage.LoadInAiEditor`: a copy of the enemy named `world/<unit>`, with the leader AI of its formation when it has one, and callbacks that call `SetUnitAi` so the pick lands in `world-enemies.json`'s `ai`) both go through `EnemyAiEditors.Current.Edit(...)` → `AiTab.OpenType`. A name that starts with `world/` is shown as "world enemy"; the unit goes on top of the list in its own folder. When a pick turns a formation off, `followNote` says so in the notice under the context bar.

**Renaming keeps references (29/11/2026).** `AiTab.RenameCurrent` (the pencil of the file chip, F2) and `FormationTab.Rename` (the pencil next to the formation's name, F2 and double-click on the list) ask `AiReferences.Find` what names the file and then `AiReferences.Rename` changes it. Text files (`enemies.json`, `world-enemies.json`, `formations.json`, every map, every formation file) go through `JsonStringRefs.Replace`, which rewrites only the string values at known paths (`types.*.ai`, `types.*.formation`, `regions.*.ai.*`, `regions.*.formations.*`, `leader.ai`, `members[].ai`, `states[].summons[].ai`, `states[].summonAi`, `formation`, and the `point:<formation>/...` places) and keeps comments and layout. The AI files are changed in the launcher's own list (`AiStore`, saved at once when they had no unsaved changes) and the map open in the editor in memory through `EnemyAiEditors.OpenMapReplace` (with a checkpoint for undo, and its file is skipped on the disk). `AiReferences.Renamed` tells the Formation tab and the open-world list to bring their in-memory copies along. The name inside every AI, behavior and formation file is its id (`AiStore.Save`, `FormationStore.Save`; the shipped files were normalized with the same `JsonStringRefs`).

**Summoned pieces (29/11/2026).** A formation member with `"summoned": true` (`FormationMember.Summoned`, `FormationSlot.Summoned`) is skipped when the formation is born (`Enemies.SpawnFormationMembers`, `AiSim.SpawnFormation`), but the formation state exists from the start (`FormationFile.HasSummoned`). A summon line with the place `member:<id>` (`AiSummonEntry.IsMemberPlace`; an empty `unit` is allowed then) goes to `Enemies.SummonIntoFormation` / `AiSim.SummonIntoFormation` instead of the ordinary summon: each unit takes the next free place of that member (`FormationSlot.MemberId`; a place is free when nobody alive fills it), is created at the place the formation computes, becomes a part (`Formation`, `FormationMemberId`, `FormationSlot`), and `UpdateFormation` runs before the clients see it. The line's unit, AI and role win over the piece's. In the Formation tab, *Born* on a member marks it; the place list of a summon line in the Enemy AI tab offers `member:<id>` for the pieces of the AI's formation, choosing it fills unit, AI and role from the piece; and the Formation tab's *Repeat...* (`FormationNames`) copies a piece with the number at the end of the id and of the unit counted up and a ring piece turned by a step.

**Generic AIs are protected (25/11/2026).** An AI in `brains\generic` (and a behavior file one of them uses) is never changed from the editor: `AiStore.IsProtected` is true for it (it exists on the disk), and `Save`, `Rename`, `Move` and `Delete` refuse it. Loading a unit opens its generic AI as it is; when an edit comes in (`AiTab.OnEdited`), the tab queues `DivertToCopy`, which calls `AiStore.DivertEdits`: the edited tree is cloned into a new unsaved AI **"new {unit} AI"** (id `new_<unit>_ai`, `units` = the unit, origin = `AiUnitChoice.AiFolder`: `dungeons/<dungeon>` for dungeon types, `world` otherwise), and the generic file is read from the disk again (`RestoreFromDisk`). The copy is loaded on the unit and the simulation goes on (`Rebind(restart: false)`). *Save as...* (`AiStore.SaveAs`), *Duplicate*, *Export* (`AiStore.Export(forUnit)`), *New AI* and *Import* (`place`) make the same kind of AI: made for the selected unit, in its folder, never generic.

In *Movement* (`AiFields.Behavior`) a movement field is hidden or greyed out (the setting above) when the selected `move.mode` does not read it (`EnabledWhen = UsedBy(...)`, the "Uses:" list of each mode in `AiCatalog.MoveModes`; an empty mode counts as `orbit`). The `orbitLeader` move (circles the leader of the unit's group, `AiSense.HasLeader/LeaderX/LeaderY`, filled by `Enemies.BrainStep` from `Enemy.Leader`) also runs in the simulator when that unit has a leader (see *Several units in the simulator* below). `AiGunAim.IsAnyDirection` (since 0.8.0): a gun the game names `anydir`, in shoot-where-it-points mode with a 360 degree arc, turns between shots and fires all around, in the simulator and on the server. Before that it only fired forward. Reconstruction: the original unit told the mount where to point. `JsonForm.SetEnabled` applies these dependencies again, so a state's own values form does not wake them up when it is switched on.

Unsaved files are kept when the language changes (the tab is rebuilt) and the launcher asks to save before closing.

## Limits

- Units in the original have gun patterns chosen by a state machine we do not have; the AI can pick `guns` per state, which
  is the closest the data allows.
- The simulator has no walls or rooms (the server adds separation and room limits after the AI). It runs the group leader, the units a state summons, and, when the AI names a formation, the glued pieces (chain, slot, ring) with the same placement and links as the server (`FormationMotion`, `FormationRules`).

**Four world units (09/12/2026, 0.15.0).** The Rhino (`unicorn_ai`), the Bomb Kitten (`ninjaa_ai` and its bombs `ninjaagrenade_ai`), the Catipede (`centipede_ai`) and the Pufferfish (`pufferfish_ai`, `puffer_small`) are AI files in `Server\ai\brains\world\` made with six generic options, so any unit can use them: the `arc` move (`curve`, `spin`), `hold` `facing` (`player`, `away`, `random`) with the conditions `turned` and `summonerInState`, the sway of a move (`waveAngle`, `wavePeriod`), `becomes` / `becomesAi` / `becomesState` on a state (a unit swap, also at birth), a summon `every` down to 0.1 s, and the formation link `killBehind` with `died: any`. They are reconstructions from a description of the fights (the original AI lived only on the server). Where each lives: movement and conditions in `AiRuntime` (`Shared\EnemyAi`), the swap in `Server\Enemies.Become.cs` (same short id, a vanished kill, the unit hidden 0.25 s, then spawned again as the new unit) and in `AiSim.ApplyBecome` (the simulator swaps the unit too, through `AiSim.BrainResolver`), the chain break in `FormationMotion` (`FormationActor.ChainIndex`). The Rhino's game speed is 0, so its states set `move.topSpeed` (a dash is a state with a high top speed for 0.5 s, then a state that brakes). The editor: Movement has *Turns to*, *Curve* and *Sway*; the State section has *Becomes another unit*; the condition form has *Summoner's state*; the Formation tab's link rule *Kill the pieces behind the one that died*.

**Formations (26/11/2026, points and the editor the same day).** `Server\ai\formations\<id>.json` is composition, not flight. A formation may list `points` (x right, y in front of the leader). Place `points` uses `motion` `patrol` (vertex to vertex, `pause` seconds turning by `spin` degrees per second, then the next edge), `fixed`, `toward` or `orbit` (`orbitRadius`). The Five Star is that pentagon. Shield `effect` empty means no bubble; `tankShield` is the player tank and is not the default. The Formation tab edits points and links, and lists the summon lines of the leader's AI. The *Enemy types* tab of the Enemy AI left panel writes one type into `enemies.json` (`deathUnit` included). An AI in `brains\world` that names exactly one unit is what that unit runs when the host did not pick another. Path `points` are edited as `x y` lines. The leader AI has `"formation": "<id>"`. Places: `chain` (behind, along the path; `spacing` is the default gap, and a member's `distance` is the gap to the piece in front, 0 uses `spacing`), `slot` (x right, y front, bolted on), `follow` (the same offset, but the piece flies toward an area around it and may stop to settle, so a moving point does not make it loop; the Sergeant Pup pods), `ring` (`count`, `radius`, `spin`, `angle`), `free` (flies with its own AI). Links: `shield` while `whileAlive` / `whileRole` / `whileAnyAlive` (empty `effect` means no damage and no `tankShield` bubble; `effect` names the look), `when.died` + `do: killAll`, `when` role `firstAlive` `healthBelow` 33 + `do.unshield: next`, `do.heal`. `bindToUnit: true` also applies when the AI is empty or `generic_*`. The map, a world site and a dungeon spawn only the leader; `Enemies.SpawnFormationMembers` adds the rest. On a map type, and on each enemy of a biome, Formation comes before AI and the two are not both set: a formation turns the AI choice off and overrides an AI chosen there or elsewhere (the leader runs the formation's leader AI); an AI turns the formation choice off. A unit type's `formation` field, and `world-enemies.json` `formations` (unit to formation id, Enemies of each biome), name a formation outright: that unit is born with every piece, and a world site then skips the random escorts. Empty keeps the AI / `bindToUnit` rule. The Formation tab (redesign of 08/12/2026) has the tabs *Leader and settings*, *Members* (sections *Piece*, *Born and place*, *Position*, *On the points*: `MemberEditor.cs`), *Links*, *Points* and *Phase summons*, a read-only list of the leader AI's summon lines by state, each with *Edit in Enemy AI* (`LauncherContext.OpenAiState` -> `AiTab.OpenState`: that state with its Summons section open). File actions are the File / Edit menus and the right-click menus of the list and of the formation's name in the context bar. The simulator column has the same `SimToolbar` as the Enemy AI tab (play, restart, speed, heal, *Edit points*; *Tested unit*: leader moves, right-click damage, health drain, respawn). The bottom panel lists the problems (`FormationChecks`: a leader with no unit, a missing AI, two members with one id, a member with no unit or an unknown point, and the unreadable files of the folder). Link edits mark the formation unsaved (they did not before 0.14.0). A state's `summons` list (unit, ai, role, place, count, every, max of that line, up to 30) replaces the single `summon` fields when it is not empty. `place` may be `point:<formation>/<point id>` (or `point:<point id>` on the summoner's own formation): the unit is born on that point, x to the right and y in front. The editors pick units from the same folders as the Enemy AI unit list. In Enemy AI, Shield is a section of the state; a formation shield is a link kind on the Links list. `shieldEffect` empty means no bubble. `summonsAtMost` takes optional `unit` and `role`. Move modes `path`, `zigzag` and `steps`, and orbit `around` the summoner, home or leader, live on the move. `steps` walks a shape that does not follow the player (square, hexagon, triangle, octagon, a 90 degree grid, or a custom angle): a straight step of `distance`, a stop while the body turns, then the next step. A summon line with `on` `corner` and place `here` is left on that corner. The Zookeeper (`gridleader`) walks a square and leaves a Laser Fence (`grid`, four fixed shots) at each corner. The Bee Queen (`beequeen`) walks a wide hexagon and summons Worker Bees (`beehex`), which walk a smaller hexagon and leave stationary trail shots along it. Reconstruction, from the units' guns and from play, not from original server data. A type with `deathUnit` leaves a wreck (`Enemies.Wrecks.cs`, `/wreck`); the death look is `ClientInstantEffect` (58535), not a bit in FieldUpdate. F1 on the Formation tab opens `FormationHelp`. The editor hides or grays (the setting) a field the current place, motion, link rule or summon line does not read (the value stays in the file), and each Formation tab has a ? with a short note plus a tip on every field. A summon amount of 0 summons nothing. The simulator log writes `shield up` / `shield down` only when the shield actually changes: an AI state and a formation link each ask, and the unit stays shielded while either one still wants it. Renewing a formation shield every tick does not write a line.

**Ambassador and Inquisitor (26/11/2026).** The shipped Ambassador fight is the AI `ambassador` (`Server\ai\brains\world\`), not `formations\ambassador_body.json`. That formation stays unbound: pointing the AI at it spawns the cats twice. The boss waits, spins, summons three cats on a locked orbit (`around` summoner, `lock`, `faceForward`), flies a triangle (`path` points as `{x,y}` or `[x,y]`, `loop`, `topSpeed` replaces the unit speed, `spinRate` slides the body), then diplomat waves. Diplomats zigzag (`legsDone` counts dashes; `pause` and `jitter` belong to the dash, not to every tick). Under 30% health he returns to the center and summons inner cats, which stay shielded until the outer cats are gone (`siblingsAtMost`), then an open triangle. `inquisitor_chase` is the highmountainhunter that closes in. A world unit whose host did not pick an AI uses the formation bound to the unit, else the only world-folder AI made for that unit (`WorldAiMadeFor`; two AIs for the same unit means the host picks), else `generic_chase`. One BOS group can hold two bosses (Solaris and the Ambassador); a part goes to the boss whose name it shares the longest start with. Parts the boss AI summons itself are not also placed on the spawn ring. Reconstruction: the phases and the numbers come from the community fight, not from original server data.
- Bullets in the simulator are plain (no homing bullets, no gun mount offsets).
- The `builtin` flights are only
  approximated there (circle and chase orbit, charge goes straight at the player, turrets stand still).
- Not done yet: an undo history in the AI editor (use *Revert*), and per-state changes of health or damage.

**Several units in the simulator (25/11/2026).** `AiSim` now holds a list of `AiSimUnit` (`Shared\EnemyAi\AiSimUnit.cs`): the edited unit (`AiSim.Main`, whose members `AiSim` still forwards), the **leader** of its group and the **summoned units**. Each one runs its own AI and guns against the scripted player. The leader exists when the unit is an escort in the open world (`AiUnitChoice.LeaderChoice`: the first leader of a biome group where the unit is a follower, with the AI the host picked for it); the launcher's *Leader* box makes it run its AI, fly to the point of a Ctrl+click (`AiSimControl.Goal`), stand still, or be taken away. A summon is made from the type the state names (`AiSim.SummonResolver`, answered by the tab: a type of the same group, any type, or a game unit; unknown names come as a dummy), stays until destroyed (at most 40) and cannot outlive a restart. A **right click** on any unit takes the percent of the *Right click takes %* box from it (a right drag still moves the view). The `orbitLeader` move uses `AiSense.HasLeader`/`LeaderX`/`LeaderY`, which the simulator fills from `AiSimUnit.Leader`, so *generic_orbit_leader* can be tried there. The AI editor still edits the main unit only: a leader or a summon runs the AI file as it was when it was created (it is not rebound while editing).

The simulator overlay (24/11/2026, `Launcher\EnemyAi\AiSimOverlay.cs`): *Ways out* draws the transitions of the current state (`AiSim.CurrentState`, with the random time of `timeInState` from `AiRuntime.Rolled`) and a legend; *Facing the player* is a cone N degrees to each side of the unit's nose, labelled with its angle and, while a player is in sight, how far off the nose the player is now (a dotted line points at the player); *not facing* is the rest of the circle, dashed (0.15.0, `AiSimOverlay.DrawFacing`). *Range* draws the reach of `AiSim.ActiveGuns()` (`AiSim.WeaponRange`) and the area where the player must be for a mount to fire (`AiGunAim.FiringHalfWidth`, the same limits as `TryAim`).

## Where each unit comes from: Settings > Units (`unit-origins.json`)

`server\unit-origins.json` (format `steambirds-unit-origins`, version 1; comments accepted, unknown keys kept when the launcher saves) says which units
belong to which dungeon, biome and "Generic". The launcher's unit pickers read it through one place, `AiUnitOrigins.Build`, so the Enemy AI tab, the
Formation tab, the map editor (template and summon pickers), the enemies of a biome (*Add enemy*) and the units table of a procedural dungeon agree. **The server
ignores the file**: it only decides what can be *picked*; a map or a world list keeps the units it already uses.

```json
{
  "format": "steambirds-unit-origins", "version": 1,
  "options": { "showAllGameUnits": true, "showGeneric": true, "showUnassigned": true },
  "units": { "<game unit name>": { "dungeons": ["bomb"], "world": ["lowlands"], "generic": false } }
}
```

- Keys are game unit names (the `template` of a map type; case does not matter). Dungeon ids are the map file without `dungeon_` (`bomb` = `dungeon_bomb.json`; `tutorial` is the
  tutorial); world ids are the region keys of `world-enemy-defaults.json`. A unit can have several.
- Each folder lists exactly the units assigned to it. A unit that a map type (or a biome list) already uses keeps the AI it runs there; any other assigned unit is a plain unit
  (in a biome it runs the open world's default AI). Options: show the *All game units* folder, the *Generic* folder, and an *Unassigned* folder with the units that have no origin
  (all on by default, so no unit is ever out of sight).
- A picker made for one dungeon (the units table of its settings form) or one biome (*Add enemy*) lists only that origin, then *All game units* when that option is on. The map editor
  lists the folder of the dungeon that is open first. Units picked there are assigned to that dungeon or biome by themselves.
- Without the file every picker lists what the maps and the world lists use, as before 0.10.0. The first change made in *Settings > Units* writes the file starting from
  that (*Fill from maps and world lists*), so nothing vanishes from a picker because one unit was assigned.
- The release carries it pre-filled in `server\defaults\unit-origins.json` (made from the `types` of the `dungeon_*.json` maps, the tutorial types of `enemies.json` and the
  lists of the world); `SettingsDefaults` copies it only when missing. *Fill from maps and world lists* never removes anything and adds nothing the second time.
- The *Units* page of Settings is part of CREATE: it exists only after the CREATE button of the header was clicked (the pickers read the file whether or not the page exists).
- Code: `Launcher\Core\UnitOriginsFile.cs` (load, save, fill), `Launcher\UI\UnitOriginsPage.cs` and `UnitOriginsPickForm.cs` (the page), `Launcher\EnemyAi\AiUnitOrigins.cs` (the pickers).
