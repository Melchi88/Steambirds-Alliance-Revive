namespace SteambirdsLauncher.Editor;

// One kind of condition of a script (a field of the "when" of a rule): what it is called, which fields it has and which keys of the
// condition object it owns. docs/map-script.md has the table the server follows; the order here is the order the rows are shown in.
internal sealed class ScriptTerm
{
    public ScriptTerm(string key, string label, string help, params ScriptArg[] args)
    {
        Key = key;
        Label = label;
        Help = help;
        Args = args;
    }

    public string Key { get; }
    public string Label { get; }
    public string Help { get; }

    // The fields it asks for. Their paths are relative to the condition ("gateNear.gate").
    public ScriptArg[] Args { get; }

    // any, all and not hold other conditions.
    public bool Nested { get; init; }

    // A room of a procedural dungeon has no lines.
    public bool NotInRoom { get; init; }

    // Keys of the condition object that go away with it (the "afterSeconds" of "done").
    public string[] OwnKeys { get; init; } = Array.Empty<string>();

    public IEnumerable<string> Keys => OwnKeys.Length > 0 ? OwnKeys : new[] { Key };

    public static readonly ScriptTerm[] All =
    {
        new ScriptTerm("line", "The furthest player reached a line",
            "True when the furthest live player is at or past the line (a height v of the map; Objects > Lines).",
            ScriptArg.Name("line", "Line", n => n.Lines())) { NotInRoom = true },

        new ScriptTerm("done", "A rule has fired",
            "True once that rule has fired. With a delay, only that many seconds after it did.",
            ScriptArg.Name("done", "Rule", n => n.Rules()),
            ScriptArg.Number("afterSeconds", "after (seconds)", 0, 3600, 0, 1, false, "Wait this long after the rule fired. 0 = no wait.")) { OwnKeys = new[] { "done", "afterSeconds" } },

        new ScriptTerm("unless", "A rule has NOT fired",
            "True while that rule has not fired yet.",
            ScriptArg.Name("unless", "Rule", n => n.Rules())),

        new ScriptTerm("gateOpen", "A gate is open",
            "True when the gate is open (a gate of the Gates tab, by its name).",
            ScriptArg.Name("gateOpen", "Gate", n => n.Gates())),

        new ScriptTerm("gateNear", "A player is near a locked gate",
            "True when the gate is unlocked and still closed and a player is within the distance of it.",
            ScriptArg.Name("gateNear.gate", "Gate", n => n.Gates()),
            ScriptArg.Number("gateNear.distance", "within (tiles)", 0, 200, 1, 1, true)),

        new ScriptTerm("cleared", "A group is cleared",
            "True when the group was spawned and none of its units is alive (a unit that could not be created counts as gone).",
            ScriptArg.Name("cleared", "Group", n => n.Groups())),

        new ScriptTerm("alive", "A group has units alive",
            "True while some unit of the group is alive.",
            ScriptArg.Name("alive", "Group", n => n.Groups())),

        new ScriptTerm("aliveAtMost", "A group has at most N units alive",
            "True when the group has this many units alive, or fewer.",
            ScriptArg.Name("aliveAtMost.group", "Group", n => n.Groups()),
            ScriptArg.Number("aliveAtMost.count", "at most", 0, 1000, 0, 0, true)),

        new ScriptTerm("dead", "A unit is dead",
            "True when the unit with that id was created and is gone.",
            ScriptArg.Name("dead", "Unit id", n => n.Aliases())),

        new ScriptTerm("failed", "A unit could not be created",
            "True when the unit with that id could not be created (for example when its point is not on the floor).",
            ScriptArg.Name("failed", "Unit id", n => n.Aliases())),

        new ScriptTerm("awake", "A group is awake",
            "True when somebody in the group is awake, or nobody is waiting any more.",
            ScriptArg.Name("awake", "Group", n => n.Groups())),

        new ScriptTerm("within", "A player is near a point",
            "True when a live player is within the radius of the point.",
            ScriptArg.Name("within.point", "Point", n => n.Points()),
            ScriptArg.Number("within.radius", "radius (units)", 0, 1000, 10, 1, true)),

        new ScriptTerm("heard", "A unit told the script a word",
            "True when a unit of the dungeon told the map script this word: the AI action Tell a word, aimed at the entrances or at the exits of the map (a boss that says \"phase2\" to close the door behind the players). True from then on, or only for a few seconds after the last time it was told.",
            ScriptArg.Name("heard", "Word", n => n.Words(), "The word as the AI file spells it. The list holds the words the AI files tell the script; any other word can be typed.", 170),
            ScriptArg.Number("heardWithin", "within the last (seconds)", 0, 3600, 0, 1, false, "0 = any time since the dungeon began. A number = only that many seconds after the unit last told it.")) { OwnKeys = new[] { "heard", "heardWithin" } },

        new ScriptTerm("roomCleared", "A room is cleared (dungeon)",
            "Dungeon maps: true when every enemy of that room (a room of the Rooms tab) is dead.",
            ScriptArg.Name("roomCleared", "Room", n => n.Rooms())),

        new ScriptTerm("typeDead", "A unit type has died (dungeon)",
            "Dungeon maps: true when a unit of that type (a type of the Units tab) has died.",
            ScriptArg.Name("typeDead", "Unit type", n => n.Types())),

        new ScriptTerm("any", "Any of these (OR)",
            "True when at least one of the conditions inside is true.") { Nested = true },

        new ScriptTerm("all", "All of these (AND)",
            "True when every condition inside is true.") { Nested = true },

        new ScriptTerm("not", "The opposite of (NOT)",
            "True when the condition inside is false (the conditions inside are all true together = this is false).") { Nested = true }
    };
}
