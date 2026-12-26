using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsShared;
using static SteambirdsProcedural.ProceduralJson;

namespace SteambirdsProcedural;

public sealed class AssembledMap
{
    public JsonObject Root { get; init; } = new JsonObject();
    public List<string> Warnings { get; } = new List<string>();

    public string ToText(bool indented = false)
    {
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented })) Root.WriteTo(writer);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}

// Turns a generated layout into a map of the usual format (`steambirds-map`), in memory: the server and the launcher read it with
// the same readers as a map file. Everything that makes the dungeon different from a fixed one is decided before, by the
// generator; here it is written down:
//   - the floor: the closed rooms, the corridors and the openings of every connection, centered on the origin;
//   - the sections of each room (points, areas, encounters, gates, decoration...), turned and moved to where the room stands and
//     renamed with the prefix of its label (`r5b2.hall`), see NameRewriter;
//   - the gates at the entrance of the rooms the generator gated (a row or a column of 2 sub-cells across the opening), opened
//     when the room before is cleared;
//   - one checkpoint per room, in the order of RoomLabels (0 1 2 3 3a1 3a2 3b1 4 ...), that counts when a plane is inside the
//     room (`area`: its tiles; `activeAtV` is huge on purpose, so a server that only knows lines never counts it);
//   - the start: the middle of the start room; the exit of the boss room; the `types` of the dungeon (assets and host merged, plus the room versions of a type a room changed);
//   - `layout`: how it was made (seed, rooms with their labels, parents, files, turns and gates; the corridors).
// The same layout, folder and settings always give the same text.
public static class DungeonAssembler
{
    public const int GeneratorVersion = 2;
    private const double NeverByHeight = 99999.0;

    public static AssembledMap Assemble(GeneratedLayout layout, ProceduralFolder folder, string mapId)
    {
        var warnings = new List<string>();
        DungeonSettings settings = folder.Settings;
        JsonObject source = settings.Source;
        LayoutBuilder builder = layout.Builder;
        RoomLabels labels = layout.Labels;
        FloorDrawing drawing = builder.Assemble();

        // the layout is centered on the origin of the map (the client keeps 54 tiles on each side)
        List<(int A, int B)> tiles = drawing.Tiles();
        int centerA = (tiles.Min(t => t.A) + tiles.Max(t => t.A) + 1) >> 1, centerB = (tiles.Min(t => t.B) + tiles.Max(t => t.B) + 1) >> 1;
        double CenterU(int si) => 3.0 * (si - 4 * centerA) + 1.5;
        double CenterV(int sj) => 3.0 * (sj - 4 * centerB) + 1.5;

        var points = new JsonObject();
        var groups = new JsonObject();
        var areas = new JsonObject();
        var routes = new JsonObject();
        var encounters = new JsonArray();
        var gates = new JsonArray();
        var sideGates = new JsonArray();
        var decor = new JsonArray();
        var floorPieces = new JsonArray();     // the art of the slots of the rooms' tiles (floor.pieces), turned and moved with each room
        var buildings = new JsonArray();
        var collisions = new JsonArray();
        var signs = new JsonArray();
        var script = new JsonObject();     // the scripts of the rooms, merged (RoomScript.Merge)
        var derivedTypes = new JsonObject();     // the unit types a room changed (typeOverrides), one per room that changes them: r5b2.<type>
        JsonObject? exit = null;

        int rooms = builder.Rooms.Count;
        var encounterRooms = new List<string>[rooms];      // the encounter rooms of each room, prefixed (the gates use them)
        var prefixes = new NameRewriter[rooms];
        var frames = new RoomFrame[rooms];

        // ---- the sections of every room
        for (int i = 0; i < rooms; i++)
        {
            PlacedRoom room = builder.Rooms[i];
            JsonObject src = room.Room.Source;
            var names = new NameRewriter(labels.Label[i]);
            var frame = new RoomFrame(room.Rot, room.OffA - centerA, room.OffB - centerB);
            prefixes[i] = names;
            frames[i] = frame;
            encounterRooms[i] = new List<string>();

            // what this room changes of a unit type: the room's version of the type, with the host's AI and the rest of the dungeon's type under it
            if (src["typeOverrides"] is JsonObject overrides && source["types"] is JsonObject dungeonTypes)
            {
                foreach ((string typeId, JsonNode? over) in overrides)
                {
                    if (over is not JsonObject fields || dungeonTypes[typeId] is not JsonObject baseType) continue;
                    var derived = (JsonObject)baseType.DeepClone();
                    DeepMerge(derived, fields);
                    string derivedId = names.Name(typeId);
                    derivedTypes[derivedId] = derived;
                    names.MapType(typeId, derivedId);
                }
            }

            if (src["points"] is JsonObject srcPoints)
                foreach ((string name, JsonNode? p) in srcPoints) points[names.Name(name)] = Place((JsonObject)p!, frame);
            if (src["groups"] is JsonObject srcGroups)
            {
                foreach ((string name, JsonNode? list) in srcGroups)
                {
                    var moved = new JsonArray();
                    foreach (JsonNode? p in (JsonArray)list!) moved.Add(Place((JsonObject)p!, frame));
                    groups[names.Name(name)] = moved;
                }
            }
            if (src["areas"] is JsonObject srcAreas)
            {
                foreach ((string name, JsonNode? a) in srcAreas)
                    areas[names.Name(name)] = RectObject((JsonObject)a!, frame);
            }
            if (src["routes"] is JsonObject srcRoutes)
            {
                foreach ((string name, JsonNode? list) in srcRoutes)
                {
                    var moved = new JsonArray();
                    foreach (JsonNode? p in (JsonArray)list!)
                    {
                        (double u, double v) = frame.Point(Num(p!["u"]), Num(p["v"]));
                        moved.Add(new JsonObject { ["u"] = u, ["v"] = v });
                    }
                    routes[names.Name(name)] = moved;
                }
            }
            foreach (JsonObject enc in Items(src, "encounters")) encounters.Add(Encounter(enc, names, frame, encounterRooms[i]));

            foreach (JsonObject gate in Items(src, "gates")) AddGate(gate, true, names, frame, gates, sideGates);
            foreach (JsonObject gate in Items(src, "sideGates")) AddGate(gate, false, names, frame, gates, sideGates);

            foreach (JsonObject d in Items(src, "decor")) decor.Add(Place(d, frame));
            foreach (JsonObject piece in Items(src["floor"] as JsonObject ?? new JsonObject(), "pieces"))
            {
                JsonObject moved = (JsonObject)piece.DeepClone();
                (int p, int q) = frame.Slot((int)Num(piece["p"]), (int)Num(piece["q"]));
                moved["p"] = p;
                moved["q"] = q;
                if (piece["rot"] != null) moved["rot"] = frame.PieceRot(Num(piece["rot"]));
                floorPieces.Add(moved);
            }
            if (src["script"] is JsonObject roomScript) RoomScript.Merge(script, roomScript, names, frame);
            foreach (JsonObject b in Items(src, "buildings"))
            {
                JsonObject moved = Place(b, frame);
                if (moved["name"] != null) moved["name"] = names.Name(Text(moved["name"]));
                if (moved["leavesWhen"] != null) moved["leavesWhen"] = names.Condition(Text(moved["leavesWhen"]));
                buildings.Add(moved);
            }
            foreach (JsonObject c in Items(src, "collisions"))
            {
                JsonObject moved = (JsonObject)c.DeepClone();
                (double minU, double maxU, double minV, double maxV) = frame.Rect(Num(c["minU"]), Num(c["maxU"]), Num(c["minV"]), Num(c["maxV"]));
                moved["minU"] = minU;
                moved["maxU"] = maxU;
                moved["minV"] = minV;
                moved["maxV"] = maxV;
                if (moved["name"] != null) moved["name"] = names.Name(Text(moved["name"]));
                collisions.Add(moved);
            }
            foreach (JsonObject s in Items(src, "signs")) signs.Add(Place(s, frame));

            if (i == layout.RouteLength - 1 && src["exit"] is JsonObject srcExit)
                exit = new JsonObject { ["point"] = names.Name(Text(srcExit["point"])), ["when"] = names.Condition(Text(srcExit["when"])) };
        }

        // ---- the gates at the entrance of the rooms the generator gated
        string gateType = settings.Doors.GateType;
        int gatesMade = 0;
        for (int i = 1; i < rooms; i++)
        {
            if (!layout.Gated[i]) continue;
            if (gateType.Length == 0) continue;
            PlacedConnection entry = builder.Connections.First(c => !c.IsLoop && c.To.Owner.Index == i);
            int parent = entry.From.Owner.Index;
            if (encounterRooms[parent].Count == 0)
            {
                warnings.Add(Msg.F("room {0} is gated but the room before it ({1}) has no encounter to clear: no gate", labels.Label[i], labels.Label[parent]));
                continue;
            }
            (int, int)[] cells = entry.To.Door.OpeningCells().Take(ProceduralRules.DoorCells).ToArray();     // the outermost cells of the opening
            int si0 = cells.Min(c => c.Item1) - 4 * centerA, si1 = cells.Max(c => c.Item1) - 4 * centerA;
            int sj0 = cells.Min(c => c.Item2) - 4 * centerB, sj1 = cells.Max(c => c.Item2) - 4 * centerB;
            bool row = Sides.AlongU(entry.To.Side) ? false : true;       // a door on a +u / -u side is crossed along u: the gate is a column
            string name = prefixes[i].Name("entrance gate");
            var gate = new JsonObject
            {
                ["name"] = name,
                ["type"] = gateType,
                ["damageable"] = false,
                ["opensWhen"] = string.Join("+", encounterRooms[parent].Select(r => NameRewriter.ClearedPrefix + r)),
            };
            if (encounterRooms[i].Count > 0) gate["room"] = encounterRooms[i][0];
            if (row)
            {
                gate["sj"] = sj0;
                gate["siFrom"] = si0;
                gate["siTo"] = si1;
                gates.Add(gate);
            }
            else
            {
                gate["si"] = si0;
                gate["sjFrom"] = sj0;
                gate["sjTo"] = sj1;
                sideGates.Add(gate);
            }
            gatesMade++;
        }

        // ---- the checkpoints, in the order of the labels
        var checkpoints = new JsonArray();
        var checkpointOf = new int[rooms];
        foreach (int i in labels.Order)
        {
            PlacedRoom room = builder.Rooms[i];
            (double u, double v, double rot) = i == 0 ? Spawn(layout, builder, CenterU, CenterV) : Respawn(builder, drawing, i, CenterU, CenterV);
            var areaNames = new JsonArray();
            int zone = 0;
            foreach ((int a0, int a1, int b0, int b1) in Rects(room.Footprint))
            {
                string zoneName = prefixes[i].Name("zone " + (++zone));
                areas[zoneName] = new JsonObject
                {
                    ["minU"] = 12.0 * (a0 - centerA), ["maxU"] = 12.0 * (a1 + 1 - centerA),
                    ["minV"] = 12.0 * (b0 - centerB), ["maxV"] = 12.0 * (b1 + 1 - centerB)
                };
                areaNames.Add(zoneName);
            }
            string side = labels.Side[i].Length > 0 ? " (" + labels.Side[i] + ")" : "";
            checkpointOf[i] = checkpoints.Count;
            checkpoints.Add(new JsonObject
            {
                ["name"] = labels.Label[i] + side + ": " + room.Room.Name,
                ["label"] = labels.Label[i],
                ["activeAtV"] = NeverByHeight,
                ["u"] = u, ["v"] = v, ["rot"] = rot,
                ["area"] = areaNames
            });
        }

        // ---- the start of the map: the middle of the start room
        (double spawnU, double spawnV, double spawnRot) = Spawn(layout, builder, CenterU, CenterV);

        // ---- the map
        JsonObject floorSource = source["floor"] as JsonObject ?? new JsonObject();
        var floor = new JsonObject
        {
            ["wallsOnEdges"] = true,
            ["voidMargin"] = Number(floorSource["voidMargin"], out int margin) ? margin : 4,
            ["voidTerritory"] = Number(floorSource["voidTerritory"], out int voidTerritory) ? voidTerritory : 74,
            ["drawingPieces"] = floorSource["drawingPieces"] is JsonArray pieces ? pieces.DeepClone() : new JsonArray(58814, 28963, 64648),
            ["pieces"] = floorPieces,
            ["drawing"] = new JsonObject
            {
                ["siStart"] = drawing.SiStart - 4 * centerA,
                ["sjStart"] = drawing.SjStart - 4 * centerB,
                ["lines"] = new JsonArray(drawing.ToLines().Select(l => (JsonNode)JsonValue.Create(l)!).ToArray())
            }
        };

        // How often each floor piece comes up (the dungeon's own pieces and weights go together).
        if (floorSource["drawingPieces"] is JsonArray && floorSource["pieceWeights"] is JsonObject pieceWeights) floor["pieceWeights"] = pieceWeights.DeepClone();

        var root = new JsonObject
        {
            ["format"] = "steambirds-map",
            ["version"] = 1,
            ["id"] = mapId,
            ["name"] = settings.Name.Length > 0 ? settings.Name : mapId,
            ["terrain"] = Text(source["terrain"]),
            ["territory"] = Number(source["territory"], out int territory) ? territory : 0,
            ["note"] = "Generated by the procedural dungeon generator (seed " + layout.Seed + "). Do not edit: the next dungeon is another layout."
        };
        foreach (string key in new[] { "key", "portalItem", "quest" })
        {
            if (Text(source[key]).Length > 0) root[key] = Text(source[key]);
        }
        root["values"] = source["values"] is JsonObject values ? values.DeepClone() : new JsonObject { ["tier"] = 1 };
        root["floor"] = floor;
        root["spawn"] = new JsonObject { ["u"] = spawnU, ["v"] = spawnV, ["rot"] = spawnRot };
        root["points"] = points;
        root["groups"] = groups;
        root["areas"] = areas;
        root["lines"] = new JsonObject();
        root["routes"] = routes;
        root["decor"] = decor;
        root["buildings"] = buildings;
        root["collisions"] = collisions;
        root["checkpoints"] = checkpoints;
        root["gates"] = gates;
        root["sideGates"] = sideGates;
        root["signs"] = signs;
        JsonObject allTypes = source["types"] is JsonObject types ? (JsonObject)types.DeepClone() : new JsonObject();
        foreach ((string derivedId, JsonNode? derived) in derivedTypes) allTypes[derivedId] = derived?.DeepClone();
        root["types"] = allTypes;
        root["encounters"] = encounters;
        if (exit != null) root["exit"] = exit;
        if (script.Count > 0)
        {
            script["note"] = "Made of the scripts of the rooms (each name starts with the room's prefix, r<number>.). Do not edit: the next dungeon is another layout.";
            root["script"] = script;
        }
        root["layout"] = LayoutSection(layout, folder, labels, checkpointOf, gatesMade, centerA, centerB);

        var result = new AssembledMap { Root = root };
        result.Warnings.AddRange(warnings);
        return result;
    }

    // ------------------------------------------------------------------ the sections of a room

    private static double Num(JsonNode? node) => Double(node, out double v) ? v : 0.0;

    private static IEnumerable<JsonObject> Items(JsonObject parent, string key)
    {
        if (!(parent[key] is JsonArray array)) yield break;
        foreach (JsonNode? item in array)
        {
            if (item is JsonObject obj) yield return obj;
        }
    }

    // A copy of an object that has u, v and rot (a point, a decoration, a sign...), moved to the room's place.
    private static JsonObject Place(JsonObject source, RoomFrame frame)
    {
        var copy = (JsonObject)source.DeepClone();
        (double u, double v) = frame.Point(Num(source["u"]), Num(source["v"]));
        copy["u"] = u;
        copy["v"] = v;
        if (source["rot"] != null || frame.Turns != 0) copy["rot"] = frame.Rot(Num(source["rot"]));
        return copy;
    }

    private static JsonObject RectObject(JsonObject source, RoomFrame frame)
    {
        var copy = (JsonObject)source.DeepClone();
        (double minU, double maxU, double minV, double maxV) = frame.Rect(Num(source["minU"]), Num(source["maxU"]), Num(source["minV"]), Num(source["maxV"]));
        copy["minU"] = minU;
        copy["maxU"] = maxU;
        copy["minV"] = minV;
        copy["maxV"] = maxV;
        return copy;
    }

    private static JsonObject Encounter(JsonObject source, NameRewriter names, RoomFrame frame, List<string> roomNames)
    {
        var copy = (JsonObject)source.DeepClone();
        string room = Text(source["room"]);
        string area = Text(source["area"]).Length > 0 ? Text(source["area"]) : room;
        copy["room"] = names.Name(room);
        copy["area"] = names.Name(area);
        if (source["wakes"] != null) copy["wakes"] = names.Condition(Text(source["wakes"]));
        roomNames.Add(names.Name(room));
        foreach (JsonObject placed in Items(copy, "enemies")) Group(placed, names, frame);
        foreach (JsonObject wave in Items(copy, "waves"))
        {
            foreach (JsonObject placed in Items(wave, "groups")) Group(placed, names, frame);
        }
        return copy;
    }

    // A group of enemies of an encounter (or of a wave): the positions move, the route and the wake condition are renamed.
    private static void Group(JsonObject placed, NameRewriter names, RoomFrame frame)
    {
        if (placed["type"] != null) placed["type"] = names.Type(Text(placed["type"]));
        if (placed["wakes"] != null) placed["wakes"] = names.Condition(Text(placed["wakes"]));
        if (Text(placed["route"]).Length > 0) placed["route"] = names.Name(Text(placed["route"]));
        if (placed["pos"] is JsonArray pos)
        {
            var moved = new JsonArray();
            foreach (JsonNode? p in pos)
            {
                JsonObject position = Place((JsonObject)p!, frame);
                // The second unit of a position ("also") is a type of the room too, and turns with it.
                if (position["also"] is JsonObject also)
                {
                    if (also["type"] != null) also["type"] = names.Type(Text(also["type"]));
                    also["rot"] = frame.Rot(Num(also["rot"]));
                }
                moved.Add(position);
            }
            placed["pos"] = moved;
        }
    }

    private static void AddGate(JsonObject gate, bool isRow, NameRewriter names, RoomFrame frame, JsonArray rows, JsonArray columns)
    {
        var copy = (JsonObject)gate.DeepClone();
        Number(gate[isRow ? "sj" : "si"], out int fixedCell);
        Number(gate[isRow ? "siFrom" : "sjFrom"], out int from);
        Number(gate[isRow ? "siTo" : "sjTo"], out int to);
        foreach (string key in new[] { "sj", "siFrom", "siTo", "si", "sjFrom", "sjTo" }) copy.Remove(key);
        (bool row, int cell, int low, int high) = frame.Gate(isRow, fixedCell, from, to);
        copy["name"] = names.Name(Text(gate["name"]));
        if (Text(gate["type"]).Length > 0) copy["type"] = names.Type(Text(gate["type"]));
        if (Text(gate["room"]).Length > 0) copy["room"] = names.Name(Text(gate["room"]));
        if (gate["opensWhen"] != null) copy["opensWhen"] = names.Condition(Text(gate["opensWhen"]));
        if (row)
        {
            copy["sj"] = cell;
            copy["siFrom"] = low;
            copy["siTo"] = high;
            rows.Add(copy);
        }
        else
        {
            copy["si"] = cell;
            copy["sjFrom"] = low;
            copy["sjTo"] = high;
            columns.Add(copy);
        }
    }

    // ------------------------------------------------------------------ places

    // Facing of a plane in the world for a direction on the map: +u is 45, +v 315, -u 225, -v 135.
    private static double Facing(Side side) => side switch { Side.PlusU => 45.0, Side.PlusV => 315.0, Side.MinusU => 225.0, _ => 135.0 };

    private static (double U, double V, double Rot) Spawn(GeneratedLayout layout, LayoutBuilder builder, Func<int, double> centerU, Func<int, double> centerV)
    {
        (int si, int sj) = layout.SpawnCell;
        Side leaves = Side.PlusU;
        PlacedConnection? next = builder.Connections.FirstOrDefault(c => !c.IsLoop && c.From.Owner.Index == 0 && c.To.Owner.Index == 1);
        if (next != null) leaves = next.From.Side;
        return (centerU(si), centerV(sj), Facing(leaves));
    }

    // Just inside the door a room is entered by (one cell behind the opening), facing into the room.
    private static (double U, double V, double Rot) Respawn(LayoutBuilder builder, FloorDrawing drawing, int room, Func<int, double> centerU, Func<int, double> centerV)
    {
        PlacedConnection entry = builder.Connections.First(c => !c.IsLoop && c.To.Owner.Index == room);
        RoomDoor door = entry.To.Door;
        (int, int)[] inside = door.InsideCells().ToArray();
        (int da, int db) = Sides.Dir(door.Side);
        // one cell deeper, when it is free floor too
        bool deeper = inside.All(c => drawing.Get(c.Item1 - da, c.Item2 - db) == FloorDrawing.Free);
        double si = inside.Average(c => (double)c.Item1) - (deeper ? da : 0), sj = inside.Average(c => (double)c.Item2) - (deeper ? db : 0);
        return (centerU((int)Math.Floor(si)) + (si - Math.Floor(si)) * 3.0, centerV((int)Math.Floor(sj)) + (sj - Math.Floor(sj)) * 3.0, Facing(Sides.Opposite(door.Side)));
    }

    // The tiles of a room as a few rectangles (rows of tiles that line up are joined).
    private static List<(int A0, int A1, int B0, int B1)> Rects(IEnumerable<(int A, int B)> footprint)
    {
        var set = new HashSet<(int A, int B)>(footprint);
        var used = new HashSet<(int A, int B)>();
        var rects = new List<(int, int, int, int)>();
        foreach ((int a, int b) in set.OrderBy(t => t.B).ThenBy(t => t.A))
        {
            if (used.Contains((a, b))) continue;
            int a1 = a;
            while (set.Contains((a1 + 1, b)) && !used.Contains((a1 + 1, b))) a1++;
            int b1 = b;
            while (Enumerable.Range(a, a1 - a + 1).All(x => set.Contains((x, b1 + 1)) && !used.Contains((x, b1 + 1)))) b1++;
            for (int x = a; x <= a1; x++)
            {
                for (int y = b; y <= b1; y++) used.Add((x, y));
            }
            rects.Add((a, a1, b, b1));
        }
        return rects;
    }

    // ------------------------------------------------------------------ the layout section

    // The pieces of the floor the minimap and the world floor show step by step (LayoutReveal), in the tiles of the map (the layout
    // moved to the origin): a room with the corridor it is entered through ("label" of the room, "parent" the room the way comes
    // from), or the corridor of a loop on its own ("loop": true, "near" the rooms it joins). "tiles" is a flat list a, b, a, b...
    // The server sends the tiles of a piece to a player when the plane gets near it or the player reaches a room on the way to it.
    private static JsonArray RevealSection(GeneratedLayout layout, RoomLabels labels, int centerA, int centerB)
    {
        LayoutReveal reveal = LayoutReveal.Build(layout);
        var list = new JsonArray();
        foreach (RevealGroup group in reveal.Groups)
        {
            var tiles = new JsonArray();
            foreach ((int a, int b) in group.Tiles)
            {
                tiles.Add(a - centerA);
                tiles.Add(b - centerB);
            }
            var entry = new JsonObject { ["tiles"] = tiles };
            if (group.Room >= 0)
            {
                entry["label"] = labels.Label[group.Room];
                if (group.Parent >= 0) entry["parent"] = labels.Label[group.Parent];
            }
            else
            {
                PlacedConnection c = layout.Builder.Connections[group.Connection];
                entry["loop"] = true;
                entry["near"] = new JsonArray(labels.Label[c.From.Owner.Index], labels.Label[c.To.Owner.Index]);
            }
            list.Add(entry);
        }
        return list;
    }

    private static JsonObject LayoutSection(GeneratedLayout layout, ProceduralFolder folder, RoomLabels labels, int[] checkpointOf, int gates, int centerA, int centerB)
    {
        LayoutBuilder builder = layout.Builder;
        var roomList = new JsonArray();
        for (int i = 0; i < builder.Rooms.Count; i++)
        {
            PlacedRoom room = builder.Rooms[i];
            RoomRole role = layout.Roles[i];
            var entry = new JsonObject
            {
                ["label"] = labels.Label[i],
                ["prefix"] = "r" + labels.Label[i] + ".",
                ["file"] = room.Room.Id,
                ["type"] = ProceduralRules.FolderName(role.Type),
                ["turns"] = room.Rot,
                ["gate"] = layout.Gated[i],
                ["checkpoint"] = checkpointOf[i]
            };
            if (i > 0) entry["parent"] = labels.Label[role.Parent];
            if (labels.Side[i].Length > 0) entry["side"] = labels.Side[i];
            roomList.Add(entry);
        }
        var corridors = new JsonArray();
        foreach (PlacedConnection c in builder.Connections)
        {
            corridors.Add(new JsonObject
            {
                ["from"] = labels.Label[c.From.Owner.Index], ["to"] = labels.Label[c.To.Owner.Index],
                ["tiles"] = c.Connector.Tiles.Length, ["shape"] = c.Connector.Shape.ToString().ToLowerInvariant(), ["loop"] = c.IsLoop
            });
        }
        var main = new JsonArray();
        for (int i = 0; i < layout.RouteLength; i++) main.Add(labels.Label[i]);
        var section = new JsonObject
        {
            ["seed"] = layout.Seed.ToString(),
            ["generatorVersion"] = GeneratorVersion,
            ["dungeon"] = folder.Settings.Name,
            ["main"] = main,
            ["boss"] = labels.Label[layout.RouteLength - 1],
            ["gates"] = gates,
            ["rooms"] = roomList,
            ["corridors"] = corridors
        };
        if (layout.Direction.HasValue) section["direction"] = RouteDirections.Name(layout.Direction.Value);
        section["reveal"] = RevealSection(layout, labels, centerA, centerB);
        return section;
    }
}
