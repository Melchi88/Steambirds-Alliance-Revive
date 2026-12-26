using System.Text.Json;

namespace SteambirdsAi;

// Loading and checking the world awareness part of an AI (AiModels.World.cs): the actions of a state, the conditions that read markers,
// variables, words and the family tree, the packs of states an AI includes, and the check that a marker or a word that one AI uses is
// used by another one too.

public sealed partial class AiCompiledState
{
    // The actions of the state (AiStateFile.Actions), cleaned: every one has a known kind and, when it needs one, a name.
    public AiAction[] Actions = Array.Empty<AiAction>();
}

public sealed partial class AiBrain
{
    // Some state sets a marker, tells a word, removes summons or asks for markers, words or the family tree in a condition or a move:
    // the caller must fill AiSense.World. False for every AI written before this part existed.
    public bool NeedsWorld;
}

public sealed partial class AiLibrary
{
    // A state of a pack gets the brain's initial state when it goes to this.
    public const string InitialToken = "$initial";

    // The states of the packs an AI includes (AiBrainFile.IncludeStates), copied so the pack file stays as it is. A state with the name of
    // one the AI has is left out with an error, and a name that is not a pack is an error too.
    private static List<AiStateFile> IncludedStates(AiBrainFile file, Func<string, AiBehaviorFile?> behaviors, List<AiStateFile> own,
        List<AiProblem> problems, string where)
    {
        var added = new List<AiStateFile>();
        if (file.IncludeStates == null) return added;
        string first = !string.IsNullOrWhiteSpace(file.Initial) ? file.Initial!.Trim() : own.Count > 0 ? own[0].Id ?? "" : "";
        var taken = new HashSet<string>(own.Select(s => (s.Id ?? "").Trim()), AiCatalog.StateIdComparer);
        foreach (string raw in file.IncludeStates)
        {
            string id = AiCatalog.CleanId(raw ?? "");
            AiBehaviorFile? pack = id.Length == 0 ? null : behaviors(id);
            if (pack == null)
            {
                problems.Add(AiProblem.Of(true, where, "includeStates names \"{0}\", which is not a file of the behaviors folder", raw));
                continue;
            }
            if (pack.States == null || pack.States.Count == 0)
            {
                problems.Add(AiProblem.Of(true, where, "includeStates names \"{0}\", which is a behavior and not a pack of states", id));
                continue;
            }
            foreach (AiStateFile state in pack.States)
            {
                if (state == null) continue;
                if (!taken.Add((state.Id ?? "").Trim()))
                {
                    problems.Add(AiProblem.Of(true, where, "the pack \"{0}\" has a state \"{1}\", which this AI has already: rename one of them", id, state.Id));
                    continue;
                }
                AiStateFile copy = JsonSerializer.Deserialize<AiStateFile>(JsonSerializer.Serialize(state, AiJson.Options), AiJson.Options)!;
                if (copy.Transitions != null)
                    foreach (AiTransition t in copy.Transitions)
                        if (string.Equals((t.To ?? "").Trim(), InitialToken, StringComparison.OrdinalIgnoreCase)) t.To = first;
                added.Add(copy);
            }
        }
        return added;
    }

    // The actions of a state, copied and cleaned; the ones that cannot work are left out with a warning or an error.
    private static AiAction[] CompileActions(AiStateFile state, List<AiProblem> problems, string where)
    {
        if (state.Actions == null || state.Actions.Count == 0) return Array.Empty<AiAction>();
        var list = new List<AiAction>();
        foreach (AiAction a in state.Actions)
        {
            if (a == null) continue;
            string kind = (a.Do ?? "").Trim();
            if (!AiCatalog.IsActionKind(kind))
            {
                problems.Add(AiProblem.Of(true, where, "unknown action \"{0}\"", a.Do));
                continue;
            }
            string name = (a.Name ?? "").Trim();
            bool needsName = kind is "setMarker" or "removeMarker" or "setVariable" or "addVariable" or "subtractVariable" or "send";
            if (needsName && name.Length == 0)
            {
                problems.Add(AiProblem.Of(false, where, "the action {0} has no name, so it does nothing", kind));
                continue;
            }
            if (kind is "setMarker" or "removeMarker" && AiMarkers.IsHome(name))
            {
                problems.Add(AiProblem.Of(false, where, "the marker _HOME_ is the place the unit was born and cannot be set or removed"));
                continue;
            }
            string to = (a.To ?? "").Trim().ToLowerInvariant();
            if (kind == "send")
            {
                if (to.Length == 0) to = "parent";
                else if (!AiCatalog.IsMessageTarget(to))
                {
                    problems.Add(AiProblem.Of(false, where, "send: unknown target \"{0}\": the word goes to the unit that summoned this one", a.To));
                    to = "parent";
                }
            }
            if (a.Delay < 0f) problems.Add(AiProblem.Of(false, where, "the action {0} has a delay below 0: it runs at once", kind));
            if (a.Seconds < 0f) problems.Add(AiProblem.Of(false, where, "the marker \"{0}\" lasts a negative time: it stays until it is removed", name));
            if (list.Count >= 31) problems.Add(AiProblem.Of(false, where, "only the first 31 actions of a state may have a delay"));
            list.Add(new AiAction
            {
                Do = kind, Name = name, Value = a.Value, Delay = Math.Max(0f, a.Delay), Angle = a.Angle, Distance = a.Distance,
                Seconds = Math.Max(0f, a.Seconds), To = kind == "send" ? to : null, Radius = Math.Max(0f, a.Radius),
                Unit = string.IsNullOrWhiteSpace(a.Unit) ? null : a.Unit.Trim()
            });
        }
        return list.ToArray();
    }

    // The checks of one condition of the world awareness part (the type itself is checked with the others).
    private static void CheckWorldCondition(AiCondition c, List<AiProblem> problems, string where)
    {
        if (AiCatalog.ReadsName(c.Type) && string.IsNullOrWhiteSpace(c.Name))
            problems.Add(AiProblem.Of(false, where, "condition {0} has no name, so it is never true", c.Type));
        if (c.Type is "nearMarker" or "farMarker" && c.Value < 0f)
            problems.Add(AiProblem.Of(false, where, "condition {0} has a negative distance", c.Type));
        if (c.Type == "typeNear" && string.IsNullOrWhiteSpace(c.Unit))
            problems.Add(AiProblem.Of(false, where, "condition typeNear names no unit, so it is never true (use allyNear for any other enemy)"));
        if (c.Type is "typeNear" or "allyNear" or "buffedEnemiesNear" && c.Value <= 0f)
            problems.Add(AiProblem.Of(false, where, "condition {0} has a distance of 0, so it is never true", c.Type));
        if (c.Amount < 0) problems.Add(AiProblem.Of(false, where, "condition {0}: a negative amount is read as 1", c.Type));
    }

    // After the states are compiled: does this AI need the world view?
    private static void CompileWorld(AiBrain brain)
    {
        foreach (AiCompiledState state in brain.States)
        {
            if (state.Actions.Length > 0 || state.Move.Mode == "toMarker" || AiCatalog.IsMarkerAround(state.Move.Around))
            {
                brain.NeedsWorld = true;
                return;
            }
            foreach (AiCompiledTransition tr in state.Transitions)
                foreach (AiCondition c in tr.When)
                    if (AiCatalog.IsWorldCondition(c.Type))
                    {
                        brain.NeedsWorld = true;
                        return;
                    }
        }
    }

    // True when the AI has a state the home leash sends the unit to, or that an AI of the original kind enters on its own: they start no
    // transition of the file, so the check for states nobody reaches treats them as starting points.
    private static bool IsEngineEntered(string stateId) =>
        stateId.StartsWith("goinghome", StringComparison.OrdinalIgnoreCase) || stateId.StartsWith("deactivation", StringComparison.OrdinalIgnoreCase);

    // The markers and the words one AI uses and no AI of the library sets or says. The loader runs it over every AI after compiling
    // them, and the editor over the one being edited. A marker may also be set by the map or by an AI of another folder, and a word by a
    // formation signal or the map script: so these are warnings that say what to look for.
    public static void CheckWorldNames(AiBrain brain, IEnumerable<AiBrain> library, List<AiProblem> problems)
    {
        if (!brain.NeedsWorld) return;
        var markersSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var markersRead = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wordsSent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wordsHeard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AiBrain other in library.Append(brain))
        {
            foreach (AiCompiledState state in other.States)
            {
                foreach (AiAction a in state.Actions)
                {
                    if (a.Do == "setMarker") markersSet.Add(a.Name);
                    else if (a.Do == "send" && a.To is not ("entrances" or "exits")) wordsSent.Add(a.Name);
                }
                if (state.Move.Mode == "toMarker" && !string.IsNullOrWhiteSpace(state.Move.Marker)) markersRead.Add(state.Move.Marker!.Trim());
                if (AiCatalog.IsMarkerAround(state.Move.Around)) markersRead.Add(AiCatalog.MarkerOfAround(state.Move.Around));
                foreach (AiCompiledTransition tr in state.Transitions)
                    foreach (AiCondition c in tr.When)
                    {
                        string name = (c.Name ?? "").Trim();
                        if (name.Length == 0) continue;
                        if (c.Type is "nearMarker" or "farMarker") markersRead.Add(name);
                        else if (c.Type == "receive") wordsHeard.Add(name);
                    }
            }
        }
        string where = "brain " + brain.Id;
        var said = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AiCompiledState state in brain.States)
        {
            string at = where + ", state " + state.Id;
            foreach (AiAction a in state.Actions)
            {
                if (a.Do == "setMarker" && !markersRead.Contains(a.Name) && said.Add("m:" + a.Name))
                    problems.Add(AiProblem.Of(false, at, "sets the marker \"{0}\", which no AI condition or move looks for (the map cannot read markers)", a.Name));
                if (a.Do == "send" && a.To is not ("entrances" or "exits") && !wordsHeard.Contains(a.Name) && said.Add("w:" + a.Name))
                    problems.Add(AiProblem.Of(false, at, "tells the word \"{0}\", which no AI waits for", a.Name));
            }
            foreach (AiCompiledTransition tr in state.Transitions)
                foreach (AiCondition c in tr.When)
                {
                    string name = (c.Name ?? "").Trim();
                    if (name.Length == 0 || AiMarkers.IsHome(name)) continue;
                    if (c.Type is "nearMarker" or "farMarker" && !markersSet.Contains(name) && said.Add("m:" + name))
                        problems.Add(AiProblem.Of(false, at, "looks for the marker \"{0}\", which no AI sets, so it is never there", name));
                    if (c.Type == "receive" && !wordsSent.Contains(name) && said.Add("w:" + name))
                        problems.Add(AiProblem.Of(false, at, "waits for the word \"{0}\", which no AI tells (only a formation signal of that name could reach it)", name));
                }
            AiMove move = state.Move;
            string marker = move.Mode == "toMarker" ? (move.Marker ?? "").Trim() : AiCatalog.IsMarkerAround(move.Around) ? AiCatalog.MarkerOfAround(move.Around) : "";
            if (marker.Length > 0 && !AiMarkers.IsHome(marker) && !markersSet.Contains(marker) && said.Add("m:" + marker))
                problems.Add(AiProblem.Of(false, at, "flies to the marker \"{0}\", which no AI sets, so the unit stays where it is", marker));
            if (move.Mode == "toMarker" && marker.Length == 0)
                problems.Add(AiProblem.Of(false, at, "toMarker names no marker, so the unit stays where it is"));
        }
    }
}
