using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using SteambirdsShared;

namespace SteambirdsProcedural;

// The `script` of a room (docs/map-script.md: spawns, rules, conditions, actions) and what happens to it when the room goes into a dungeon.
//
// A room writes its script with its own local names, like the rest of the room: its points, groups of points, areas, gates and encounter
// rooms, plus the names the script makes (a spawn's `name`, `id` and `group`, a rule's `id`). The assembler (Merge) gives every name the prefix of
// the room (`r5b2.`), turns what has a direction (the `rot` of a spawn, a ring of units: `startDegrees` and the two radii) with the room, and adds the spawns
// and rules to the one `script` of the dungeon map, which the dungeon server runs like the script of a fixed map. A spawn that names no
// `group` gets the group `<prefix>units`: the server hides the units of a room from a player that is not in it (the radar arrows), by group.
//
// Not in a room: `steps`, `stages`, `completeWhen` and the `stage` action (they belong to the whole map), the `line` condition (a room has
// no lines), the `portal` action outside the boss room (the exit carrier is the boss room's), and a `say` without `by` or a `guide` without
// `who` (the default speaker and guide do not exist in a dungeon). Unit types are the dungeon's (`_dungeonassets.json`); a room that names one
// the dungeon does not have is left out of the draw, like any room.
internal static class RoomScript
{
    internal enum Kind { Point, PointGroup, Area, Gate, EncounterRoom, Rule, SpawnName, Group, Alias, AliasOrGroup, Type, Line, Stage }

    // Called for every name the script uses. Returns the text to put there (the same text when only checking).
    internal delegate string Ref(Kind kind, string value, string where);

    private static readonly string[] ForbiddenTop = { "steps", "stages", "completeWhen" };

    // ------------------------------------------------------------------ the check, against the names of the room

    public static void Check(JsonObject root, RoomType type, RoomParse result)
    {
        if (root["script"] is not JsonObject script)
        {
            if (root["script"] != null) result.Errors.Add(Msg.T("\"script\" must be an object"));
            return;
        }
        foreach (string key in ForbiddenTop)
        {
            if (script[key] != null) result.Errors.Add(Msg.F("script: \"{0}\" belongs to the whole map and is not allowed in a room", key));
        }

        var points = KeysOf(root, "points");
        var pointGroups = KeysOf(root, "groups");
        var areas = KeysOf(root, "areas");
        var gates = new HashSet<string>(StringComparer.Ordinal);
        foreach (string section in new[] { "gates", "sideGates" })
        {
            if (root[section] is JsonArray list)
                foreach (JsonNode? g in list)
                    if (g is JsonObject gate && gate["name"] is JsonValue v && v.TryGetValue(out string? gateName) && gateName != null) gates.Add(gateName);
        }
        var encounterRooms = new HashSet<string>(StringComparer.Ordinal);
        if (root["encounters"] is JsonArray encounters)
        {
            foreach (JsonNode? e in encounters)
                if (e is JsonObject enc && enc["room"] is JsonValue v && v.TryGetValue(out string? roomName) && roomName != null) encounterRooms.Add(roomName);
        }

        // what the script itself makes
        var rules = new HashSet<string>(StringComparer.Ordinal);
        var spawnNames = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? node in script["rules"] as JsonArray ?? new JsonArray())
        {
            string id = Text((node as JsonObject)?["id"]);
            if (id.Length == 0) result.Errors.Add(Msg.T("script: a rule has no \"id\""));
            else if (!NameRewriter.IsLocalName(id)) result.Errors.Add(Msg.F("script: the rule id '{0}' must not hold ':', '+' or '/'", id));
            else if (!rules.Add(id)) result.Errors.Add(Msg.F("script: two rules have the id '{0}'", id));
        }
        foreach (JsonNode? node in script["spawns"] as JsonArray ?? new JsonArray())
        {
            if (node is not JsonObject spawn) continue;
            string where = "spawn '" + (Text(spawn["name"]).Length > 0 ? Text(spawn["name"]) : Text(spawn["type"])) + "'";
            if (Text(spawn["type"]).Length == 0) result.Errors.Add(Msg.F("script: {0} has no \"type\"", where));
            foreach ((string key, HashSet<string> set) in new[] { ("name", spawnNames), ("group", groups), ("id", aliases) })
            {
                string name = Text(spawn[key]);
                if (name.Length == 0) continue;
                if (!NameRewriter.IsLocalName(name)) result.Errors.Add(Msg.F("script: {0}: \"{1}\" '{2}' must not hold ':', '+' or '/'", where, key, name));
                else if (key == "name" && !set.Add(name)) result.Errors.Add(Msg.F("script: two spawns are named '{0}'", name));
                else set.Add(name);
            }
            string when = Text(spawn["when"]);
            if (when.Length > 0 && !when.Equals("start", StringComparison.OrdinalIgnoreCase) && !when.Equals("manual", StringComparison.OrdinalIgnoreCase))
                result.Errors.Add(Msg.F("script: {0}: \"when\" must be \"start\" or \"manual\"", where));
            int places = (Text(spawn["point"]).Length > 0 ? 1 : 0) + (Text(spawn["points"]).Length > 0 ? 1 : 0) + (spawn["ellipse"] != null ? 1 : 0);
            if (places != 1) result.Errors.Add(Msg.F("script: {0}: use exactly one of \"point\", \"points\" and \"ellipse\"", where));
        }

        string Fail(Kind kind, string value, string where)
        {
            bool known = kind switch
            {
                Kind.Point => points.Contains(value),
                Kind.PointGroup => pointGroups.Contains(value),
                Kind.Area => areas.Contains(value),
                Kind.Gate => gates.Contains(value),
                Kind.EncounterRoom => encounterRooms.Contains(value),
                Kind.Rule => rules.Contains(value),
                Kind.SpawnName => spawnNames.Contains(value),
                Kind.Group => groups.Contains(value),
                Kind.Alias => aliases.Contains(value),
                Kind.AliasOrGroup => groups.Contains(value) || aliases.Contains(value),
                Kind.Type => true,
                _ => false
            };
            if (known) return value;
            string what = kind switch
            {
                Kind.Point => Msg.F("there is no point '{0}' in the room", value),
                Kind.PointGroup => Msg.F("there is no group of points '{0}' in the room", value),
                Kind.Area => Msg.F("there is no area '{0}' in the room", value),
                Kind.Gate => Msg.F("there is no gate '{0}' in the room", value),
                Kind.EncounterRoom => Msg.F("there is no room '{0}' in the \"encounters\" of the room", value),
                Kind.Rule => Msg.F("there is no rule '{0}' in the script", value),
                Kind.SpawnName => Msg.F("there is no spawn named '{0}' in the script", value),
                Kind.Group => Msg.F("no spawn makes the group '{0}'", value),
                Kind.Alias => Msg.F("no spawn has the id '{0}'", value),
                Kind.AliasOrGroup => Msg.F("nothing is called '{0}' (an \"id\" or a \"group\" of a spawn)", value),
                Kind.Line => Msg.T("a room has no lines"),
                _ => Msg.T("this is not allowed in a room")
            };
            result.Errors.Add(Msg.F("script: {0}: {1}", where, what));
            return value;
        }

        Walk(script, Fail, null, type == RoomType.Boss, result);
    }

    // The unit types a script names (spawns and `typeDead`): the dungeon must have them.
    public static IEnumerable<string> TypesUsed(JsonObject root)
    {
        var found = new List<string>();
        if (root["script"] is not JsonObject script) return found;
        string Collect(Kind kind, string value, string where)
        {
            if (kind == Kind.Type && value.Length > 0) found.Add(value);
            return value;
        }
        Walk(script, Collect, null, true, null);
        return found;
    }

    // ------------------------------------------------------------------ into the dungeon

    // Adds the script of a room to the script of the dungeon (`target`), with its names prefixed and its directions turned.
    public static void Merge(JsonObject target, JsonObject roomScript, NameRewriter names, RoomFrame frame)
    {
        var script = (JsonObject)roomScript.DeepClone();
        // a spawn with no group goes in the group of the room: the units of a room are told to a player only while the plane is in it
        foreach (JsonNode? node in script["spawns"] as JsonArray ?? new JsonArray())
        {
            if (node is JsonObject spawn && Text(spawn["group"]).Length == 0) spawn["group"] = "units";
        }
        string Rename(Kind kind, string value, string where) => kind == Kind.Type ? names.Type(value) : names.Name(value);
        Walk(script, Rename, frame, true, null);

        MoveAll(script, target, "spawns");
        MoveAll(script, target, "rules");
        if (script["speakers"] is JsonObject speakers)
        {
            if (target["speakers"] is not JsonObject all) target["speakers"] = all = new JsonObject();
            foreach ((string key, JsonNode? value) in speakers.ToList())
            {
                speakers.Remove(key);
                all[key] = value;
            }
        }
    }

    private static void MoveAll(JsonObject from, JsonObject to, string key)
    {
        if (from[key] is not JsonArray items || items.Count == 0) return;
        if (to[key] is not JsonArray list) to[key] = list = new JsonArray();
        foreach (JsonNode? item in items.ToList())
        {
            items.Remove(item);
            list.Add(item);
        }
    }

    // ------------------------------------------------------------------ the walk: every name the script uses goes through `r`

    private static void Walk(JsonObject script, Ref r, RoomFrame? frame, bool bossRoom, RoomParse? result)
    {
        if (script["speakers"] is JsonObject speakers)
        {
            foreach ((string key, JsonNode? value) in speakers.ToList())
            {
                string renamed = r(Kind.AliasOrGroup, key, "speakers");
                if (renamed == key) continue;
                speakers.Remove(key);
                speakers[renamed] = value;
            }
        }
        foreach (JsonNode? node in script["spawns"] as JsonArray ?? new JsonArray())
        {
            if (node is JsonObject spawn) WalkSpawn(spawn, r, frame);
        }
        foreach (JsonNode? node in script["rules"] as JsonArray ?? new JsonArray())
        {
            if (node is not JsonObject rule) continue;
            string where = "rule '" + Text(rule["id"]) + "'";
            Set(rule, "id", Kind.Rule, r, where);
            if (rule["when"] is JsonObject when) WalkCondition(when, r, where);
            foreach (JsonNode? a in rule["do"] as JsonArray ?? new JsonArray())
            {
                if (a is JsonObject action) WalkAction(action, r, where, bossRoom, result);
            }
        }
    }

    private static void WalkSpawn(JsonObject spawn, Ref r, RoomFrame? frame)
    {
        string where = "spawn '" + (Text(spawn["name"]).Length > 0 ? Text(spawn["name"]) : Text(spawn["type"])) + "'";
        Set(spawn, "type", Kind.Type, r, where);
        Set(spawn, "name", Kind.SpawnName, r, where);
        Set(spawn, "id", Kind.Alias, r, where);
        Set(spawn, "group", Kind.Group, r, where);
        Set(spawn, "point", Kind.Point, r, where);
        Set(spawn, "points", Kind.PointGroup, r, where);
        Set(spawn, "area", Kind.Area, r, where);
        Set(spawn, "atUnit", Kind.Alias, r, where);
        if (frame != null && spawn["rot"] is JsonValue rot && rot.TryGetValue(out double degrees)) spawn["rot"] = frame.Rot(degrees);
        if (spawn["ellipse"] is JsonObject ellipse)
        {
            Set(ellipse, "center", Kind.Point, r, where);
            if (frame == null) return;
            double start = ellipse["startDegrees"] is JsonValue s && s.TryGetValue(out double d) ? d : 270.0;
            ellipse["startDegrees"] = frame.Rot(start);
            if ((frame.Turns & 1) == 1)
            {
                JsonNode? u = ellipse["radiusU"]?.DeepClone(), v = ellipse["radiusV"]?.DeepClone();
                double ru = u is JsonValue uv && uv.TryGetValue(out double x) ? x : 6.0, rv = v is JsonValue vv && vv.TryGetValue(out double y) ? y : 6.0;
                ellipse["radiusU"] = rv;
                ellipse["radiusV"] = ru;
            }
        }
    }

    private static void WalkCondition(JsonObject c, Ref r, string where)
    {
        Set(c, "line", Kind.Line, r, where);
        Set(c, "done", Kind.Rule, r, where);
        Set(c, "unless", Kind.Rule, r, where);
        Set(c, "gateOpen", Kind.Gate, r, where);
        if (c["gateNear"] is JsonObject near) Set(near, "gate", Kind.Gate, r, where);
        Set(c, "cleared", Kind.Group, r, where);
        Set(c, "alive", Kind.Group, r, where);
        Set(c, "awake", Kind.Group, r, where);
        if (c["aliveAtMost"] is JsonObject atMost) Set(atMost, "group", Kind.Group, r, where);
        Set(c, "dead", Kind.Alias, r, where);
        Set(c, "failed", Kind.Alias, r, where);
        if (c["within"] is JsonObject within) Set(within, "point", Kind.Point, r, where);
        Set(c, "roomCleared", Kind.EncounterRoom, r, where);
        Set(c, "typeDead", Kind.Type, r, where);
        foreach (string key in new[] { "any", "all" })
        {
            foreach (JsonNode? sub in c[key] as JsonArray ?? new JsonArray())
                if (sub is JsonObject o) WalkCondition(o, r, where);
        }
        if (c["not"] is JsonObject not) WalkCondition(not, r, where);
    }

    private static void WalkAction(JsonObject a, Ref r, string where, bool bossRoom, RoomParse? result)
    {
        if (a["if"] is JsonObject cond) WalkCondition(cond, r, where);
        Set(a, "unless", Kind.Rule, r, where);
        Set(a, "by", Kind.AliasOrGroup, r, where);
        Set(a, "byGate", Kind.Gate, r, where);
        Set(a, "who", Kind.AliasOrGroup, r, where);
        Set(a, "guide", Kind.Point, r, where);
        Set(a, "until", Kind.Rule, r, where);
        Set(a, "wake", Kind.Group, r, where);
        Set(a, "quiet", Kind.Group, r, where);
        Set(a, "remove", Kind.Group, r, where);
        Set(a, "area", Kind.Area, r, where);
        Set(a, "unlock", Kind.Gate, r, where);
        Set(a, "open", Kind.Gate, r, where);
        Set(a, "spawn", Kind.SpawnName, r, where);
        Set(a, "portal", Kind.Point, r, where);
        if (a["stage"] != null) r(Kind.Stage, Text(a["stage"]), where);
        if (result == null) return;     // only the check below
        if (Text(a["say"]).Length > 0 && Text(a["by"]).Length == 0 && Text(a["byGate"]).Length == 0)
            result.Errors.Add(Msg.F("script: {0}: a \"say\" needs \"by\" (a unit \"id\" or a \"group\" of the room): the default speaker does not exist in a dungeon", where));
        if (Text(a["guide"]).Length > 0 && Text(a["who"]).Length == 0)
            result.Errors.Add(Msg.F("script: {0}: a \"guide\" needs \"who\" (a unit \"id\" or a \"group\" of the room)", where));
        if (Text(a["portal"]).Length > 0 && !bossRoom)
            result.Errors.Add(Msg.F("script: {0}: the \"portal\" action (the exit carrier) is only for the boss room", where));
    }

    // ------------------------------------------------------------------ small helpers

    private static void Set(JsonObject o, string key, Kind kind, Ref r, string where)
    {
        string value = Text(o[key]);
        if (value.Length == 0) return;
        string next = r(kind, value, where);
        if (next != value) o[key] = next;
    }

    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    private static HashSet<string> KeysOf(JsonObject root, string key)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (root[key] is JsonObject o)
            foreach (KeyValuePair<string, JsonNode?> p in o) set.Add(p.Key);
        return set;
    }
}
