using Lidgren.Network;
using SteambirdsAi;

// Enemy AI files: the summons of a brain's states and their upkeep (orphans, doomed units, stranded units).
public static partial class Enemies
{
    // The AI's durationSeconds is over. The clock starts the first tick the unit is awake and active, so a unit that waits asleep in
    // a room for the players does not run out before they arrive.
    private static bool LifetimeOver(Enemy enemy, double now)
    {
        float life = enemy.Ai?.Brain.DurationSeconds ?? 0f;
        if (life <= 0f || enemy.Downed || (enemy.Asleep && !enemy.Resting) || enemy.Wreck || now < enemy.ActiveAt) return false;
        if (enemy.LifeStartedAt < 0) enemy.LifeStartedAt = now;
        return now >= enemy.LifeStartedAt + life;
    }

    // The units that died since the last tick leave what their AI names in "deathSummons", where they died. These units have no
    // summoner: the dead unit's own summons conditions and killSummonsOnDeath never count them.
    private static void SummonOnDeath(Instance inst, double now, Action<string, string> log)
    {
        if (inst.DeathSummonsDue.Count == 0) return;
        List<Enemy> dead = inst.DeathSummonsDue.ToList();
        inst.DeathSummonsDue.Clear();
        foreach (Enemy enemy in dead)
        {
            AiRuntime? ai = enemy.Ai;
            if (ai == null) continue;
            foreach (AiSummonEntry line in ai.Brain.DeathSummons)
                SummonUnits(inst, enemy, AiSummonOrder.From(line), now, log, fromDeath: true);
        }
    }

    // Creates "count" units behind the summoner (they stay in its group and room, so a script counts them together).
    // fromDeath: the summoner has just died (deathSummons): the units are left on its spot with no summoner and no leader.
    private static void SummonUnits(Instance inst, Enemy enemy, AiSummonOrder order, double now, Action<string, string>? log,
        bool fromDeath = false)
    {
        if (order.Count <= 0) return;
        // "member:<id>": the units take a place of the leader's formation (FormationMember.Summoned) instead of the ones around the summoner.
        if ((order.Place ?? "").StartsWith("member:", StringComparison.OrdinalIgnoreCase))
        {
            SummonIntoFormation(inst, enemy, order, now, log);
            return;
        }
        string typeName = order.Type;
        EnemyType? type = FindSummonType(enemy, typeName, out string key);
        if (type == null)
        {
            if (log != null && reportedBrainFailures.Add("summon|" + enemy.TypeKey + "|" + typeName))
                log("ENEMY", "the AI of '" + enemy.TypeKey + "' summons the type '" + typeName + "', which does not exist");
            return;
        }
        if (order.Ai.Length > 0 && !string.Equals(type.Ai, order.Ai, StringComparison.OrdinalIgnoreCase))
        {
            string alt = key + "~" + order.Ai;
            if (GetEnemyType(alt) == null)
            {
                RegisterDefaultType(alt, new EnemyType
                {
                    Name = type.Name, Template = type.Template, Ai = order.Ai, FreeRoam = type.FreeRoam,
                    HealthMultiplier = type.HealthMultiplier, Boss = type.Boss, Attacks = type.Attacks,
                    TargetDamage = type.TargetDamage, TargetDamageShare = type.TargetDamageShare,
                    DrawsHarmlessGuns = type.DrawsHarmlessGuns
                });
            }
            EnemyType? swapped = GetEnemyType(alt);
            if (swapped != null) { type = swapped; key = alt; }
        }

        var summoned = new List<Enemy>();
        int count = Math.Clamp(order.Count, 1, 30);
        // minionCap (the game's, or the unit type's): the live countable minions of this summoner never pass it.
        if (!fromDeath) count = RoomUnderMinionCap(inst, enemy, count);
        if (count <= 0) return;
        // A ring: the slots the live units of this line already hold (a summon by a death has no summoner, so nothing holds one).
        bool ring = AiSummonEntry.IsRing(order.Place);
        int ringSlots = AiSummonEntry.RingSlots(order.Max, count);
        var heldSlots = new HashSet<int>();
        if (ring && !fromDeath)
        {
            foreach (Enemy other in enemy.Summoned ?? NoUnits)
            {
                if (other.RingSlot < 0) continue;
                if (!other.SummonUnit.Equals(typeName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!other.SummonRole.Equals(order.Role ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                heldSlots.Add(other.RingSlot);
            }
        }
        for (int i = 0; i < count; i++)
        {
            int slot = ring ? AiSummonEntry.PickRingSlot(ringSlots, heldSlots.Contains, i) : -1;
            if (ring) heldSlots.Add(slot);
            SummonOffset(enemy, order, i, count, slot, ringSlots, out float x, out float y);
            // A free-roaming summoner (the open world) flies outside the arena square. Clamping the new unit into
            // that square dropped every summon on the starting beach, and a ring of one always on the same point.
            bool roam = enemy.FreeRoam || type.FreeRoam;
            ConfineTo(enemy.Area, roam, ref x, ref y, DestMargin);
            // A unit left on the spot the summoner stands on (the Zookeeper's Laser Fence at each corner) is not left again on top of
            // one of its own kind that is still there: the Zookeeper walks its square again and again, and every lap used to stack
            // another fence on the same corner. A summon by a death is left as asked.
            if (!fromDeath && AiSummonEntry.IsHere(order.Place) && SameKindStandsNear(inst, key, x, y, summoned)) continue;
            Enemy? fresh = CreateEnemy(inst, key, type, x, y, enemy.FromWave, now, log ?? ((_, _) => { }));
            if (fresh == null) continue;
            fresh.Group = enemy.Group;
            fresh.FreeRoam = roam;
            fresh.Area = roam ? null : enemy.Area;
            // "here" is the corner the summoner is standing on. Rotation 0 keeps a fixed four-way gun on the map axes
            // (the Laser Fence's mount is 45 degrees, and four bullets 90 degrees apart then leave on the cardinals).
            if (AiSummonEntry.IsHere(order.Place)) fresh.Rot = 0f;
            // The line's own heading wins over the unit's default (faces the player) and over "here" (up the map).
            float? facing = AiSummonEntry.FacingRot(order.Facing, order.Turn, enemy.Rot, enemy.X, enemy.Y, fresh.X, fresh.Y);
            if (facing.HasValue) fresh.Rot = facing.Value;
            // Where a thrown unit lands: a point beside the summoner as it stands now.
            if (order.To.Length > 0)
            {
                if (SummonAtPoint(enemy, order.To, out float spotX, out float spotY))
                {
                    ConfineTo(enemy.Area, roam, ref spotX, ref spotY, DestMargin);
                    fresh.HasSpot = true;
                    fresh.SpotX = spotX;
                    fresh.SpotY = spotY;
                }
                else if (log != null && reportedBrainFailures.Add("to|" + enemy.TypeKey + "|" + order.To))
                    log("ENEMY", "the AI of '" + enemy.TypeKey + "' throws to '" + order.To + "', which is not a point of its formation");
            }
            if (!fromDeath) SetSummoner(fresh, enemy);
            fresh.MadeByOther = true;
            fresh.FromBoss |= enemy.FromBoss || enemy.IsBoss;
            fresh.SummonUnit = typeName;
            fresh.SummonRole = order.Role ?? "";
            fresh.RingSlot = slot;
            fresh.Leader = fromDeath ? null : enemy;
            // Left by a death: it fights at once, like a summon of a live unit that is awake.
            if (fromDeath) fresh.Aggro = true;
            summoned.Add(fresh);
        }
        if (summoned.Count == 0) return;
        SendSpawns(inst, summoned, now);
        log?.Invoke("ENEMY", inst.Role + " " + Describe(enemy) + (fromDeath ? " left " : " summoned ") + summoned.Count + " x " + key +
            (fromDeath ? " where it died" : ""));
    }

    // How close (units) a living unit of the same type has to be for a unit left "here" not to be left again.
    private const float SameSpotGap = 2.5f;

    private static bool SameKindStandsNear(Instance inst, string key, float x, float y, List<Enemy> madeNow)
    {
        float gap2 = SameSpotGap * SameSpotGap;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (other.Wreck || other.AllyKind != 0 || !string.Equals(other.TypeKey, key, StringComparison.Ordinal)) continue;
            if (madeNow.Contains(other)) continue;
            float dx = other.X - x, dy = other.Y - y;
            if (dx * dx + dy * dy <= gap2) return true;
        }
        return false;
    }

    private static void SummonOffset(Enemy enemy, AiSummonOrder order, int index, int count, int ringSlot, int ringSlots, out float x, out float y)
    {
        string place = (order.Place ?? "behind").ToLowerInvariant();
        if (AiSummonEntry.IsRing(place))
        {
            float ringRad = AiSummonEntry.RingAngle(order.Angle + (order.Relative ? enemy.Rot : 0f), ringSlot, ringSlots) * Rad;
            float radius = order.Distance <= 0f ? 5f : order.Distance;
            x = enemy.X + MathF.Sin(ringRad) * radius;
            y = enemy.Y + MathF.Cos(ringRad) * radius;
            return;
        }
        if (AiSummonEntry.IsHere(place))
        {
            x = enemy.X;
            y = enemy.Y;
            return;
        }
        if (AiSummonEntry.IsNear(place))
        {
            AiSummonEntry.Scatter(enemy.X, enemy.Y, Math.Max(0f, order.Distance), rng, out x, out y);
            return;
        }
        if (AiSummonEntry.IsRandom(place))
        {
            AiSummonEntry.Spread(enemy.X, enemy.Y, order.Distance, rng, out x, out y);
            return;
        }
        if (SummonAtPoint(enemy, place, out x, out y)) return;
        float distance = order.Distance <= 0f ? 5f : order.Distance;
        // The same fan as the simulator's (AiSim.SummonPoint).
        float rad = AiSummonEntry.SideAngle(place, enemy.Rot, index, count, order.Gap) * Rad;
        x = enemy.X + MathF.Sin(rad) * distance;
        y = enemy.Y + MathF.Cos(rad) * distance;
    }

    // An AI with "killSummonsOnDeath": once its unit is dead (gone from the room, or a wreck playing its death), every unit it summoned
    // blows up "killSummonsAfter" seconds later, with no XP and no loot (like a self-destruct), or at a time of its own up to
    // "killSummonsAfterMax". The clock of each summon starts the first tick its summoner is seen dead. Formation pieces it summoned
    // (member:<id>) are its summons too.
    private static void KillOrphanedSummons(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? doomed = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.DiesAt >= 0) continue;   // dying already (its death guns)
            Enemy? summoner = enemy.Summoner;
            if (summoner?.Ai == null || !summoner.Ai.Brain.KillSummonsOnDeath || enemy.Wreck)
            {
                enemy.OrphanDiesAt = -1;
                continue;
            }
            bool summonerAlive = inst.Enemies.TryGetValue(summoner.ShortId, out Enemy? found) && ReferenceEquals(found, summoner) && !summoner.Wreck;
            if (summonerAlive)
            {
                enemy.OrphanDiesAt = -1;
                continue;
            }
            if (enemy.OrphanDiesAt < 0) enemy.OrphanDiesAt = now + summoner.Ai.Brain.KillSummonsWait(Random.Shared.NextDouble());
            if (now >= enemy.OrphanDiesAt) (doomed ??= new List<Enemy>()).Add(enemy);
        }
        if (doomed == null) return;
        foreach (Enemy enemy in doomed) inst.SelfDestructed.Add(enemy.ShortId);
        Remove(inst, doomed, ReasonDestroyedByDamage, ResultDamage, now);
        log("ENEMY", inst.Role + " " + doomed.Count + " summon(s) of " + Describe(doomed[0].Summoner!) + " died with their summoner");
    }

    // A state with "despawnSummons" started: everything the unit has summoned so far goes away. Only marked here, before the state's own
    // summons are made: the caller is going through the room's units. KillDoomed takes them at the end of the same tick.
    // With despawnSummonsUnit only the summons of that unit go (AiCompiledState.DespawnsSummon): a boss's shots stay.
    private static void DoomSummons(Instance inst, Enemy summoner, AiCompiledState state)
    {
        foreach (Enemy other in summoner.Summoned ?? NoUnits)
        {
            if (other.Wreck) continue;   // one still firing its death guns goes too
            if (!state.DespawnsSummon(other.SummonUnit)) continue;
            other.Doomed = true;
            other.RingSlot = -1;   // its place on a ring is free for the units the state summons
        }
    }

    // The marked units go away without a sound: no explosion, no XP, no loot, no death guns and no death summons. A phase change can take
    // ten units at once, and that many explosions and bullet rings cost the players their frame rate (Kai's Timed Bombs). A unit whose AI
    // has "explodeOnDespawn" blows up instead, still with no XP, no loot, no death guns and no death summons (Kai's spear missiles).
    private static void KillDoomed(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? doomed = null;
        List<Enemy>? blown = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (!enemy.Doomed) continue;
            enemy.Doomed = false;
            if (enemy.Ai?.Brain.ExplodeOnDespawn == true && enemy.DiesAt < 0)
            {
                enemy.NoDeathGuns = true;
                (blown ??= new List<Enemy>()).Add(enemy);
            }
            else (doomed ??= new List<Enemy>()).Add(enemy);
        }
        if (doomed == null && blown == null) return;
        if (doomed != null)
        {
            foreach (Enemy enemy in doomed) inst.SelfDestructed.Add(enemy.ShortId);
            Remove(inst, doomed, ReasonVanished, ResultNone, now);
            log("ENEMY", inst.Role + " " + doomed.Count + " unit(s) vanished with an AI state, " + Describe(doomed[0]) + " first");
        }
        if (blown != null)
        {
            foreach (Enemy enemy in blown) inst.SelfDestructed.Add(enemy.ShortId);
            Remove(inst, blown, ReasonDestroyedByDamage, ResultDamage, now);
            log("ENEMY", inst.Role + " " + blown.Count + " unit(s) blew up with an AI state of their summoner (explodeOnDespawn), " + Describe(blown[0]) + " first");
        }
    }

    // Open world: what a unit summoned stays behind when it dies or is unloaded, and no site keeps track of it. Once its
    // summoner is gone and no player is within "radius", it vanishes, so the world does not fill with them.
    public static int RemoveStrandedSummons(NetConnection connection, IReadOnlyList<(float X, float Y)> players, float radius, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            float radius2 = radius * radius;
            List<Enemy> stranded = inst.Enemies.Values.Where(e => SummonerIsGone(inst, e) &&
                players.All(p => (p.X - e.X) * (p.X - e.X) + (p.Y - e.Y) * (p.Y - e.Y) > radius2)).ToList();
            Remove(inst, stranded, ReasonVanished, ResultNone, now);
            return stranded.Count;
        }
    }

    // A place "point:id" or "point:formation/id" sits on that formation point, in front of and beside the summoner.
    private static bool SummonAtPoint(Enemy enemy, string place, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (!place.StartsWith("point:", StringComparison.OrdinalIgnoreCase)) return false;
        string rest = place.Substring(6);
        int slash = rest.IndexOf('/');
        FormationFile? file = slash >= 0 ? Formations.Library.Get(rest.Substring(0, slash)) : ResolveFormation(enemy);
        file ??= ResolveFormation(enemy);
        if (!FormationMotion.TryPointOffset(place, file, out float localX, out float localY)) return false;
        FormationMotion.Pose pose = FormationMotion.Slot(enemy.X, enemy.Y, enemy.Rot, 0f, localX, localY);
        x = pose.X;
        y = pose.Y;
        return true;
    }
}
