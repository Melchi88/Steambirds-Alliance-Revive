using SteambirdsShared;

// Freezing the units that are far from every pilot: the game's AIUnitActivationController (PLAYER_ACTIVATION_RADIUS = 20). A unit whose whole family
// (what it summoned, what summoned it, its formation, its group) has no pilot within the distance stands still and thinks and shoots nothing; it starts
// again when a pilot comes within the distance of ANY unit of the family, or when something hits it (and stays awake a while after that). The game
// freezes every AI unit this way; its own distance is 20 and it applies in the open world, so that is the default there. A dungeon keeps its units running
// unless its host asks for a distance. The distances: world.json > enemies > freezeDistance and dungeons.json (the top level and each entry);
// Shared\Maps\AiRoomRules.cs has the limits; docs/enemies.md says what each unit type does (deactivationType).
public static partial class Enemies
{
    // How long a hit keeps the family of the unit hit awake, whatever the distance.
    private const double WakeAfterHitSeconds = 10.0;

    // A frozen unit does not move, so the clients hear about it this often instead of on every tick (a change of health, effect or flags goes at once).
    private const double FrozenUpdateSeconds = 0.5;

    private sealed partial class Instance
    {
        // The number of the last UpdateFreezing pass: a family root marked with it had a pilot within the distance in that pass.
        public int FreezePass;
        // How many of its units are frozen (counted again in every pass; the pass that finds the freeze off thaws them all).
        public int FrozenCount;
        public readonly List<(float X, float Y)> FreezePilots = new List<(float X, float Y)>();
        // The formations of the units, listed again every tick (UpdateFormations) and kept so the set is not made again.
        public readonly HashSet<FormationState> FormationScratch = new HashSet<FormationState>();
        // Group name -> the pass in which a pilot was near one of its units.
        public readonly Dictionary<string, int> FreezeGroups = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    // The unit that stands for the family of "enemy": the top of its summoner / leader chain. The root may be dead (its minions are still one family).
    private static Enemy FamilyRootOf(Enemy enemy)
    {
        Enemy root = enemy;
        for (int depth = 0; depth < 16; depth++)
        {
            Enemy? up = root.Summoner ?? root.Leader;
            if (up == null || ReferenceEquals(up, root)) break;
            root = up;
        }
        return root;
    }

    // May this unit freeze at all? Not the players' allies, a unit waiting asleep (its own rule), a wreck, a unit on its way out, one the game never
    // deactivates (deactivationType never or activateOnSpawn) or one being replaced by another.
    private static bool Freezable(Enemy enemy, double now)
    {
        return enemy.Team == EnemyTeam && enemy.AllyKind == 0 && !enemy.Asleep && !enemy.Wreck && enemy.DiesAt < 0 && !enemy.Arriving &&
            !enemy.Departing && enemy.HiddenUntil <= now && enemy.Data?.StaysActive != true;
    }

    // Once a tick, before the units think: finds the families with a pilot near, freezes the ones without (after the delay the game gives a unit) and wakes
    // the ones that have one again.
    private static void UpdateFreezing(Instance inst, double now)
    {
        float range = FreezeDistanceOf(inst, now);
        if (range <= 0f)
        {
            if (inst.FrozenCount > 0) ThawAll(inst, now);
            return;
        }
        List<(float X, float Y)> pilots = inst.FreezePilots;
        pilots.Clear();
        foreach (PlayerTrack track in inst.Tracks.Values)
        {
            if (track.Has && track.Alive) pilots.Add((track.X, track.Y));
        }
        // Nobody is flying (everyone fell, or has not spawned yet): there is nothing to judge the distance by, so nothing changes.
        if (pilots.Count == 0) return;

        int pass = ++inst.FreezePass;
        float reach2 = range * range;
        if (inst.FreezeGroups.Count > 256) inst.FreezeGroups.Clear();

        // 1. Which families have a pilot within the distance of one of their units, or were hit a moment ago.
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Team != EnemyTeam || enemy.AllyKind != 0) continue;
            bool near = enemy.HitAwakeUntil > now;
            if (!near)
            {
                foreach ((float X, float Y) pilot in pilots)
                {
                    float dx = pilot.X - enemy.X, dy = pilot.Y - enemy.Y;
                    if (dx * dx + dy * dy > reach2) continue;
                    near = true;
                    break;
                }
            }
            if (!near) continue;
            FamilyRootOf(enemy).NearPass = pass;
            if (enemy.Group.Length > 0) inst.FreezeGroups[enemy.Group] = pass;
        }

        // 2. Freeze or wake each unit by what its family found.
        int frozen = 0;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (!Freezable(enemy, now))
            {
                if (enemy.Frozen) Thaw(enemy, now);
                if (enemy.Asleep)
                {
                    enemy.AwakeSince = -1;
                    enemy.FarSince = -1;
                }
                continue;
            }
            Enemy root = FamilyRootOf(enemy);
            bool near = root.NearPass == pass ||
                (enemy.Group.Length > 0 && inst.FreezeGroups.TryGetValue(enemy.Group, out int seen) && seen == pass);
            if (near)
            {
                if (enemy.Frozen) Thaw(enemy, now);
                if (enemy.AwakeSince < 0) enemy.AwakeSince = now;
                enemy.FarSince = -1;
                continue;
            }
            if (enemy.Frozen)
            {
                frozen++;
                continue;
            }
            if (enemy.AwakeSince < 0) enemy.AwakeSince = now;
            if (enemy.FarSince < 0) enemy.FarSince = now;
            // The game keeps a unit (and its root) active for delayBeforeDeactivation after it woke, and gives an ai_delayed unit
            // delayDeactivationForSeconds after the pilots left, so its AI can react.
            float delay = enemy.Data?.DelayBeforeDeactivationSeconds ?? 1f;
            double rootSince = ReferenceEquals(root, enemy) || root.AwakeSince < 0 ? enemy.AwakeSince : root.AwakeSince;
            if (now - enemy.AwakeSince < delay || now - rootSince < delay) continue;
            if (enemy.Data != null && string.Equals(enemy.Data.Deactivation, "ai_delayed", StringComparison.OrdinalIgnoreCase) &&
                now - enemy.FarSince < enemy.Data.DelayDeactivationForSeconds) continue;
            Freeze(enemy);
            frozen++;
        }
        inst.FrozenCount = frozen;
    }

    private static void Freeze(Enemy enemy)
    {
        enemy.Frozen = true;
        enemy.Vel = 0f;
        enemy.Aggro = false;
        enemy.Course = null;
        enemy.SlideCourse = null;
        enemy.OnCourse = false;
        // Not stepping the AI any more: drop the plume the state it froze in had asked for.
        if (enemy.Ai != null) enemy.Ai.Out.Trail = "";
        enemy.FrozenSentAt = 0;
    }

    private static void Thaw(Enemy enemy, double now)
    {
        enemy.Frozen = false;
        enemy.AwakeSince = now;
        enemy.FarSince = -1;
    }

    private static void ThawAll(Instance inst, double now)
    {
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Frozen) Thaw(enemy, now);
        }
        inst.FrozenCount = 0;
    }

    // A hit keeps the family of the unit awake for a while (UpdateFreezing counts it as a pilot near). Only the unit and the top of its family are
    // marked: every unit of the family looks at that top, and the group of the unit at its own mark.
    private static void WakeFamilyOnHit(Instance inst, Enemy enemy, double now)
    {
        if (inst.RulesFreeze <= 0f) return;
        double until = now + WakeAfterHitSeconds;
        enemy.HitAwakeUntil = until;
        FamilyRootOf(enemy).HitAwakeUntil = until;
    }

    // The formation of a frozen leader stands still too, and its clock stops with it: when the leader wakes, the formation goes on from the instant it
    // froze, so a ring does not jump to a new angle.
    private static bool FormationIsFrozen(Instance inst, FormationState f)
    {
        if (inst.Enemies.ContainsKey(f.Leader.ShortId)) return f.Leader.Frozen;
        foreach (Enemy part in f.Parts)
        {
            if (inst.Enemies.ContainsKey(part.ShortId)) return part.Frozen;
        }
        return false;
    }
}
