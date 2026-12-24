using Lidgren.Network;
using SteambirdsAi;

// Enemies: ordinary enemies of the open world keep out of the fights of the bosses.
//
// The world server names the zones (WorldServer.KeepOut.cs): the arena of each living world boss and event boss, grown by
// bossArenaFleeDistance of world.json. An ordinary enemy that crosses that line drops the pilot it was chasing, stops shooting, turns
// around and flies in a straight line away from the middle of the arena. Once it is KeepOutClearance units past the line it rests where
// it is, like a group nobody has woken: a pilot who stays inside the line does not wake it (else it would turn back at once and go
// to and fro on the border), a pilot outside who comes close does, and so does a shot.
//
// Who flees: units of the world's spawn sites ("site:" groups) and what they summon. Not a boss, its parts and its minions, nor the
// units a biome keeps (the exempt groups; the roaming bosses the world server names, Doctor Octo and the Jester, do flee with their minions), nor what the host places by hand (/enemy, the launcher's map), nor a unit that cannot fly.
// A formation flees as one: the glued pieces follow their leader and hold their fire with it.
//
// Not in the original game: an addition of this project.
public static partial class Enemies
{
    // One zone: its middle, and whether a point is within "extra" units of its sides.
    public sealed record KeepOutZone(float X, float Y, Func<float, float, float, bool> Within);

    // How far past the line a fleeing unit goes before it stops (units).
    private const float KeepOutClearance = 15f;
    // A slow or clumsy unit still gets out of the way: the least speed (units per second) and turn (degrees per second) of the flight.
    private const float FleeMinSpeed = 5f;
    private const float FleeMinTurn = 180f;

    private static readonly IReadOnlyList<KeepOutZone> NoZones = Array.Empty<KeepOutZone>();
    private static readonly IReadOnlySet<string> NoGroups = new HashSet<string>();

    // The zones of this instance from now on. "distance" is the line, in units from the sides of a zone; "exempt" are the groups that
    // stay whatever happens; "roamingBosses" are the groups of a boss that flee like ordinary ones, the boss and its minions; "wakeRadius" wakes a resting unit that had none (a summon).
    public static void SetKeepOut(NetConnection handle, IReadOnlyList<KeepOutZone> zones, float distance, IReadOnlySet<string> exempt,
        IReadOnlySet<string> roamingBosses, float wakeRadius)
    {
        lock (Game.Lock)
        {
            Instance? inst = InstanceOf(handle);
            if (inst == null) return;
            inst.KeepOut = zones;
            inst.KeepOutDistance = distance;
            inst.KeepOutExempt = exempt;
            inst.KeepOutRoamingBosses = roamingBosses;
            inst.KeepOutWakeRadius = wakeRadius;
        }
    }

    private static bool InKeepOut(Instance inst, float x, float y, float extra)
    {
        foreach (KeepOutZone zone in inst.KeepOut)
            if (zone.Within(x, y, extra)) return true;
        return false;
    }

    // An ordinary enemy of the open world, or one of a roaming boss's group (see the top of the file).
    private static bool IsCommon(Instance inst, Enemy enemy) =>
        enemy.Team == EnemyTeam && enemy.AllyKind == 0 && (inst.KeepOutRoamingBosses.Contains(enemy.Group) ||
        !enemy.IsBoss && !enemy.FromBoss && enemy.Group.StartsWith("site:", StringComparison.Ordinal) && !inst.KeepOutExempt.Contains(enemy.Group));

    // The pilot this ordinary enemy looks at is in a boss fight: a sleeping one does not wake for them.
    private static bool PilotIsInBossFight(Instance inst, Enemy enemy) =>
        inst.KeepOut.Count > 0 && IsCommon(inst, enemy) && InKeepOut(inst, inst.PlayerX, inst.PlayerY, inst.KeepOutDistance);

    // Called by Think for a unit that is awake. True = the unit is fleeing (or just stopped to rest) and does nothing else this tick.
    private static bool FleeBossFight(Instance inst, Enemy enemy, float dt)
    {
        if (inst.KeepOut.Count == 0 && !enemy.Fleeing) return false;

        // A piece glued to a living leader goes where the leader goes (PlaceParts): it only holds its fire.
        if (enemy.Formation != null && enemy.PartIndex >= 0 && !LeftFormationPlace(enemy))
        {
            Enemy leader = enemy.Formation.Leader;
            enemy.Fleeing = leader.Fleeing && inst.Enemies.ContainsKey(leader.ShortId);
            if (!enemy.Fleeing) return false;
            DropFight(enemy);
            enemy.Vel = leader.Vel;
            return true;
        }

        bool was = enemy.Fleeing;
        if (!was && !CanFlee(inst, enemy)) return false;
        float line = inst.KeepOutDistance + (was ? KeepOutClearance : 0f);
        // Away from the middle of every zone it is in (two zones can touch: an event boss near the arena of a world boss).
        float awayX = 0f, awayY = 0f;
        bool inside = false;
        foreach (KeepOutZone zone in inst.KeepOut)
        {
            if (!zone.Within(enemy.X, enemy.Y, line)) continue;
            inside = true;
            float dx = enemy.X - zone.X, dy = enemy.Y - zone.Y;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < 0.01f) continue;
            awayX += dx / d;
            awayY += dy / d;
        }

        if (!inside)
        {
            if (!was) return false;
            Rest(inst, enemy);
            return true;
        }

        enemy.Fleeing = true;
        DropFight(enemy);
        // On the very middle, or halfway between two zones: straight on.
        if (awayX * awayX + awayY * awayY < 0.0001f)
        {
            awayX = MathF.Sin(enemy.Rot * Rad);
            awayY = MathF.Cos(enemy.Rot * Rad);
        }
        float speed = Math.Max(enemy.VelMax, FleeMinSpeed);
        AiMotion.Steer(ref enemy.X, ref enemy.Y, ref enemy.Rot, ref enemy.Vel, enemy.X + awayX * 50f, enemy.Y + awayY * 50f,
            speed, 0f, speed, Math.Max(enemy.MaxTurn, FleeMinTurn), false, dt);
        return true;
    }

    // Walls, turrets and mines stay where they are; a thrown unit (a grenade) lands first.
    private static bool CanFlee(Instance inst, Enemy enemy)
    {
        if (enemy.VelMax <= 0.05f || enemy.Thrown || enemy.Lobbed || enemy.Downed || enemy.AttackTarget != null) return false;
        string flight = enemy.Ai != null && enemy.Ai.Out.UseBuiltin && enemy.Ai.Out.Builtin.Length > 0
            ? NormalizeBehavior(enemy.Ai.Out.Builtin) : enemy.Behavior;
        if (flight is "fixed" or "mine" or "idle" or "turret") return false;
        return IsCommon(inst, enemy);
    }

    // No target, and none of the special flight of the AI state it was in.
    private static void DropFight(Enemy enemy)
    {
        enemy.Aggro = false;
        enemy.OnCourse = false;
        enemy.Course = null;
        enemy.SlideCourse = null;
        if (enemy.Ai != null) enemy.Ai.Out.Trail = "";
    }

    // Out of the zone: it waits here, its glued pieces with it, until something wakes it.
    private static void Rest(Instance inst, Enemy enemy)
    {
        RestOne(inst, enemy);
        if (enemy.Formation == null || !ReferenceEquals(enemy.Formation.Leader, enemy)) return;
        foreach (Enemy part in enemy.Formation.Parts)
            if (part.PartIndex >= 0 && inst.Enemies.ContainsKey(part.ShortId) && !LeftFormationPlace(part)) RestOne(inst, part);
    }

    private static void RestOne(Instance inst, Enemy enemy)
    {
        DropFight(enemy);
        enemy.Fleeing = false;
        enemy.Asleep = true;
        enemy.Resting = true;
        if (enemy.WakeRadius <= 0f) enemy.WakeRadius = inst.KeepOutWakeRadius;
        enemy.Vel = 0f;
        // A patrol starts from here, not from the place it was born at.
        enemy.HomeX = enemy.PatrolX = enemy.X;
        enemy.HomeY = enemy.PatrolY = enemy.Y;
    }
}
