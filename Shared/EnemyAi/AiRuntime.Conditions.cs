namespace SteambirdsAi;

// The running AI: when a transition's condition is met, and the lock on a player.
public sealed partial class AiRuntime
{
    // The player conditions of a transition: the ones that look at where a player is.
    private static bool IsAboutPlayer(string type) => type is "playerWithin" or "playerBeyond" or "hasTarget" or "facingTarget" or "turned" or "playerInArc";

    // True when the conditions of a transition are met. aboutPlayer: only the conditions about a player, or only the others (null = all).
    private bool Met(AiCompiledTransition tr, int index, in AiSense s, float dist, bool? aboutPlayer)
    {
        for (int c = 0; c < tr.When.Length; c++)
        {
            if (aboutPlayer.HasValue && IsAboutPlayer(tr.When[c].Type) != aboutPlayer.Value) continue;
            if (!Evaluate(tr.When[c], rolled[index][c], s, dist)) return false;
        }
        if (!aboutPlayer.HasValue) UseWords(tr, s);
        return true;
    }

    // Whether one condition of a way out of the current state holds for what the unit senses, by the rule the transitions themselves use.
    // For a display (the simulator's "Ways out" box): it changes nothing and rolls no dice, so "chance" is never said to hold.
    public bool Holds(int transition, int condition, in AiSense s)
    {
        if (transition < 0 || transition >= State.Transitions.Length) return false;
        AiCondition[] when = State.Transitions[transition].When;
        if (condition < 0 || condition >= when.Length || when[condition].Type == "chance") return false;
        float dist = s.HasTarget ? AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY) : float.MaxValue;
        return Evaluate(when[condition], Rolled(transition, condition), s, dist);
    }

    // A transition into a state with lockTarget: any live player may be the one that meets the conditions, the nearest first, and one
    // player has to meet them all. That player becomes the target, so the state that starts locks on them. The other conditions (time,
    // health, chance) do not depend on the player and are read once.
    private bool MetByAPlayer(AiCompiledTransition tr, int index, ref AiSense s, ref float dist)
    {
        if (!Met(tr, index, s, dist, false)) return false;
        if (Met(tr, index, s, dist, true)) return true;
        if (s.Players == null) return false;
        float best = float.MaxValue;
        AiSense found = s;
        foreach (AiPlayerSense player in s.Players)
        {
            float d = AiMath.Distance(s.X, s.Y, player.X, player.Y);
            if (d >= best) continue;
            AiSense seen = s;
            LookAt(ref seen, player);
            if (!Met(tr, index, seen, d, true)) continue;
            best = d;
            found = seen;
        }
        if (best == float.MaxValue) return false;
        s = found;
        dist = best;
        return true;
    }

    private static void LookAt(ref AiSense s, in AiPlayerSense player)
    {
        s.HasTarget = true;
        s.TargetKey = player.Key;
        s.TargetX = player.X;
        s.TargetY = player.Y;
        s.TargetVX = player.VX;
        s.TargetVY = player.VY;
    }

    // Before a tick: a state with lockTarget looks at its player, not at the one the caller picked. A locked player who is gone is no
    // target at all for this tick; on the next one the state, when it still runs, locks on the player the caller picks (the nearest).
    private void HoldLock(ref AiSense s)
    {
        if (!State.LockTarget)
        {
            LockedPlayer = null;
            return;
        }
        if (LockedPlayer == null)
        {
            if (s.HasTarget) LockedPlayer = s.TargetKey;
            return;
        }
        if (s.HasTarget && s.TargetKey == LockedPlayer.Value) return;
        if (s.Players != null)
        {
            foreach (AiPlayerSense player in s.Players)
            {
                if (player.Key != LockedPlayer.Value) continue;
                LookAt(ref s, player);
                return;
            }
        }
        LockedPlayer = null;
        s.HasTarget = false;
    }

    private bool Evaluate(AiCondition c, float value, in AiSense s, float dist)
    {
        bool result;
        switch (c.Type)
        {
            case "always":
                result = true;
                break;
            case "timeInState":
                result = s.Now - enteredAt >= value - 0.001;
                break;
            case "playerWithin":
                result = s.HasTarget && dist <= value;
                break;
            case "playerBeyond":
                result = s.HasTarget && dist > value;
                break;
            case "outsideRoom":
                result = s.HasRoom && s.RoomOutside > Math.Max(0f, value);
                break;
            case "routeDone":
                result = s.RouteDone;
                break;
            case "outsideArena":
                result = s.ArenaOutside >= value;
                break;
            case "summonerWithin":
                result = s.HasSummoner && AiMath.Distance(s.X, s.Y, s.SummonerX, s.SummonerY) <= value;
                break;
            case "summonerBeyond":
                result = s.HasSummoner && AiMath.Distance(s.X, s.Y, s.SummonerX, s.SummonerY) > value;
                break;
            case "hasTarget":
                result = s.HasTarget;
                break;
            case "healthBelow":
                result = s.HealthFraction <= value;
                break;
            case "healthAbove":
                result = s.HealthFraction >= value;
                break;
            case "recentlyHit":
                result = s.LastHitAt >= 0 && s.Now - s.LastHitAt <= value;
                break;
            case "recentlyHealed":
                result = s.LastHealedAt > 0 && s.Now - s.LastHealedAt <= value;
                break;
            case "hitInState":
                // Strictly after the state started, so the hit that caused this entry does not fire the transition again
                // on the same tick (LastHitAt and enteredAt are the same "now").
                result = s.LastHitAt > enteredAt;
                break;
            case "damageTaken":
                result = DamageCounted(c, true, s.Now) >= value - 0.000001;
                break;
            case "damageTakenPoints":
                result = DamageCounted(c, false, s.Now) >= value - 0.000001;
                break;
            case "playerInArc":
                result = InArc(c, s, dist);
                break;
            case "playersNear":
                result = PlayersNear(c, s, dist) >= Math.Max(1, c.Count);
                break;
            case "facingTarget":
                result = s.HasTarget &&
                    Math.Abs(AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY))) <= value;
                break;
            case "turned":
                // Pointing where the state wants it to point (a hold with a facing): the heading it picked, away from the player, or
                // the player. Without a heading of its own it is the same as facingTarget.
                if (!float.IsNaN(wantedHeading)) result = Math.Abs(AiMath.AngleDifference(s.Rot, wantedHeading)) <= value;
                else result = s.HasTarget && Math.Abs(AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY))) <= value;
                break;
            case "summonerInState":
                result = s.HasSummoner && c.State.Length > 0 && string.Equals(s.SummonerState ?? "", c.State, StringComparison.Ordinal);
                break;
            case "summonInState":
                result = c.State.Length > 0 && s.SummonInState != null && s.SummonInState(c.Unit, c.State);
                break;
            case "summonerDead":
                result = s.SummonerDied;
                break;
            case "signaled":
                result = c.Signal.Length > 0 && s.Signals != null && s.Signals.Contains(c.Signal);
                break;
            case "summonsAtMost":
            {
                int alive = s.SummonsAlive;
                if ((c.Unit.Length > 0 || c.Role.Length > 0) && s.CountMatching != null) alive = s.CountMatching(c.Unit, c.Role);
                result = alive <= value;
                break;
            }
            case "legsDone":
                result = legsDone >= value;
                break;
            case "visited":
                // That state of this AI has started at least once in the unit's life (a breakpoint that must run only once).
                result = statesStarted.Contains((c.State ?? "").Trim());
                break;
            case "siblingWithin":
                result = (s.SiblingDistance?.Invoke((c.Unit ?? "").Trim()) ?? float.MaxValue) <= value;
                break;
            case "siblingsAtMost":
                result = (s.CountSiblings?.Invoke((c.Unit ?? "").Trim()) ?? 0) <= value;
                break;
            case "chance":
                // Probability per second, whatever the tick length.
                result = rng.NextDouble() < 1.0 - Math.Exp(-Math.Max(0f, value) * Math.Max(0f, s.Dt));
                break;
            default:
                result = EvaluateWorld(c, value, s);
                break;
        }
        return c.Not ? !result : result;
    }
}
