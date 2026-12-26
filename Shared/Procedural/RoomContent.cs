using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using SteambirdsShared;
using static SteambirdsProcedural.ProceduralJson;

namespace SteambirdsProcedural;

// What a room file may hold besides the floor and the doors: the sections of a map that belong to one room (points, groups,
// areas, routes, encounters with their enemies, gates, decoration, a storage carrier, collisions, signs). The checks make sure
// the assembler can turn, move and rename all of it, and that every name the room uses is one of its own.
//
// Not allowed in a room, because the dungeon decides them: types (they live in `_dungeonassets.json`; a room changes one with `typeOverrides`), lines, checkpoints, values,
// terrain, territory, key, portalItem, quest, nextDungeon. The `script` of a room is checked and merged into the dungeon's script
// (RoomScript.cs). The `floor.pieces` of a room (the art of a slot of a tile, `p`, `q`, `id`, optional `rot`) are turned and moved with it. Read but not
// used: spawn (the start of the map is always the middle of the start room).
internal static class RoomContent
{
    // typeOverrides: { "<type>": { <fields of the type> } }: what this room changes of a unit type of the dungeon (its health, its role, what it shoots...).
    // Not the game unit (`template`) and not what the host decides for every room (the AI, the formation, what the unit leaves when it dies, what it
    // summons: DungeonFiles.HostTypeKeys). The assembler makes the type `r5b2.<type>` of it for that room.
    private static void CheckTypeOverrides(JsonObject root, RoomParse result)
    {
        if (root["typeOverrides"] == null) return;
        if (!(root["typeOverrides"] is JsonObject overrides))
        {
            result.Errors.Add(Msg.T("\"typeOverrides\" must be an object: { \"<unit type>\": { fields } }"));
            return;
        }
        foreach ((string type, JsonNode? node) in overrides)
        {
            if (!(node is JsonObject fields))
            {
                result.Errors.Add(Msg.F("typeOverrides.{0} must be an object of fields", type));
                continue;
            }
            if (!NameRewriter.IsLocalName(type)) result.Errors.Add(Msg.F("typeOverrides: the type name '{0}' cannot hold ':', '+' or '/'", type));
            foreach (string key in fields.Select(p => p.Key))
            {
                if (key == "template") result.Errors.Add(Msg.F("typeOverrides.{0}: \"template\" (the game unit) is the dungeon's, a room cannot change it", type));
                else if (DungeonFiles.IsHostTypeKey(key)) result.Errors.Add(Msg.F("typeOverrides.{0}: \"{1}\" is the host's, the same in every room (Server > Maps and dungeons)", type, key));
            }
        }
    }

    // floor.pieces: {p, q, id, name?, rot?}, two slots to a tile in each direction, on a tile of the room (its own frame, like the drawing).
    private static void CheckFloorPieces(JsonObject root, FloorDrawing drawing, RoomParse result)
    {
        if (!((root["floor"] as JsonObject)?["pieces"] is JsonArray pieces)) return;
        var tiles = new HashSet<(int A, int B)>(drawing.Tiles());
        var used = new HashSet<(int P, int Q)>();
        int n = 0;
        foreach (JsonNode? node in pieces)
        {
            n++;
            if (!(node is JsonObject piece)) { result.Errors.Add(Msg.F("floor piece {0} must be an object {{p, q, id}}", n)); continue; }
            if (!Number(piece["p"], out int p) || !Number(piece["q"], out int q)) { result.Errors.Add(Msg.F("floor piece {0} needs whole numbers \"p\" and \"q\"", n)); continue; }
            int a = (int)Math.Floor(p / 2.0), b = (int)Math.Floor(q / 2.0);
            if (!tiles.Contains((a, b))) result.Errors.Add(Msg.F("floor piece {0} ({1}, {2}) is not on a tile of the room (tile {3}, {4})", n, p, q, a, b));
            if (!used.Add((p, q))) result.Errors.Add(Msg.F("two floor pieces are on the slot {0}, {1}", p, q));
            if (piece["id"] == null) result.Errors.Add(Msg.F("floor piece {0} needs an \"id\"", n));
            if (piece["rot"] != null && !Double(piece["rot"], out _)) result.Errors.Add(Msg.F("floor piece {0}: \"rot\" must be a number (degrees counterclockwise, relative to the tile)", n));
        }
    }

    private static readonly string[] Forbidden = { "types", "lines", "checkpoints", "values", "terrain", "territory", "key", "portalItem", "quest", "nextDungeon" };

    public static void Check(JsonObject root, RoomType type, FloorDrawing drawing, RoomParse result)
    {
        foreach (string key in Forbidden)
        {
            if (root[key] != null) result.Errors.Add(Msg.F("\"{0}\" is not allowed in a room: {1}", key, Why(key)));
        }
        RoomScript.Check(root, type, result);
        if (root["spawn"] != null) result.Warnings.Add(Msg.T("\"spawn\" is ignored: the dungeon always begins in the middle of the start room"));
        CheckFloorPieces(root, drawing, result);
        CheckTypeOverrides(root, result);

        var points = Names(root, "points", result);
        var areas = Names(root, "areas", result);
        Names(root, "groups", result);
        var routes = Names(root, "routes", result);
        var rooms = new HashSet<string>(StringComparer.Ordinal);

        foreach ((string name, JsonObject area) in Objects(root, "areas", result))
        {
            if (!Double(area["minU"], out double a) || !Double(area["maxU"], out double b) || !Double(area["minV"], out double c) || !Double(area["maxV"], out double d) || a > b || c > d)
                result.Errors.Add(Msg.F("area '{0}' needs minU <= maxU and minV <= maxV", name));
        }
        foreach ((string name, JsonObject point) in Objects(root, "points", result)) CheckPoint(point, Msg.F("point '{0}'", name), drawing, false, result);
        if (root["groups"] is JsonObject groupObject)
        {
            foreach ((string name, JsonNode? list) in groupObject)
            {
                if (!(list is JsonArray array)) { result.Errors.Add(Msg.F("group '{0}' must be a list of points", name)); continue; }
                foreach (JsonNode? p in array) CheckPoint(p as JsonObject, Msg.F("a point of group '{0}'", name), drawing, false, result);
            }
        }
        if (root["routes"] is JsonObject routeObject)
        {
            foreach ((string name, JsonNode? list) in routeObject)
            {
                if (!(list is JsonArray array)) { result.Errors.Add(Msg.F("route '{0}' must be a list of {{u, v}}", name)); continue; }
                foreach (JsonNode? p in array) CheckPoint(p as JsonObject, Msg.F("a point of route '{0}'", name), drawing, false, result);
            }
        }

        // encounters: the rooms of the map (cleared:<room> and gate rooms refer to them)
        var encounters = Items(root, "encounters", result);
        foreach (JsonObject enc in encounters)
        {
            string room = Text(enc["room"]);
            if (!NameRewriter.IsLocalName(room)) result.Errors.Add(Msg.T("an encounter needs a \"room\" name (no ':', '+' or '/')"));
            else if (!rooms.Add(room)) result.Errors.Add(Msg.F("encounter room '{0}' is used twice", room));
        }
        foreach (JsonObject enc in encounters)
        {
            string room = Text(enc["room"]);
            string area = Text(enc["area"]).Length > 0 ? Text(enc["area"]) : room;
            if (enc["line"] != null) result.Errors.Add(Msg.F("encounter '{0}': \"line\" is not allowed in a room (use \"area\"; the dungeon has no lines)", room));
            if (!areas.Contains(area)) result.Errors.Add(Msg.F("encounter '{0}': there is no area '{1}' in the room", room, area));
            CheckCondition(Text(enc["wakes"]), rooms, Msg.F("encounter '{0}' wakes", room), result);
            foreach (JsonObject placed in Items(enc, "enemies", result)) CheckPlaced(placed, room, routes, rooms, drawing, result);
            foreach (JsonObject wave in Items(enc, "waves", result))
            {
                foreach (JsonObject placed in Items(wave, "groups", result)) CheckPlaced(placed, room, routes, rooms, drawing, result);
            }
        }

        var gateNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (string section in new[] { "gates", "sideGates" })
        {
            foreach (JsonObject gate in Items(root, section, result))
            {
                string name = Text(gate["name"]);
                if (!NameRewriter.IsLocalName(name)) result.Errors.Add(Msg.F("a gate of \"{0}\" needs a name (no ':', '+' or '/')", section));
                else if (!gateNames.Add(name)) result.Errors.Add(Msg.F("gate name '{0}' is used twice", name));
                if (Text(gate["type"]).Length == 0) result.Errors.Add(Msg.F("gate '{0}' needs a \"type\"", name));
                bool row = section == "gates";
                if (!Number(gate[row ? "sj" : "si"], out _) || !Number(gate[row ? "siFrom" : "sjFrom"], out int from) || !Number(gate[row ? "siTo" : "sjTo"], out int to) || from > to)
                    result.Errors.Add(Msg.F("gate '{0}' needs {1}", name, (row ? "sj, siFrom <= siTo" : "si, sjFrom <= sjTo")));
                string gateRoom = Text(gate["room"]);
                if (gateRoom.Length > 0 && !rooms.Contains(gateRoom)) result.Errors.Add(Msg.F("gate '{0}': there is no encounter room '{1}'", name, gateRoom));
                CheckCondition(Text(gate["opensWhen"]), rooms, Msg.F("gate '{0}' opensWhen", name), result);
            }
        }

        foreach (JsonObject building in Items(root, "buildings", result))
        {
            string name = Text(building["name"]);
            if (!Number(building["prefab"], out int prefab) || !SteambirdsShared.DungeonBuildings.IsAllowed(prefab))
                result.Errors.Add(Msg.F("building '{0}': a dungeon only takes the storage carrier (prefab {1})", name, SteambirdsShared.DungeonBuildings.StorageCarrier));
            if (name.Length > 0 && !NameRewriter.IsLocalName(name)) result.Errors.Add(Msg.F("building name '{0}' cannot hold ':', '+' or '/'", name));
            CheckPoint(building, Msg.F("building '{0}'", name), drawing, false, result);
            CheckCondition(Text(building["leavesWhen"]), rooms, Msg.F("building '{0}' leavesWhen", name), result);
        }
        foreach (JsonObject decor in Items(root, "decor", result)) CheckPoint(decor, Msg.T("a decoration"), drawing, false, result);
        foreach (JsonObject sign in Items(root, "signs", result))
        {
            if (Text(sign["key"]).Length == 0) result.Errors.Add(Msg.T("a sign needs a \"key\""));
            CheckPoint(sign, Msg.F("sign '{0}'", Text(sign["key"])), drawing, false, result);
        }
        foreach (JsonObject box in Items(root, "collisions", result))
        {
            if (!Double(box["minU"], out double a) || !Double(box["maxU"], out double b) || !Double(box["minV"], out double c) || !Double(box["maxV"], out double d) || a > b || c > d)
                result.Errors.Add(Msg.T("a collision needs minU <= maxU and minV <= maxV"));
            string name = Text(box["name"]);
            if (name.Length > 0 && !NameRewriter.IsLocalName(name)) result.Errors.Add(Msg.F("collision name '{0}' cannot hold ':', '+' or '/'", name));
        }

        if (root["exit"] != null)
        {
            if (type != RoomType.Boss) result.Errors.Add(Msg.T("\"exit\" belongs to the boss room only"));
            else if (!(root["exit"] is JsonObject exit) || !points.Contains(Text(exit["point"]))) result.Errors.Add(Msg.T("\"exit\" needs a \"point\" that is one of the points of the room"));
            else CheckCondition(Text(exit["when"]), rooms, Msg.T("exit when"), result);
        }
    }

    // Every unit type the room names (encounters and their waves, and the inner gates).
    public static HashSet<string> TypesUsed(JsonObject root)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        void Add(JsonNode? node)
        {
            string type = Text(node);
            if (type.Length > 0) used.Add(type);
        }
        foreach (JsonObject enc in Items(root, "encounters", null))
        {
            foreach (JsonObject placed in Items(enc, "enemies", null)) Add(placed["type"]);
            foreach (JsonObject wave in Items(enc, "waves", null))
            {
                foreach (JsonObject placed in Items(wave, "groups", null)) Add(placed["type"]);
            }
        }
        foreach (string section in new[] { "gates", "sideGates" })
        {
            foreach (JsonObject gate in Items(root, section, null)) Add(gate["type"]);
        }
        foreach (string scripted in RoomScript.TypesUsed(root)) used.Add(scripted);
        if (root["typeOverrides"] is JsonObject overrides)
        {
            foreach (string type in overrides.Select(p => p.Key)) used.Add(type);
        }
        return used;
    }

    private static string Why(string key) => key switch
    {
        "types" => Msg.T("the unit types live in the dungeon's _dungeonassets.json, and a room names them (and changes one with \"typeOverrides\")"),
        "lines" or "checkpoints" => Msg.T("the generator makes the checkpoints of the dungeon, one for each room"),
        "values" or "terrain" or "territory" or "key" or "portalItem" or "quest" or "nextDungeon" => Msg.T("it belongs to the whole dungeon (_dungeonassets.json)"),
        _ => ""
    };

    private static void CheckPlaced(JsonObject placed, string room, HashSet<string> routes, HashSet<string> rooms, FloorDrawing drawing, RoomParse result)
    {
        string type = Text(placed["type"]);
        if (type.Length == 0) result.Errors.Add(Msg.F("encounter '{0}': a group of enemies has no \"type\"", room));
        string route = Text(placed["route"]);
        if (route.Length > 0 && !routes.Contains(route)) result.Errors.Add(Msg.F("encounter '{0}': there is no route '{1}' in the room", room, route));
        CheckCondition(Text(placed["wakes"]), rooms, Msg.F("encounter '{0}' group wakes", room), result);
        if (!(placed["pos"] is JsonArray pos) || pos.Count == 0) result.Errors.Add(Msg.F("encounter '{0}': the group of '{1}' needs \"pos\"", room, type));
        else foreach (JsonNode? p in pos) CheckPoint(p as JsonObject, Msg.F("a '{0}' of encounter '{1}'", type, room), drawing, true, result);
    }

    // `cleared:<room>` must name an encounter of the same room file.
    private static void CheckCondition(string text, HashSet<string> rooms, string where, RoomParse result)
    {
        foreach (string room in NameRewriter.ClearedRooms(text))
        {
            if (!rooms.Contains(room)) result.Errors.Add(Msg.F("{0}: cleared:{1} is not an encounter room of this file", where, room));
        }
    }

    private static void CheckPoint(JsonObject? point, string what, FloorDrawing drawing, bool onFloor, RoomParse result)
    {
        if (point == null || !Double(point["u"], out double u) || !Double(point["v"], out double v))
        {
            result.Errors.Add(Msg.F("{0} needs u and v", what));
            return;
        }
        if (point["rot"] != null && !Double(point["rot"], out _)) result.Errors.Add(Msg.F("{0}: \"rot\" must be a number", what));
        int si = (int)Math.Floor(u / 3.0), sj = (int)Math.Floor(v / 3.0);
        char cell = drawing.Get(si, sj);
        if (cell == FloorDrawing.NoFloor) result.Warnings.Add(Msg.F("{0} at ({1}, {2}) is outside the room", what, u, v));
        else if (onFloor && cell != FloorDrawing.Free) result.Warnings.Add(Msg.F("{0} at ({1}, {2}) stands on a wall", what, u, v));
    }

    // The names of a section that is an object (points, areas, groups, routes), checked for local names.
    private static HashSet<string> Names(JsonObject root, string key, RoomParse result)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (root[key] == null) return names;
        if (!(root[key] is JsonObject obj))
        {
            result.Errors.Add(Msg.F("\"{0}\" must be an object", key));
            return names;
        }
        foreach (KeyValuePair<string, JsonNode?> pair in obj)
        {
            if (!NameRewriter.IsLocalName(pair.Key)) result.Errors.Add(Msg.F("the name '{0}' in \"{1}\" cannot be empty or hold ':', '+' or '/'", pair.Key, key));
            names.Add(pair.Key);
        }
        return names;
    }

    private static IEnumerable<(string Name, JsonObject Value)> Objects(JsonObject root, string key, RoomParse result)
    {
        if (!(root[key] is JsonObject obj)) yield break;
        foreach (KeyValuePair<string, JsonNode?> pair in obj)
        {
            if (pair.Value is JsonObject value) yield return (pair.Key, value);
            else result.Errors.Add(Msg.F("'{0}' in \"{1}\" must be an object", pair.Key, key));
        }
    }

    // The objects of a list section (a section that is missing is an empty list; a wrong one is an error when `result` is given).
    private static List<JsonObject> Items(JsonObject parent, string key, RoomParse? result)
    {
        var list = new List<JsonObject>();
        if (parent[key] == null) return list;
        if (!(parent[key] is JsonArray array))
        {
            result?.Errors.Add(Msg.F("\"{0}\" must be a list", key));
            return list;
        }
        foreach (JsonNode? item in array)
        {
            if (item is JsonObject obj) list.Add(obj);
            else result?.Errors.Add(Msg.F("an item of \"{0}\" is not an object", key));
        }
        return list;
    }
}
