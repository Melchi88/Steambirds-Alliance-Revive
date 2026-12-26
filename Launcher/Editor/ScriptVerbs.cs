namespace SteambirdsLauncher.Editor;

// One verb of a script action (say, wake, unlock...): its main field and the extra fields the server reads next to it. The server runs
// the first verb it finds in an action, so an action holds exactly one of them. docs/map-script.md has the table.
internal sealed class ScriptVerb
{
    public ScriptVerb(string key, string label, string help, ScriptArg main, params ScriptArg[] extra)
    {
        Key = key;
        Label = label;
        Help = help;
        Main = main;
        Extra = extra;
    }

    public string Key { get; }
    public string Label { get; }
    public string Help { get; }

    // The field that holds the verb ("say": the speech key).
    public ScriptArg Main { get; }

    // The fields that only mean something with this verb ("by", "portrait", "mode" of a say).
    public ScriptArg[] Extra { get; }

    // A room of a procedural dungeon has no stages, and its "say" and "guide" must name who.
    public bool NotInRoom { get; init; }

    public static readonly ScriptVerb[] All =
    {
        new ScriptVerb("say", "Say a line",
            "A unit says a line of the game (a speech key of Texts/bark): portrait, bubble and chat line, or only the bubble.",
            ScriptArg.Text("say", "Speech key", "The key of the line in the game's texts, for example newtutorialally1.", 190),
            ScriptArg.Name("by", "by unit or group", n => n.AliasesAndGroups(), "Who says it: the id of a unit or a group of the Spawns list. Empty = the guide (\"instructor\"); a room has no default speaker."),
            ScriptArg.Name("byGate", "by gate", n => n.Gates(), "A unit of that gate says it (instead of a unit of the Spawns list).", 130),
            ScriptArg.Name("portrait", "portrait", n => n.Portraits(), "Portrait shown beside the line. Empty = the one set for the speaker in the General list.", 110),
            ScriptArg.Fixed("mode", "mode", new[] { "", "dialog", "bubble" }, "dialog (default): portrait, bubble and chat line. bubble: only the bubble over the unit.")),

        new ScriptVerb("chat", "Write in the chat",
            "A line of text in the chat of the players.",
            ScriptArg.Text("chat", "Text", "", 300)),

        new ScriptVerb("sound", "Play a sound",
            "Plays a sound of the game for the players of the session (a name of the game's audio bank, for example Stinger Mission Objective).",
            ScriptArg.Text("sound", "Sound", "", 260)),

        new ScriptVerb("guide", "Send the guide to a point",
            "The guide unit flies to the point for some seconds, or until a rule fires.",
            ScriptArg.Name("guide", "Point", n => n.Points()),
            ScriptArg.Name("who", "guide unit", n => n.AliasesAndGroups(), "Who flies there. Empty = \"instructor\"; a room has no default guide.", 130),
            ScriptArg.Number("seconds", "for (seconds)", 0, 3600, 0, 1, false, "How long it stays. 0 = until the rule below fires."),
            ScriptArg.Name("until", "until rule", n => n.Rules(), "The guide stays until this rule fires.", 130)),

        new ScriptVerb("wake", "Wake a group",
            "The units of the group stop waiting and start to act.",
            ScriptArg.Name("wake", "Group", n => n.Groups()),
            ScriptArg.Number("stagger", "one every (seconds)", 0, 600, 0, 2, false, "Wake one unit every this many seconds, in the order they were made. 0 = all at once.")),

        new ScriptVerb("quiet", "Put a group to wait",
            "The units of the group go back to waiting, idle.",
            ScriptArg.Name("quiet", "Group", n => n.Groups())),

        new ScriptVerb("area", "Change the area the AI flies in",
            "The room (an area of the map) the units' AI flies in from now on.",
            ScriptArg.Name("area", "Area", n => n.Areas())) { },

        new ScriptVerb("stage", "Mark a stage",
            "Marks the stage in the server log and for the /step command (the General list holds the names).",
            ScriptArg.Stage("stage", "Stage")) { NotInRoom = true },

        new ScriptVerb("unlock", "Unlock a gate",
            "The gate starts taking damage (a locked gate that the players can break).",
            ScriptArg.Name("unlock", "Gate", n => n.Gates())),

        new ScriptVerb("open", "Open a gate",
            "Opens the gate at once.",
            ScriptArg.Name("open", "Gate", n => n.Gates()),
            ScriptArg.Check("explode", "blow up", "The boxes blow up (otherwise they just disappear).")),

        new ScriptVerb("spawn", "Make the units of a spawn",
            "Makes the units of a spawn that is set to \"manual\" (a spawn of the Spawns list, by its name).",
            ScriptArg.Name("spawn", "Spawn", n => n.SpawnNames())),

        new ScriptVerb("remove", "Remove a group",
            "Removes every unit of the group.",
            ScriptArg.Name("remove", "Group", n => n.Groups()),
            ScriptArg.Check("explode", "blow up", "The units blow up (otherwise they just disappear).")),

        new ScriptVerb("portal", "Open the exit portal",
            "The exit carrier to the Nexus appears at the point; the server takes the player there after the time. Only the boss room has it in a procedural dungeon.",
            ScriptArg.Name("portal", "Point", n => n.Points()),
            ScriptArg.Number("autoExitSeconds", "leave after (seconds)", 0, 3600, 0, 1, false, "The server takes the players out after this many seconds. 0 = they dock by themselves.")),

        new ScriptVerb("autoTeleport", "Teleport the pilots after a countdown",
            "The game's client counts down in the chat and then presses its own teleport key for every pilot: it flies them to the target of the quest pointer (or the squad leader). It does nothing where the map's Hints tab turns the teleport to a player off, or when the pilot is already at the target.",
            ScriptArg.Number("autoTeleport", "countdown (seconds)", 0, 600, 5, 1, true, "Seconds the client counts down in the chat before it teleports."),
            ScriptArg.Number("hold", "keep trying for (seconds)", 0, 60, 3, 1, false, "How long the client keeps the teleport key down after the countdown. 0 = 3 seconds.")),

        new ScriptVerb("log", "Write in the server log",
            "A line in the server log (for testing a script).",
            ScriptArg.Text("log", "Text", "", 300))
    };

    // Every key a verb or its extra fields can use, so changing the verb leaves nothing of the old one behind. "delay", "if" and "unless" are not here: they belong to every action.
    public static readonly string[] VerbKeys = All.SelectMany(v => new[] { v.Key }.Concat(v.Extra.Select(a => a.Path))).Distinct().ToArray();
}
