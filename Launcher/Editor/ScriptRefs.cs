namespace SteambirdsLauncher.Editor;

// The kinds of names a script uses: the ones the map has and the ones the script makes itself.
internal enum ScriptName { Rule, SpawnName, Group, Alias, Gate, Point, PointGroup, Area, Line, Room, Type, Checkpoint }

// Which field of a spawn, a condition or an action holds which kind of name. One table for the two things that walk the script: the rename
// (ScriptRefactor) and the check (ScriptValidator), so they cannot disagree about what points where.
internal static class ScriptRefs
{
    public readonly record struct Field(string Path, ScriptName[] Kinds);

    private static Field F(string path, params ScriptName[] kinds) => new Field(path, kinds);

    public static readonly Field[] SpawnFields =
    {
        F("name", ScriptName.SpawnName), F("group", ScriptName.Group), F("id", ScriptName.Alias), F("atUnit", ScriptName.Alias),
        F("point", ScriptName.Point), F("points", ScriptName.PointGroup), F("ellipse.center", ScriptName.Point),
        F("area", ScriptName.Area), F("type", ScriptName.Type)
    };

    public static readonly Field[] ConditionFields =
    {
        F("line", ScriptName.Line), F("done", ScriptName.Rule), F("unless", ScriptName.Rule), F("gateOpen", ScriptName.Gate),
        F("gateNear.gate", ScriptName.Gate), F("cleared", ScriptName.Group), F("alive", ScriptName.Group), F("awake", ScriptName.Group),
        F("aliveAtMost.group", ScriptName.Group), F("dead", ScriptName.Alias), F("failed", ScriptName.Alias),
        F("within.point", ScriptName.Point), F("roomCleared", ScriptName.Room), F("typeDead", ScriptName.Type)
    };

    public static readonly Field[] ActionFields =
    {
        F("unless", ScriptName.Rule), F("by", ScriptName.Group, ScriptName.Alias), F("byGate", ScriptName.Gate),
        F("who", ScriptName.Group, ScriptName.Alias), F("guide", ScriptName.Point), F("until", ScriptName.Rule),
        F("wake", ScriptName.Group), F("quiet", ScriptName.Group), F("remove", ScriptName.Group), F("area", ScriptName.Area),
        F("unlock", ScriptName.Gate), F("open", ScriptName.Gate), F("spawn", ScriptName.SpawnName), F("portal", ScriptName.Point)
    };

    // What the name stands for, for the text of a problem ("there is no rule 'x'").
    public static string Describe(params ScriptName[] kinds)
    {
        if (kinds.Length > 1) return "unit id or group";
        return kinds[0] switch
        {
            ScriptName.Rule => "rule",
            ScriptName.SpawnName => "spawn",
            ScriptName.Group => "group of units",
            ScriptName.Alias => "unit id",
            ScriptName.Gate => "gate",
            ScriptName.Point => "point",
            ScriptName.PointGroup => "group of points",
            ScriptName.Area => "area",
            ScriptName.Line => "line",
            ScriptName.Room => "room",
            ScriptName.Type => "unit type",
            _ => "checkpoint"
        };
    }
}
