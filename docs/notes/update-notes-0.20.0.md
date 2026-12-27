# Steambirds Alliance Revive 0.20.0

**Status: released (26/12/2026).** English notes for GitHub: `release-notes-0.20.0.md`.

Base: 0.19.0 (21/12/2026). Client **201219.1413**. Steambirds Quieter **1.46.0**.

This version brings in what the game has and the project did not use yet: the data of every unit, the status effects, the vocabulary of the
original AI scripts, the events of the client's maps and the rules of the game's own config. It comes from an audit of the decompiled
client against the server, the launcher and the editors. Everything is a direct game rule (no setting) or a setting of the open world
(`world.json`) or of the dungeons (`dungeons.json`); what is rebuilt without original data says so and starts off. Nothing here was
played in the game yet: each part was checked with headless harnesses, round trips and the launcher window.

## Thanks

- **Thank you, Zacharias Xenakis ([@Xarishark](https://github.com/Xarishark)).** Pull request [#15](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/15) keeps RecompLauncher from showing a second Discord status next to the game's own, and tells it that Play opens the launcher and what the PC needs.

## Enemies: status effects

- **The game's status effects work on enemies** (`Server\Enemies.Status.cs`): Slow and Confuse cut the speed (Confuse also stops the
  shooting), Jam makes shots fail, Weaken lowers the rate of fire, Shielded lets only part of the damage through, Blind keeps the unit from
  aiming at a pilot (a reconstruction) and Burn takes health over time, with the XP and the loot going to the pilot who set the fire.
  The client's rules hold: one slot per effect, a new one replaces the old only if it is stronger or lasts longer, and only one ordinary
  effect at a time (Shielded, Scaled, Bash and Teleporting live beside it). The icons reach the players through the unit flags; Sicken
  and Silence show an icon and Sicken slows the regeneration.
- **Units immune to Confuse** (211: the tank, the bosses, the trains) are no longer stunned, and a stun weapon does four times its
  elemental damage to them (`stunImmunityDamageMultiplier`). Jam and Bash no longer stun (no weapon of the game uses them).
- **The "...Secondary" element tables** are read: a burning unit takes double Water and half Lightning, a wet one double Lightning.
- **Mine blasts slow** (`Server\GameData\GunEffects.cs`): the blast of the engineer's and the raptor's mines puts the Slow of the mine's own
  gun on the enemies it reaches, so the level of the mine on the ground decides how strong it is (`allymine<N>_explode`: 0.50 + 0.02 for each
  level, 2.5 s + 0.1 s for each level, so level 3 slows by 0.56 for 2.8 s and level 10 by 0.70 for 3.5 s). The game's `effectDamage` of the
  blast (0.1) is not applied.
- **`/effect NAME [amount] [seconds] [radius]`** (`clear`, `list`) puts an effect on the enemies near the host's plane, to test them
  (`Chat commands.md`).
- **Messages:** `ServerShowInstantEffect` `60850` is forwarded to the other players of the room and `ServerReportPlayerEffect` `13289` is
  recorded per player. The one-shot protection of the game is the local player's plane only, so the server has nothing to do for it.

## Enemies: the game's own unit data

- **Spawn protection:** a unit takes no damage for the time its data gives and is painted shielded meanwhile (`spawnInvulnerabilitySeconds`;
  `Server\Enemies.UnitData.cs`). It covers every spawn path and is separate from `invulnerable` and from the map script's
  `SetInvulnerable`. Up to 10 s the number is the unit's real protection (most units 1 or 2 s); a game value above 10 s (the phoenix egg,
  the orbitroid and, from a minute up, 201 units such as key locks, kaiju arms and guards, which the original released by script) counts
  as 1 s, so nothing becomes unkillable. A unit type may set its own `spawnInvulnerabilitySeconds`. Units that land in a pod cannot be
  hurt until it lands.
- **Health regeneration** (15 units, `healthRegenRate`), **hidden from the AI** (`isVisibleToAI` false, 96 units: the player's turrets
  and mines skip them), **not a kill and not a minion** (`isCountable` false) and the game's own minion cap (`minionCap`, Combat Sim
  master 60; a type may set `minionCap`).
- **Units that never deactivate or start active** are no longer put to sleep by distance. The distance of the tutorial's encounter
  dialogues uses the game's formula (`questEncounterDistance`).
- **Editors:** the Enemy AI tab has a unit info strip with the game's own rules for the unit (spawn protection, regeneration, hidden from
  AI, deactivation, home distance, immunities; read only), the simulator applies spawn protection and regeneration, and the Unit types page
  has *Spawn protection (s)* and *Summon limit* with the game's value beside them.
- **A unit type can change those rules** (`Shared\Units\UnitRuleOverrides.cs`, applied in `Server\Enemies.UnitData.cs`): `healthRegenRate`
  (0 = none), `visibleToAi`, `staysActive` (true = never freezes far from the pilots, false = freezes like any unit), `countsAsKill` and
  `effectImmunities` (the list replaces the game's; `none` = immune to nothing). A field left out keeps the game's value, so every older type
  plays as before. Decided on 22/12/2026: the home leash (`maxHomeDistance`) stays the global setting of the open world and is not a field of a
  unit type; regeneration may be changed, always with the game's value shown beside the box; the spawn effect and pod, the loot-worthy kill
  count and the tutorial's encounter distance are not offered per type. The AI tab strip and the simulator show and apply the type's values
  (regeneration and spawn protection) over the game's.
- **Unit type fields that had no editor** are now in the map editor's Unit types page and in the new *More settings* section of the Enemy
  types list (Enemy AI tab), written to `enemies.json` without touching its comments or the fields the form does not show: *Passes through
  walls* (`passesWalls`), *Counts as a boss minion* (`bossMinion`), *Aim lead* (`aimLead`), *Preferred distance* and *Starts attacking
  within* (`preferredDistance`, `aggroRadius`: only for a unit with no AI or a state that flies a built-in flight), *Status paint*
  (`statusEffect`) and the wreck of a death (`deathUnit`, `deathSeconds`, `deathSequence` one `seconds effect` line each, `deathEffect`,
  `deathState`). The Enemy AI editor has `move.faceOffset` for the locked orbit.

## Enemy AI: the combat vocabulary of the original scripts

- **New optional state fields:** `damageTaken` (the share of the damage a state lets through; a shield stays 0), `adjustHealth` and
  `setHealth` (fractions of the maximum health, when the state starts; hurt to 0 blows the unit up with no XP and no loot), `markDamage`,
  `thinkTime`, `fireNow` (guns fired at once), `sound`, `giveBuffs` with `giveBuffRadius` (0 = the whole room), and the move fields
  `minSpeed`, `turnRate` and `avoidance`.
- **New conditions:** `damageTaken` (a share) and `damageTakenPoints` over some seconds or since a mark, `playerInArc` and `playersNear`.
  A transition can have weighted `options`: a random way out.
- **Crowd resistance** is the ladder the original bosses used: the more pilots fly within 30 units of a unit, the less of each hit it takes
  (90% with 3 pilots, 80% with 5, 70% with 7, 60% with 9, 50% with 11, 40% with 13, 30% with 15, 20% with 17, 15% with 23, 12% with 29, 10%
  with 36 or more). **It is set per unit in Settings > Units** (`unit-origins.json`, `units.<name>.resistance` and `resistanceRadius`;
  `Shared\Units\UnitResistance.cs`, `Server\Enemies.Resistance.cs`): *Not set*, *No resistance*, *The game's ladder* or a formula of `x`, the
  pilots near the unit (`lower(110-(x*10),10)` takes 10 points off for each pilot and stops at 10%; `Shared\Units\ResistanceFormula.cs`), with
  a chart of what it does for 1 to 40 pilots and buttons for the usual choices. The setting holds wherever the unit appears (the open world,
  every dungeon, the Combat Sim), so nobody has to guess which fight a ladder belongs to. **One ladder at a time, never added up:** what the
  host set for the unit, else the ladder its AI file carries (`crowdResistance`, below), else the default of its role. The distance a pilot
  counts at is 30 (`options.resistanceRadius` of the file changes it; a unit can have its own).
- **Roles** (`Shared\Units\UnitRoles.cs`, `UnitRoleLists.cs`): Settings > Units has a *Role* column, a *Crowd resistance* column and a roles
  filter (Boss, Miniboss, Boss part, Spawn, Common, Other). **Bosses, minibosses and parts of a boss have the game's ladder by default;
  spawns, common units and everything else take every hit in full, whatever the crowd.** The game flags its bosses only, so the miniboss,
  boss part and spawn lists are a reconstruction made from the original boss scripts, the maps' `miniboss` marks and the AI files (any unit
  can be set by hand, whatever its role; a map's own `miniboss` mark does not change a unit's role).
- **The AI files of 21 original bosses carry the ladder** (`crowdResistance` of an AI: a radius and steps; the Whole AI page edits it). Ten
  of them (SN-Z, the Ice Boss, High Priestess Tiffany, the eye, the Traitor Phoenix, The Grinder, the Turbine King, the Bomb Maker, the
  banshee leader, the Buried Guardian) had the ladder in the game's 2018 boss scripts; later builds replaced it with a difficulty table whose
  numbers are in no file, so for the 190510 fights it is a reconstruction. Eleven more that name that table (the other Traitor Phoenix, the
  Poison God, the Lobbyist, Doctor Notra, the Noble Politician, the White Spider, the Geb Mechanisms, the Ra Generator and the Bast Statue)
  got the same ladder as a pure reconstruction, because no script of theirs ever held it. A host who wants one of them (or a Phoenix of a
  dungeon) fought without it sets *No resistance* for that unit in Settings > Units.
- **Left out on purpose** (reasons in `docs/enemy-ai.md`): `Reset`, `SetActionThinkTime`, a random transition as an event, `ChooseEvent`
  and the Combat Sim and server-role events. `Emote` already existed.
- **The AI editor** has the new fields, a *Random way out* list, a crowd resistance box in *Whole AI*, summaries, graph edges per option
  and a help topic; the simulator runs all of them (no push between units, sounds and buffs are only logged).
- **Eleven small original scripts are AIs now** (`Server\ai\brains\original\orig_190510_*`, from the game's config 190510_2231: the units that are
  not bosses and whose script is a rule or two). The Robot of Unusual Design lays two laser towers when a pilot is within 15 units and again every
  6 seconds; the mine-laying Robot of Unusual Design waits 1 to 4 seconds at random and lays a mine when none is within 5 units, three at most; the Hound of Meowza
  blows up near Meowza's laser and nuke minions; five treasures (the supplies of The Dig, the Coin Cache and the Buried Treasure of the daily
  quests) stay shielded until a pilot is within 5 units; the treasure of the Ice Entrance opens four locks at four marks (nothing sets those marks
  yet, so the editor warns about it); the prisoner of the Fire Entrance blinks its weak spot every 2 seconds; and the turret missile of The Dig has
  its jet of fire. The Highlands robots run them by default in the open world; every other unit runs its file only where a map or a host names it,
  so only one map changed (the supply chests of The Dig, next bullet). The laser tower has an AI of its own (`brains\world\robotowerlaser_ai.json`): the original never wrote down what a tower did,
  so it is a stationary shooter that blows up after 6 seconds. Checked in the simulator, not played.
- **The supply chests of The Dig run the game's own script.** The Abandoned, Ancient and Legendary Supplies stay shielded until a pilot is within
  5 units and stay open after that (`orig_190510_escortdungeontreasure`, `2` and `3` in place of `generic_idle` in `dungeon_rescue_by_ulisesvolador`). A chest took
  a hit before it looked at a shield, so the server now looks at the AI's shield first: a shot at a shielded chest does nothing, and the first shot at an open
  one still opens it 1.5 s later. Chests whose AI never shields (the tutorial's, the other dungeons') are not changed. Built, not played.
- **The jet of the goliath's missile** plays ten times a second now (it was once a second): its script puts ten bursts 0.1 s apart in a loop of one
  second.

## Enemy AI: world awareness and the home leash

- **Markers and variables:** a state can set and remove named markers (`_HOME_` is the birth place), move toward one (`toMarker`) and
  change per-AI variables. Conditions: near or far from a marker, variable below, equal, above.
- **Words between units:** a state can tell a word to the units near, in the room or to the entrances and exits; a transition `receive`s it
  (it waits 5 s in a small inbox). Formation signals work as before. A word told to the entrances or the exits is kept for the map script, which reads it
  with the condition `heard` (and `heardWithin` seconds if it must be recent; `docs/map-script.md`), for example a boss that says "phase2" to
  close the door behind the pilots.
- **Awareness:** conditions for units of a kind or allies near, the summoner near or far, and the counts of children, the family and
  descendants; units the game hides from the AI are not seen. **Players with a buff within** (`buffedEnemiesNear`, with `amount`, `value`
  and `name`) is true when enough of the pilots near carry a buff of the game (the curse of the Temple Cultists, Meowza's silence), for
  example the one the unit's own state gave them (`giveBuffs`); it merges the game's `BuffedEnemiesNear` and `EnemyBuffsNear`, which no
  original script uses, so the meaning is ours. States can remove their children, descendants or family.
- **Packs of states:** a behavior file can hold `states`, which a brain includes with `includeStates`. The original `goinghome`,
  `goinghome_shielded`, `goinghome_groupleader`, `goinghome_die` and `deactivation_groupleader` ship in `Server\ai\behaviors\original`.
- **Home leash:** the enemies the game leashes (90 units, 45 or 60 away) turn back when pulled too far, show "!", fly home without
  shooting and heal half their health when a pilot is near, then resume. It runs in the open world; the world setting
  `world.json` `enemies.homeLeash` scales the distance (1 = the game's, 0 = off, up to 3). Dungeons get no setting: their rooms already
  hold the units.
- **Editor:** a *Markers, variables and words* section in the state form, help, problem checks (a marker or word never set or heard) and
  markers and the leash circle in the simulator.

## Enemy AI: which pilot a unit goes for

- **`targetPriority`** (Whole AI > The unit > *Goes for*) says which pilot a unit looks at, aims at and chases when several fly in its room:
  `nearest` (every unit's default), `strongestGear`, `lowestHealth` or `random` (one pilot, kept for 8 s). `targetRadius` limits the pilots
  it looks at (0 = the whole room; with none inside it goes for the nearest). A state with `lockTarget` keeps its player. The simulator has one
  player, so it shows no difference (`Shared\EnemyAi\AiTargeting.cs`, `Server\Enemies.Targeting.cs`).
- **The Meowza fights:** the old Meowza went for the pilots whose gear was the most supercharged, to make them lose it. Both Meowza AIs of the
  dungeons use `strongestGear`: the pilot with the most supercharged items equipped (100 each, plus the sum of the tiers of what is equipped;
  the alternative loadout does not count), the nearest one among equals. The original rule was never in a file, so the weights are ours.
- **A host switch for each place:** `world.json` `enemies.aiTargetPriority` and `dungeons.json` `aiTargetPriority` (a dungeon of the table can
  have its own). Off = every unit goes for the nearest pilot.

## Enemies: freezing units far from the pilots

- **The game's own rule** (`AIUnitActivationController`, its `PLAYER_ACTIVATION_RADIUS` is 20): a unit whose **whole family** (what it
  summoned, what summoned it up to the root, its formation and the units of its group name) has no live pilot within the distance of **any**
  member stands still and thinks and shoots nothing. It wakes when a pilot comes within the distance of any member of its family or when
  something hits it, and it stays awake for 10 s after a hit (the project's number). A frozen unit is sent to the players twice a second.
  `Server\Enemies.Freeze.cs`.
- **Who never freezes:** the units the game never deactivates (`deactivationType` never, 93 units) or starts active, units asleep or held by
  a map script, allies, wrecks, dying, arriving and leaving units and hidden ones. A unit is active for at least the `delayBeforeDeactivation`
  of its data (1 s) after waking, and an `ai_delayed` one (65 units) waits its `delayDeactivationForSeconds` after the pilots left. The game's
  `despawn` type is not built: no unit uses it. With no live pilot nothing changes.
- **A frozen unit only stops moving:** the timers of its AI keep counting, so a unit may change state at once when it wakes, and the clock of
  a frozen formation is paused (the formation does not run late).
- **Settings:** `world.json` `enemies.freezeDistance` (**20**, the game's number; Server > Open world > Enemies, *Freeze*) and `dungeons.json`
  `freezeDistance` (**0**, never, so the units of a dungeon keep running; Server > Maps and dungeons > Enemies, with a *Freeze at* column for
  a dungeon of its own). 0 wakes everything at once; a change applies within a second. A sleeping unit wakes by the wake distance first and
  freezes again when the pilots are beyond the freeze distance.
- **World map:** the *Reach* layer draws the freeze distance (light blue) around a plane together with the two spawn distances (violet and
  pink), and the settings rows carry the same colored chip.

## Enemy AI: the look of a state, bullet speed and reach

- **A state can set `look`:** size (`scale`), opacity (`alpha`), tint, how long the change takes (`fade`), the name on the radar and the
  direction of the turret (`aim`, `aimOffset`). A state without a look puts the unit back at once. The server sends the game's SCALE,
  ALPHA, COLOR, NAME and AIM unit fields (late joiners get the current look); easing runs at 10 Hz.
- **Weapons:** `fire.shotSpeed` and `fire.shotReach` (0.1 to 10) change the speed and the flight time of the bullets: the client
  multiplies them, and the server uses the same numbers for tracers, aim lead and range.
- **What the game does:** the stock client changes only bullet speed and reach; the radar name and the turret direction (`aim`) it
  already honors. **Plugin 1.44.0 paints size, opacity and tint** (`QuieterPlugin\EntityLook.cs`): size scales the picture only (the
  hit box and the server's distances stay), opacity and tint put lit see-through copies of the unit's materials on it while they last,
  easing between the server's 10 Hz steps; the option `UnitLook` (Client > Quieter > More fixes, on) switches it off. It was not played
  in the game. STATE, ENERGY, AMMO, VARIANT and DECORATION are not offered (player-only fields; see `docs/enemy-ai.md`).
- **Editor:** a *Look* section in the state form, *Bullet speed* and *Bullet reach* in Weapons, a help topic, and the simulator draws size,
  opacity, tint and name.

## Weapons: what each bullet does

- **The game's config says what each bullet of a mount is and does** (`Shared\EnemyAi\AiGunBullets.cs`, read with the gun pattern by
  `GunConfigCatalog` in the server and the launcher; the mount's own overrides over the gun type, as the client's `GunMountInfo` does):
  scatter (`spread`), `multiSpeed`, `multiLifetime`, `turn`, piercing, passes through walls, ricochet, guaranteed hit, health from damage
  and infusion, and the effect of a hit with its strength, time and extra elemental damage (a gun type may name it with `effectId`). Counted
  on build 201219 against an independent survey of the same config: 2342 mounts, scatter on 281, `multiSpeed` on 64, `multiLifetime` on 35,
  `turn` on 87, piercing on 444, through walls on 97, no ricochet at all, guaranteed hit on 3 (all `PerShot`), an effect on 627 (Burn 204,
  Lightning 135, Slow 129, Water 91, Poison 67, Weaken 1) and heal or infusion on none.
- **The server does not act on them,** and nothing it sends changes: the client makes every bullet from its own config, and the server only
  says which mount fired, at what angle and with which seed (`GunFire`). Guaranteed hit never applies to a unit the AI flies (the client
  returns no target for it), heal and infusion belong to the vampire plane's own weapons, and no mount of an enemy has them.
- **The simulator draws the shots as the client does** (`AiSimUnit.Shoot`): each bullet strays by the scatter times the difference of two
  numbers drawn with a fixed seed (the same every run, and it does not disturb the other random numbers of a run), speed and life grow by
  `multiSpeed` and `multiLifetime` for each bullet after the first (not centered like the angle), `turn` is added to the way the bullet
  flies but not to where it leaves the barrel, a bullet a negative `multiLifetime` leaves with no life is not made, and a piercing bullet
  flies on after it hits the test pilot and hurts it once.
- **The weapon list** (Weapons of a state, and its checklists) shows the effect of each mount as a colored tag (Burn, Slow, Lightning...), so
  a state can pick the mounts of one element, and its data lists the effect with its numbers, the scatter, the per bullet changes, the turn,
  piercing, walls, ricochet, guaranteed hit and heal or infusion. Choosing an element means choosing another mount (`fire.guns`) or another
  unit; the plugin does not change. The unit strip of the Enemy AI tab says which effects the shots of the unit carry ("Shots carry: Slow x3").
- **The weapon list has a new look** (`Launcher\Editor\GunMountList.cs`, `GunMountDetails.cs`, `GunPalette.cs`, `WideEditor.cs`). It lived in the
  right column of the state form (about 230 px of a window that was mostly empty), so names wrapped and a mount's data was a wall of text.
  Now the title sits above the list and the list takes the whole width of the form. *Weapons (mounts)* is one card per mount: the check box
  (shoots in this state), the color the simulator draws that mount with, its number and name, the element as a tag, and one line with the
  pattern, shots per second, damage and reach; a click on a card opens its data as a small table (pattern, aim, firing arc, position, fire
  rate and burst, bullets per shot, damage per second, spread, shot type, which mount it follows, and what the bullets do). A bar over the
  cards says how many mounts shoot and has *All*, *None*, *Invert*, *Details* (opens or closes every card) and *Wide view*; the row *Pick by
  element* picks the mounts of one element in a click (Ctrl adds them to the ones that are on). The keyboard works too: arrows move, Space
  picks, Enter opens. The other lists (burst, harmless, tracer, fire now, guns fired on death) are chips with the mount's color and its
  data in a tip. *Wide view* hides the simulator and shrinks the list of states so the editor gets the whole window, until *Show simulator*
  (nothing is remembered). The colors are the simulator's own, so a mount has the same color in both.
- **Fix:** the weapon list said the bullets "steer by themselves" for a `turn`; it is a fixed angle added to the way each bullet leaves.

## Maps: hints and events of the game's client

- **Maps and `world.json` can carry a `clientInfo` section:** the hints, speech bubbles, conversations, fireworks and teleport locks that the
  game's own client runs (`Shared\Maps\ClientInfo*.cs`, `Server\ClientInfoMerge.cs`). It adds to the original info of the terrain or
  replaces it (`mode`), flags are tri-state, and a section with errors is left out with an error in the log while the map still plays.
- **Map editor:** a *Hints* tab (templates such as "show a hint when the pilot reaches this spot", events, conditions and reactions from
  lists) and *Check map* checks the hints. **Server > Open world** has a *Hints and events* tab for the open world.
- **Script action `autoTeleport`** (with `hold`) starts the client's auto-teleport countdown (`ClientTriggerAction` `12005`).
- **Live portal counts** (`ClientReceivePortalUpdate` `35053`) on the Nexus dungeon portals, the world portal, the world carriers and the
  dungeon unit carriers.

## Open world: rules and difficulty

- **Spawn pacing from the game's numbers:** no group spawns within 60 units of a pilot, kept bosses come no closer than 30 and one at a
  time, 10 s apart; an optional cap of groups per check (`enemies.minSpawnDistance`, `questSpawnMinDistance`, `bossGapSeconds`,
  `maxGroupsPerCheck`). Existing worlds change a little, because these start at the game's values.
- **Island timer** (`islandTimerSeconds`, off, with `islandTimerRandomSeconds`, `islandTimerAction` and `islandTimerWaitSeconds`; Server >
  Open world > Enemies): an island that has had pilots for the time (plus a random part, 3600 s by default) ends. `restart` (the default)
  sends everybody back to Rebel City and the next pilot finds a new world; `meowza` takes them to the Meowza fight, as when the guards are
  down. The chat warns the pilots first (15 minutes before by default) and again a minute before, because the old servers did it with no
  word and the new pilots died without knowing why. A reconstruction of the game's `triggerFinalPhaseAfterTimeout` family; the numbers
  (3600, 3600 and 900) are the game's.
- **Guards of Meowza by level** (`meowzaGuardLevel`): 0 keeps the tier rule, 1 to 99 uses the game's island level window.
- **Difficulty scaling** (a reconstruction, off): enemy health, rate of fire (it stands in for damage, which the player's client applies)
  and group size grow with the pilots near. `world.json` `difficulty` for the open world, `dungeons.json` `difficulty` and a per-dungeon
  override for the dungeons; the *Difficulty* tabs show what it does at 1, 2 and 4 pilots.
- **The `territories` keys of the game's config, audited** (the table is in `docs/open-world.md`): a zone keeps no more units than its
  `maxBossEnemies` (100, the game's number, so nothing changes until a host asks for more); new options `chatDistance` (0 = the whole
  world, the game's value; a distance is a reconstruction), `friendJoinExtra` (-1 = a friend or flockmate can always join with Join
  Server, the game's value; 0 = a firm limit) and `wallDensity` (1 = the game's walls, 0 = none; a change rebuilds the waiting world).
  Rebel City has the same rule in `network.json` `nexusFriendJoinExtra` (-1 = always, the game's rule; it matters only with more than
  one Nexus). Not applied: the keys the client reads itself.
- **Checked and left alone:** the loot bag lifetime was already honored through `items.json`; the wall and bullet flags and the lag
  protection are read by the client (`docs/open-world.md`, "Other global rules checked").

## Dungeons: joining and portals

- **The pilot limit of a run is enforced** (`maxPlayers`, global and per dungeon): a full run takes nobody more and the next pilot starts a
  second run of the same dungeon. A **join window** (`joinWindowSeconds`, 120 s like the game's squads;
  0 = until the run ends) does the same after some seconds. The game's own missions hold 20 pilots, so that is the default, and the four
  dungeons of 60 (the Three Brothers, the two Meowza fights and the Urchin's Sea) carry their own number. The Mission Transport list and the
  portal numbers show the run a newcomer would join.
- **A friend or a flockmate can still join with Join Server** over the limit and past the window (`friendJoinExtra`: -1 = always, the
  game's own rule and the default; 0 = both are firm for everybody; a number = that many over; a dungeon of the table can have its own). The
  joiner starts at the dungeon's normal start. The same rule exists for the open world (`world.json`) and for Rebel City (`network.json`).
- **New dungeon settings** in Server > Maps and dungeons > *Joining*: the join window, the *dungeons open* switch (the game's
  `doesntSpawnDungeons`), how long the carrier of an item stays open (30 s, the game's number; it used to stay until the automatic exit)
  and the duplicate-carrier check.
- **Items spent on a dungeon that does not open come back** (the game's `rewardItemsBackIfDungeonSpawningFailed`), and a key is refused
  when its map is missing.
- **Client-only:** the idle kicks and the safety after a teleport are read by the client from its own config; they are documented in
  `docs/dungeon-server.md` and not changed.
- **A chain carrier to the next dungeon** (`nextDungeon`, `dungeons.json` `chainPortals`, on): Meowza's Throne leads to The Three Brothers and
  that one to the Inner Sanctum. When the map's condition is met (the exit opening by default) a carrier stands beside the exit one; entering it
  counts the dungeon as finished and starts a new run of the next map with no key. The Map editor's *Next dungeon* section is no longer grey: next
  map, carrier point and condition. Nothing is made when no dungeon of the file plays that map, or it is off or closed.
- **A repeating schedule for a dungeon** (`repeatEveryMinutes`, `openForMinutes`, off for every dungeon): it is open for some minutes out of every
  so many, counted from `opensAt` (60 and 10 open it for the first 10 minutes of each hour, the way the original offered the Meowza fight after
  March 2020). Only the entrance follows it, a closed dungeon has no carrier, and the mission list shows its next opening as an upcoming mission.
  Server > Maps and dungeons has two columns for it.
- **The quest arrow in Rebel City** (`dungeons.json` `nexusQuestPointer`, on): while the mission you track needs a dungeon (The Dig, The Vaults, a
  bounty done in one dungeon), the game's arrow points at that dungeon's carrier in the city. A reconstruction: the original's rule is unknown.

## Quests, flocks, trade and chat

- **Quest window:** "found in mission" (`12007`) from the missions and the carrier schedule, hidden above the game's threshold.
- **Flocks:** flockmates near a pilot give the plane XP bonus of the game's data: 10% for each mate within 20 units (`nearbyMateXpBonus`,
  `nearbyMateRadius`; -1 = the game's numbers), up to `nearbyMateXpCap` percent (50 by default). The game declares the 10 and the 20 only:
  that the bonus counts for each mate, and the cap, are the project's. The other reading of the same numbers is off: `mateKillXpShare` (a
  percent of the plane XP a mate was given for a kill, within `mateKillXpRadius`). The Sergeant tells a pilot arriving in Rebel City that
  their flock is inactive (`12004`) by `zombieFlockMode`: `off` (the default), `onePilot` (one active pilot at most) or `game` (the game's own
  number, three at most).
- **Open-world trade tokens** (a reconstruction of the names in the client's trade config, `tradeTokens*`): a trade request costs a token,
  a pilot starts with 2 and gets one more every 60 s. The Nexus, the dungeons and the sale stalls are not limited.
- **Chat speed limit** (`chatRateLimit`, on): the original's `quick_chat` rule (2 lines at once, then one a second). The server refills it
  `chatRateFactor` times as fast as the client does (2 by default, so only a flood is dropped; 1.1 is the game's own server), and a player
  whose lines are dropped is told so, at most every 15 s (`chatRateWarn`).
- **Currency packages** (a reconstruction, on by default and free): the host's list in `stores.json` fills the game's "Buy currency" window
  (`54297`, `54298`, `54254`); the "$" is only a label and the pick gives the currency at once.
- **Launcher:** a new *Server > Quests* page, *Currency packages* in Server > Store, new keys in `social.json` and `quests.json` (older
  files get them, with their comments).

## The death rule, event salvage, squads and the stores

- **The death rule of the last build is an option** (`progression.json`, Server > Progression). With `permadeath` off a plane that crashes stays in
  the hangar; its equipped items (the loadout in use and the alternative one) lose one wear level (`deathItemWear`, the cargo too with
  `deathWearCargo`) and half of its accumulated upgrades are lost (`deathUpgradeReduction` 0.5; `deathUpgradeRounding` `down` lets a plane with one
  upgrade keep it, or `nearest`, `up`). XP, level and rank never change. Every part is the host's choice, the default of a new install is the last
  build's rule (`permadeath` off), and a `progression.json` from before 0.20.0 keeps `permadeath` as it was and gets the new keys with the old rule
  (no wear, no loss). The launcher hides the wear and upgrade options while `permadeath` is on, because every item goes with a plane that is lost.
  The data does not say which items wore, which upgrades were lost or how a half was rounded: the choices above are the project's
  (`docs/progression.md`, *The death rule*).
- **Superior salvage on the weekday events** (`progression.json` > `events` > `bonuses`). Where the day's double XP applies, the loot is one tier
  higher (`lootTierBonus`, the draw still tops out at tier 10) and the catalysts of that place (the zone's or the dungeon's own) are twice as
  likely (`materialChanceMultiplier`) and give one more unit (`materialExtraAmount`); 0 (1 for the multiplier) turns each part off. A bonus that has
  none of these keys gets the weekday numbers, so a host who updates has what the texts of the events promise. The numbers are the project's.
  The game's news list needs nothing: the client shows only news from the last 7 days and the newest one is from 2019.
- **Squads are rebuilt** (`Server\Social\Squads*.cs`, `social.json`, Server > Social > Settings). `squadMode` is `full` (power levels), `grouping`
  (squads with no power levels: the radar shows your squad) or `off`; `squadGrouping` is `original` (the game's own rule: pilots within 30 units
  fly together and the link chains, a flock stays together, a dungeon run is one squad) or `room` (everybody of the room, the old rule). The leader
  is the pilot with the most XP. The power of a pilot (0 to 100) comes from the game's curve over the tier of the main gun (the armor item for the
  armor), the level of the plane and its upgrades; `ClientSquadSetPowerLevel` `13505` is sent, so the weaker pilots of a squad are lifted towards the
  strongest one near them, never above what a plane of the tier of the dungeon (or of the biome) has, and the stronger ones are lowered to that
  tier. Each half is a setting (damage, armor, the cap, the lowering, the extra tiers, the distance, a pilot flying alone). The game's client
  has the lowering switched off, so the server does it (the pilot's damage multiplier, with a chat line that says by how much). A new install has `full` with the `original` grouping; a `social.json` made before
  0.20.0 keeps `grouping` with `room`. The other leader timers of the game and the squad teleports are not rebuilt.
- **Sales on the General Store** (`stores.json`, Server > Store > Sales): the Sales shelf is off, drawn at random every day or set by the host. The
  random draw (the default of a new install) shows up to four products at the sale discount (20% on top of the store's own discount), picked from
  the host's local date, so every player sees the same ones and a new day brings new ones; the pool is what the store sells on its other
  shelves, without the slots and the bundles. In *set by me* the host picks products and the dates when each is on sale, with its own percent if
  wanted. A `stores.json` from before 0.20.0 reads as off. What the original server sold there is unknown, so this is a reconstruction.
- **Store:** a section's `min_pilot_level` (the keys at rank 20) is now enforced by the server, not only hidden by the client; the "Buy currency"
  window is **on by default** (the pilot picks a package and gets the currency, nothing real is charged); the docs no longer list the iron for
  pilot XP and the saved dye paint as missing (both were done).
- **Left open on purpose:** the quest set pieces (`SP_5XHMT_*`), the thief ambush, the special mechanics (Horus key and altar, Bast altars,
  Venom conveyors, nurse rails, heat vents), the open-world hunt missions in the mission list and the limits of the procedural dungeon editor each
  need a map or an AI to be designed first. They stay in `CHECKLIST.md`. Moving an account from inside the game, damage between players in the
  Nexus and a Nexus on another machine were dropped from the project.

## Editors and launcher

- **New pages and tabs:** Enemy AI unit info strip, the *Look*, *Combat* and *Markers, variables and words* parts of the state form, the
  crowd resistance box, the Unit types fields, the map editor *Hints* tab, and in the Server tab *Open world* (Enemies: home leash and
  spawn rules; Difficulty; Hints and events), *Maps and dungeons* (Difficulty, Joining), *Quests* and *Social*.
- **Settings > Units:** a *Role* column and filter, a *Crowd resistance* column, a panel with ready-made choices, a formula box and a chart of
  the share of each hit for 1 to 40 pilots; the roles filter and the shared help explain how the ladder is picked.
- **Choices with words:** the settings that hold one word (chat commands, dungeon difficulty, boss minion loot, store price mode, open-world
  layout, edge mode, island timer action, zombie flock) show a readable text for each choice in a drop-down; the file keeps the same word.
- **The AI graph** shows the new world conditions in words instead of ids.
- **Language:** about 930 new texts in Portuguese (`Launcher\lang\pt-BR.json`) and 52 setting descriptions, and later in the version about 180 more texts
  and 22 descriptions for the death rule, the squads, the Sales tab and the Crafting page.
- **The checks speak Portuguese too:** the messages the shared code writes (the problem list of the Enemy AI tab, the checks of formations, units
  and the like) go through the launcher's translation (`Shared\Text\Msg.cs`, which `Lang.Load` points at `L.T`), with 464 more texts in
  `pt-BR.json`. The files and the server keep English; a problem keeps its English text for the code that locates it (`AiProblem.Text`) and
  shows the translated one (`AiProblem.Display`).
- **Empty choices say what empty means:** a drop-down or an editable box with nothing chosen shows a muted hint in the box and in the empty
  row of its list ("(none)", "(on a timer)", "(the unit type's AI)", "(type or pick)"); `FieldSpec.Placeholder` and `EmptyText` set it, and
  the editable kind uses the system's own cue banner.
- **Sections open into view:** a section or a fold opened near the bottom of a page scrolls the page so its title and as much of its body as
  fits are in view (it used to grow below the edge).
- **The Enemy AI tab opens faster** (about 2.6 s for the first open instead of 3.1 s on the test PC): the unit pickers keep the AI files, the
  formation files and `enemies.json` they read until one of them changes (they listed the AI folders about a hundred times while an AI opened),
  and a drop-down no longer repaints for each item while its list is filled. The startup self-test (`--startup-selftest`) lists the parts of
  the tab's first open.
- **Captions on the settings:** a number box that holds the game's own value (-1 or 0 on the Social, Quests and Open world pages) shows
  "= the game's value: N" beside it (`SettingInfo` `ValueNote`).
- **Polish checked in the real window** (dark and light, English and Portuguese): units on the Open world *Enemies* rows (spawn pacing, home
  leash), the *Hints* editor layout, long setting titles shortened so they fit in Portuguese, the *Joining* grid header, the crowd
  resistance box of *Whole AI* showing every step, and the *heard* term of the map script editor.
- **Fix:** the map editor's view aids (grid size, heavy line step) no longer try to translate the numbers of their drop-downs; the Portuguese
  launcher listed them as missing texts (`ViewAidsPanel`).
- **Narrow forms stack:** a form can put its labels above its boxes and wrap the note beside a box under it (`JsonForm`, `stacked`), which
  the *More settings* of the Enemy types list use in the left column; a form may also list a text one line per row (`LineList`, the wreck's
  sequence). The Save row of the Enemy types list stays in view while the form scrolls.
- **A Crafting page** (Server > Crafting, `crafting.json`): the Workshop's 398 recipes in a table with their costs (the game's, read only) and what
  each one makes; a tick turns a recipe on or off and *Change what it makes...* sets its output (an item, an ingredient or a currency). Saving
  keeps the comments of the file and moves a removed rule's comments to the next recipe.
- **The Store page, reorganized:** a new *Sales* tab (the three modes, the percent, a seven-day preview of the random draw, the grid of planned
  sales, a dates window with quick choices) and a product picker made of cards with category pills, a search box and keyboard control, used by
  the Sales tab and by the shelves' include and exclude lists. *Prices and products* has one compact bar to set a discount, a stock or a limit
  (or to reset it, sell all or stop selling all) for the products shown. The card pictures are drawn by the launcher from the game's data (the
  game's item icons are prefab art the plugin does not export), and the product names of plane classes, variants and emotes are built from the
  game's texts. New themed control: `DateTimeBox` (the native date picker stayed white in the dark theme).
- **Settings that hide when they are moot** (`SettingsPage.HideWhen`): Progression shows the wear and upgrade options only while `permadeath`
  is off, and Social shows the squad settings that the mode and the grouping use. The two new dungeon switches and the schedule columns are in
  Server > Maps and dungeons; the columns are as wide as their heading in the language of the launcher.
- **Undo and Redo in the Enemy AI tab** (Ctrl+Z, Ctrl+Y, the Edit menu): each open file has its own history, a burst of changes is one step,
  and a file that goes back to what the disk holds is clean again. It follows a behavior file changed from a state, and an AI made from the
  edits of a generic one starts with the generic file as its first undo step. *Revert* still throws every change away.
- **One Discord status under RecompLauncher:** `recomplauncher.json` declares `handles_discord_presence`, so RecompLauncher (from the
  version that reads the field) shows no Discord status of its own while the game runs. The launcher's Rich Presence is the only one.
- **What RecompLauncher says about the project:** `recomplauncher.json` also declares that Play opens the launcher (`start.opens`) and
  what the PC needs: Windows 10 or 11, Steam and the game in the library (`system.minimum`, `system.notes`).
- **Map field:** the `ambush` block of `maps\dungeon_thief.json` had a Portuguese key, `grupo`; it is `group` now. The server does not read
  the block yet, so nothing changes in play.
- **Plugin 1.44.0:** draws the look of an AI state (size, opacity, tint; `QuieterPlugin\EntityLook.cs`). The server's plugin gate for the
  experimental planes stays at 1.43.0, so a 1.43.x client still joins.
- **Fix:** Settings > Units no longer swaps the place and role lists when the page opens on *AI files* and you switch to *Units*.
- **Fix:** in the simulator's *Ways out*, a negated condition reads "has no player" (it said "not has a player"), and the other negated ones
  are written "not (...)", as on the arrows of the AI graph.
- **Fix:** the same box no longer shows internal ids ("summonerDead 0") for the conditions that had no words of their own: it uses
  the ones of the editor's list of ways out.
- **Fix:** its ✓ now works for every condition, by the rule the AI itself uses (it was missing for damage taken, hit since the state
  started, healed, turned, visited, variables, players near and others). A negated distance or health is now right with no player in sight
  and exactly on the value, and a count of summons of one kind counts only that kind. "Chance" is never ticked.
- **Fix:** the simulator now remembers that a unit healed itself, so ways out that wait on "healed in the last" happen there too.
- **Fix:** in the same box a random way out names every destination with its chance, a time no longer shows as 0 s before the first tick,
  and the note at the bottom no longer says the list has every condition when some ways out do not fit in it.
- **Fix:** counts of summons show the unit and role they are limited to, in that box, in the editor's list of ways out and on the graph.
- **Fix:** a paused simulator now redraws after *-25%*, *Heal*, *Summons*, restart, a click, a drag, the wheel and the player settings
  (the picture stayed as it was while the line under it changed).

## Help of the editors

The help of the Map editor, Room editor, Enemy AI, Formation and Settings > Units was checked against the code and remade.

- **A tutorial per editor** ("Tutorial: your first dungeon / room / enemy AI / formation", "give a unit its place and AI"), first in the topic
  list: the steps, animated diagrams drawn by the launcher, a picture of the editor as it is now with its parts numbered, **Show me**
  buttons that frame the real button or panel, and **Load the example**, which builds a finished example in the editor (nothing is saved;
  the Units one only selects a unit). *Beside the editor* narrows the help to a column so it can be followed while working.
- **First time:** each editor shows a line that offers its tutorial; closing it (or opening the tutorial) hides it for good.
- **Pictures and links:** the topics have diagrams (dungeon pieces, painting, gates, a map rule, AI states, movement, guns, flow,
  formation places and links, room chains and doors, the AI a unit runs, crowd resistance) and links between topics and editors.
- **Corrected texts:** the topics now say what the editors do today, among them the newer movement modes, orbit facing, reload and bursts,
  harmless guns, death options, healed and counting conditions, the Hints tab, the role filter of Units, how a new formation or AI asks who
  made it, and the Members, Leader and Links pages of a formation.
- All of it is translated into Portuguese, with the old texts that nothing used removed from the language files.
- The pictures of the help are taken from the open editor, so no picture file ships and they follow the theme and language.
- **Code:** the help window moved to `Launcher\UI\Help\` (window, page, markup, figures, photos, the frame and the first-time line), and each
  editor says what its help can photograph, point at and do in its own `*.Help.cs` file.

## Help of the Client and Server tabs

Every **?** of the two PLAY tabs was checked against the code and rewritten, and both tabs got a help window like the editors'.

- **The ? of a setting** opens a note with chips (the default value, whether the file differs from it, when a change takes effect: now, at
  the next server restart or in the next world, and the Steambirds Quieter version players need), short lines with icons, an animated
  diagram where a picture says more than words, and links that take you to the page or setting it talks about.
- **F1 on either tab** (also a **Help (F1)** button on each tab) opens the help of the page on screen. Each help starts with a tutorial
  ("Tutorial: play on a server", "Tutorial: host your first server"), then has a topic for each page of the Server tab or part of the Client
  tab, and ends with *Problems and answers*. The topics have pictures of the tab as it is now with its parts numbered, **Show me** buttons
  and *Beside the launcher*. Each tab shows a line that offers its tutorial the first time.
- **Diagrams** (21): how a server is found, several Nexus, chat reach, the death rule, loot drops, enemy health, elements, gun mounts and
  walls, squads, trade tokens, stall radius and the open world (radii, layouts, edge, island mission and events).
- **Stale comments fixed** in `progression.json` and in the default the server writes: the client does have *Retire plane*, and the
  pre-release planes need Steambirds Quieter 1.43.0 or newer to join.
- **Fix:** clicking the **?** of an open note again closes it (it used to close and open the note again at once).
- **Fix:** F1 works right after a click on a tab of the header, on every tab, the editors included (the focus stayed on the header, so
  no tab heard the key; `UI\MainForm.Help.cs` passes it on).
- All of it is translated into Portuguese.
- **Code:** the popup is `Launcher\UI\Help\HelpPopup.cs`, the chips `UI\SettingBadges.cs`, the topics `UI\ClientHelp.cs` and
  `UI\ServerHelp*.cs`, and each tab says what its help can photograph and point at in `ClientTab.Help.cs` and `ServerTab.Help.cs`.

## Public IP and router port test

- **Public IP on Server > Network and multiplayer:** when the router ports are open, the public IP (with the login port when it is not 6443)
  heads the *Addresses to share*, with its **Copy** button. The launcher asks the router for it over UPnP: no website is asked, and nothing in
  the router is changed.
- **The "How other players join" card was redesigned and folds:** a click on its title (or Space, Enter, the arrow keys) folds it, and the
  choice is kept. Folded, it still shows who can reach the server (*Open to the internet*, *Local network and VPN*, *Only this PC*, *The
  firewall may block players*) and the best address with its **Copy** button. Open, each address is a tile (the one to send first is framed),
  and the players of other PCs, the Windows Firewall and the router ports are a checklist with a mark each (✓, !, ✕, ?) and the action beside
  it. **Copy** says *Copied ✓* for a moment.
- **The page scrolls as one:** the card is above the settings and scrolls with them, so a small window can no longer push them out of
  sight. It steps aside while **Filter settings** is used.
- **Router ports row:** with a server of this PC running, every port (login TCP, each Nexus, tutorial, dungeon, open world, Combat Sim and, as
  optional, the server search) is tried through the public IP and marked open (✓), closed (✗), not confirmed (?) or answered by something else
  (!), with the advice in the **?**. It runs by itself when the server or the ports change, and **Test again** repeats it. When no port answers
  at all it says *not confirmed*, since a router without NAT loopback looks the same as closed ports, and offers **Copy the public IP**. It also
  tells CGNAT (or a second router) and a router without UPnP.
- **Server:** every UDP server and the server search answer the port test, and `GET /revive/info` carries an `instance` id of the run, so a
  server of another PC behind the same router is not taken for this one. A server from before this version has to be restarted to be tested.
- **Code:** `Shared\Network\PortProbe.cs`, `Launcher\Core\PortTest.cs`, `Launcher\Core\UpnpGateway.cs`, `Launcher\UI\NetworkPage.Join.cs` and
  `NetworkPage.Internet.cs`; the folding card, the checklist row, the address tile and the port tag are `UI\Controls\FoldCard.cs`,
  `CheckRow.cs`, `AddressTile.cs` and `MarkChip.cs`.

## Launcher languages

- **Spanish, French and Simplified Chinese:** `Launcher\lang\es.json`, `fr.json` and `zh-CN.json`, the other languages of the game,
  with all 8,904 texts and the game's own words where it has them. Translated with AI, not reviewed by a native speaker yet.
- **Chinese in the help:** a help paragraph now also breaks its lines between Chinese characters, not only at spaces
  (`UI\Help\HelpLineBreak.cs`); before, a Chinese paragraph would run past the side of the page.
- **Portuguese:** 16 texts that still showed in English are translated, and one formation help text lost an extra line break.
- **Maintenance:** the three new files are filled at the end of each version; `tools\check_translations.py` lists what is missing
  and checks placeholders, help marks and links.

## Quieter plugin: only what the client alone can do (1.46.0)

Everything the plugin did was checked for a way to do it on the server.

- **Moved to the server:**
  - **Damage boost, shield, resistance and damage auras of the skills.** The server sent their clouds without a velocity, so they flew off the
    map and no client applied them. With it, the unmodified game applies them by itself, other pilots see the clouds, and
    `Server\Game.DamageBoost.cs` is gone. The hits of an ally who did not report its boost are still multiplied by the server.
  - **Squads' lowering of the stronger pilots:** `Server\Social\Squads.Nerf.cs` divides the pilot's damage with the game's own curve and says so
    in the chat. `GET /revive/info` no longer has `squadNerf`.
  - **Map test God mode:** the test server does it. The speed multiplier stays in the plugin.
- **Removed:** the chat filter switch (the game has its own in Options > Interface > Chat Profanity Filter), the F6 sale stall key (`/stall`
  stays), the radar without a distance or count limit (the game's own limits are back: 2000 units, about 20 players) and the filter that hid
  the warnings of `Player.log`.
- **Nothing goes to the original developer:** the game sends every error, bug report and abuse report to the developer's error service. The
  plugin now stops that request (`QuieterPlugin\NoCrashUploads.cs`). Errors stay in `Player.log`, abuse reports still reach the host, and a
  bug report written in the game reaches nobody.
- **The export mode is a plugin of its own** (`ExportPlugin\`, `SteambirdsExport.dll`): `SteambirdsGameFiles.exe` puts it in the game only
  while it takes the game's files, and removes it afterwards. The players' plugin went from about 6,900 lines to about 3,900.
- **Stays, because only the client can do it:** login without Steam, the GIF recorder, abuse reports to the host, shots in the Nexus, the island
  mission, the location music, the death window, yellow boost numbers, every poison number, the bash damage report, the look of enemies, engine
  plumes and sparks, The Dig's panel, the Spanish and French sign text, the storage shortcuts, dropping cargo, Big Bird and Angler.
- **Fix:** **Play test** no longer breaks on entering the map (the server sent the new plane before the welcome).

## Code

- **New server files:** `Server\Social\Squads.Grouping.cs`, `Squads.Power.cs`, `SquadRules.cs`, `SquadPower.cs` and `SquadPowerCurve.cs`;
  `Server\Items\InventoryHandler.Crash.cs` (the death rule); `Server\Stores\StoreSales.cs` and `Shared\Stores\SaleDraw.cs` (the daily draw, shared
  with the launcher's preview); `Server\Quests\NexusQuestPointer.cs`; `Shared\Network\ProgressionFileKeys.cs` (the new progression keys for an
  older file). In the launcher, `UI\Store\` and `UI\Crafting\` hold the new pages and `EnemyAi\AiHistory.cs` the undo history.
- **The biggest source files were split by topic** into `partial` files (`AiRuntime`, `AiModels`, `AiLibrary`, `AiSim`, `AiSimUnit`, `AiFields`,
  `AiHelp`, `AiSimView`, `MapEditorTab`, `SettingLabels`, `Enemies`, `Enemies.Ai`, `Enemies.Brains`, `Maps`, `WorldServer.Sites`,
  `WorldSettings`, `PilotProgression` and `JsonForm`, whose commits went to `JsonForm.Commits.cs`); the code only moved. The two rule panels and the two rule classes share their number helpers.
  The docs name the new files (`docs/enemy-ai.md`, "Pieces").
- **Lighter enemy ticks:** the unit update, spawn and kill batches are sized before they are written (Lidgren used to grow each message a few
  bytes at a time: a 15 KB batch cost 2.3 ms and 22 MB). A busy open world of about 750 units allocates 0.45 MB per tick instead of 9 MB and
  ticks about 25% faster (8.4 to 6.1 ms in a synthetic run). Each unit's AI makes no new objects per tick for its family questions, and the
  status paint bits are worked out once per unit type. The bytes on the wire are the same.
- **Cheaper rules per unit:** the home leash and the freeze distance are read once a second for each room instead of once for each unit and
  tick, and a formation with no links skips its rule pass.
- **A second pass over the tick:** the formation update and its link rules (`Shared\EnemyAi\FormationRules.cs`, split out of
  `FormationMotion.cs`) reuse their lists instead of making new ones each tick; a summoner keeps the set of the units it summoned
  (`Enemy.Summoned`), so counting them, the ring slots and sending them away no longer walk every enemy of the room; the gun count of a
  unit and the questions its AI asks about its family make no closures; and the push between neighbors reads each unit once. The same
  synthetic open world of about 750 units: 0.16 MB allocated per tick instead of 0.42 MB, about 4.7 ms a tick instead of 5.7 ms. The
  link rules give the same orders as before (a randomized comparison with the old code, and every shipped formation file).
