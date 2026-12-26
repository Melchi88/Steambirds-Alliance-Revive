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
        // The units far from every pilot freeze, and wake when one comes near (Enemies.Freeze.cs).
        UpdateFreezing(inst, now);
        BuildNear(inst);
        foreach (Enemy enemy in inst.Enemies.Values.ToList())
        {
            if (!inst.Enemies.ContainsKey(enemy.ShortId)) continue;
            // Frozen: it stands still and thinks, regenerates and shoots nothing until its family wakes.
            if (enemy.Frozen) continue;
            if (enemy.Regen > 0f) Regenerate(enemy, dt, now);

            // Dead, firing its death guns before it goes.
            if (enemy.DiesAt >= 0)
            {
                FocusNearest(inst, enemy, now);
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

            FocusNearest(inst, enemy, now);
            // A unit that attacks another one looks at it instead of the pilot, until the end of its turn.
            Enemy? target = enemy.AttackTarget = TargetOf(inst, enemy);
            Looking pilot = target != null ? LookAt(inst, target) : default;
            bool blows = false;
            float wasX = enemy.X, wasY = enemy.Y;
            Think(inst, enemy, dt, now, log);
            // Slow and a weak Confuse: the unit covers only part of the distance its AI chose (Enemies.Status.cs).
            if (enemy.Status != null) ScaleStatusMove(enemy, wasX, wasY, now);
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

        // Status effects (Slow, Burn...): the burn health, and the ones that ran out (Enemies.Status.cs).
        TickStatusEffects(inst, now, log);

        // Shield paint and the other status flags, from the type and from a shield that is up right now.
        SyncStatusFlags(inst, now);
        SyncLook(inst, now);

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
    // state locks on a player (lockTarget) looks at that one while it lives, however close the others are; a unit whose AI says which
    // pilot to go for (targetPriority: the best equipped one, for the Meowza fights) looks at that one (Enemies.Targeting.cs).
    private static void FocusNearest(Instance inst, Enemy enemy, double now)
    {
        if (inst.Members.Count < 2 || FocusLocked(inst, enemy) || FocusByPriority(inst, enemy, now)) return;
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

    // How close to its leaving point a departing unit has to be before it vanishes.
    private const float DepartArrival = 3f;

    // The tunneling drill of this instance, if it is still alive.
    private static Enemy? DrillOf(Instance inst)
    {
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Health > 0f && string.Equals(enemy.Behavior, "drill", StringComparison.OrdinalIgnoreCase)) return enemy;
        }
        return null;
    }
}
