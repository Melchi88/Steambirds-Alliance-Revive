using System.Globalization;

namespace SteambirdsAi;

// Compile and checks of the combat vocabulary that came from the original scripts (docs\enemy-ai.md, "Combat vocabulary of the original
// scripts"): the damage a state lets through, health set or hurt when a state starts, a gun fired at once, a sound, a reaction time, the
// mark of the damage count, random ways out, the damage and arc conditions, and the minimum speed and turn rate of a move. Every one is
// optional: a file without them compiles to what it always did.
public sealed partial class AiLibrary
{
    private static string Num(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void CompileCombat(AiStateFile s, AiCompiledState run, List<AiProblem> problems, string where)
    {
        if (s.AdjustHealth != 0f)
        {
            run.AdjustHealth = Math.Clamp(s.AdjustHealth, -1f, 1f);
            if (run.AdjustHealth != s.AdjustHealth)
                problems.Add(AiProblem.Of(false, where, "adjustHealth is a fraction of the maximum health, from -1 to 1: {0} is used", Num(run.AdjustHealth)));
        }
        if (s.SetHealth.HasValue)
        {
            run.SetHealth = Math.Clamp(s.SetHealth.Value, 0f, 1f);
            if (run.SetHealth != s.SetHealth.Value)
                problems.Add(AiProblem.Of(false, where, "setHealth is a fraction of the maximum health, from 0 to 1: {0} is used", Num(run.SetHealth)));
        }
        if (s.DamageTaken.HasValue)
        {
            run.DamageTaken = Math.Max(0f, s.DamageTaken.Value);
            if (s.DamageTaken.Value < 0f)
                problems.Add(AiProblem.Of(false, where, "damageTaken is negative: 0 (no damage) is used"));
            if (s.Shield && s.ShieldSeconds <= 0f)
                problems.Add(AiProblem.Of(false, where, "damageTaken is not read: the shield ignores all damage for the whole state"));
        }
        if (s.FireNow is { Count: > 0 })
        {
            var mounts = new List<int>();
            foreach (int mount in s.FireNow)
            {
                if (mount < 0) problems.Add(AiProblem.Of(false, where, "fireNow has a negative gun number: it is skipped"));
                else if (!mounts.Contains(mount)) mounts.Add(mount);
            }
            run.FireNow = mounts.ToArray();
        }
        if (s.GiveBuffs is { Count: > 0 })
        {
            var gifts = new List<AiBuffGift>();
            if (s.GiveBuffRadius < 0f)
                problems.Add(AiProblem.Of(false, where, "giveBuffRadius is negative: every player of the room gets the buffs"));
            foreach (string? name in s.GiveBuffs)
            {
                string buff = (name ?? "").Trim();
                if (buff.Length == 0)
                {
                    problems.Add(AiProblem.Of(false, where, "giveBuffs has an empty name: it is skipped"));
                    continue;
                }
                if (gifts.Any(g => g.Buff == buff)) continue;
                gifts.Add(new AiBuffGift { Buff = buff, Radius = Math.Max(0f, s.GiveBuffRadius) });
            }
            run.GiveBuffs = gifts.ToArray();
        }
        run.Sound = (s.Sound ?? "").Trim();
        run.MarkDamage = s.MarkDamage;
        if (s.ThinkTime.HasValue)
        {
            if (s.ThinkTime.Value < 0f)
                problems.Add(AiProblem.Of(false, where, "thinkTime is negative: the ways out are checked every moment"));
            // Shorter than one server tick is every tick.
            else if (s.ThinkTime.Value >= 0.05f) run.ThinkTime = s.ThinkTime.Value;
        }
    }

    // The states a random way out may go to, with the running total of their weights. Nothing usable = empty (the way out then goes to
    // its "to"). A state that does not exist is an error; a weight of 0 or less only means the state is never picked.
    private static void CompileOptions(AiTransition t, AiBrain brain, List<AiProblem> problems, string where, out int[] options, out float[] cumulative)
    {
        options = Array.Empty<int>();
        cumulative = Array.Empty<float>();
        if (t.Options == null || t.Options.Count == 0) return;
        var states = new List<int>();
        var totals = new List<float>();
        float sum = 0f;
        foreach (AiTransitionOption option in t.Options)
        {
            if (option == null) continue;
            int to = brain.IndexOf(option.To ?? "");
            if (to < 0)
            {
                problems.Add(AiProblem.Of(true, where, "a random way out goes to \"{0}\", which is not a state", option.To));
                continue;
            }
            if (!(option.Weight > 0f))
            {
                problems.Add(AiProblem.Of(false, where, "the random way out to \"{0}\" has a weight of 0 or less: it is never picked", option.To));
                continue;
            }
            sum += option.Weight;
            states.Add(to);
            totals.Add(sum);
        }
        if (states.Count == 0)
        {
            problems.Add(AiProblem.Of(false, where, "a transition has \"options\" but none of them can be picked: it goes to its \"to\" instead"));
            return;
        }
        options = states.ToArray();
        cumulative = totals.ToArray();
    }

    private static void CheckCombatCondition(AiCondition c, List<AiProblem> problems, string where)
    {
        switch (c.Type)
        {
            case "damageTaken":
            case "damageTakenPoints":
                if (c.Value <= 0f)
                    problems.Add(AiProblem.Of(false, where, "condition {0}: the value is 0 or less, so it is always true", c.Type));
                if (c.Seconds < 0f)
                    problems.Add(AiProblem.Of(false, where, "condition {0}: seconds is negative: the count starts when the state starts", c.Type));
                else if (c.Seconds > 0f && c.FromMark)
                    problems.Add(AiProblem.Of(false, where, "condition {0}: fromMark is not read when seconds is set", c.Type));
                break;
            case "playersNear":
                if (c.Value <= 0f)
                    problems.Add(AiProblem.Of(false, where, "condition playersNear: the radius is 0 or less, so nobody is ever near (with \"not\" it is always true)"));
                if (c.Count < 0)
                    problems.Add(AiProblem.Of(false, where, "condition playersNear: the count is negative: one player is used"));
                break;
            case "playerInArc":
                if (c.ArcFrom < -180f || c.ArcFrom > 180f || c.ArcTo < -180f || c.ArcTo > 180f)
                    problems.Add(AiProblem.Of(false, where, "condition playerInArc: the angles go from -180 to 180 degrees"));
                if (c.ArcFrom == 0f && c.ArcTo == 0f && c.Value <= 0f)
                    problems.Add(AiProblem.Of(false, where,
                        "condition playerInArc: no arc and no distance, so it is true whenever there is a player (hasTarget does the same)"));
                break;
        }
    }

    // What the whole brain needs once its states are compiled: does it count damage, and how far back.
    private static void FinishCombat(AiBrain brain)
    {
        foreach (AiCompiledState state in brain.States)
        {
            foreach (AiCompiledTransition t in state.Transitions)
            {
                foreach (AiCondition c in t.When)
                {
                    if (c.Type == "playersNear") brain.NeedsPlayers = true;
                    if (c.Type != "damageTaken" && c.Type != "damageTakenPoints") continue;
                    brain.NeedsDamage = true;
                    if (c.Seconds > brain.MaxDamageWindow) brain.MaxDamageWindow = c.Seconds;
                }
            }
        }
    }

    // Which player the unit goes for when several fly in its room (targetPriority, targetRadius).
    private static void CompileTargeting(AiBrainFile file, AiBrain brain, List<AiProblem> problems, string where)
    {
        brain.TargetPriority = AiTargeting.Parse(file.TargetPriority, out bool known);
        if (!known)
            problems.Add(AiProblem.Of(false, where,
                "targetPriority \"{0}\" is not one of nearest, strongestGear, lowestHealth, random: the nearest pilot is used", file.TargetPriority));
        if (float.IsNaN(file.TargetRadius) || file.TargetRadius < 0f)
        {
            problems.Add(AiProblem.Of(false, where, "targetRadius is negative: every pilot of the room counts"));
            brain.TargetRadius = 0f;
        }
        else
        {
            brain.TargetRadius = Math.Min(file.TargetRadius, 5000f);
        }
        if (file.TargetRadius > 0f && brain.TargetPriority == AiTargetPriority.Nearest)
            problems.Add(AiProblem.Of(false, where, "targetRadius is set but targetPriority is nearest: it is not read"));
    }

    // The resistance ladder of the brain: steps sorted by players, the same number twice keeps the last. A bad step is reported and left out.
    private static void CompileCrowd(AiBrainFile file, AiBrain brain, List<AiProblem> problems, string where)
    {
        AiCrowdResistance? crowd = file.CrowdResistance;
        if (crowd == null) return;
        if (crowd.Steps == null || crowd.Steps.Count == 0)
        {
            problems.Add(AiProblem.Of(false, where, "crowdResistance has no steps: it does nothing"));
            return;
        }
        brain.CrowdRadius = crowd.Radius > 0f ? crowd.Radius : 30f;
        if (crowd.Radius < 0f) problems.Add(AiProblem.Of(false, where, "crowdResistance: the radius is negative, 30 is used"));
        var steps = new SortedDictionary<int, float>();
        foreach (AiCrowdStep? step in crowd.Steps)
        {
            if (step == null) continue;
            if (step.Players < 1)
            {
                problems.Add(AiProblem.Of(false, where, "crowdResistance: a step needs at least 1 player, {0} is skipped", step.Players));
                continue;
            }
            if (step.DamageTaken < 0f) problems.Add(AiProblem.Of(false, where, "crowdResistance: damageTaken is negative at {0} players: 0 is used", step.Players));
            steps[step.Players] = Math.Max(0f, step.DamageTaken);
        }
        brain.CrowdPlayers = steps.Keys.ToArray();
        brain.CrowdShare = steps.Values.ToArray();
        if (brain.CrowdPlayers.Length > 0) brain.NeedsPlayers = true;
    }

    private static void CheckMoveCombat(List<AiProblem> problems, string where, AiMove move)
    {
        if (move.MinSpeed < 0f) problems.Add(AiProblem.Of(false, where, "negative minSpeed: there is no floor"));
        else if (move.MinSpeed > 0f && move.TopSpeed > 0f && move.MinSpeed > move.TopSpeed)
            problems.Add(AiProblem.Of(false, where, "minSpeed is above topSpeed: topSpeed is used"));
        if (move.Avoidance is < 0f) problems.Add(AiProblem.Of(false, where, "negative avoidance: 0 (no push away from other units) is used"));
        if (move.TurnRate < 0f) problems.Add(AiProblem.Of(false, where, "negative turnRate: the turn rate of the unit is used"));
    }
}
