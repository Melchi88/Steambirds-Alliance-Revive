# The Dig (`dungeon_rescue`)

Written on 02/12/2026 for 0.11.0. The map is `Server\maps\dungeon_rescue.json` (recreated on 15/11, see `docs/dungeons-190828.md`). The mechanic is
`Server\Dungeons\DungeonServer.Drill.cs`. Status: **phase 1 is built and compiled, not played yet**.

## What the dungeon is

A tier 10 escort mission ("Defend the Drill"). A giant tunneling drill starts at the entrance and has to reach the end of a long tunnel, drilling
through the stone walls nobody could pass otherwise. The pilots protect it.

From the reference videos (a written review of the release and a gameplay run, 11:51 long; the run has no captions, so only a few frames were read):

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

1. **The drill (done in code, 02/12).** A unit with `"behavior": "drill"` flies along its `route` at its top speed (the speed of the unit in the game's
   config: 1 unit per second; the route is about 300 units, so about 5 minutes of travel). The dungeon server holds it:
   - until a pilot is within `drillStartRadius` and `drillStartDelay` seconds have passed;
   - in front of a closed gate on the route (4 units before it). A damageable gate (the stone walls) is dug: the drill takes the health of one piece
     away over `drillDigSeconds`, and the pilots' shots add to it. A locked gate (the old vault door) is waited for;
   - while the boss or miniboss of a room that wakes with `"drill"` is alive (the milestones);
   - at the end of the route.
   Rooms with `"wakes": "drill"` come up when the drill is inside their area (the map with no drill wakes them when the player comes in, as before).
   The numbers are in the map's `values` (`drillDigSeconds` 30, `drillStartRadius` 24, `drillStartDelay` 5); the speed is the unit's.
2. **Threat to the drill.** Magnet Bombs, turrets and the spotters hurt the drill (the grunts keep hunting the pilots). Today enemies only pick
   players as targets and their shots are not simulated on the server, so this needs a way to make a shot or a blast take health from an ally unit.
3. **Defeat and victory.** The drill dies: the mission fails and the loot from there on is lost. The end: Legendary Supplies and the exit carrier.
4. **Repair.** The Repair Drones heal the drill. Open question: does the pilot lead the drone to the drill or does it heal by itself when close?
5. **Waves by progress.** Instead of enemies waiting in each tunnel, mines, turrets and grunts appear ahead of the drill as it advances, more of them with
   more players (the original had dynamic difficulty). Rooms of enemies are replaced by map script rules on the drill's position.
6. **Bosses, boxes and loot.** The Abandoned Supplies before the walls, the loot tables, the Drill Operator barks, the quest `dungeon_rescue_01` and the mission text.
7. **Launcher and docs.** Host settings in `dungeons.json` (speed, health, dig time, repair), the map editor check, the checklist.

Out of this plan: the dungeon modifiers. The Dig stays a fixed map (not procedural): the drill's route depends on the layout.

## Calibration to do in the game

- Total time of a run (target 10 to 12 minutes): the speed is the unit's, the stops are the 3 walls plus 3 boss fights.
- Whether the drill turns the corners of the route cleanly (turn rate 45 degrees per second, waypoints count at 2.5 units).
- Whether the walls open at the same time the drill reaches them (30 seconds of digging against the time it takes the pilots).
