# Steambirds Alliance Revive 0.20.0

**Status: not released.** English notes for GitHub: `release-notes-0.20.0.md`.

Base: 0.19.0 (21/12/2026). Client **201219.1413**. Steambirds Quieter **1.45.0**.

This version brings in what the game has and the project did not use yet: the data of every unit, the status effects, the vocabulary of the
original AI scripts, the events of the client's maps and the rules of the game's own config. It comes from an audit of the decompiled
client against the server, the launcher and the editors. Everything is a direct game rule (no setting) or a setting of the open world
(`world.json`) or of the dungeons (`dungeons.json`); what is rebuilt without original data says so and starts off. Nothing here was
played in the game yet: each part was checked with headless harnesses, round trips and the launcher window.

## Thanks

- **Thank you, Zacharias Xenakis ([@Xarishark](https://github.com/Xarishark)).** Pull request [#15](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/15) keeps RecompLauncher from showing a second Discord status next to the game's own.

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

## Enemy AI: Jinn, the four phases

- **Jinn (`raijin_ai`, by Melchi88) is rebuilt as four phases**, replacing the gun-group AI of 0.13.0. He waits, shielded, until a pilot comes
  within 20 units or shoots him. Each phase (limits at 75%, 50% and 25% health) opens shielded and ends when its Flame Disc is destroyed:
  the shield drops and he creeps slowly toward the nearest pilot, locked on them until the next limit. One big hit never skips a phase.
- **Phase 1 (100% to 75%) is written**, with two new AIs, `raijinring_ai` (the Flame Disc) and `raijinringminion_ai` (the five small Flame
  Discs that circle it), which follow Jinn's state:
  - 5 s after the fight starts he calls six Holy Serpents, which come out of his middle. He turns to the pilot and keeps facing them all through phase 1 (but for the full turn below), at an even 48 degrees a second, slow
    enough for a pilot who boosts to get behind him. A shielded Flame Disc sits right behind him (2.4 units) and keeps that place as he
    turns, ringed by five small discs that circle it a lap every 1.2 s. Shielded, he loops: vortex 2 s, vortex2 alone 2 s, then vortex
    again while the small discs swing out wide (6 units, a lap every 4.8 s, spread evenly 72 degrees apart) firing tracers for 4 s, then
    they ease back in over 3.6 s, turning faster as their circle gets smaller, and lose their shield for 6 s while he fires vortex2 for 3 s.
  - When the last small disc dies the Flame Disc vanishes. After 4 s Jinn turns a full circle in 3 s, and halfway round a new disc and small
    discs appear behind him; he locks on the nearest pilot, starts firing his bfg (not before) and calls three Holy Serpents. The disc circles him
    at 6 units, a lap every 6 s, with its small discs firing tracers; they swing out on the second lap, which is cut short (4 s) and
    tighter (4.5 units). The third lap goes straight on from there: the disc eases out to 5.2 units in 2 s, a lap every 8 s, unshielded,
    with the game's weak spot rings (`weakspot_stateful`) on it for 1 s, then off for 3 s, over and over until it is destroyed.
    He fires bfg during the first two laps and bfg2 from the third on, until the waves of the burn window, where the bfg is back.
  - When it is destroyed his shield drops with one ring of shieldgone shots, the serpents and small discs vanish, and he fires vortex for
    2 s, then wave and wave2 in bursts of 1 s with 0.5 s pauses until 75%, with bfg2 during the vortex and bfg during the waves. They keep their own rhythm there: a
    state's `reload` reloads every gun of the state, so his bfg fired twice in a row at the start of the burn window and at each burst of
    waves; the ring of shieldgone shots now has a short state of its own and the states after it do not reload. That ring never came
    out before: shieldgone deals no damage in the game data, and the server only fires such a mount when the state lists it in
    `harmlessGuns`. It does now, and every phase's shield drop fires it once (phases 2 to 4 too).
  - The Flame Disc fires its own gun (main) all the time it is there.
  - From the disc's third lap the five small discs circle it in a "C", 7 units out and a lap every 4.8 s, with room inside for a few pilots to shoot the disc (the new *Spread over* option below).
- **Jinn's Holy Serpents have their own AI** (`raijinminion_ai`, by Melchi88), in every phase: born in Jinn's middle facing
  straight out, shielded for about 2 s, they fly out for 1 s (5.5 units), then in runs of 3 s at 5.5 units a second and make every turn on the spot before they fly on. They only shoot
  ahead: splash1 straight ahead all the time, flash1 (aimed) only while turning to and running at a pilot they saw. When a run ends, a
  serpent more than 15 units from Jinn turns to face him and runs back; one with a pilot in the cone in front (20 units, 60 degrees
  wide) turns to that pilot and runs at them; otherwise it turns 90 to 180 degrees to a random side and runs on. The cone is looked at
  when a run ends, not all along it. A reconstruction, checked in the simulator, not played in the game.
- **Phase 2 (75% to 50%) is written**, in the same three files:
  - At 75% his serpents go, six new ones come out, and he turns a full circle in 3 s where he is, shielded and not firing. He then faces the
    nearest pilot and a shielded Flame Disc appears in front of him with five small discs circling it tight, firing tracers all the time.
  - Before each launch the disc aims for 1 s on Jinn's nose, and the game's red rectangle (`dangerRect_3`, 9 units long) turns with it as he
    turns to the pilot. It is launched the way it points at the end.
  - The disc shoots straight ahead at 12 units a second for 1.1 s (about 13 units) the way Jinn pointed. From there it circles him, clockwise,
    wherever he creeps, and closes in on him (1.5 units a second, never nearer than 5.2 units), at the speed of
    its unshielded lap in phase 1: 45 degrees a second at 5.2 units, about 4.1 units a second.
  - Its small discs, still shielded, fly out from it in straight lines in 0.5 s, 72 degrees apart, to 7 units. Then its shield drops, with
    the weak spot rings on it for 1 s, then off for 3 s, as in phase 1, and they circle it out there for 8 s, a lap every 4.8 s.
  - Then the disc is shielded again and a striped red circle (6 units) marks it for 2 s. Meanwhile the small discs spiral back to it in 3 s, faster and faster (75 to 270
    degrees a second). They stay shielded and circle it tight until the disc is launched again.
  - 2.5 s after the circle is gone the disc, still shielded, glides back to Jinn in 1.5 s, moves in front of him
    and is launched again once he faces the nearest pilot, until it is destroyed.
  - All that time Jinn, shielded, creeps after the nearest pilot firing his bfg, or bfg2 while the disc has no shield. Whenever the disc is destroyed the small discs vanish, his
    serpents are replaced by six new ones, shieldgone fires once, the shield drops and he locks on the nearest pilot: bfg all along, with wave and
    wave2 for 1 s and 0.5 s pauses, until 50%.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- **Phase 3 (50% to 25%) is written.** Everything in it but the burn window is shielded, and phases 1 and 2 play as before:
  - Jinn glides back to where he appeared in 3 s, however far he is, turning a full circle on the way. There his serpents are replaced by six
    new ones and he fires his three main guns (main, main2 and main3) together for 4 s.
  - Then three **Jinn Infernos** (`raijinthunderball`, new AI `raijinthunderball_ai`) come out of him at once, each its own way. They cannot be
    destroyed, fire both their guns all the time and fly after the nearest pilot at 4 units a second, turning only 30 degrees a second, so they
    overshoot one who dodges. They burn out after 9 s. A shielded Flame Disc
    appears right behind him with its five small discs, and he creeps after the nearest pilot firing his bfg.
  - 1 s later the small discs are thrown out, in half a second, to a pentagon 10.24 units round the place where Jinn is at that moment, a size at
    which the burst_2 shots of each small disc end where those of the next one end. It stays there while
    he and his disc go on. They face outward, lose their shield and fire burst, burst_2 and burst2 (rings of shots built round the way
    they point) until all five are destroyed or 45 s have passed since the Infernos came out; then they and their disc vanish.
  - He glides back to where he appeared in 3 s and repeats the second half of phase 1 with the same numbers: the full turn with a new disc, the
    lock, three more serpents and bfg, the disc's laps at 6 and 4.5 units, then unshielded at 5.2 with the small discs in a C and bfg2.
  - When the disc is destroyed everything he summoned vanishes (serpents and any Inferno left too), shieldgone fires once, the shield drops
    and the burn window of phase 1 runs until 25%: vortex with bfg2 for 2 s, then bfg with wave and wave2 for 1 s and 0.5 s pauses.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- **Phase 4 (25% to 0%) is written.** Everything in it but the burn window is shielded, and phases 1 to 3 play as before:
  - At 25% Jinn is shielded at once and turns to the nearest pilot where he is, firing his three main guns (main, main2 and main3) together for 4 s.
  - Then six **Jinn Infernos** come out of him at once, the same as in phase 3 (they burn out after 9 s). As they do he turns a full
    circle in 3 s firing vortex and vortex2, his serpents are replaced by six new ones, and a shielded Flame Disc appears right behind him
    (2.4 units) with its five small discs.
  - Then he creeps after the nearest pilot, locked on them, at 1.2 units a second, twice his usual creep, firing XXXgun, XXXgun2 and XXXgun3 (three streams fixed on
    his body: 60 degrees to each side of his nose, and straight back) and his bfg. As he starts, the small discs lose their shield; they keep circling their
    disc tight, without tracers. He does not stop until all five are destroyed, with no time limit; their disc then vanishes.
  - He repeats the second half of phase 1 where he is, with the same numbers: the full turn with a new disc, the lock, three more serpents and bfg, the
    disc's laps at 6 and 4.5 units, then unshielded at 5.2 with the small discs in a C and bfg2.
  - When the disc is destroyed everything he summoned vanishes (any Inferno left too), shieldgone fires once, the shield drops and the burn
    window of phase 1 runs until he is destroyed: vortex with bfg2 for 2 s, then bfg with wave and wave2 for 1 s and 0.5 s pauses. An Inferno also goes out if he dies.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- Jinn's files are still marked not finished, so a world with *Only spawn finished units* leaves him out. The whole fight is a reconstruction.
- Jinn never leaves the arena painted under him (20 units from where he appeared), and a change of phase sends only his Holy Serpents
  away: shots he summons as units will fly on.
- **New Enemy AI options, for any unit** (server, simulator and the Enemy AI tab, in every language of the launcher):
  - *Closes in by (units/s)* (`closeRate`) and *Turns up to (degrees/s)* (`revolveTo`), on an orbit with *Lock to the circle*: the circle shrinks
    or grows at a pace instead of in a set time, so states in a row go on as one, and the turn can speed up as the circle closes. Jinn's
    small Flame Discs spiral back into their disc this way, and the disc closes in on Jinn. Checked in the simulator and the real window,
    not played in the game.
  - *Arrives in (s)* (`arriveSeconds`), on a path: the whole way takes exactly that many seconds, however far it is, with the body spinning or
    facing the player meanwhile. One point 0 0 brings a boss back to where it was born (Jinn's phase 3). Checked in the simulator, not
    played in the game.
  - *Fixed on the map* (`absolute`, until now only for wander) on an orbit with *Lock to the circle*: the circle stays around where its center
    was when the state started, through every such state in a row. And *Around* has a new place, `summonerSummoner`, the unit that summoned
    its summoner. Jinn's small Flame Discs hold their pentagon with both. Checked in the simulator, not played in the game.
  - *A summon of its own is in state* (condition `summonInState`): a summoner can follow what its summons do, the other way round from
    *Summoner is in state*. Jinn changes his gun with his disc's shield. Checked in the simulator, not played in the game.
  - *Closer to its summoner than (units)* (condition `summonerWithin`): the other side of *Farther from its summoner than*.
  - *Only vanish* (`despawnSummonsUnit`): with *Its summons vanish*, only the summons of one unit go and the others stay. The editor's
    problem list warns when the AI never summons that unit.
  - *Stays near home (units)* (`homeLimit`, Whole AI > The unit): the unit never goes farther than this from where it was born, along x or y,
    whatever it does or whatever pushes it. Made for event bosses on their painted arena. Checked in the simulator, not played in the game.
  - *Spread over (degrees)* (`arc`, on an orbit with *Lock to the circle*): the units of one kind its summoner made share that many degrees of
    the circle, evenly from end to end, instead of the whole circle: five on 180 make a C, with the open side behind the center. They
    move there in *Closes in over*. On a circle that revolves the arc is centered where the units are, and their order is counted from one
    of them, not from a fixed heading: units that started the state a tick apart could take the same place, which bent Jinn's C.
    Checked in the simulator and the real window, not played in the game.
- **A locked orbit keeps up with a center that moves:** its units aim at where the center will be instead of trailing it by a quarter
  second of its flight, so they stay on their circle around a boss that flies. The Ambassador's cats and Jinn's small Flame Discs
  (which bunched up on one side of a moving disc) show it; around a center that stands still nothing changes. In the same way a place
  held on the summoner's body (no revolve) follows a summoner that turns instead of trailing it, so Jinn's Flame Disc stays right behind
  him as he turns (the Ambassador's cats and Meowza's health nodes keep their places better too).
- **A unit is no longer pushed around by what it summoned.** The server keeps enemies from stacking by pushing where they fly to away from any
  neighbour within 4 units, and a boss's own summons counted: Jinn's Flame Disc right behind him kept him flying the way he already pointed
  and its small discs swung his nose left and right, so he did not creep at the pilot (phases 2 to 4). Now he goes straight at them. It holds for
  every unit with summons (`Server\Enemies.Near.cs`); the summons still keep their distance from it, and other enemies push it as before. Found in the
  game; the fix was checked in the simulator with the server's push added, not played yet.

- **The simulator wakes new units as the server does:** a new unit does nothing for its first 0.3 seconds (or until its launch pod lands, when
  it comes in one, and it cannot be hurt before that). The simulator started its AI at once, so a chain of units that call one another could
  look right there and break in the game, as the first versions of Rei's lightning bolt did. The two now read the same numbers
  (`Shared\EnemyAi\AiBirth.cs`); nothing changes on the server.

## Enemy AI: Rei, the four loops

- **Rei (`thunderboss_ai`, by Melchi88) is rebuilt as one loop that runs four times** (100% to 75%, to 50%, to 25%, to his death), from a video of
  the fight. It replaces the gun-group AI of 0.13.0. He waits, shielded, until a pilot comes within 20 units or shoots him. He never leaves the
  spot he appeared on: he only turns to face the nearest pilot.
  - Shielded, he fires rings of stars while three Defence Orbs (`thunderbossorb`, 2 and 3) circle him. When all three are destroyed a striped
    red circle and rings of green stars show that the shield is about to go, he fires 108 lasers at once, and the shield drops.
  - While the orbs are out, three forks of lightning (`thunderboltmini`, new AI `thunderboltmini_ai`) branch out of him every 3.2 seconds, one
    ahead of him and the other two 120 degrees to each side: faint red for a second, then they strike.
  - **He can be hurt for 15 seconds or until his health reaches the limit of the loop, whichever comes first.** Three Rei Plasmas
    (`thunderbossthunderball`) fly out of him and hunt the nearest pilot, and three Suppressors (`thunderbosslightningwall`) drift away from him
    with their lightning walls. Then the shield is back and all he summoned is gone. When the time ran out above the limit, the same loop
    starts again.
  - Loops 1 and 3: two rings of six storm clouds (`thunderbosscloud`) hide him, the inner one turning clockwise and the outer one
    counter-clockwise, both fast (110 degrees a second) and so close together that
    their clouds overlap. They only form once a pilot is within 12 units.
  - Loop 2, the Defence Grid (`thunderbossgridleader`, `thunderbossgrid`): thirty small planes fly out to three rings, which turn
    slowly (the inner and outer ones clockwise, the middle one counter-clockwise), and a web of lightning lights up between them from the inside out, each part shown in red a second before (the inner sides, whose warning the game data aims at
    the pilot, by the dots of the inner ring). It goes out for 4 seconds and starts again. When the shield breaks the planes fly back to him.
  - Loop 4: twenty-four shielded planes (`thunderbossshieldblade`) circle him in runs of two to five on three circles, close and then
    wide. The circles turn slowly (10 degrees a second), each the other way from the one inside it, and the gaps between the runs never close,
    so there is always a way to fly and shoot through. While the planes are wide, the three Defence Orbs go out to 4.5 units and stay still;
    when the planes close in, the orbs come back and circle him as before. A lightning bolt
    (`thunderbolt`) strikes every 3 seconds from 11 seconds on: four pieces, each longer than the one before
    (its mounts zap5, zap10, zap15 and zap20), come out of him one right after the other, curving to one side, through the place where the
    nearest pilot will be when they show. The first three curve gently, 22 degrees at each joint, and the last one turns as far as it takes: with a
    near pilot the first three pass beside them and the last one comes back across them. The game's own rectangles for them (`dangerRectMid_1` to `_4`) flash twice, then they strike
    in the same order; then six plasmas come out, with one of
    his minions (`thunderminion`).
  - When he is destroyed he says his last words, with his portrait.
  - The numbers to tune are listed at the top of `thunderboss_ai.json`. The first version was played in the game; the changes made after that
    (he stays put, the forks, the two cloud rings, the turning rings, the four-piece bolt) are only checked in the simulator.
- Rei's files are marked not finished, so a world with *Only spawn finished units* leaves him out. The whole fight is a reconstruction. Golden Rei
  (`thunderboss3B`) keeps the AI he had.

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

## Open world: boss arenas and event bosses

- **Common enemies stay out of the boss fights.** An ordinary enemy that comes within 10 units of the arena of a living world boss or event
  boss stops chasing and shooting, turns around and flies straight away from it. Once clear it rests, and does not come back for a pilot
  who is still in the fight; a pilot outside who comes close, or a shot, wakes it. Bosses, their minions, the units a biome keeps (the
  Five Star, the train) and turrets are not affected, except Doctor Octo and the Jester: they have no arena of their own, so they and their minions keep out too. An event boss with no arena of its own has the zone around itself, wherever it flies.
- `world.json` `bossArenaFleeDistance` (default 10, 0 to 300, 0 = off) sets the line; it is in Server > Open world > World settings too
  and applies at once. An older `world.json` gets the key by itself. Not in the original game. Not played yet.
- **The ground of a killed event boss stays clear for 5 minutes.** Common enemies and bosses used to spawn there as soon as it died. Now
  nothing new spawns within the arena's safe zone (`bossArenaSafeZone`, 60 units) and common enemies still keep out of it until the time is
  up. An event boss with no arena of its own leaves the same zone around the place it died. World bosses at their own arenas and what the host
  places by hand are not held back. `/worldinfo` shows the seconds left.
- `world.json` `eventBossQuietSeconds` (default 300, 0 to 3600, 0 = off) sets the time; it is in Server > Open world > World settings too and
  applies at once. An older `world.json` gets the key by itself. Not in the original game.

## Boss deaths

- **Bosses that leave a wreck also play the game's `explosionPrelude`** (light beams and a glow that swell, shrink back and end
  in a last pulse, 4 seconds in all). It starts 3 seconds before the wreck is destroyed (3 s after the boss falls with the usual 6 s, and
  later or sooner for a wreck that lasts longer or shorter, `/wreck` with a time included), so the light shrinks back as the final
  explosion goes off and its last pulse plays under the blast: open world, dungeons, the drill of The Dig and `/wreck`. The final explosion
  and the 6 seconds are unchanged. `/wreck` without a time now lasts those 6 seconds too (it was 20), so it ends with the final explosion. No config of the game uses that effect, so its place is a reconstruction. Not played yet.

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

## Dungeon keys

- **A dungeon key summons a drop ship instead of moving you to the dungeon at once.** The carrier comes up right under your plane (beside you when another carrier, another player, the spawn point or a building's dock is in the way, so it takes nobody along by accident) with the game's own
  animation (15.5 seconds, nobody can enter yet), opens its doors and waits 60 seconds with the yellow countdown on it; at 0 it closes its
  doors and leaves. Fly into it to go to the dungeon. Every player of that Nexus sees it and can take it, also one who arrives while it waits.
- A key is not spent when a drop ship to the same dungeon is already coming up or waiting in that Nexus; the chat says so. Keys still only work in the Nexus.
- `dungeons.json` `keyCarrierSeconds` (default 60, 10 to 99) sets how long it waits. The place and the 60 seconds are a reconstruction; the
  animations and the countdown are the client's (`Server\Dungeons\KeyCarriers.cs`).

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

## Chat commands

- **`/enemy` and `/spawn` work in the open world.** The units appear in the ring around your plane and roam freely. They were
  held in a small square at the middle of the map, wherever you were. Dungeons are unchanged (the ring stays inside the room). Not played yet.
- **`/guntest`, `/wreck` and the waves (`/wave`, `/next`, `/boss`, `/encounter`)** had the same fault and the same fix. Not played yet.
- **`/maxstats`** puts every stat upgrade of the plane you are flying (maximum health, steam, damage, elemental damage and resistances...)
  at the cap the game gives its class, and refills its health and steam. Your other planes, the plane's level and its items stay as they are.
  It follows `chatCommands` of `network.json`, and the server console refuses it (`Server\Items\InventoryHandler.MaxStats.cs`). Not played yet.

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
  tier. Each half is a setting (damage, armor, the cap, the lowering, the extra tiers, the distance, a pilot flying alone). The lowering needs
  **plugin 1.45.0** (the game's client has it switched off). A new install has `full` with the `original` grouping; a `social.json` made before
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
- **Map field:** the `ambush` block of `maps\dungeon_thief.json` had a Portuguese key, `grupo`; it is `group` now. The server does not read
  the block yet, so nothing changes in play.
- **Plugin 1.44.0:** draws the look of an AI state (size, opacity, tint; `QuieterPlugin\EntityLook.cs`). The server's plugin gate for the
  experimental planes stays at 1.43.0, so a 1.43.x client still joins.
- **Plugin 1.45.0:** switches on the game's own lowering of the stronger pilots of a squad (`squad.shouldNerfByTier`, off in the client) when the
  server says so (`QuieterPlugin\SquadNerf.cs`, `GET /revive/info` `squadNerf`), so the host's *Lower the stronger pilots* setting works. The
  server's gate stays at 1.43.0: an older client only misses the lowering.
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
