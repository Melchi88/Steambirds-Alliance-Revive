using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;
using SteambirdsAi;

// Enemy AI: Think, the decision of one unit at each tick (target, behavior, flight and guns).
public static partial class Enemies
{
    // Plane flight: picks a destination point according to the behavior, turns at most MaxTurn degrees
    // per second and accelerates between the minimum and maximum speed. Rotation 0 = +Y, positive = clockwise.
    private static void Think(Instance inst, Enemy enemy, float dt, double now, Action<string, string> log)
    {
        if (now < enemy.ActiveAt)
        {
            // The AI has not started: a shield its first state asks for already holds.
            HoldSpawnShield(enemy, now);
            return;
        }

        // A /guntest unit stands still and faces the player (Enemies.GunTest.cs).
        if (enemy.GunTestLoop > 0f)
        {
            GunTestThink(inst, enemy);
            return;
        }

        // Still flying in to its point (before the "idle" test: a turret flies in too). No shooting until it gets there.
        if (enemy.Arriving)
        {
            FlyIn(enemy, dt);
            return;
        }

        // Walls, chests and wrecks: they do not move or turn. (A unit with an AI file decides by itself.)
        if (enemy.Behavior == "idle" && enemy.Ai == null)
        {
            enemy.Vel = 0f;
            return;
        }

        // The repair drone, once the drill is full: straight to the start of the route, through whatever is in the way,
        // and the update above takes it away when it arrives. It does not shoot on the way.
        if (enemy.Departing)
        {
            FlyDeparting(enemy, dt);
            return;
        }

        bool validTarget = inst.HasPlayer && inst.PlayerAlive;
        float dx = inst.PlayerX - enemy.X;
        float dy = inst.PlayerY - enemy.Y;
        float dist = MathF.Sqrt(dx * dx + dy * dy);

        // Waiting in place (pre-placed by the script): does not move, turn or aim.
        if (enemy.Asleep)
        {
            if (!(validTarget && enemy.WakeRadius > 0f && dist <= enemy.WakeRadius) || PilotIsInBossFight(inst, enemy))
            {
                enemy.Vel = 0f;
                // Not stepping the AI: drop a plume the state it fell asleep in had asked for.
                if (enemy.Ai != null) enemy.Ai.Out.Trail = "";
                return;
            }
            WakeGroupInternal(inst, enemy, now);
        }

        // Open world: an ordinary enemy that comes near a boss fight leaves it (Enemies.KeepOut.cs).
        if (FleeBossFight(inst, enemy, dt)) return;

        // Set again below while the state flies a course: nothing holds the unit then.
        bool onCourse = enemy.OnCourse;
        enemy.OnCourse = false;
        enemy.SlideCourse = null;

        // A unit with an AI file: the AI decides when it fights (aggroRadius does not apply), unless the state flies the unit
        // with a built-in flight: then the unit type's aggroRadius decides, as it does without an AI.
        bool builtinState = enemy.Ai != null && enemy.Ai.Out.UseBuiltin;
        if (enemy.Ai != null && !builtinState) enemy.Aggro = validTarget;
        else if (!validTarget) enemy.Aggro = false;
        else if (!enemy.Aggro && (enemy.Type.AggroRadius <= 0f || dist <= enemy.Type.AggroRadius)) enemy.Aggro = true;

        // Glued to a leader (a train car, a pod, a ring piece): UpdateFormations places it. The AI still runs so it can shoot.
        // A piece whose state flies on its own (AiMove.LeavePlace) goes on below, like a unit in no formation.
        AiOutput? stepped = null;
        if (enemy.Formation != null && enemy.PartIndex >= 0)
        {
            if (enemy.Ai != null)
                stepped = BrainStep(inst, enemy, now, dt, Math.Min(enemy.VelMin, enemy.VelMax), enemy.VelMax, validTarget, log);
            if (!LeftFormationPlace(enemy))
            {
                enemy.Vel = enemy.Formation.Leader.Vel;
                return;
            }
            // It flies by itself now: the course the formation gave a bolted piece would push the client's picture off.
            enemy.Course = null;
        }

        // Fixed cannon: does not move or turn; it fires straight where it points (see Fire). A mine does not move either.
        if ((enemy.Behavior == "fixed" || enemy.Behavior == "mine") && enemy.Ai == null)
        {
            enemy.Vel = 0f;
            return;
        }

        float velMax = enemy.VelMax;
        float velMin = Math.Min(enemy.VelMin, velMax);
        float turnRate = enemy.MaxTurn;
        string mode = FlightMode(enemy, enemy.Behavior, velMax);
        float preferred = Math.Max(2f, enemy.Type.PreferredDistance);

        float targetX = 0f;
        float targetY = 0f;
        float targetVel = 0f;
        bool brainHold = false;
        bool slide = false;
        if (enemy.Ai != null)
        {
            // The AI picks the destination itself ("brain"), or hands the flight to one of the built-in ones below.
            // A follower that left its place has already stepped its AI this tick (above).
            AiOutput brain = stepped ?? BrainStep(inst, enemy, now, dt, velMin, velMax, validTarget, log);
            // A state's own turn rate replaces the unit's (AiMove.TurnRate), its minimum speed too (AiMove.MinSpeed).
            if (brain.TurnRate > 0f) turnRate = brain.TurnRate;
            if (brain.TurnMult > 0f) turnRate *= brain.TurnMult;
            if (brain.TopSpeed > 0f)
            {
                velMax = brain.TopSpeed;
                velMin = Math.Min(velMin, velMax);
            }
            if (brain.MinSpeed > 0f) velMin = Math.Min(brain.MinSpeed, velMax);
            if (brain.UseBuiltin)
            {
                string flight = brain.Builtin.Length > 0 ? NormalizeBehavior(brain.Builtin) : enemy.Behavior;
                velMax *= brain.SpeedMult;
                velMin = Math.Min(velMin * brain.SpeedMult, velMax);
                if (flight is "fixed" or "mine" or "idle")
                {
                    // Walls, crates, wrecks and fixed cannons do not move or turn.
                    enemy.Vel = 0f;
                    return;
                }
                mode = FlightMode(enemy, flight, velMax);
            }
            else
            {
                mode = "brain";
                targetX = brain.TargetX;
                targetY = brain.TargetY;
                targetVel = brain.TargetVel;
                brainHold = brain.Hold;
                slide = brain.Slide;
                if (brain.MinTurn > 0f) turnRate = Math.Max(turnRate, brain.MinTurn);
                if (brain.Free)
                {
                    // The client is told the heading of the line, not only the way the body points.
                    enemy.OnCourse = true;
                    enemy.Course = brain.Course;
                }
            }
        }

        if (onCourse && !enemy.OnCourse) enemy.Course = null;

        // Thrown (the toss move): the AI says where it is. No steering, no separation, and it flies over walls.
        if (enemy.Ai != null && enemy.Ai.Out.Thrown)
        {
            enemy.Thrown = true;
            enemy.Course = enemy.Ai.Out.ThrowDir;
            AiMotion.Thrown(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, enemy.Ai.Out, SpinOf(enemy), dt);
            return;
        }
        // It landed: nothing of the flight speed is left.
        if (enemy.Thrown)
        {
            enemy.Thrown = false;
            enemy.Course = null;
            enemy.Vel = 0f;
        }

        switch (mode)
        {
            case "brain":
                break;

            case "turret":
                targetX = validTarget ? inst.PlayerX : enemy.X + MathF.Sin(enemy.Rot * Rad);
                targetY = validTarget ? inst.PlayerY : enemy.Y + MathF.Cos(enemy.Rot * Rad);
                targetVel = 0f;
                break;

            case "circle":
                OrbitPoint(inst, enemy, preferred, 75f, out targetX, out targetY);
                targetVel = Lerp(velMin, velMax, 0.75f);
                break;

            case "route":
                // Follows the path of the map, whether or not the player is close: forever (a boss circling a ring), or once
                // ("routeStops": a boss that backs down a tunnel). Where it stops, or waits for the drill, it stands turned
                // the way it was.
                targetVel = velMax;
                if (enemy.Type.RoutePoints is not { Count: > 1 } || AwaitsDrill(inst, enemy) ||
                    !RouteTarget(enemy, velMax, out targetX, out targetY))
                {
                    targetX = enemy.X + MathF.Sin(enemy.Rot * Rad) * 5f;
                    targetY = enemy.Y + MathF.Cos(enemy.Rot * Rad) * 5f;
                    targetVel = 0f;
                    brainHold = true;
                }
                break;

            case "drill":
                // The tunneling drill: the dungeon server sets where it goes and when it stops. No aggro, no dodging, no separation.
                targetX = enemy.HasDest ? enemy.DestX : enemy.X + MathF.Sin(enemy.Rot * Rad);
                targetY = enemy.HasDest ? enemy.DestY : enemy.Y + MathF.Cos(enemy.Rot * Rad);
                targetVel = enemy.DrillHold || !enemy.HasDest ? 0f : velMax;
                break;

            case "kamikaze":
                // Bomb: goes straight for the player (a little ahead of where the plane is going) at 60% of its top
                // speed, so it can be outrun and shot down; it explodes on contact (see Update).
                targetX = validTarget ? inst.PlayerX + inst.PlayerVX * 0.25f : enemy.X + MathF.Sin(enemy.Rot * Rad);
                targetY = validTarget ? inst.PlayerY + inst.PlayerVY * 0.25f : enemy.Y + MathF.Cos(enemy.Rot * Rad);
                targetVel = velMax * 0.6f;
                break;

            case "charge":
                if (enemy.Charging)
                {
                    // Dives at the player...
                    targetX = inst.PlayerX + inst.PlayerVX * 0.4f;
                    targetY = inst.PlayerY + inst.PlayerVY * 0.4f;
                    targetVel = velMax;
                    if (dist < Math.Max(3f, preferred * 0.35f))
                    {
                        enemy.Charging = false;
                        enemy.ManeuverChangeAt = now + 1.4;
                    }
                }
                else
                {
                    // ...passes straight through and turns around.
                    targetX = enemy.X + MathF.Sin(enemy.Rot * Rad) * 20f;
                    targetY = enemy.Y + MathF.Cos(enemy.Rot * Rad) * 20f;
                    targetVel = velMax;
                    if (now >= enemy.ManeuverChangeAt) enemy.Charging = true;
                }
                break;

            case "patrol":
                if (now >= enemy.NextPatrol || Distance(enemy.X, enemy.Y, enemy.PatrolX, enemy.PatrolY) < 3f)
                {
                    float a = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = 4f + (float)rng.NextDouble() * 8f;
                    enemy.PatrolX = enemy.HomeX + MathF.Sin(a) * r;
                    enemy.PatrolY = enemy.HomeY + MathF.Cos(a) * r;
                    enemy.NextPatrol = now + 4.0 + rng.NextDouble() * 3.0;
                }
                targetX = enemy.PatrolX;
                targetY = enemy.PatrolY;
                targetVel = Math.Max(velMin, velMax * 0.45f);
                break;

            case "escort":
                if (enemy.HasDest)
                {
                    // Goes to the destination and circles there (shows the way to the player). A unit that shoots another
                    // one (the repair drone) stops at the spot and faces that unit, so its gun can hit.
                    float until = Distance(enemy.X, enemy.Y, enemy.DestX, enemy.DestY);
                    bool atSpot = until <= (enemy.AttackTarget != null ? 1.2f : 3f);
                    if (!atSpot)
                    {
                        targetX = enemy.DestX;
                        targetY = enemy.DestY;
                        targetVel = velMax;
                    }
                    else if (enemy.AttackTarget is { Health: > 0f } aimed)
                    {
                        targetX = aimed.X;
                        targetY = aimed.Y;
                        targetVel = 0f;
                        brainHold = true;
                    }
                    else
                    {
                        float around = (float)(now * 90.0) * Rad;
                        targetX = enemy.DestX + MathF.Sin(around) * 3f;
                        targetY = enemy.DestY + MathF.Cos(around) * 3f;
                        targetVel = velMax;
                    }
                }
                else if (validTarget)
                {
                    // Follows the player closely.
                    OrbitPoint(inst, enemy, preferred, 40f, out targetX, out targetY);
                    targetVel = dist > preferred * 2f ? velMax : Lerp(velMin, velMax, 0.5f);
                }
                else
                {
                    targetX = enemy.X + MathF.Sin(enemy.Rot * Rad) * 5f;
                    targetY = enemy.Y + MathF.Cos(enemy.Rot * Rad) * 5f;
                    targetVel = velMin;
                }
                break;

            default: // chase: gets close and circles at the preferred distance
                OrbitPoint(inst, enemy, preferred, 30f, out targetX, out targetY);
                targetVel = dist > preferred * 1.6f ? velMax : Lerp(velMin, velMax, 0.55f);
                break;
        }

        // A route flown once ("routeStops") is a path the map drew: no room holds the unit back on it, and the units it goes
        // past do not push it aside.
        // A course move is one too: a straight line that no room, wall or neighbour bends (AiCatalog "course").
        bool onRails = (mode == "route" && enemy.Type.RouteStops) || (mode == "brain" && enemy.OnCourse);

        // Separation: enemies do not stack. A unit that slides (a locked guard, a dash) keeps the place its AI gives it, and one
        // that holds does not move anyway: the push would only swing its nose off where its state points it.
        // A unit that attacks another one goes straight for it: it does not keep its distance from the others on the way.
        // A state's avoidance (AiMove.Avoidance) scales the push: 0 = the unit flies through the others.
        float avoidance = enemy.Ai?.Out.Avoidance ?? 1f;
        if (!slide && !brainHold && mode != "drill" && !onRails && enemy.AttackTarget == null && avoidance > 0f)
            SeparateFromNeighbors(inst, enemy, ref targetX, ref targetY, avoidance);

        // A turret stands where it was placed. The room margin below is for units that fly: on a corridor only a few
        // units wide (The Dig's tunnel is 9) it clamps a turret on the wall into the middle of the room.
        bool standing = mode == "turret";

        // Area: outside it, goes back to the center; the destination is never outside.
        // With an area (script room) the room's rotated rectangle applies; without one, the arena square.
        ArenaConfig arena = config.Arena;
        float limit = Math.Max(5f, arena.Limit);
        if (standing || enemy.FreeRoam || onRails)
        {
            // No limit: an ally that passes through the rooms, a turret on its point, or a unit on its route.
        }
        else if (enemy.Area.HasValue)
        {
            Ground.Rect room = enemy.Area.Value;
            if (!Inside(room, enemy.X, enemy.Y, HardMargin))
                Ground.ToWorld(room.CenterA, room.CenterB, out targetX, out targetY);
            ConfineTo(room, false, ref targetX, ref targetY, DestMargin);
        }
        else
        {
            if (Math.Abs(enemy.X - arena.CenterX) > limit || Math.Abs(enemy.Y - arena.CenterY) > limit)
            {
                targetX = arena.CenterX;
                targetY = arena.CenterY;
            }
            targetX = Math.Clamp(targetX, arena.CenterX - limit, arena.CenterX + limit);
            targetY = Math.Clamp(targetY, arena.CenterY - limit, arena.CenterY + limit);
        }
        // The AI's own square around home (homeLimit: an event boss on its painted arena), whatever the flight above chose.
        float homeLimit = enemy.Ai?.Brain.HomeLimit ?? 0f;
        AiMath.HoldNearHome(ref targetX, ref targetY, enemy.HomeX, enemy.HomeY, homeLimit);

        float prevX = enemy.X;
        float prevY = enemy.Y;

        // Turn toward the destination, or slide straight there while the body spins (Shared\EnemyAi\AiMath.cs).
        if (slide && enemy.Ai != null)
        {
            AiMotion.Slide(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, out float slideDir, targetX, targetY,
                brainHold ? 0f : targetVel, velMax, turnRate, SpinOf(enemy), enemy.Ai.Out.FaceRot, dt, enemy.Ai.Out.Accel);
            enemy.SlideCourse = slideDir;
        }
        else
            AiMotion.Steer(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, targetX, targetY, targetVel,
                velMin, velMax, turnRate, mode == "turret" || brainHold, dt, enemy.Ai?.Out.Accel ?? 0f);

        AiMath.HoldNearHome(ref enemy.X, ref enemy.Y, enemy.HomeX, enemy.HomeY, homeLimit);
        if (enemy.FreeRoam) return;
        if (!standing && !onRails)
        {
            if (enemy.Area.HasValue)
            {
                // Never crosses the room's wall.
                ConfineTo(enemy.Area, false, ref enemy.X, ref enemy.Y, HardMargin);
            }
            else
            {
                float hard = limit + 4f;
                enemy.X = Math.Clamp(enemy.X, arena.CenterX - hard, arena.CenterX + hard);
                enemy.Y = Math.Clamp(enemy.Y, arena.CenterY - hard, arena.CenterY + hard);
            }
        }

        // The walls inside the room (pillars, narrowings, the sides of a corridor): the unit stops at them and slides along.
        if (mode != "drill" && !enemy.OnCourse) KeepOutOfWalls(inst, enemy, prevX, prevY);
    }
}
