namespace SteambirdsAi;

// The links of a formation file (shield, signal, kill, heal, state) read one tick at a time: what each piece should be told or made to
// do. The same code runs in the server and in the simulator of the launcher. (Moved out of FormationMotion.cs on 22/12/2026, with the
// allocations of its tick taken out: it runs for every formation at 20 Hz, so it uses loops and reused lists, not iterators and lambdas.)

// One living (or just-dead) piece the link rules can see.
public sealed class FormationActor
{
    public string Id = "";
    public string Role = "";
    public int RoleOrder;
    public bool Alive = true;
    public bool IsLeader;
    public float HealthFraction = 1f;
    // Set by a previous "unshield": a shield link no longer covers this piece.
    public bool ShieldSuppressed;
    // The leader only: the id of the state its AI is in (the leaderState condition of a link).
    public string AiState = "";
    // Place in the chain behind the leader (0 = the piece right behind it, 1 = the next...). -1 = not a chain piece (the leader too:
    // it is the head of the chain). The killBehind action reads it.
    public int ChainIndex = -1;
}

// What to do to one piece this tick.
public sealed class FormationOrder
{
    public string ActorId = "";
    public bool Shield;
    public string Effect = "";
    public bool ClearShield;
    public bool Kill;
    public float HealFraction;
    // With Kill: seconds to wait before it, and the most when the piece rolls its own time (FormationDo.Delay, DelayMax).
    public float Delay, DelayMax;

    // The wait this order asks for, "roll" being a number from 0 to 1.
    public float Wait(double roll) => DelayMax > Delay ? Delay + (DelayMax - Delay) * (float)roll : Delay;
    // Not for one piece: the formation goes to this state (FormationClock.GoTo). Empty otherwise.
    public string State = "";
    // The piece is told this word this tick (a signal link): its AI reads it with "signaled". Empty otherwise.
    public string Signal = "";
}

public static class FormationRules
{
    // The lists a call fills and reads again at once (the pieces a link names, the pieces that make a link fire). One set per thread, since
    // the server and the simulator run on different ones; Evaluate never calls itself.
    private sealed class Scratch
    {
        public readonly List<FormationActor> Targets = new List<FormationActor>();
        public readonly List<FormationActor> Causes = new List<FormationActor>();
    }

    [ThreadStatic] private static Scratch? scratch;

    // state is the id of the state the formation is in ("" when it has none): a link with InState only counts in those.
    public static void Evaluate(FormationFile file, IReadOnlyList<FormationActor> actors, HashSet<string> seenAlive,
        HashSet<string> fired, List<FormationOrder> into, string state = "")
    {
        for (int i = 0; i < actors.Count; i++)
            if (actors[i].Alive) seenAlive.Add(actors[i].Id);

        // No links, nothing to say (most formations are only a shape).
        List<FormationLink>? links = file.Links;
        if (links == null || links.Count == 0) return;
        Scratch work = scratch ??= new Scratch();
        List<FormationActor> targets = work.Targets;

        // Shields hold while their link counts: one order per piece, and when two links shield the same piece the later one names the
        // effect (the order keeps the place of the first).
        int shieldFrom = into.Count;
        foreach (FormationLink link in links)
        {
            if (link.Shield == null || link.Shield.Count == 0 || !Counts(link, state) || !Holds(link, actors)) continue;
            targets.Clear();
            CollectTargets(link.Shield, actors, null, targets);
            foreach (FormationActor actor in targets)
            {
                if (!actor.Alive || actor.ShieldSuppressed) continue;
                string effect = (link.Effect ?? "").Trim();
                FormationOrder? have = null;
                for (int i = shieldFrom; i < into.Count; i++)
                {
                    if (into[i].Shield && string.Equals(into[i].ActorId, actor.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        have = into[i];
                        break;
                    }
                }
                if (have != null) have.Effect = effect;
                else into.Add(new FormationOrder { ActorId = actor.Id, Shield = true, Effect = effect });
            }
        }

        // Signals hold like shields: the pieces are told the word for as long as the link counts. The caller clears what each piece
        // was told before and takes these.
        foreach (FormationLink link in links)
        {
            string word = (link.Signal ?? "").Trim();
            if (word.Length == 0 || link.To == null || !Counts(link, state) || !Holds(link, actors)) continue;
            targets.Clear();
            CollectTargets(link.To, actors, null, targets);
            foreach (FormationActor actor in targets)
                if (actor.Alive) into.Add(new FormationOrder { ActorId = actor.Id, Signal = word });
        }

        int linkIndex = 0;
        foreach (FormationLink link in links)
        {
            int index = linkIndex++;
            if (link.When == null || link.Do == null || link.Do.Kind.Length == 0) continue;
            bool counts = Counts(link, state);
            // Outside its states a health line waits (it is still true later), while a death is over: it is not heard afterwards.
            if (!counts && string.IsNullOrWhiteSpace(link.When.Died)) continue;
            List<FormationActor> causes = work.Causes;
            causes.Clear();
            CollectCauses(link.When, actors, seenAlive, causes);
            foreach (FormationActor cause in causes)
            {
                string key = index + "|" + cause.Id;
                if (!fired.Add(key) || !counts) continue;
                Apply(link.Do, cause, actors, into, targets);
            }
        }
    }

    private static bool Counts(FormationLink link, string state)
    {
        List<string>? only = link.InState;
        if (only == null || only.Count == 0) return true;
        foreach (string s in only)
            if (state.Equals((s ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool Holds(FormationLink link, IReadOnlyList<FormationActor> actors)
    {
        if (!string.IsNullOrWhiteSpace(link.WhileAlive))
        {
            FormationActor? who = Find(actors, link.WhileAlive!);
            return who != null && who.Alive;
        }
        if (link.WhileAnyAlive != null && link.WhileAnyAlive.Count > 0)
        {
            foreach (string id in link.WhileAnyAlive)
            {
                FormationActor? who = Find(actors, id);
                if (who != null && who.Alive) return true;
            }
            return false;
        }
        if (!string.IsNullOrWhiteSpace(link.WhileRole))
        {
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].Alive && actors[i].Role.Equals(link.WhileRole, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        return true;
    }

    // The pieces that make a link fire this tick (one for a named piece or a health line, any number for "any"), added to "into" in order.
    private static void CollectCauses(FormationWhen when, IReadOnlyList<FormationActor> actors, HashSet<string> seenAlive, List<FormationActor> into)
    {
        if (!string.IsNullOrWhiteSpace(when.LeaderState))
        {
            string wanted = when.LeaderState!.Trim();
            for (int i = 0; i < actors.Count; i++)
            {
                FormationActor a = actors[i];
                if (a.IsLeader && a.Alive && a.AiState.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                {
                    into.Add(a);
                    break;
                }
            }
            return;
        }
        if (!string.IsNullOrWhiteSpace(when.Died))
        {
            if (when.Died!.Trim().Equals(FormationWhen.AnyPiece, StringComparison.OrdinalIgnoreCase))
            {
                // Every piece that died (each one fires the link once).
                for (int i = 0; i < actors.Count; i++)
                    if (!actors[i].Alive && seenAlive.Contains(actors[i].Id)) into.Add(actors[i]);
                return;
            }
            FormationActor? who = Find(actors, when.Died!);
            if (who != null && !who.Alive && seenAlive.Contains(who.Id)) into.Add(who);
            return;
        }
        if (when.HealthBelow.HasValue)
        {
            float line = when.HealthBelow.Value > 1f ? when.HealthBelow.Value / 100f : when.HealthBelow.Value;
            bool byMember = !string.IsNullOrWhiteSpace(when.Member);
            bool byRole = !byMember && !string.IsNullOrWhiteSpace(when.Role);
            // The living piece (of that member or role) with the lowest place in its role; the first listed when two share it.
            FormationActor? first = null;
            for (int i = 0; i < actors.Count; i++)
            {
                FormationActor a = actors[i];
                if (!a.Alive) continue;
                if (byMember && !a.Id.Equals(when.Member, StringComparison.OrdinalIgnoreCase)) continue;
                if (byRole && !a.Role.Equals(when.Role, StringComparison.OrdinalIgnoreCase)) continue;
                if (first == null || a.RoleOrder < first.RoleOrder) first = a;
            }
            if (first != null && first.HealthFraction <= line) into.Add(first);
        }
    }

    private static void Apply(FormationDo action, FormationActor cause, IReadOnlyList<FormationActor> actors, List<FormationOrder> into,
        List<FormationActor> targets)
    {
        string kind = action.Kind.Trim().ToLowerInvariant();
        if (kind == "state")
        {
            into.Add(new FormationOrder { State = action.Target.Trim() });
            return;
        }
        if (kind == "killall")
        {
            for (int i = 0; i < actors.Count; i++)
            {
                FormationActor actor = actors[i];
                if (!actor.Alive || actor.Id.Equals(cause.Id, StringComparison.OrdinalIgnoreCase)) continue;
                into.Add(Death(actor, action));
            }
            return;
        }
        if (kind == "killbehind")
        {
            // The chain breaks where the piece fell: only the pieces behind it die (the Catipede's segments). The leader is the head of
            // the chain, so its death takes every chain piece. A piece that is not in a chain breaks nothing.
            if (cause.ChainIndex < 0 && !cause.IsLeader) return;
            for (int i = 0; i < actors.Count; i++)
            {
                FormationActor actor = actors[i];
                if (!actor.Alive || actor.ChainIndex <= cause.ChainIndex) continue;
                into.Add(Death(actor, action));
            }
            return;
        }
        targets.Clear();
        CollectTarget(action.Target, actors, cause, targets);
        foreach (FormationActor actor in targets)
        {
            if (kind == "unshield") into.Add(new FormationOrder { ActorId = actor.Id, ClearShield = true });
            else if (kind == "heal" && actor.Alive)
            {
                float amount = action.Amount <= 0f ? 0.25f : action.Amount > 1f ? action.Amount / 100f : action.Amount;
                into.Add(new FormationOrder { ActorId = actor.Id, HealFraction = amount });
            }
        }
    }

    private static FormationOrder Death(FormationActor actor, FormationDo action) => new FormationOrder
    {
        ActorId = actor.Id, Kill = true, ClearShield = true, Delay = Math.Max(0f, action.Delay), DelayMax = Math.Max(0f, action.DelayMax)
    };

    // The pieces the names stand for, added to "into" in order.
    private static void CollectTargets(List<string> names, IReadOnlyList<FormationActor> actors, FormationActor? cause, List<FormationActor> into)
    {
        foreach (string raw in names) CollectTarget(raw, actors, cause, into);
    }

    // "leader", an id, "next" (needs the piece that triggered the link), or "role:<name>".
    private static void CollectTarget(string? raw, IReadOnlyList<FormationActor> actors, FormationActor? cause, List<FormationActor> into)
    {
        string name = (raw ?? "").Trim();
        if (name.Length == 0) return;
        if (name.Equals("next", StringComparison.OrdinalIgnoreCase) && cause != null)
        {
            // The living piece of the same role with the lowest place after the cause's; the first listed when two share it.
            FormationActor? next = null;
            for (int i = 0; i < actors.Count; i++)
            {
                FormationActor a = actors[i];
                if (!a.Alive || !a.Role.Equals(cause.Role, StringComparison.OrdinalIgnoreCase) || a.RoleOrder <= cause.RoleOrder) continue;
                if (next == null || a.RoleOrder < next.RoleOrder) next = a;
            }
            if (next != null) into.Add(next);
            return;
        }
        if (name.StartsWith("role:", StringComparison.OrdinalIgnoreCase))
        {
            ReadOnlySpan<char> role = name.AsSpan(5);
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].Role.AsSpan().Equals(role, StringComparison.OrdinalIgnoreCase)) into.Add(actors[i]);
            return;
        }
        FormationActor? found = Find(actors, name);
        if (found != null) into.Add(found);
    }

    private static FormationActor? Find(IReadOnlyList<FormationActor> actors, string id)
    {
        if (id.Equals("leader", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].IsLeader) return actors[i];
            return null;
        }
        for (int i = 0; i < actors.Count; i++)
            if (actors[i].Id.Equals(id, StringComparison.OrdinalIgnoreCase)) return actors[i];
        return null;
    }
}
