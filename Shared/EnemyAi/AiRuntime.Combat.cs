namespace SteambirdsAi;

// What a state tells the caller about the damage it lets through, the speed floor and turn rate it asks for and the push it feels from
// other units. The rest of AiOutput is in AiRuntime.cs.
public sealed partial class AiOutput
{
    // The share of the damage the unit takes now (AiStateFile.DamageTaken) with the brain's resistance ladder: 1 = all of it, 0 = none. A
    // shield still ignores everything. It is StateDamageTaken x CrowdShare.
    public float DamageTaken = 1f;
    // The two parts of DamageTaken: what the state lets through, and what the brain's crowd ladder (AiBrainFile.CrowdResistance) lets
    // through for the pilots near the unit. The server applies the first and picks the second from the host's settings (UnitResistance).
    public float StateDamageTaken = 1f, CrowdShare = 1f;
    // The slowest the unit flies in this state, and how fast it may turn, replacing the unit's own (AiMove.MinSpeed, TurnRate). 0 = the unit's own.
    public float MinSpeed, TurnRate;
    // How hard other units push this one away (AiMove.Avoidance): 1 = as usual, 0 = not at all.
    public float Avoidance = 1f;
}

// The combat vocabulary of the original scripts in the running AI: the damage count of the damageTaken conditions, the arc of
// playerInArc, the reaction time of a state (thinkTime), and what a state tells the caller about damage taken and speed (AiOutput).
// The rest of it (health set or hurt, a gun fired at once, a sound) is done by the caller when a state starts: AiCompiledState.
public sealed partial class AiRuntime
{
    // ------------------------------------------------------------------ damage count

    // Everything the unit lost to hits so far, in health points and as a share of its maximum health at the time of each hit.
    private double damagePoints, damageShare;
    // The totals when the state started and when the last state with markDamage started.
    private double stateStartPoints, stateStartShare, markPoints, markShare;
    // The hits of the last Brain.MaxDamageWindow seconds, newest last (a ring). Made when the first hit comes, and only for a brain
    // that counts a window. Hits less than a spacing apart share an entry, so a crowd of players never fills it.
    private double[]? hitAt;
    private float[]? hitPoints, hitShare;
    private int hitHead, hitCount;
    private const int HitRingSize = 1024;
    // The next time one of the ways out is checked (thinkTime).
    private double nextThink;

    // The caller reports every hit that took health, between two ticks: the points of health it took (what was really lost, after the
    // damage multiplier and with no overkill) and the unit's maximum health then. A hit a shield ignored is not one. Cheap for a brain
    // with no damage condition.
    public void RecordDamage(float points, float maxHealth, double now)
    {
        if (!Brain.NeedsDamage || !(points > 0f)) return;
        float share = maxHealth > 0f ? points / maxHealth : 0f;
        damagePoints += points;
        damageShare += share;
        if (Brain.MaxDamageWindow <= 0f) return;
        if (hitAt == null)
        {
            hitAt = new double[HitRingSize];
            hitPoints = new float[HitRingSize];
            hitShare = new float[HitRingSize];
        }
        double spacing = Math.Max(0.05, Brain.MaxDamageWindow / (HitRingSize - 24.0));
        int last = (hitHead - 1 + HitRingSize) % HitRingSize;
        if (hitCount > 0 && now - hitAt[last] < spacing)
        {
            hitPoints![last] += points;
            hitShare![last] += share;
            return;
        }
        hitAt[hitHead] = now;
        hitPoints![hitHead] = points;
        hitShare![hitHead] = share;
        hitHead = (hitHead + 1) % HitRingSize;
        if (hitCount < HitRingSize) hitCount++;
    }

    // The damage a damageTaken / damageTakenPoints condition counts (a share of the maximum health, or health points).
    private double DamageCounted(AiCondition c, bool share, double now)
    {
        if (c.Seconds > 0f)
        {
            if (hitAt == null) return 0.0;
            double sum = 0.0;
            for (int n = 0; n < hitCount; n++)
            {
                int i = (hitHead - 1 - n + HitRingSize) % HitRingSize;
                if (now - hitAt[i] > c.Seconds) break;
                sum += share ? hitShare![i] : hitPoints![i];
            }
            return sum;
        }
        if (c.FromMark) return share ? damageShare - markShare : damagePoints - markPoints;
        return share ? damageShare - stateStartShare : damagePoints - stateStartPoints;
    }

    // A player inside the arc of a playerInArc condition and no farther than its value (0 = any distance): the bearing is measured
    // clockwise from the unit's nose, the arc runs from ArcFrom to ArcTo and wraps behind the unit when ArcFrom is above ArcTo.
    private static bool InArc(AiCondition c, in AiSense s, float dist)
    {
        if (!s.HasTarget || (c.Value > 0f && dist > c.Value)) return false;
        if (c.ArcFrom == 0f && c.ArcTo == 0f) return true;
        float bearing = AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY));
        return c.ArcFrom <= c.ArcTo ? bearing >= c.ArcFrom && bearing <= c.ArcTo : bearing >= c.ArcFrom || bearing <= c.ArcTo;
    }

    // How many players are within c.Value units of the unit: every live player of the room when the caller sent the list (more than one
    // member), else the one it is looking at.
    private static int PlayersNear(AiCondition c, in AiSense s, float dist) => PlayersWithin(c.Value, s, dist);

    private static int PlayersWithin(float radius, in AiSense s, float dist)
    {
        if (!(radius > 0f)) return 0;
        if (s.Players == null) return s.HasTarget && dist <= radius ? 1 : 0;
        float reach = radius * radius;
        int count = 0;
        for (int i = 0; i < s.Players.Count; i++)
        {
            float dx = s.Players[i].X - s.X;
            float dy = s.Players[i].Y - s.Y;
            if (dx * dx + dy * dy <= reach) count++;
        }
        return count;
    }

    // ------------------------------------------------------------------ states

    // A state starts: the damage count of its conditions starts from nothing, the mark moves when the state says so, and its first
    // check of the ways out is now.
    private void EnterCombat(AiCompiledState state, in AiSense s)
    {
        stateStartPoints = damagePoints;
        stateStartShare = damageShare;
        if (state.MarkDamage)
        {
            markPoints = damagePoints;
            markShare = damageShare;
        }
        nextThink = s.Now;
    }

    // False while a state with a thinkTime waits for its next check of the ways out. At the time of a check it fixes the next one.
    private bool Thinks(AiCompiledState state, double now)
    {
        if (state.ThinkTime <= 0f) return true;
        if (now + 0.001 < nextThink) return false;
        nextThink = now + state.ThinkTime;
        return true;
    }

    // What the state tells the caller about the damage it lets through and the speed and turn it asks for. A move that would go slower
    // than MinSpeed goes at it, except one that holds still.
    private void CombatOutput(AiCompiledState state, AiMove m, float top, in AiSense s, float dist)
    {
        AiOutput o = Out;
        float crowd = CrowdShare(s, dist);
        o.StateDamageTaken = state.DamageTaken;
        o.CrowdShare = crowd;
        o.DamageTaken = state.DamageTaken * crowd;
        o.MinSpeed = Math.Max(0f, m.MinSpeed);
        o.TurnRate = Math.Max(0f, m.TurnRate);
        o.Avoidance = m.Avoidance.HasValue ? Math.Max(0f, m.Avoidance.Value) : 1f;
        if (o.MinSpeed > 0f && !o.Hold && !o.UseBuiltin && !o.Thrown)
        {
            float floor = top > 0f ? Math.Min(o.MinSpeed, top) : o.MinSpeed;
            if (o.TargetVel < floor) o.TargetVel = floor;
        }
    }

    // The share of the damage the brain's resistance ladder lets through now: the highest step whose number of players is near the unit.
    private float CrowdShare(in AiSense s, float dist)
    {
        int[] steps = Brain.CrowdPlayers;
        if (steps.Length == 0) return 1f;
        int near = PlayersWithin(Brain.CrowdRadius, s, dist);
        float share = 1f;
        for (int i = 0; i < steps.Length && steps[i] <= near; i++) share = Brain.CrowdShare[i];
        return share;
    }

    // No state at all: nothing is let through, asked or held.
    private static void CombatIdle(AiOutput o)
    {
        o.DamageTaken = 1f;
        o.StateDamageTaken = 1f;
        o.CrowdShare = 1f;
        o.MinSpeed = 0f;
        o.TurnRate = 0f;
        o.Avoidance = 1f;
    }
}
