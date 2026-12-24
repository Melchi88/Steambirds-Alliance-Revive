using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;
using SteambirdsAi;

// Enemy AI: flight, aim and guns of each tick (called 20 times per second).
public static partial class Enemies
{
    // ================================================================== tick: IA

    private static void UpdateInstance(Instance inst, float dt, double now, Action<string, string> log)
    {
        ReadPlayer(inst, now);

        // The player's plane fell: the current wave disappears and comes back when they spawn again.
        if (inst.PlayerWasAlive && !inst.PlayerAlive)
        {
            log("ENEMY", inst.Role + " player's plane fell with " + inst.Enemies.Count + " enemy(ies) alive");
            EncounterConfig? encounter = inst.Encounter;
            if (encounter != null && encounter.RestartWaveOnDeath && !inst.Done && inst.CurrentWave >= 0 && inst.WaveScheduled < 0)
            {
                Remove(inst, inst.Enemies.Values.Where(i => i.FromWave).ToList(), ReasonVanished, ResultNone, now);
                inst.WaveScheduled = inst.CurrentWave;
                inst.WaveScheduledFor = now + 4.0;
                Warn(inst, "You fell! The wave " + (inst.CurrentWave + 1) + " restarts when you come back.");
            }
        }
        inst.PlayerWasAlive = inst.PlayerAlive;

        Steer(inst, now, log);

        if (inst.Enemies.Count == 0) return;

        // Shields that ended: the visual effect goes back to the normal one of the unit.
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.ShieldUntil <= 0 || now < enemy.ShieldUntil) continue;
            enemy.ShieldUntil = 0;
            if (enemy.EffectId != enemy.BaseEffect)
            {
                enemy.EffectId = enemy.BaseEffect;
                enemy.EffectChanged = true;
            }
        }

        // Chests that were hit: they open (explode) when time passes.
        List<Enemy>? open = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Type.OpensAfterHitSeconds > 0f && enemy.HitAt >= 0 && now >= enemy.HitAt + enemy.Type.OpensAfterHitSeconds)
                (open ??= new List<Enemy>()).Add(enemy);
        }
        if (open != null)
        {
            Remove(inst, open, ReasonDestroyedByDamage, ResultDamage, now);
            foreach (Enemy enemy in open)
            {
                log("ENEMY", inst.Role + " " + Describe(enemy) + " opened at (" + Num(enemy.X) + ", " + Num(enemy.Y) + ")");
                // Chest opened: its loot (the tutorial crate uses loot_tables\tutorial_walker_chest.json).
                foreach (NetConnection member in inst.Members.ToList())
                    LootDrops.EnemyKilled(inst.Server, member, inst.Role.Trim('[', ']'), enemy.Model.Name, enemy.Model.Tier,
                        false, enemy.X, enemy.Y, now, log);
            }
            if (inst.Enemies.Count == 0) return;
        }

        // A copy of the units alive at the start of this pass. Think summons into inst.Enemies (the Bee Queen
        // every 6 s, the Ambassador, a fence left at a corner) and a drill hit removes one. Enumerating the
        // dictionary live throws "Collection was modified" and drops the rest of the tick.
        List<Enemy>? exploded = null;
        List<Enemy>? expired = null;
        List<Enemy>? lastShotOut = null;
        List<Enemy>? leaving = null;
        BuildNear(inst);
        foreach (Enemy enemy in inst.Enemies.Values.ToList())
        {
            if (!inst.Enemies.ContainsKey(enemy.ShortId)) continue;

            // Dead, firing its death guns before it goes.
            if (enemy.DiesAt >= 0)
            {
                FocusNearest(inst, enemy);
                if (TickDeathGuns(inst, enemy, now)) (lastShotOut ??= new List<Enemy>()).Add(enemy);
                continue;
            }

            // Stunned (EMP): stands still and does not shoot.
            if (now < enemy.StunUntil)
            {
                enemy.Vel = 0f;
                continue;
            }

            if (enemy.Wreck)
            {
                enemy.Vel = 0f;
                FireWreck(inst, enemy, now);
                continue;
            }

            FocusNearest(inst, enemy);
            // A unit that attacks another one looks at it instead of the pilot, until the end of its turn.
            Enemy? target = enemy.AttackTarget = TargetOf(inst, enemy);
            Looking pilot = target != null ? LookAt(inst, target) : default;
            bool blows = false;
            float wasX = enemy.X, wasY = enemy.Y;
            Think(inst, enemy, dt, now, log);
            Rebucket(inst, enemy, wasX, wasY);
            // A state with "despawn", or a repair drone that reached the start of the route: it leaves before it shoots
            // or blows up on anybody. No explosion, no loot.
            bool vanished = enemy.Ai != null && enemy.Ai.Out.Despawn;
            if (!vanished && enemy.Departing && Distance(enemy.X, enemy.Y, enemy.DepartX, enemy.DepartY) <= DepartArrival)
                vanished = true;
            if (vanished || enemy.Departing)
            {
                if (target != null) LookBack(inst, pilot);
                if (vanished) (leaving ??= new List<Enemy>()).Add(enemy);
                continue;
            }
            // A unit that flees from a boss fight does not shoot or blow up.
            bool peaceful = enemy.Fleeing || enemy.Resting;
            if (!enemy.Arriving && !peaceful) Fire(inst, enemy, now, log);
            if (enemy.Type.DrawsHarmlessGuns && !peaceful) DrawHarmlessGuns(inst, enemy, now);

            // Bombs ("kamikaze") and mines ("mine"): a player inside the contact radius blows them up (no XP, no loot: the
            // bomb used itself). A mine does nothing until it is armed: that happens once no player is inside its radius.
            if ((enemy.Ai == null || enemy.Ai.Out.UseBuiltin) && (enemy.Behavior == "kamikaze" || enemy.Behavior == "mine") &&
                !enemy.Asleep && enemy.Aggro && AnyLivePlayer(inst) &&
                (enemy.Behavior == "kamikaze" || now >= enemy.ActiveAt))
            {
                float reach = Math.Max(0.5f, enemy.Type.ContactRadius);
                bool inside = AnyLivePlayerWithin(inst, enemy.X, enemy.Y, reach);
                if (enemy.Behavior == "mine" && !inside) enemy.Armed = true;
                if (inside && (enemy.Behavior == "kamikaze" || enemy.Armed)) blows = true;
            }
            // The same, for an AI file: a state with "contact.explodeRadius" or "selfDestruct" asks for it.
            else if (enemy.Ai != null && !enemy.Asleep && !peaceful && now >= enemy.ActiveAt && enemy.Ai.Out.Explode)
                blows = true;

            if (target != null)
            {
                LookBack(inst, pilot);
                if (blows) BlastTarget(inst, enemy, target, now, log);
                // "contact.pilotRadius": a pilot who flies into it sets it off too (its blast is on the target only).
                else if (!enemy.Asleep && now >= enemy.ActiveAt && enemy.Ai?.Out.PilotRadius > 0f &&
                    AnyLivePlayerWithin(inst, enemy.X, enemy.Y, enemy.Ai.Out.PilotRadius))
                    blows = true;
            }
            if (blows) (exploded ??= new List<Enemy>()).Add(enemy);

            // The AI's "durationSeconds" ran out: the unit blows up by itself, like a timed unit of a dungeon map.
            if (LifetimeOver(enemy, now) && exploded?.Contains(enemy) != true) (expired ??= new List<Enemy>()).Add(enemy);
        }
        if (exploded != null)
        {
            foreach (Enemy enemy in exploded)
            {
                inst.SelfDestructed.Add(enemy.ShortId);
                // "noDeathGuns": the blast only, no bullets (Kai's spear missile that hits an orb).
                if (enemy.Ai?.State is { SelfDestruct: true, NoDeathGuns: true }) enemy.NoDeathGuns = true;
            }
            // Units a blast takes with it (a state's "blastKills") go the same way, and at the same time.
            exploded.AddRange(BlastVictims(inst, exploded, now, log));
            Remove(inst, exploded, ReasonDestroyedByDamage, ResultDamage, now);
            foreach (Enemy enemy in exploded)
                log("ENEMY", inst.Role + " " + Describe(enemy) + " exploded at (" + Num(enemy.X) + ", " + Num(enemy.Y) + ")");
        }
        if (expired != null)
        {
            Remove(inst, expired, ReasonDestroyedByDamage, ResultDamage, now);
            foreach (Enemy enemy in expired)
                log("ENEMY", inst.Role + " " + Describe(enemy) + " lived its " + Num(enemy.Ai!.Brain.DurationSeconds) + " s and blew up");
        }

        // Harmless bullets that reached a player end there.
        UpdateTracers(inst, now);

        if (lastShotOut != null) Remove(inst, lastShotOut, ReasonDestroyedByDamage, ResultDamage, now);

        // Summons of a unit that entered a state that clears them (despawnSummons).
        KillDoomed(inst, now, log);

        if (leaving != null) Despawn(inst, leaving, now, log);

        // Summons whose summoner died, when its AI takes them along (killSummonsOnDeath).
        KillOrphanedSummons(inst, now, log);

        // What the AIs of the units that died since the last tick leave on the spot (deathSummons).
        SummonOnDeath(inst, now, log);

        // Units attached to a leader: shields and places them.
        UpdateFormations(inst, now);

        // Turrets and mines of the players.
        UpdateAllies(inst, now, log);

        // Shield paint and the other status flags, from the type and from a shield that is up right now.
        SyncStatusFlags(inst, now);

        // Units that became another unit show their new body when their time comes.
        ShowBecomeUnits(inst, now);

        // Open world: each player is told about the units near them (and only those) before the updates go out.
        UpdateInterest(inst, now);
        SendDueEffects(inst, now);
        RemoveExpired(inst, now);

        if (now - inst.LastSend >= SendInterval)
        {
            inst.LastSend = now;
            SendUpdates(inst, now);
        }
        inst.NearReady = false;
    }

    // Position and velocity of the planes of the players of the instance (the velocity is estimated from samples, for
    // the lead aim). Afterwards inst.Player* describes the first live player; with several players, every enemy looks at
    // the nearest one (FocusNearest).
    private static void ReadPlayer(Instance inst, double now)
    {
        PlayerTrack? main = null;
        PlayerTrack? firstWithPlane = null;
        foreach (NetConnection member in inst.Members.ToList())
        {
            long peer = member.RemoteUniqueIdentifier;
            if (!inst.Tracks.TryGetValue(peer, out PlayerTrack? t))
            {
                t = new PlayerTrack { Peer = peer };
                inst.Tracks[peer] = t;
            }

            if (!Game.GetPlane(peer, out float x, out float y, out bool alive, out int shortId))
            {
                t.Has = false;
                t.Alive = false;
                continue;
            }

            t.Has = true;
            t.Alive = alive;
            t.ShortId = shortId;

            if (!t.HasSample)
            {
                t.HasSample = true;
                t.SampleX = x;
                t.SampleY = y;
                t.SampleAt = now;
                t.VX = 0f;
                t.VY = 0f;
            }
            else if (now - t.SampleAt >= 0.1)
            {
                float interval = (float)(now - t.SampleAt);
                float vx = (x - t.SampleX) / interval;
                float vy = (y - t.SampleY) / interval;
                if (vx * vx + vy * vy > 60f * 60f)
                {
                    // A big jump (teleport or respawn): it is not velocity.
                    vx = 0f;
                    vy = 0f;
                }
                t.VX += (vx - t.VX) * 0.5f;
                t.VY += (vy - t.VY) * 0.5f;
                t.SampleX = x;
                t.SampleY = y;
                t.SampleAt = now;
            }

            t.X = x;
            t.Y = y;
            firstWithPlane ??= t;
            if (alive) main ??= t;
        }

        PlayerTrack? pick = main ?? firstWithPlane;
        if (pick == null)
        {
            inst.HasPlayer = false;
            inst.PlayerAlive = false;
            return;
        }
        Focus(inst, pick);
        inst.PlayerAlive = main != null;
    }

    private static void Focus(Instance inst, PlayerTrack t)
    {
        inst.HasPlayer = true;
        inst.PlayerAlive = t.Alive;
        inst.PlayerShortId = t.ShortId;
        inst.FocusPeer = t.Peer;
        inst.PlayerX = t.X;
        inst.PlayerY = t.Y;
        inst.PlayerVX = t.VX;
        inst.PlayerVY = t.VY;
    }

    // With several players: the enemy looks at the nearest live plane (the one it chases, aims at and can blow up on). A unit whose AI
    // state locks on a player (lockTarget) looks at that one while it lives, however close the others are.
    private static void FocusNearest(Instance inst, Enemy enemy)
    {
        if (inst.Members.Count < 2 || FocusLocked(inst, enemy)) return;
        PlayerTrack? best = null;
        float bestDistance = float.MaxValue;
        foreach (PlayerTrack t in inst.Tracks.Values)
        {
            if (!t.Has || !t.Alive) continue;
            float d = Distance(enemy.X, enemy.Y, t.X, t.Y);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = t;
            }
        }
        if (best != null) Focus(inst, best);
    }

    // Looks at the player the unit's AI is locked on. False when it is locked on nobody, or that plane fell or left.
    private static bool FocusLocked(Instance inst, Enemy enemy)
    {
        if (enemy.Ai?.LockedPlayer is not long peer) return false;
        if (!inst.Tracks.TryGetValue(peer, out PlayerTrack? t) || !t.Has || !t.Alive) return false;
        Focus(inst, t);
        return true;
    }

    // Every live plane of the room, for the states that lock on a player. Null with a single member: the player in focus is the only one.
    private static List<AiPlayerSense>? PlayersInSight(Instance inst)
    {
        if (inst.Members.Count < 2) return null;
        var players = new List<AiPlayerSense>(inst.Tracks.Count);
        foreach (PlayerTrack t in inst.Tracks.Values)
            if (t.Has && t.Alive) players.Add(new AiPlayerSense(t.Peer, t.X, t.Y, t.VX, t.VY));
        return players;
    }

    // The plane of this connection spawned again: the estimated velocity restarts from zero (lead aim).
    private static void ResetSample(Instance inst, NetConnection connection)
    {
        if (inst.Tracks.TryGetValue(connection.RemoteUniqueIdentifier, out PlayerTrack? t)) t.HasSample = false;
    }

    // A straight flight to DestX/DestY at ArriveSpeed that slows down to the unit's own speed over the last stretch
    // (Shared\Maps\ArriveDirections.cs: BrakeDistance, MinOwnSpeed, SecondsToPoint).
    private static void FlyIn(Enemy enemy, float dt)
    {
        float dx = enemy.DestX - enemy.X;
        float dy = enemy.DestY - enemy.Y;
        float left = MathF.Sqrt(dx * dx + dy * dy);
        float fast = enemy.ArriveSpeed;
        float own = Math.Min(fast, Math.Max(enemy.VelMax, SteambirdsShared.ArriveDirections.MinOwnSpeed));
        float speed = MathF.Sqrt(own * own + (fast * fast - own * own) * Math.Min(1f, left / SteambirdsShared.ArriveDirections.BrakeDistance));
        if (left <= speed * dt)
        {
            enemy.X = enemy.DestX;
            enemy.Y = enemy.DestY;
            enemy.Vel = Math.Min(own, enemy.VelMax);
            enemy.Arriving = false;
            enemy.HasDest = false;
            enemy.Aggro = true;
            return;
        }
        enemy.X += dx / left * speed * dt;
        enemy.Y += dy / left * speed * dt;
        enemy.Rot = HeadingTo(dx, dy);
        enemy.Vel = speed;
    }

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
            if (brain.TurnMult > 0f) turnRate *= brain.TurnMult;
            if (brain.TopSpeed > 0f)
            {
                velMax = brain.TopSpeed;
                velMin = Math.Min(velMin, velMax);
            }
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
        if (!slide && !brainHold && mode != "drill" && !onRails && enemy.AttackTarget == null)
            SeparateFromNeighbors(inst, enemy, ref targetX, ref targetY);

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

    // How close to its leaving point a departing unit has to be before it vanishes.
    private const float DepartArrival = 3f;

    // Straight to the leaving point at top speed. The body turns to face the way, and nothing (a wall, a room) bends the line.
    private static void FlyDeparting(Enemy enemy, float dt)
    {
        float top = Math.Max(enemy.VelMax, enemy.VelMin);
        if (top < 0.05f) top = 3.5f;
        float face = Heading(enemy.X, enemy.Y, enemy.DepartX, enemy.DepartY);
        AiMotion.Slide(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, out float moveDir,
            enemy.DepartX, enemy.DepartY, top, top, Math.Max(enemy.MaxTurn, 1f), 0f, face, dt);
        enemy.OnCourse = true;
        enemy.Course = moveDir;
    }

    // Units whose AI state has "despawn": they vanish (no explosion, no XP, no loot, no wreck), a leader with its formation.
    private static void Despawn(Instance inst, List<Enemy> leaving, double now, Action<string, string> log)
    {
        var gone = new List<Enemy>(leaving);
        foreach (Enemy enemy in leaving)
        {
            if (enemy.Formation == null || !ReferenceEquals(enemy.Formation.Leader, enemy)) continue;
            gone.AddRange(enemy.Formation.Parts.Where(part => inst.Enemies.ContainsKey(part.ShortId) && !gone.Contains(part)));
        }
        foreach (Enemy enemy in gone) inst.Despawned.Add(enemy.ShortId);
        Remove(inst, gone, ReasonVanished, ResultNone, now);
        foreach (Enemy enemy in gone) log("ENEMY", inst.Role + " " + Describe(enemy) + " left at (" + Num(enemy.X) + ", " + Num(enemy.Y) + ")");
    }

    // A piece of a formation flies on its own while the state of its AI says so (AiMove.LeavePlace): it leaves the place it was
    // glued to (ring, slot, chain, points or follow) until a state without it begins.
    private static bool LeftFormationPlace(Enemy enemy)
    {
        return enemy.Formation != null && enemy.Ai != null && enemy.Ai.Out.LeavePlace && enemy.FormationSlot is { Glued: true };
    }

    // Degrees per second the body of the unit turns by itself in the state it is in (0 = it does not). The turn multipliers
    // of the state and of the unit type scale it, like they scale how fast the unit may turn.
    private static float SpinOf(Enemy enemy)
    {
        AiOutput? o = enemy.Ai?.Out;
        if (o == null || o.SpinRate == 0f) return 0f;
        return AiMotion.ScaledSpin(o.SpinRate, o.TurnMult, enemy.Type.TurnMultiplier);
    }

    // Which flight code a behavior name runs: away from the player a unit patrols; a route needs its points; a unit that
    // cannot move stands like a turret.
    private static string FlightMode(Enemy enemy, string behavior, float velMax)
    {
        if (behavior == "route") return "route";    // without points it stands turned the way it is (Think)
        if (behavior == "drill") return "drill";
        if (velMax <= 0.05f) return "turret";
        return behavior == "escort" ? "escort" : (enemy.Aggro ? behavior : "patrol");
    }

    // Next point of the unit's route: starts at the nearest one (a route flown once: at the first) and goes on to the next
    // each time it gets close. False = a route flown once has reached its end.
    private static bool RouteTarget(Enemy enemy, float velMax, out float x, out float y)
    {
        List<(float X, float Y)> points = enemy.Type.RoutePoints!;
        bool once = enemy.Type.RouteStops;
        if (enemy.RouteIndex < 0 || enemy.RouteIndex >= points.Count)
        {
            float best = float.MaxValue;
            int pick = 0;
            for (int i = 0; !once && i < points.Count; i++)
            {
                float d = Distance(enemy.X, enemy.Y, points[i].X, points[i].Y);
                if (d < best)
                {
                    best = d;
                    pick = i;
                }
            }
            enemy.RouteIndex = pick;
        }
        for (int guard = 0; guard < points.Count && Distance(enemy.X, enemy.Y, points[enemy.RouteIndex].X, points[enemy.RouteIndex].Y) < RouteArrival; guard++)
        {
            if (once && enemy.RouteIndex == points.Count - 1) break;
            enemy.RouteIndex = (enemy.RouteIndex + 1) % points.Count;
        }
        x = points[enemy.RouteIndex].X;
        y = points[enemy.RouteIndex].Y;
        if (once && enemy.RouteIndex == points.Count - 1 && Distance(enemy.X, enemy.Y, x, y) <= Math.Max(0.3f, velMax * 0.1f))
            enemy.RouteDone = true;
        return !enemy.RouteDone;
    }

    // The Dig: a unit the drill follows stands while the drill is far behind it (a little more than the distance the drill
    // waits at, so the two move together).
    private static bool AwaitsDrill(Instance inst, Enemy enemy) =>
        enemy.Type.DrillFollowDistance > 0f && DrillOf(inst) is Enemy drill &&
        Distance(enemy.X, enemy.Y, drill.X, drill.Y) > enemy.Type.DrillFollowDistance + 2f;

    // Point on the circle of radius "radius" around the player, ahead by "deviation" degrees in the orbit direction.
    // Far from the player the point is almost on the line to them (the enemy approaches); close, it goes around.
    private static void OrbitPoint(Instance inst, Enemy enemy, float radius, float deviation, out float x, out float y)
    {
        float heading = Heading(inst.PlayerX, inst.PlayerY, enemy.X, enemy.Y);
        float a = (heading + enemy.OrbitDirection * deviation) * Rad;
        x = inst.PlayerX + MathF.Sin(a) * radius;
        y = inst.PlayerY + MathF.Cos(a) * radius;
    }

    // The tunneling drill of this instance, if it is still alive.
    private static Enemy? DrillOf(Instance inst)
    {
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Health > 0f && string.Equals(enemy.Behavior, "drill", StringComparison.OrdinalIgnoreCase)) return enemy;
        }
        return null;
    }

    // The guns with no damage of a type with "drawsHarmlessGuns", each at its own fire rate, straight out of its mount. Not
    // an attack: no target, no range and no AI state is needed (Fire leaves those guns alone).
    private static void DrawHarmlessGuns(Instance inst, Enemy enemy, double now)
    {
        if (enemy.Asleep || enemy.Arriving) return;
        foreach (GunState gun in enemy.Guns)
        {
            GameGun m = gun.Model;
            if (m.Damage > 0f || now < gun.NextShot) continue;
            SendShot(inst, enemy, m, m.Angle, now);
            gun.NextShot = now + 1.0 / Math.Max(0.5f, m.FireRate);
        }
    }

    // Guns: a charge (burst) fired at the fire rate (rof); after the charge, it waits for the reload (cooldown).
    // Same logic as the client's GunMountInfo.FireBullet/MaybeReload.
    private static void Fire(Instance inst, Enemy enemy, double now, Action<string, string>? log = null)
    {
        // Allies and idle objects do not shoot the pilots. A repair drone does shoot the unit it was sent to heal.
        if (enemy.Departing || enemy.Behavior == "idle") return;
        if (enemy.Team != EnemyTeam && enemy.ShotHealPerSecond <= 0f) return;
        if (now < enemy.ActiveAt + FirstShotDelay(enemy)) return;
        // An AI file decides, state by state, whether the unit shoots, with which guns, how fast, how far and how it aims.
        AiOutput? brain = enemy.Ai?.Out;
        // Guns that take turns (fire.oneAtATime, AiGunTurns). It takes two guns to take turns.
        bool oneAtATime = brain != null && brain.OneAtATime &&
            enemy.Guns.Count(g => g.Model.Damage > 0f && GunAllowed(enemy, g.Model.Index)) > 1;
        // The mounts' own clocks run whether or not the unit shoots now (the client ticks every mount every frame). Guns that take
        // turns follow no clock but their own.
        if (!oneAtATime) TickMounts(enemy, now);
        bool canAim = enemy.Aggro && inst.HasPlayer && inst.PlayerAlive;
        float fireRateMult = Positive(enemy.Type.FireRateMultiplier);

        float aimLead = enemy.Type.AimLead;
        float rangeOverride = 0f;
        // fire.always: shoots with or without a player and ignores the range. A unit that is asleep (waiting for the script or
        // for a player to come near) still does not shoot.
        bool always = false;
        if (brain != null)
        {
            if (!brain.FireEnabled) return;
            fireRateMult *= brain.RateMult;
            rangeOverride = brain.Range;
            if (brain.AimLead >= 0f) aimLead = brain.AimLead;
            always = brain.AlwaysFire && !enemy.Asleep;
        }
        fireRateMult *= DungeonFireScale(inst, enemy, fireRateMult, oneAtATime);
        // A /guntest unit fires whether or not the player is in range, also the mounts that deal no damage (warnings, markers,
        // charge-up rings), and restarts its mount soon after each burst (Enemies.GunTest.cs).
        bool gunTest = enemy.GunTestLoop > 0f;
        if (gunTest) always = true;

        if (oneAtATime && !enemy.GunTurns.Ready(now)) return;
        for (int step = 0; step < enemy.Guns.Count; step++)
        {
            // Every gun in order, or (one at a time) from the gun that holds the turn until one takes it.
            int at = oneAtATime ? enemy.GunTurns.Gun(step, enemy.Guns.Count) : step;
            GunState gun = enemy.Guns[at];
            GameGun m = gun.Model;
            // A harmless mount the state shoots as a tracer (fire.tracerGuns): only at a player in its range and arc.
            bool tracer = m.Damage <= 0f && !gunTest && brain != null && brain.IsTracer(m.Index);
            // A harmless mount the state fires as an ordinary shot (fire.harmlessGuns): a warning or a marker the game draws.
            bool plain = m.Damage <= 0f && !gunTest && !tracer && brain != null && brain.IsHarmless(m.Index);
            if (!tracer && !plain && !GunAllowed(enemy, m.Index)) continue;
            // Any other shot with no damage is only a picture, unless this state named the mount and the shots heal (the repair drone).
            if (m.Damage <= 0f && !gunTest && !tracer && !plain && !ListedHealGun(enemy, m.Index)) continue;
            if (tracer && !canAim) continue;
            // fire.sweep: this mount's start offset, counted from the beginning of the state.
            if (brain != null && brain.Sweep && m.Pattern != null && enemy.Ai!.StateTime(now) < m.Pattern.SyncOffset) continue;

            int burst = brain?.BurstOf(m.Index, m.Burst) ?? Math.Max(1, m.Burst);
            if (gun.Ammo <= 0 && now >= gun.ReloadUntil) gun.Ammo = burst;
            // Loaded with the gun's own burst (at birth, by a mount it follows, in another state): the state's number is the limit.
            else if (gun.Ammo > burst) gun.Ammo = burst;
            if (gun.Ammo <= 0) continue;    // cooling down (with turns: the next gun may have it)
            // Between two shots of its burst, or nobody to shoot at: with turns, the others wait for it.
            if ((!canAim && !always) || now < gun.NextShot)
            {
                if (!oneAtATime) continue;
                enemy.GunTurns.Hold(at);
                return;
            }

            float tx = inst.PlayerX;
            float ty = inst.PlayerY;
            float dist = Distance(enemy.X, enemy.Y, tx, ty);
            float range = rangeOverride > 0f ? rangeOverride : enemy.Type.ShotRange > 0f ? enemy.Type.ShotRange : GunRange(m);
            // A bullet that does not travel is laid along the steps whether or not the player is in range (AiGunAim.IsMarker).
            bool marker = SteambirdsAi.AiGunAim.IsMarker(m.Mode, m.Arc, m.Speed);
            if (!marker && (!always || tracer) && dist > range) continue;

            float gunRotation;
            if (IsFixedGun(enemy) || marker)
            {
                // Fixed cannon, or a stationary marker: the burst goes straight out of the gun's mouth.
                gunRotation = m.Angle;
            }
            else
            {
                if (canAim && aimLead > 0f && m.Speed > 0.5f)
                {
                    float t = dist / m.Speed * aimLead;
                    tx += inst.PlayerVX * t;
                    ty += inst.PlayerVY * t;
                }

                // Always fire with no player to aim at: the gun aims along its own mount. A player outside the gun's arc:
                // the shot leaves out of its mouth anyway.
                float relative = canAim ? AngleDifference(enemy.Rot, Heading(enemy.X, enemy.Y, tx, ty)) : m.Angle;
                if (!AimGun(gun, enemy.Type.FreeAim, relative, now, out gunRotation, burst))
                {
                    if (!always || tracer) continue;
                    gunRotation = m.Angle;
                }
            }

            bool follows = tracer && TrackTracer(inst, enemy, m, gunRotation, now);
            SendShot(inst, enemy, m, gunRotation, now, follows);
            if (!tracer && !plain && enemy.AttackTarget is Enemy victim && inst.Enemies.ContainsKey(victim.ShortId)) HurtTarget(inst, enemy, victim, now, log ?? ((_, _) => { }));
            float shotRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult;
            if (!tracer && !plain && ListedHealGun(enemy, m.Index) && enemy.AttackTarget is Enemy healed && inst.Enemies.ContainsKey(healed.ShortId) &&
                HealByShot(inst, enemy, healed, shotRate, now, log)) return;
            gun.Aim = gunRotation;
            gun.AimAt = now;
            gun.Ammo--;

            float fireRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult;
            double betweenShots = 1.0 / Math.Max(0.05f, fireRate);
            gun.NextShot = now + betweenShots;
            double reload = Math.Max(0f, m.Reload) / Math.Max(0.05f, fireRateMult);
            gun.ReloadUntil = now + Math.Max(reload, betweenShots);
            if (gunTest) gun.ReloadUntil = Math.Min(gun.ReloadUntil, now + Math.Max(enemy.GunTestLoop, betweenShots));
            if (!oneAtATime) continue;
            enemy.GunTurns.Hold(at);
            if (enemy.GunTurns.Fired(burst, gun.Ammo, fireRate, brain!.TurnSeconds, gun.NextShot)) gun.Ammo = 0;
            return;
        }
    }

    // Which mount follows which for this unit (null = none does, or "mountSync" is off in enemies.json). See SteambirdsAi.MountSyncPlan.
    private static SteambirdsAi.MountSyncPlan? SyncPlanOf(Enemy enemy)
    {
        if (!config.MountSync) return null;
        GameUnit model = enemy.Model;
        if (!model.SyncPlanBuilt)
        {
            model.SyncPlanBuilt = true;
            SteambirdsAi.MountSyncPlan plan = SteambirdsAi.MountSyncPlan.Build(
                model.Guns.Select(g => g.Name).ToList(), model.Guns.Select(g => g.Pattern).ToList());
            model.SyncPlan = plan.Any ? plan : null;
        }
        return model.SyncPlan;
    }

    // The mount clocks of the game (GunMountInfo.Sync / MaybeReload), for a unit whose mounts follow each other: when the unit wakes,
    // every mount starts empty and reloads its syncOffset later; whenever a mount reloads, the mounts that follow it are emptied and reload
    // their syncOffset later, so their bursts start in step with it. Units whose mounts follow nobody fire as before.
    private static void TickMounts(Enemy enemy, double now)
    {
        if (enemy.Asleep) return;
        // A /guntest mount fires on its own clock, without waiting for the mount it follows.
        if (enemy.GunTestLoop > 0f) return;
        SteambirdsAi.MountSyncPlan? plan = SyncPlanOf(enemy);
        if (plan == null || plan.Parent.Length != enemy.Guns.Count) return;

        if (!enemy.MountsSynced)
        {
            enemy.MountsSynced = true;
            for (int i = 0; i < enemy.Guns.Count; i++)
            {
                GunState g = enemy.Guns[i];
                g.Ammo = 0;
                g.NextShot = now;
                g.ReloadUntil = now + plan.Offset[i];
            }
        }
        for (int i = 0; i < enemy.Guns.Count; i++)
        {
            GunState g = enemy.Guns[i];
            if (g.Ammo > 0 || now < g.ReloadUntil) continue;
            g.Ammo = Math.Max(1, g.Model.Burst);
            foreach (int child in plan.Children[i])
            {
                GunState c = enemy.Guns[child];
                c.Ammo = 0;
                c.NextShot = now;
                c.ReloadUntil = now + plan.Offset[child];
            }
        }
    }

    // Dungeons only: the original units picked ONE gun pattern at a time with a state machine that is not in any client
    // build, while this server fires every gun of the template together (the Slicer has four guns and put out ~70 bullets
    // per second). Host settings (dungeons.json): "fireRateScale" multiplies every fire rate and "maxBulletsPerSecond" limits
    // what one unit puts out (the fire rate of all its active guns goes down together until it fits; 0 = no limit). A map may
    // set its own limit ("values.maxBulletsPerSecond"), and a type or one placed unit its own too ("maxBulletsPerSecond",
    // -1 = none).
    private static float DungeonFireScale(Instance inst, Enemy enemy, float fireRateMult, bool oneAtATime = false)
    {
        if (!string.Equals(inst.Role.Trim('[', ']'), DungeonServer.Role, StringComparison.Ordinal)) return 1f;

        float scale = Positive(DungeonCatalog.FireRateScale);
        float cap = enemy.BulletLimit != 0f ? enemy.BulletLimit
            : enemy.Type.MaxBulletsPerSecond != 0f ? enemy.Type.MaxBulletsPerSecond
            : inst.BulletLimit ?? DungeonCatalog.MaxBulletsPerSecond;
        if (cap <= 0f) return scale;

        float perSecond = 0f;
        foreach (GunState gun in enemy.Guns)
        {
            GameGun m = gun.Model;
            if (m.Damage <= 0f && !ListedHealGun(enemy, m.Index)) continue;
            if (!GunAllowed(enemy, m.Index)) continue;
            float rate = (m.FireRate > 0.05f ? m.FireRate : 2f) * fireRateMult * scale;
            float bullets = rate * Math.Max(1, m.Multi);
            if (m.Burst > 1 && m.Burst < 1000 && m.Reload > 0f)
            {
                // A charge of "burst" shots and then the reload: the average over the whole cycle.
                float charge = m.Burst / Math.Max(0.05f, rate);
                float reload = m.Reload / Math.Max(0.05f, fireRateMult * scale);
                bullets *= charge / (charge + reload);
            }
            // Guns that take turns never put out more than one of them does.
            perSecond = oneAtATime ? Math.Max(perSecond, bullets) : perSecond + bullets;
        }
        return perSecond > cap ? scale * cap / perSecond : scale;
    }

    // Angle of the gun (relative to the unit's front) for this shot. False = the player is outside the arc.
    // The patterns live in Shared\EnemyAi\AiMath.cs (AiGunAim), shared with the launcher's simulator.
    private static bool AimGun(GunState gun, bool freeAim, float relative, double now, out float rotation, int burst = 0)
    {
        GameGun m = gun.Model;
        return AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, burst > 0 ? burst : m.Burst, gun.Ammo, ref gun.Turn, ref gun.Reverse, freeAim, relative, now, out rotation,
            AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi);
    }

    private static float GunRange(GameGun m)
    {
        return AiGunAim.Range(m.Speed, m.Duration, m.Range);
    }

}
