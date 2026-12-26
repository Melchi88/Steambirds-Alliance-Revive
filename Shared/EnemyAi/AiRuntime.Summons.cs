namespace SteambirdsAi;

// The running AI: queuing and arming the summons of a state.
public sealed partial class AiRuntime
{
    // False = the line waits for the player to be where it wants one (AiSummonEntry.NeedsPlayer): the caller leaves it due.
    private bool QueueSummon(AiSummonEntry line, in AiSense s)
    {
        if ((line.Unit.Length == 0 && !AiSummonEntry.IsMemberPlace(line.Place)) || line.Count <= 0) return true;
        if (line.NeedsPlayer && !PlayerFits(line, s)) return false;
        if (line.Max > 0 && cleanSlate?.DespawnsSummon(line.Unit) != true)
        {
            int alive = s.CountMatching != null ? s.CountMatching(line.Unit, line.Role) : s.SummonsAlive;
            if (alive >= line.Max) return true;
        }
        Out.Summons.Add(AiSummonOrder.From(line));
        return true;
    }

    private static bool PlayerFits(AiSummonEntry line, in AiSense s) =>
        s.HasTarget && line.PlayerFits(AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY),
            AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY)));

    // One clock per summon line. A line with KeepTimer keeps the time it already chose: coming back does not summon
    // until that time, and time spent in another state still counts. The first entry still summons at once.
    private void ArmSummons(AiCompiledState state, double now, in AiSense s)
    {
        summonAt = new double[state.Summons.Length];
        SummonMemory? memory = null;
        if (!HasKeptSummonClock(state)) summonMemory.Remove(state.Id);
        else if (!summonMemory.TryGetValue(state.Id, out memory) || memory.Next.Length != state.Summons.Length)
        {
            memory = new SummonMemory(state.Summons.Length);
            summonMemory[state.Id] = memory;
        }

        for (int i = 0; i < state.Summons.Length; i++)
        {
            AiSummonEntry line = state.Summons[i];
            // A corner line waits for a steps move to finish a straight step. It is not part of the state's clock.
            if (AiSummonEntry.IsCorner(line.On))
            {
                summonAt[i] = double.MaxValue;
                continue;
            }

            if (line.Timer.Length > 0 && line.Delay > 0f)
            {
                // A delayed line starts its shared timer over: it and the lines of that name in the next states summon when it runs out.
                summonAt[i] = now + line.Delay;
                sharedTimers[line.Timer] = summonAt[i];
                continue;
            }
            if (line.Timer.Length > 0)
            {
                // Due or never started: summon now and start the interval again. Otherwise wait for the time another state chose.
                if (!sharedTimers.TryGetValue(line.Timer, out summonAt[i]) || now + 0.001 >= summonAt[i])
                {
                    summonAt[i] = !QueueSummon(line, s) ? now : line.Every > 0f ? now + line.Every : double.MaxValue;
                    sharedTimers[line.Timer] = summonAt[i];
                }
                continue;
            }

            if (line.KeepTimer && memory != null && memory.Started[i])
            {
                summonAt[i] = memory.Next[i];
                // Already due, including a visit that ends before the next tick: summon once and start the interval again.
                if (line.Every > 0f && now + 0.001 >= summonAt[i])
                {
                    summonAt[i] = QueueSummon(line, s) ? now + line.Every : now;
                }
            }
            else if (line.Delay > 0f)
            {
                // The first summon waits; then "every" goes on from it (Compute).
                summonAt[i] = now + line.Delay;
            }
            else
            {
                summonAt[i] = !QueueSummon(line, s) ? now : line.Every > 0f ? now + line.Every : double.MaxValue;
            }

            if (memory == null) continue;
            if (line.KeepTimer)
            {
                memory.Started[i] = true;
                memory.Next[i] = summonAt[i];
            }
            else memory.Started[i] = false;
        }
    }

    private static bool HasKeptSummonClock(AiCompiledState state)
    {
        for (int i = 0; i < state.Summons.Length; i++)
            if (state.Summons[i].KeepTimer && !AiSummonEntry.IsCorner(state.Summons[i].On)) return true;
        return false;
    }

    private void StoreSummonClock(AiCompiledState state, int index)
    {
        if (state.Summons[index].Timer.Length > 0)
        {
            sharedTimers[state.Summons[index].Timer] = summonAt[index];
            return;
        }
        if (!state.Summons[index].KeepTimer || AiSummonEntry.IsCorner(state.Summons[index].On)) return;
        if (!summonMemory.TryGetValue(state.Id, out SummonMemory? memory) || index >= memory.Next.Length) return;
        memory.Started[index] = true;
        memory.Next[index] = summonAt[index];
    }
}
