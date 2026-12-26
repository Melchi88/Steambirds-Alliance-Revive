namespace SteambirdsAi;

// The lists and texts of the world awareness part of the AI files (AiModels.World.cs): what a state can do (AiAction), who a word can be
// sent to, and the help of the conditions and the move that read markers, variables, words and the family tree. The conditions and the
// move themselves are entries of AiCatalog.ConditionTypes and AiCatalog.MoveModes, which point at the texts below.
public static partial class AiCatalog
{
    // The "do" of an action of a state.
    public static readonly AiOption[] ActionKinds =
    {
        new AiOption("setMarker", "Set a marker",
            "Puts a named marker in the world, on the unit or at a spot measured from it (angle degrees clockwise from its nose, distance units away). Other conditions and moves of any unit can look for it: Marker closer than, Fly to a marker. A \"$\" in the name stands for this unit's own key, so \"shielded_$\" is a marker only this unit knows. A marker goes away when its unit does, or after \"Lasts (s)\"."),
        new AiOption("removeMarker", "Remove a marker",
            "Takes away every marker with that name, whoever set it."),
        new AiOption("setVariable", "Set a variable",
            "Gives the variable that number. A variable belongs to this unit's AI, starts at 0 and is read by Variable is below, at least or equals. A health breakpoint that must run once sets a variable and checks it."),
        new AiOption("addVariable", "Add to a variable", "Adds the number to the variable."),
        new AiOption("subtractVariable", "Subtract from a variable", "Takes the number off the variable."),
        new AiOption("send", "Tell a word to other units",
            "Sends a word to the units named in \"To\". A unit hears it with the condition Heard a word. The word waits for the unit for 5 seconds, whatever state it is in, and the transition that hears it uses it up."),
        new AiOption("killChildren", "Remove the units it summoned",
            "The units this one summoned vanish at once: no explosion, XP or loot."),
        new AiOption("killDescendants", "Remove its summons and theirs",
            "The units this one summoned, the ones they summoned and so on vanish at once: no explosion, XP or loot (the group leader that goes home takes its escort along)."),
        new AiOption("killFamily", "Remove its whole summon family",
            "Everything that came from the same first unit as this one (its summoner, the other summons, their summons) vanishes at once, not counting itself: no explosion, XP or loot.")
    };

    public static bool IsActionKind(string? id) => ActionKinds.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.Ordinal));

    // Who a "send" action tells.
    public static readonly AiOption[] MessageTargets =
    {
        new AiOption("parent", "the unit that summoned it", "The unit that summoned this one, when it is still alive. The default."),
        new AiOption("children", "the units it summoned", "Every unit this one summoned that is still alive."),
        new AiOption("family", "its whole summon family", "The unit's summoner, the other summons and their summons: everything that came from the same first unit, not itself."),
        new AiOption("near", "every unit within a distance", "Every other unit within \"Distance\" (30 units when 0)."),
        new AiOption("room", "every unit of the room",
            "Every other unit of the dungeon room it is in. In the open world, which has no rooms, the units within \"Distance\" (60 units when 0)."),
        new AiOption("entrances", "the map script, as the entrances",
            "Tells the word to the map script of the dungeon, which reads it with the condition \"A unit told the script a word\" (heard), for example to close the door behind the players. The entrances and the exits are the same word store: the two names only say what the word is for. A map with no script ignores it."),
        new AiOption("exits", "the map script, as the exits",
            "Tells the word to the map script of the dungeon, for example to open the exit when the boss says so (the condition \"A unit told the script a word\"). The same word store as the entrances.")
    };

    public static bool IsMessageTarget(string? id) => MessageTargets.Any(o => string.Equals(o.Id, (id ?? "").Trim(), StringComparison.Ordinal));

    // The condition types that need the world view (AiBrain.NeedsWorld), and the ones that read a name.
    public static bool IsWorldCondition(string? type) => type is "receive" or "nearMarker" or "farMarker" or "typeNear" or "allyNear" or "buffedEnemiesNear"
        or "childrenBelow" or "childrenAtLeast" or "descendantsBelow" or "descendantsAtLeast" or "familyBelow" or "familyAtLeast";

    public static bool ReadsName(string? type) => type is "receive" or "nearMarker" or "farMarker" or "variableBelow" or "variableAtLeast" or "variableEquals";

    // "marker:<name>" in a move's "around".
    public static bool IsMarkerAround(string? around) => (around ?? "").TrimStart().StartsWith("marker:", StringComparison.OrdinalIgnoreCase);

    public static string MarkerOfAround(string? around)
    {
        string text = (around ?? "").Trim();
        return text.Length > 7 ? text.Substring(7).Trim() : "";
    }
}

// The help of the conditions and of the move, kept here so the lists in AiCatalog.cs stay short.
public static class AiWorldHelp
{
    public const string Receive =
        "True when another unit told this one the word in \"Name\" (a Tell a word action; a formation signal of that name counts too) in the last 5 seconds. The transition that hears a word uses it up, so a unit hears each word once. Use \"not\" for: nobody told it.";
    public const string NearMarker =
        "True when a marker with that name is within the value (units) of the unit. The name \"_HOME_\" is the place the unit was born. A \"$\" in the name stands for this unit's own key. A big number (99) asks only if the marker exists.";
    public const string FarMarker =
        "True when a marker with that name exists and the nearest one is farther than the value (units). False when there is no such marker, which \"not\" on Marker closer than would call true.";
    public const string VariableBelow =
        "True when the variable in \"Name\" (0 until an action sets it) is below the value. With a variable set to 1 by the state a breakpoint leads to, it runs the breakpoint once.";
    public const string VariableAtLeast = "True when the variable in \"Name\" is at least the value.";
    public const string VariableEquals = "True when the variable in \"Name\" equals the value.";
    public const string TypeNear =
        "True when at least \"How many\" (1 when empty) other units of the kind in \"Unit\" are within the value (units) of this unit, on any side but not counting the ones the game hides from AI. \"Only counted units\" skips chests, markers and props. Use \"not\" for: none of them (a node master waits until its nodes are gone).";
    public const string AllyNear =
        "True when at least \"How many\" (1 when empty) other enemy units, of the kind in \"Unit\" when it is set, are within the value (units) of this unit. Use \"not\" for: none are.";
    public const string BuffedEnemiesNear =
        "True when at least \"How many\" (1 when empty) players within the value (units) of this unit carry a buff of the game (the ids the admin command /buffs lists: the curse of the Temple Cultists, Meowza's silence). \"Name\" limits it to one buff; empty = any buff. Use it after a state that gives a buff (Buffs given to the players): the boss goes on once the curse has landed. Use \"not\" for: nobody near has it (the game has this as NoBuffedEnemiesNear).";
    public const string NearParent =
        "For a summoned unit: true when its summoner is alive and within the value (units). False for a unit nobody summoned. For the opposite use \"Farther from its summoner than\".";
    public const string ChildrenBelow = "True when the units this one summoned that are alive number fewer than the value. Unit limits it to one kind; Only counted units skips what the game does not count.";
    public const string ChildrenAtLeast = "True when the units this one summoned that are alive number at least the value.";
    public const string DescendantsBelow = "True when the units this one summoned, the ones they summoned and so on number fewer than the value.";
    public const string DescendantsAtLeast = "True when the units this one summoned and theirs number at least the value.";
    public const string FamilyBelow = "True when the whole summon family (everything that came from the same first unit, not counting this unit) numbers fewer than the value.";
    public const string FamilyAtLeast = "True when the whole summon family numbers at least the value.";
    public const string ToMarker =
        "Flies straight to the nearest marker named in \"marker\" (\"_HOME_\" is the place the unit was born) and stops within distance of it. Without such a marker the unit stays where it is. The return home of the original game (goinghome) is this move at speed 10. Uses: marker, distance, speed.";
}
