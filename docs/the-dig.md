# The Dig (`dungeon_rescue_by_ulisesvolador`)

Last reviewed: 20/12/2026.

The map is `Server\maps\dungeon_rescue_by_ulisesvolador.json` (`dungeon_rescue.json` until 0.17.0). The mechanic is
`Server\Dungeons\DungeonServer.Drill.cs`. Status: **the drill, the turret and bomb damage, the repair and the failed run are built and compiled, not played yet**. The Dig is not procedural: the Procedural
switch is not offered for `DungeonRescue` (`Shared\Procedural\ProceduralRules.cs`), and a host file that still has the flag plays this map.

## What the dungeon is

A tier 10 escort mission ("Defend the Drill"). A giant tunneling drill starts at the entrance and goes to the end in a perfectly straight line,
drilling through the stone walls nobody could pass otherwise. The pilots protect it. The pace is the drill's: it does not speed up, so a run takes
about the same time every time.

The layout of the map is a reconstruction, first made from the reference videos (03/12/2026). The original dungeon file is empty in every client
build that was checked, so the shape comes from the runs, not from a server dump. The videos are the Bakery Box review
(`youtu.be/0C8hNSoqu6o`, with a transcript) and three gameplay runs with no commentary (`youtu.be/i1sG-Dy0rKE`, `youtu.be/h24dC5g7ZEA`,
`youtu.be/0bEoAr7VEMs`). The positions come from the minimap of the two 720p runs that have one (`h24dC5g7ZEA`, `0bEoAr7VEMs`): the circle was
cropped out of each frame and the frames were laid along the direction the player moved. `i1sG-Dy0rKE` has no minimap, only static, and was not used.
The minimap is a straight diagonal (the world's +v), the same width the whole way.

What those runs show, and what the first layout (03/12) was built from:

- One straight corridor of the same width the whole way; the drill never turns.
- The fights, the repair drones, the stone walls and the doors stay in order along the line, with the Legendary Supplies at the end, after the Buried Guardian.
- Mines on the line, turrets by the walls, and the grunt packs in the narrow stretches.

**The map since 0.17.1** is a reconstruction by Ulisesvolador that uses that first one as its base:

- The drill's route is the straight line `u = 1.5`, from v -334.5 to 306, in a passage with much more room on both sides of the drill.
- 18 rooms in order: the entrance (with a storage carrier), a tunnel, a first cave in two halves, the other caves with their turrets, mines and grunts, six checkpoints with Repair Drones and supplies between them, the Deep Leviathans (`cave_4_miniboss_goliath`), the Stone Worm (`cave_5_stone_snake`), the Buried Guardian and the treasure room.
- 31 wall blocks (`escort_wallgate` with `breakApart`) close the passage. A pilot comes back at the entrance or at `checkpoint_1`.

From the review (the same points the frames agree with):

- The drill moves by itself at a constant speed; it stops at each wall until the wall falls. A run takes about 10 to 12 minutes, always about the same.
- The drill has its own health bar. Repair ships on the sides heal it. Pilots can also break the walls by hand, slowly.
- Mines come first (they sit in front of the drill and hit hard), then turrets and towers (long range), then the swarm of enemies.
- Boxes of Abandoned Supplies stand before some walls; the Legendary Supplies come only at the end, after the Buried Guardian, and only if the drill lived.
- Bosses along the way (Deep Leviathan, Stone Worm) and the Buried Guardian at the end, which explodes when it dies.
- A "Drill Operator" talks in the chat ("Get the defense turrets!", "Repairing damage"), and the drill has a green healing aura.
- The dungeon modifiers shown at the entrance (one good, one bad) are a separate feature: not part of this plan.

## What the game data has

- `escortmission` (the drill): 1000 health, speed 1, turn 45, art `FriendlyDrillShipPrefab`; `escortmissionDEATH` is its death effect.
- The original server's controllers, invisible units placed along the track: `escortbombspawner`, `escortturretspawner`, `escortturretstrongspawner`,
  `escortspotter1spawner`, `escortspotter2spawner`, `escortfleetspawner` (and `2`), `escortgrunt3spawner`, `escortgoliathmasterleft/right`,
  `escortevilorbmaster`, `escorttrainmaster`, `escortbossstopper`, `escortfastforward`, `escortlasergate`, `escort_milestone1..3` with their spawners.
  What each did is not in the data; the plan rebuilds the behavior they stand for.
- `escort_01..03_*` (goal, startbutton, missile, reward) are the open-world escort missions, not The Dig.
- Quest `dungeon_rescue_01` (drill milestones), the drill and drone barks (`escortmission_0..4`, `escorthealdrone_0/1`).

## Phases

1. **The drill (done in code, 02/12; the route replaced 03/12).** A unit with `"behavior": "drill"` flies along its `route` at its top speed (the speed of the unit in the game's
   config: 1 unit per second). The route is a straight line, about 640 world units in the shipped map, so about eleven minutes of travel. The dungeon server holds it:
   - until a pilot is within `drillDistanceBeforeItStarts` and `drillSecondsBeforeItStarts` seconds have passed;
   - in front of a closed gate on the route (4 units before it). A gate with `breakApart` (the stone walls) stops the drill only while a rock is still on the route. The drill chews an area: every rock of that wall inside the head's reach (`drillHeadReach`, 6 units from the nose) takes the same damage, so the one in front is reached first and breaks first, and the others follow. A rock more than `drillSameWallDistance` (3.2) further along the route is the next wall and is left alone. One broken rock does not drop the others. A gate without `breakApart` still falls when any box breaks. A rock inside the reach lasts `drillSecondsToBreakOneRock` divided by 8. The next wall is a row further on, so it is not in the area.
     The pilots' shots add to it. A locked gate (the old vault door) is waited for;
   - while the boss or miniboss of a room that wakes with `"drill"` is alive (the milestones);
   - at the end of the route.
   Rooms with `"wakes": "drill"` wake when the drill is inside their area (the map with no drill wakes them when the player comes in, as before).
   The numbers are in the map's `values` (the server's own are `drillSecondsToBreakOneRock` 30, `drillDistanceBeforeItStarts` 24, `drillSecondsBeforeItStarts` 5, `drillHeadReach` 6, `drillSameWallDistance` 3.2; the shipped map sets 17 and 5 for the first and the fourth); the speed is the unit's.
   Since 0.15.0 the keys are spelled out in plain words. A map saved with the older names (`drillDigSeconds`, `drillStartRadius`, `drillStartDelay`, `drillHealPerSecond`, `drillHealRadius`, `drillHealCallRadius`, `drillHealCost`, `drillMissileSpeed`, `drillMissileGap`, `drillPopSpeed`, `drillMineRadius`, `drillMineFraction`, `drillTurretBallSpeed`, `drillSecondsBetweenTurretBalls`) still works: the server reads the new name first and the old one when the new one is missing. The fly-in speed is not one of them: `drillFlyInSpeed` and `drillFlySpeed` are no longer read, units fly in at `flyInSpeed`.
2. **Threat to the drill (04/12; map settings and AI files since 0.17.0).** Ancient turrets, their missiles and magnet bombs have `attacks: "escortmission"`
   in the map's `types`: the drill takes the players' place for them. The client's AI bullets are not authoritative against a green-team unit, so the
   server applies `targetDamage` / `targetDamageShare`. Every turret position has `also` {`escortturretpillar`, `rot` 180, `atStart`}: the stone tower
   (art `EnemyAncientTurretPillarPrefab`) is in the world from the start and its square top is upright on the screen. Its rock looks darker than in the
   videos: the colors are in the model and the server cannot change them. A turret does not use its gun (a muzzle marker that deals 0): its AI
   (`dungeon_rescue_escortturret` / `...strong`) summons `escortturretmissile` every 7 seconds while the drill is in reach (16 / 18). The missile's AI
   flies at 4 units a second through walls and blows up on the drill for 20. A pilot can shoot it down on the way; the drill then takes nothing. The
   missile's own gun deals no damage: fired all the time (`drawsHarmlessGuns`), it is the fire that trails behind it.
3. **Defeat and victory (done in code, 04/12; the wait is 18 seconds in 0.17.3).** The drill dies: the death unit appears, the chat says the mission is lost, and after 18 seconds everyone
   goes back to the Nexus. The run is not marked complete, so the Legendary Supplies do not finish it once the drill is dead. While the drill lives,
   the end is still the Legendary Supplies and the exit carrier.
4. **Repair (done in code, 04/12; shots instead of an area heal in 0.17.3).** The drill and each Repair Drone wear `detectionZoneFriendly_1`, the smaller green circle (about 4
   world units; `_2` is about 7 and `_3` about 11). A drone stays where it was placed until a pilot enters that circle (`drillGreenCircleOnTheDrone`, 4). Then it
   flies to a point just inside its gun's reach (the gun reaches 8, so it stops about 6.5 out, and never closer than `drillGreenCircleOnTheDrill`) and shoots the drill with its own aimed gun
   (`main`: green `leisurelyBullet`, 20 shots a second, range 8). The client's bullets do not heal an ally, so each shot the server fires is the heal. While the shots are hitting,
   that is `drillHealthRestoredEachSecond` (25; the shipped map sets 50). The host's bullet limit slows the gun, and the health per second stays the same for as long as the shots connect.
   The mount named `healgun` sits 500 units off the drone and is not fired. While they heal, the drill and the drones show the game's health cross (`Enemy_Health`), again every 4 seconds. Each point restored costs
   the drone `drillDroneHealthSpentPerHealPoint` of its own health (the shipped map sets 0.3), so a drone only heals as much as it has (100 in the game data) and then it is destroyed. When the drill is at full health,
   the drone stops shooting, flies straight to the start of the drill's route and vanishes (no explosion, no loot). It does not come back if the drill is hurt again. The pilot has to
   fly up to the drone; it does not come on its own. The numbers are map `values`, edited in the map editor's Script tab, Variables (only a map that has a drill carries them; selecting one says what it does and what the server uses without it).
   The original server AI is lost. The gun, the green bullet and the leave-when-full are what the unit and the hosted game did.
5. **Enemies and mines (14/12).** A room with `"wakes": "drill"` stays empty until the drill is inside its area: then its enemies appear where the map
   puts them and wake, however far ahead the pilots are flying (the stone towers of its turrets stand from the start). A room with `"wakes": "onEnter"`
   is set up as the pilots come near, like any dungeon's. Nothing flies in unless a type says so (`arrive`: the side it comes from, `docs/map-format.md`). Since the drill passes most rooms by, what is left alive piles up, and the walls and towers are units too: an
   instance takes every unit its map places (every dungeon does, `docs/dungeon-server.md`).
   **Strafing runs (0.17.1).** A unit type that flies in (`arrive`) and runs `escortgrunt_strafe_ai` (grunts, V+) or `escortspotter_escort_ai` (War and Super Relics, V-) flies a straight line down the passage or beside the drill, turns away out of its room and leaves (`Server\ai\brains\dungeons\rescue\`). The shipped map's grunts and War and Super Relics run them.
   **When each unit appears (0.17.3).** A room with `"wakes": "drill"` starts its clock when the drill enters the room's area (the area's `minV`, since the route runs straight up +v). The drill moves at 1 unit a second, and one unit of v is one unit of world along that line, so the seconds until the drill reaches a point are that point's `v` minus the area's `minV`. The placed `delay` is that many seconds minus a lead: grunts 14 (they are in front of the drill and fly down toward it), spotters 2 (they appear a little ahead of the drill, off to the side), mines and turrets 20. A result below zero is left off, so the unit appears when the room wakes, which is as early as that room can be. The time the drill spends chewing a wall is not added: the clock is the distance. Units that were standing outside the Entrance (that room wakes when a pilot comes in, so its clock is not the drill) belong to the drill room whose area holds them.
   A grunt or a spotter whose appearance would be within 24 units of a living pilot is moved up the tunnel (+v), the point and the fly-in together, until that appearance is 36 units ahead of the pilot. Mines stay on the map point (sliding one forward put it inside the next checkpoint). Turrets stay on their towers. Bosses stay where the map puts them.
   **The Deep Leviathan and the Stone Worm (0.17.2).** The Deep Leviathan flies like the spotters: the unit type flies in from V-, and its AI (`dungeon_rescue_escortgoliath`) is the spotters' own states (`course` at the drill's speed, then out of the room and gone), with the Leviathan missiles it sends under half health kept. The Stone Worm is a formation (`escorttrain1_stone_worm`: the head and six chained segments) whose head runs `dungeon_rescue_escorttrain1`. Only the last segment can be hurt: the head and the other segments wear the shield paint and take no damage. When that segment dies, the next one toward the head loses its shield 1 second later, and so on until the head is open (0.17.3). Both launch the turrets' own missile (`escortturretmissile`) at the drill every 7 seconds, from the unit itself: the missile's type is the one that "attacks" the drill, so the summoner needs nothing. A miniboss that leaves is not killed: the room counts it as gone, so the drill waits for the rest of the room.
   A mine wears nothing while it waits. Its AI (`dungeon_rescue_escortbomb`): with the drill within 5 it shows the game's double red ring
   (`weakspot_stateful`); within 3.5 it leaves its place and flies at the drill (speed 3), and within 1.5 it blows up for `targetDamageShare` of the
   drill's health (0.05, five percent: the game data has no damage for this bomb). A pilot within 1.4 sets it off too (`contact.pilotRadius`). The
   distances and speeds are edited in the Enemy AI tab, the damage on the map editor's unit type page. No rule of the code is tied to a unit's name:
   a map of The Dig from 0.16.0 (the fields `drillThreat`, `stand`, `missile`) starts with a chat warning and its turrets and mines do nothing.
   **The Buried Guardian (14/12).** It starts in the middle of the last room and, when the drill gets there, backs down the tunnel turned toward it, a
   laser to each side closing the passage, and stops just before the reward room. The path is a map route (`routes.guardian`) that the unit type names
   (`route`), flown once (`routeStops`) by the built-in route flight its AI asks for, at the drill's speed
   (`Server\ai\brains\dungeons\rescue\dungeon_rescue_escortevilorb.json`, `topSpeed` 1). The drill does not stop for this fight: the type's
   `drillFollowDistance` (10) makes it follow, waiting only when it gets that close behind, and the boss moves only while the drill is about that close.
   Its heading is the way it goes (315, down the tunnel), which shows its head toward the drill. Its guns are not slowed by the host's bullet limit
   (`maxBulletsPerSecond: -1` on its position). The boss's route ends before the walls of the reward room (v 288).
   **Shields and the stop (0.17.3).** The old config (`VersoesAntigas\config-history\extracted\ai\escortevilorb.txt`, `toggle_safety`) shields it for 15 seconds at 90, 80, 70, 60 and 50 percent, once each, and the guns sleep while the shield is up. Reaching the end of the route (`routeDone`) ends the shield and the retreat. There it holds: every 7 seconds it launches the turrets' missile (`escortturretmissile`, at most two) and every 10 seconds one magnet bomb 8 units behind it, toward the drill (at most two). The drill is already stopped about 10 behind. The missiles and the bombs are what the gameplay video shows at that stop; the old script's own end pattern pulsed the charge gun and the faster ring.
6. **Bosses, boxes and loot.** The Abandoned Supplies before the walls, the loot tables, the Drill Operator barks, the quest `dungeon_rescue_01` and the mission text.
   **The supply chests (24/12/2026).** The three chest types (`escortdungeontreasure`, the Abandoned Supplies; `2`, the Ancient Supplies; `3`, the Legendary Supplies) run the game's own script, `orig_190510_escortdungeontreasure`, `...2` and `...3` (`docs/original-boss-ai.md`): each stays shielded until a pilot is within 5 units of it and is open for good after that. A shot at a shielded chest does nothing (the server looks at an AI's shield before it starts a chest opening, `Enemies.Damage.cs`); the first shot at an open one opens it 1.5 s later, as before (`opensAfterHitSeconds`), and the exit still waits for the death of the Legendary Supplies. Before 0.20.0 the three types ran `generic_idle`, so a shot from any distance opened them; naming `generic_idle` on the types brings that back. Not played yet. *(reviewed 24/12/2026)*
   **The mission panel (0.17.3).** Entering the dungeon shows `dungeon_rescue_01`. The older client called it "Defend the Drill" and gave it five goals: encounter `escort_milestone1` (Fight the Deep Leviathans), `escort_milestone2` (Fight the Stone Worm), `escort_milestone3` (Defeat the Buried Guardian), `escortmission_poop` ×20 (Help the drill reach its destination) and kill `escortdungeontreasure3` (Get the Legendary Supplies). Build 201219 kept the id and cut the quest to that last kill, and the English title became "The Dig"; the Spanish, French and Chinese texts of that build still name the five goals. The client draws the panel from its own quest, so Steambirds Quieter 1.41.0 puts the five goals and those texts back (`DigMissionQuest.cs`). The server sends the quest on entering, ticks a fight when every unit of that type has appeared and none is left, ticks the arrival when the drill reaches the end of the route, and ticks the supplies when they are taken. The panel leaves when the drill is destroyed, and when every goal is done. The quest is not saved on the account.
7. **Launcher and docs.** Host settings in `dungeons.json` (speed, health, dig time, repair), the map editor check, the checklist.

Out of this plan: the dungeon modifiers. The Dig is a fixed map. The drill's route is one straight line, so the dungeon cannot be procedural.

## Calibration to do in the game

- Total time of a run (the review says 10 to 12 minutes): the route is about 640 world units at the unit's speed (about eleven minutes of travel), plus the walls and the boss fights. The absolute length is not in the minimap (a clip shows only the part the player flew through).
- The drill does not turn. Every waypoint of its route is on `u = 1.5`.
- Whether the walls open at the same time the drill reaches them (30 seconds of digging against the time it takes the pilots).
