using System.Text.Json;

namespace SteambirdsAi;

// The AI library: Compile, which turns a brain file into the brain the runtime runs.
public sealed partial class AiLibrary
{
    // Checks a brain and turns it into something that runs. Returns null when it cannot work (no states, no valid first state).
    public static AiBrain? Compile(string id, AiBrainFile file, Func<string, AiBehaviorFile?> behaviors, List<AiProblem>? problems = null)
    {
        problems ??= new List<AiProblem>();
        string where = "brain " + id;
        List<AiStateFile> states = (file.States ?? new List<AiStateFile>()).Where(s => s != null).ToList();
        states.AddRange(IncludedStates(file, behaviors, states, problems, where));
        if (states.Count == 0)
        {
            problems.Add(AiProblem.Of(true, where, "has no states"));
            return null;
        }

        var ids = new HashSet<string>(AiCatalog.StateIdComparer);
        foreach (AiStateFile state in states)
        {
            if (string.IsNullOrWhiteSpace(state.Id)) problems.Add(AiProblem.Of(true, where, "a state has no id"));
            else if (!ids.Add(state.Id.Trim())) problems.Add(AiProblem.Of(true, where, "two states are called \"{0}\" (case is ignored)", state.Id));
        }

        // Behaviors embedded in the file: only this AI's states see them, and they win over a behavior file with the same id.
        var embedded = new Dictionary<string, AiBehaviorFile>(StringComparer.OrdinalIgnoreCase);
        foreach (AiBehaviorFile own in (file.Behaviors ?? new List<AiBehaviorFile>()).Where(b => b != null))
        {
            string ownId = AiCatalog.CleanId(own.Id ?? "");
            if (ownId.Length == 0) problems.Add(AiProblem.Of(true, where, "an embedded behavior has no id"));
            else if (behaviors(ownId) != null)
                problems.Add(AiProblem.Of(true, where, "the embedded behavior \"{0}\" has the id of a file of the behaviors folder: name it \"{1}_<name>\"", ownId, id));
            else if (!embedded.TryAdd(ownId, own)) problems.Add(AiProblem.Of(true, where, "two embedded behaviors are called \"{0}\"", ownId));
            else problems.AddRange(CheckBehavior(id + "/" + ownId, own));
        }
        Func<string, AiBehaviorFile?> sharedBehaviors = behaviors;
        behaviors = name => embedded.TryGetValue(AiCatalog.CleanId(name), out AiBehaviorFile? hit) ? hit : sharedBehaviors(name);

        var brain = new AiBrain
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(file.Name) ? id : file.Name,
            Formation = (file.Formation ?? "").Trim(),
            KillSummonsOnDeath = file.KillSummonsOnDeath,
            KillSummonsAfter = Math.Max(0f, file.KillSummonsAfter),
            KillSummonsAfterMax = Math.Max(0f, file.KillSummonsAfterMax),
            ComesAlone = file.ComesAlone,
            DeathSummons = CompileDeathSummons(file, problems, where),
            DeathGuns = AiDeathGuns.Clean(file.DeathGuns),
            DeathBark = (file.DeathBark ?? "").Trim(),
            DeathBarkPortrait = (file.DeathBarkPortrait ?? "").Trim(),
            ExplodeOnDespawn = file.ExplodeOnDespawn,
            HomeLimit = float.IsFinite(file.HomeLimit) ? Math.Max(0f, file.HomeLimit) : 0f,
            FirstShotDelay = file.FirstShotDelay.HasValue ? Math.Max(0f, file.FirstShotDelay.Value) : null,
            DurationSeconds = Math.Max(0f, file.DurationSeconds),
            LoopEffect = (file.LoopEffect ?? "").Trim(),
            LoopEffectEvery = file.LoopEffectEvery is > 0f ? Math.Max(0.1f, file.LoopEffectEvery.Value) : 1f,
            LoopEffectX = file.LoopEffectX,
            LoopEffectY = file.LoopEffectY,
            ExcludeFromRoomClear = file.ExcludeFromRoomClear
        };
        if (file.KillSummonsAfter < 0f) problems.Add(AiProblem.Of(false, where, "killSummonsAfter is negative: 0 (at once) is used"));
        if (file.KillSummonsAfterMax != 0f && file.KillSummonsAfterMax < Math.Max(0f, file.KillSummonsAfter))
            problems.Add(AiProblem.Of(false, where, "killSummonsAfterMax is under killSummonsAfter: every summon dies after killSummonsAfter"));
        if (file.FirstShotDelay < 0f) problems.Add(AiProblem.Of(false, where, "firstShotDelay is negative: 0 (at once) is used"));
        if (file.DurationSeconds < 0f) problems.Add(AiProblem.Of(false, where, "durationSeconds is negative: 0 (the unit lives on) is used"));
        if (file.LoopEffectEvery is <= 0f) problems.Add(AiProblem.Of(false, where, "loopEffectEvery is not above 0: 1 second is used"));
        if (file.DeathGuns != null && file.DeathGuns.Any(g => g < 0)) problems.Add(AiProblem.Of(false, where, "deathGuns has a negative gun number: it is skipped"));
        if (brain.DeathBarkPortrait.Length > 0 && brain.DeathBark.Length == 0) problems.Add(AiProblem.Of(false, where, "deathBarkPortrait without a deathBark shows nothing"));
        brain.States = new AiCompiledState[states.Count];
        for (int i = 0; i < states.Count; i++)
        {
            AiStateFile s = states[i];
            string stateWhere = where + ", state " + s.Id;
            var run = new AiCompiledState
            {
                Id = s.Id ?? "",
                BehaviorId = s.Behavior ?? "",
                SelfDestruct = s.SelfDestruct,
                BlastKills = (s.BlastKills ?? "").Trim(),
                BlastRadius = Math.Max(0f, s.BlastRadius),
                NoDeathGuns = s.NoDeathGuns,
                LockTarget = s.LockTarget,
                Despawn = s.Despawn,
                DespawnSummons = s.DespawnSummons,
                DespawnSummonsUnit = s.DespawnSummons ? (s.DespawnSummonsUnit ?? "").Trim() : "",
                Heal = Math.Clamp(s.Heal, 0f, 1f),
                Message = s.Message ?? "",
                Bark = s.Bark ?? "",
                BarkBy = (s.BarkBy ?? "").Trim(),
                Emote = AiCatalog.EmoteId(s.Emote),
                Summons = CompileSummons(s, problems, stateWhere),
                SummonType = "",
                SummonCount = 1,
                SummonEvery = 0f,
                SummonMax = 0,
                Shield = s.Shield,
                ShieldSeconds = Math.Max(0f, s.ShieldSeconds),
                ShieldEffect = (s.ShieldEffect ?? "").Trim(),
                Becomes = (s.Becomes ?? "").Trim(),
                BecomesAi = (s.BecomesAi ?? "").Trim(),
                BecomesState = (s.BecomesState ?? "").Trim(),
                Effect = (s.Effect ?? "").Trim(),
                Effect2 = (s.Effect2 ?? "").Trim(),
                ClearEffect = s.ClearEffect,
                Warning = (s.Warning ?? "").Trim(),
                WarningEvery = s.WarningEvery <= 0f ? 0f : Math.Max(0.1f, s.WarningEvery),
                WarningOnCorner = AiSummonEntry.IsCorner(s.WarningOn),
                Trail = SteambirdsShared.EngineTrails.Canonical(s.Trail ?? ""),
                Homing = string.Equals(s.Homing?.Trim(), "on", StringComparison.OrdinalIgnoreCase) ? true
                    : string.Equals(s.Homing?.Trim(), "off", StringComparison.OrdinalIgnoreCase) ? false : null
            };
            if (s.Heal < 0f || s.Heal > 1f)
                problems.Add(AiProblem.Of(false, stateWhere,
                    "heal is a fraction of the maximum health, from 0 to 1: {0} is used", run.Heal.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            CompileCombat(s, run, problems, stateWhere);
            CompileLook(s, run, problems, stateWhere);
            if ((s.Trail ?? "").Trim().Length > 0 && run.Trail.Length == 0)
                problems.Add(AiProblem.Of(false, stateWhere, "trail \"{0}\" is not an engine plume (darkSmoke or darkSmokeSlow): nothing is played", (s.Trail ?? "").Trim()));
            if (!AiCatalog.IsWarningTime(s.WarningOn))
                problems.Add(AiProblem.Of(false, stateWhere, "warningOn \"{0}\" is neither empty nor corner: the warning plays on its timer", (s.WarningOn ?? "").Trim()));
            if (run.BarkBy.Length > 0 && run.Bark.Length == 0)
                problems.Add(AiProblem.Of(false, stateWhere, "barkBy without a bark says nothing"));
            if (run.NoDeathGuns && !run.SelfDestruct)
                problems.Add(AiProblem.Of(false, stateWhere, "noDeathGuns is only read in a state that blows the unit up (selfDestruct)"));
            if (run.BlastKills.Length > 0 && !run.SelfDestruct)
                problems.Add(AiProblem.Of(false, stateWhere, "blastKills is only read in a state that blows the unit up (selfDestruct)"));
            else if (run.BlastKills.Length > 0 && run.BlastRadius <= 0f)
                problems.Add(AiProblem.Of(false, stateWhere, "blastKills without a blastRadius destroys nothing"));
            if (run.Emote.Length > 0 && AiCatalog.Emote(run.Emote) == null)
                problems.Add(AiProblem.Of(false, stateWhere,
                    "emote \"{0}\" is not an icon of the list: the game shows nothing unless it has a quick chat with that id", run.Emote));
            if (run.Summons.Length > 0)
            {
                run.SummonType = run.Summons[0].Unit;
                run.SummonCount = run.Summons[0].Count;
                run.SummonEvery = run.Summons[0].Every;
                run.SummonMax = run.Summons[0].Max;
            }

            AiMove? move = s.Move;
            AiFire? fire = s.Fire;
            AiContact? contact = s.Contact;
            if (!string.IsNullOrWhiteSpace(s.Behavior))
            {
                AiBehaviorFile? behavior = behaviors(s.Behavior!);
                if (behavior == null)
                    problems.Add(AiProblem.Of(true, stateWhere, "uses the behavior \"{0}\", which does not exist", s.Behavior));
                else
                {
                    move = behavior.Move;
                    fire = behavior.Fire;
                    contact = behavior.Contact;
                    CheckMove(problems, stateWhere + " (behavior " + s.Behavior + ")", move);
                }
            }
            else
            {
                CheckMove(problems, stateWhere, move);
            }
            CheckFire(problems, stateWhere, fire);
            run.Actions = CompileActions(s, problems, stateWhere);

            run.Move = move ?? new AiMove { Mode = "hold" };
            if (!AiCatalog.IsMoveMode(run.Move.Mode)) run.Move = new AiMove { Mode = "hold" };
            run.Fire = fire ?? new AiFire();
            run.Contact = contact ?? new AiContact();
            brain.States[i] = run;
        }

        for (int i = 0; i < states.Count; i++)
        {
            AiStateFile s = states[i];
            var list = new List<AiCompiledTransition>();
            foreach (AiTransition t in s.Transitions ?? new List<AiTransition>())
            {
                if (t == null) continue;
                int to = brain.IndexOf(t.To ?? "");
                // A random way out: it names its states in "options", and "to" is not read.
                CompileOptions(t, brain, problems, where + ", state " + s.Id, out int[] options, out float[] cumulative);
                if (options.Length > 0) to = options[0];
                else if (to < 0)
                {
                    problems.Add(AiProblem.Of(true, where + ", state " + s.Id, "a transition goes to \"{0}\", which is not a state", t.To));
                    continue;
                }
                var conditions = new List<AiCondition>();
                foreach (AiCondition c in t.When ?? new List<AiCondition>())
                {
                    if (c == null) continue;
                    if (!AiCatalog.IsConditionType(c.Type))
                    {
                        problems.Add(AiProblem.Of(true, where + ", state " + s.Id, "unknown condition \"{0}\"", c.Type));
                        continue;
                    }
                    if (c.Max.HasValue && c.Max.Value < c.Value)
                        problems.Add(AiProblem.Of(false, where + ", state " + s.Id, "condition {0}: max is smaller than value", c.Type));
                    if (c.Type == "signaled" && (c.Signal ?? "").Trim().Length == 0)
                        problems.Add(AiProblem.Of(false, where + ", state " + s.Id, "condition signaled: no signal is named, so it is never true"));
                    if (c.Type == "summonInState" && (c.State ?? "").Trim().Length == 0)
                        problems.Add(AiProblem.Of(false, where + ", state " + s.Id, "condition summonInState: no state is named, so it is never true"));
                    if (c.Type == "visited" && brain.IndexOf((c.State ?? "").Trim()) < 0)
                        problems.Add(AiProblem.Of(true, where + ", state " + s.Id, "condition visited: \"{0}\" is not a state of this AI, so it is never true", c.State));
                    if (c.Type == "siblingWithin" && c.Value <= 0f)
                        problems.Add(AiProblem.Of(false, where + ", state " + s.Id, "condition siblingWithin: the distance is 0, so it is never true"));
                    CheckCombatCondition(c, problems, where + ", state " + s.Id);
                    CheckWorldCondition(c, problems, where + ", state " + s.Id);
                    conditions.Add(c);
                }
                list.Add(new AiCompiledTransition
                {
                    To = to,
                    When = conditions.ToArray(),
                    // One state is the plain way out: only two or more need the weights.
                    Options = options.Length > 1 ? options : Array.Empty<int>(),
                    Cumulative = options.Length > 1 ? cumulative : Array.Empty<float>()
                });
            }
            brain.States[i].Transitions = list.ToArray();
        }

        brain.NeedsSummonCount = brain.States.Any(st => st.Summons.Length > 0 || st.Transitions.Any(tr => tr.When.Any(c => c.Type == "summonsAtMost")));
        brain.LocksTarget = brain.States.Any(st => st.LockTarget);
        brain.NeedsPace = brain.States.Any(st => st.Move.KeepPace);
        // despawnSummonsUnit names a unit no line of this AI summons: nothing would ever vanish (a typo, or a unit renamed). A piece of the
        // formation (member:) may be that unit, so a member line keeps it quiet.
        bool memberLines = brain.States.Any(st => st.Summons.Any(l => AiSummonEntry.IsMemberPlace(l.Place)));
        foreach (AiCompiledState st in brain.States)
        {
            if (!st.DespawnSummons || st.DespawnSummonsUnit.Length == 0 || memberLines) continue;
            if (!brain.States.Any(other => other.Summons.Any(l => st.DespawnsSummon(l.Unit))))
                problems.Add(AiProblem.Of(false, where + ", state " + st.Id,
                    "despawnSummonsUnit \"{0}\" is not a unit this AI summons: nothing vanishes", st.DespawnSummonsUnit));
        }
        FinishCombat(brain);
        CompileCrowd(file, brain, problems, where);
        CompileTargeting(file, brain, problems, where);
        CompileWorld(brain);
        brain.Initial = brain.IndexOf(file.Initial ?? "");
        if (brain.Initial < 0)
        {
            problems.Add(string.IsNullOrWhiteSpace(file.Initial)
                ? AiProblem.Of(false, where, "has no initial state: the first one is used")
                : AiProblem.Of(true, where, "the initial state \"{0}\" does not exist: the first one is used", file.Initial));
            brain.Initial = 0;
        }

        string downed = (file.DownedState ?? "").Trim();
        if (downed.Length > 0)
        {
            brain.Downed = brain.IndexOf(downed);
            if (brain.Downed < 0) problems.Add(AiProblem.Of(true, where, "downedState \"{0}\" is not a state: the unit dies", downed));
            else if (!brain.States[brain.Downed].Shield)
                problems.Add(AiProblem.Of(false, where, "the downedState \"{0}\" has no shield: the next hit kills the unit", downed));
        }

        // States nobody reaches.
        var reached = new HashSet<int> { brain.Initial };
        var queue = new Queue<int>();
        queue.Enqueue(brain.Initial);
        if (brain.Downed >= 0 && reached.Add(brain.Downed)) queue.Enqueue(brain.Downed);
        for (int i = 0; i < brain.States.Length; i++)
            if (IsEngineEntered(brain.States[i].Id) && reached.Add(i)) queue.Enqueue(i);
        while (queue.Count > 0)
        {
            int at = queue.Dequeue();
            foreach (AiCompiledTransition t in brain.States[at].Transitions)
            {
                if (reached.Add(t.To)) queue.Enqueue(t.To);
                foreach (int option in t.Options)
                    if (reached.Add(option)) queue.Enqueue(option);
            }
        }
        for (int i = 0; i < brain.States.Length; i++)
        {
            if (!reached.Contains(i))
                problems.Add(AiProblem.Of(false, where, "the state \"{0}\" can never be reached", brain.States[i].Id));
        }

        return brain;
    }
}
