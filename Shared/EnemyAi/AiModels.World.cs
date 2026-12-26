using System.Text.Json.Serialization;

namespace SteambirdsAi;

// The "world awareness and structure" part of the AI files: what the original game's scripts did with named markers, per-unit
// variables, messages between units and the family tree of summons. Every field is optional and a file without them runs as before.
// docs\enemy-ai.md ("World awareness") and docs\writing-enemy-ai.md have the worked examples.

// One thing a state does while it runs (the original "events"): set a marker, change a variable, tell other units a word, remove the
// units it summoned. "delay" says how many seconds after the state starts; 0 = the moment it starts.
public sealed class AiAction
{
    // AiCatalog.ActionKinds: setMarker, removeMarker, setVariable, addVariable, subtractVariable, send, killChildren, killDescendants,
    // killFamily.
    public string Do { get; set; } = "";
    // The marker, the variable or the word (send) this is about. A "$" in a marker name stands for this unit's own key.
    public string Name { get; set; } = "";
    // setVariable, addVariable, subtractVariable: the number.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Value { get; set; }
    // Seconds after the state starts. The action runs once per time the state starts, and not at all when the unit has left the state.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Delay { get; set; }
    // setMarker: where, from the unit: degrees clockwise from its nose, and how many units away. 0 and 0 = on the unit.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Angle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Distance { get; set; }
    // setMarker: the marker goes away by itself after this many seconds. 0 = it stays until a removeMarker.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Seconds { get; set; }
    // send: who hears it (AiCatalog.MessageTargets). Empty = the unit that summoned this one.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? To { get; set; }
    // send to near (and to room in the open world): how far. 0 = 30 units.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Radius { get; set; }
    // send: only units of this kind hear it (a unit name). Empty = any.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Unit { get; set; }
}

public sealed partial class AiStateFile
{
    // Things the state does besides moving and shooting, in this order: markers, variables, words for other units, removing summons.
    // Without delay they happen the moment the state starts, before its transitions are looked at.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AiAction>? Actions { get; set; }
}

public sealed partial class AiCondition
{
    // nearMarker, farMarker: the marker. variableBelow, variableAtLeast, variableEquals: the variable. receive: the word.
    // A "$" in a marker name stands for this unit's own key.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }
    // typeNear, allyNear: how many units have to be near (0 = one). buffedEnemiesNear: how many players (0 = one); Name is the buff, empty = any.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Amount { get; set; }
    // The family counts (children, descendants, family) and typeNear/allyNear: only the units the game counts as kills (not chests, markers,
    // hazards and props). Unit, when set, limits any of these to that kind of unit.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Countable { get; set; }
}

public sealed partial class AiMove
{
    // toMarker: the marker the unit flies to ("_HOME_" = the place it was born). The unit stops within Distance of it (0 = on it).
    // orbit and wander: "around": "marker:<name>" makes the circle or the wandering area be around the nearest marker of that name.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Marker { get; set; }
    // toMarker: the unit stops this close to the marker (0 = right on it).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float StopWithin { get; set; }
}

public sealed partial class AiBehaviorFile
{
    // A behavior file may also be a pack of states (the original "named unit states": goinghome, deactivation_groupleader). A brain that
    // lists the file in includeStates gets these states as if it had written them. The pack has no move, fire or contact of its own.
    // A transition of a pack state that goes to "$initial" goes to the brain's first state.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AiStateFile>? States { get; set; }
}

public sealed partial class AiBrainFile
{
    // Ids of behavior files that are packs of states (AiBehaviorFile.States). The states come into this AI under their own names, so a
    // pack that has a state called "goinghome" gives the unit its way home when the home leash pulls it back.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? IncludeStates { get; set; }
}
