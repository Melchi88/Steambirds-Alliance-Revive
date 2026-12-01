using System;
using System.Collections.Generic;
using System.Linq;

namespace SteambirdsProcedural;

// The names a room uses stay local in its file (`hall`, `boss_door`). In the map every room gets a prefix (`r5b2.`, the label
// of the room), so two rooms can use the same names and the map still has one of each. This is the one table of what is a name
// of the room and what is global:
//   local (prefixed)  points, groups, areas, routes, encounter rooms, gates, collisions, buildings, `cleared:<room>` in a condition
//   global (kept)     unit types (they live in `_dungeonassets.json`), `death:<type>`, `quest:<id>`, the words of `wakes` (onEnter, script, drill)
//   derived           a unit type that the room changes (`typeOverrides`) becomes the type `r5b2.<type>` for everything of that room, `death:<type>` too
// A local name never holds `:`, `+` or `/` (RoomContent checks it), because conditions are joined with `+` and cut at `:`.
public sealed class NameRewriter
{
    public const string ClearedPrefix = "cleared:";
    public const string DeathPrefix = "death:";

    private readonly string prefix;
    private readonly Dictionary<string, string> types = new Dictionary<string, string>(StringComparer.Ordinal);

    public NameRewriter(string label)
    {
        prefix = "r" + label + ".";
    }

    public string Prefix => prefix;

    public string Name(string local) => local.Length == 0 ? local : prefix + local;

    // The room changes this unit type: for the room it is `derived` from now on.
    public void MapType(string type, string derived) => types[type] = derived;

    // A unit type as the map names it for this room: the type itself, or the room's own version of it.
    public string Type(string type) => types.TryGetValue(type, out string? derived) ? derived : type;

    // "cleared:hall+death:boss" -> "cleared:r5.hall+death:boss". Anything that is not a `cleared:` term stays as it is.
    public string Condition(string text)
    {
        if (text.Length == 0 || (text.IndexOf(ClearedPrefix, StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf(DeathPrefix, StringComparison.OrdinalIgnoreCase) < 0)) return text;
        string[] parts = text.Split('+');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();
            if (part.StartsWith(ClearedPrefix, StringComparison.OrdinalIgnoreCase)) parts[i] = ClearedPrefix + Name(part.Substring(ClearedPrefix.Length));
            else if (part.StartsWith(DeathPrefix, StringComparison.OrdinalIgnoreCase)) parts[i] = DeathPrefix + Type(part.Substring(DeathPrefix.Length));
            else parts[i] = part;
        }
        return string.Join("+", parts);
    }

    // The rooms a condition asks to be cleared, as the names the room file uses.
    public static IEnumerable<string> ClearedRooms(string text)
    {
        foreach (string raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.StartsWith(ClearedPrefix, StringComparison.OrdinalIgnoreCase)) yield return part.Substring(ClearedPrefix.Length);
        }
    }

    // True when a local name can be used: not empty, and none of the characters that conditions are cut at.
    public static bool IsLocalName(string name) => name.Length > 0 && name.IndexOfAny(new[] { ':', '+', '/' }) < 0 && name == name.Trim();
}
