# The Dig (`dungeon_rescue`)

Written on 02/12/2026 for 0.11.0, layout rebuilt on 03/12/2026. The map is `Server\maps\dungeon_rescue.json`. The mechanic is
`Server\Dungeons\DungeonServer.Drill.cs`. Status: **the drill, the turret and bomb damage, the repair and the failed run are built and compiled, not played yet**. The Dig is not procedural: the Procedural
switch is not offered for `DungeonRescue` (`Shared\Procedural\ProceduralRules.cs`), and a host file that still has the flag plays this map.

## What the dungeon is

A tier 10 escort mission ("Defend the Drill"). A giant tunneling drill starts at the entrance and goes to the end in a perfectly straight line,
drilling through the stone walls nobody could pass otherwise. The pilots protect it. The pace is the drill's: it does not speed up, so a run takes
about the same time every time.

The layout in `dungeon_rescue.json` is a reconstruction from the reference videos (03/12/2026). The original dungeon file is empty in every client
build that was checked, so the shape comes from the runs, not from a server dump. The videos are the Bakery Box review
(`youtu.be/0C8hNSoqu6o`, with a transcript) and three gameplay runs with no commentary (`youtu.be/i1sG-Dy0rKE`, `youtu.be/h24dC5g7ZEA`,
`youtu.be/0bEoAr7VEMs`). The positions come from the minimap of the two 720p runs that have one (`h24dC5g7ZEA`, `0bEoAr7VEMs`): the circle was
cropped out of each frame and the frames were laid along the direction the player moved. `i1sG-Dy0rKE` has no minimap, only static, and was not used.
The minimap is a straight diagonal (the world's +v), the same width the whole way.

What those runs show, and what the map now is:

- One straight corridor. The drill's route is the line `u = 0` from the entrance to the destination: every waypoint has the same `u`, so the drill never turns. The rock walls on both sides are parallel to that line.
- The floor is one shaft of constant width (8 floor cells, `si` -4..3). Two minimap-only clips from different runs, measured on 04/12/2026, keep that width for the whole clip; the side bays from the earlier stitch are gone. The rooms stay in order along the shaft: a repair stretch, the Deep Leviathans (two of them, one each side of the line, inside the shaft), the Stone Worm, two more repair stretches, and the Buried Guardian.
- Three stone walls (`stone wall 1`, `2`, `3`) seal the corridor, one in front of each fight. The old vault door after the guardian opens when it dies.
- The repair drones stand just off the line, inside the shaft, on the three repair stretches. Abandoned Supplies sit on the line in front of the later walls. The Legendary Supplies are only at the end, after the guardian.
- Mines on the line, turrets by the walls, and the grunt packs in the narrow stretches.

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
   config: 1 unit per second). The route is the straight line `u = 0`, about 56 world units, so about a minute of travel. The dungeon server holds it:
   - until a pilot is within `drillStartRadius` and `drillStartDelay` seconds have passed;
   - in front of a closed gate on the route (4 units before it). A damageable gate (the stone walls) is dug: every piece within 18 world
     units of the drill loses health at 8 times the old rate (one piece used to last `drillDigSeconds`; it now lasts that divided by 8), so the
     head breaks several blocks at once. The pilots' shots add to it. A locked gate (the old vault door) is waited for;
   - while the boss or miniboss of a room that wakes with `"drill"` is alive (the milestones);
   - at the end of the route.
   Rooms with `"wakes": "drill"` come up when the drill is inside their area (the map with no drill wakes them when the player comes in, as before).
   The numbers are in the map's `values` (`drillDigSeconds` 30, `drillStartRadius` 24, `drillStartDelay` 5); the speed is the unit's.
2. **Threat to the drill (done in code, 04/12).** Ancient turrets (`drillThreat: "shot"`) and magnet bombs (`"blast"`) take health from the drill.
   The client's AI bullets are not authoritative against a green-team unit, so the server applies the damage. Turrets stand and shoot the drill while
   it is inside `shotRange` (16 and 18); each shot is `drillDamage` points (5 and 8) at the gun's own rate. Magnet bombs fly at the drill and blow up
   on contact for 160. Those numbers are a reconstruction: the turret guns deal 0 in the game data (they are muzzle markers) and the bomb has no gun.
   Grunts and spotters still hunt the pilots.
3. **Defeat and victory (done in code, 04/12).** The drill dies: the death unit appears, the chat says the mission is lost, and after 8 seconds everyone
   goes back to the Nexus. The run is not marked complete, so the Legendary Supplies do not finish it once the drill is dead. While the drill lives,
   the end is still the Legendary Supplies and the exit carrier.
4. **Repair (done in code, 04/12).** A Repair Drone stays where it was placed until a pilot comes within `drillHealCallRadius` (8). Then it
   flies to the drill and heals it while it stays inside `drillHealRadius` (8), at `drillHealPerSecond` (25). Each point restored costs the drone
   `drillHealCost` of its own health (1), so a drone only heals as much as it has (100 in the game data) and then it is destroyed. The pilot has to
   fly up to the drone; it does not come on its own.
5. **Waves by progress.** Instead of enemies waiting in each tunnel, mines, turrets and grunts appear ahead of the drill as it advances, more of them with
   more players (the original had dynamic difficulty). Rooms of enemies are replaced by map script rules on the drill's position.
6. **Bosses, boxes and loot.** The Abandoned Supplies before the walls, the loot tables, the Drill Operator barks, the quest `dungeon_rescue_01` and the mission text.
7. **Launcher and docs.** Host settings in `dungeons.json` (speed, health, dig time, repair), the map editor check, the checklist.

Out of this plan: the dungeon modifiers. The Dig is a fixed map. The drill's route is one straight line, so the dungeon cannot be procedural.

## Calibration to do in the game

- Total time of a run (the review says 10 to 12 minutes): the route is about 56 world units at the unit's speed (about a minute of travel), plus 3 walls of 30 seconds and 3 boss fights. The absolute length is not in the minimap (a clip shows only the part the player flew through); if a run is much shorter than the review, the line can be stretched without reordering the rooms.
- The drill does not turn. Every waypoint is on `u = 0`, and the centerline of the floor is open from the entrance to the destination, including the rows the gates stand on.
- Whether the walls open at the same time the drill reaches them (30 seconds of digging against the time it takes the pilots).
