using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// One named area of a map (a room of a fixed dungeon is usually an area with an encounter in it).
internal sealed record MapArea(string Name, double MinU, double MaxU, double MinV, double MaxV, int Enemies);

// "Copy from a map...": a new room of a procedural dungeon made from an area of a fixed dungeon map. The tiles of the map's floor inside the area are the
// shape (the room's own wall ring closes it), every enemy of the map inside the area is placed, and the unit types they use that the dungeon does not
// have yet are offered to be copied into its _dungeonassets.json. Doors are not copied (a fixed room's doors are part of its walls): the new room gets one in the
// middle of each side where it can, and the room editor opens on it to be fixed.
internal static class MapRegionCopier
{
    // The areas of a map, biggest enemy count first.
    public static List<MapArea> Areas(string map)
    {
        var list = new List<MapArea>();
        JsonObject? root = Read(map);
        if (root?["areas"] is not JsonObject areas) return list;
        foreach ((string name, JsonNode? node) in areas)
        {
            if (node is not JsonObject a) continue;
            double minU = Num(a["minU"]), maxU = Num(a["maxU"]), minV = Num(a["minV"]), maxV = Num(a["maxV"]);
            if (maxU <= minU || maxV <= minV) continue;
            var area = new MapArea(name, minU, maxU, minV, maxV, 0);
            list.Add(area with { Enemies = EnemiesIn(root, area).Count });
        }
        return list.OrderByDescending(a => a.Enemies).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // The room made from the area. `error` says why it cannot be made (the area is too big, has no floor...). `typesToAdd` holds the unit types of the map the
    // enemies use that `dungeonTypes` does not have: the caller copies them into the dungeon's settings (after asking).
    public static RoomModel? Copy(string map, MapArea area, RoomType type, string id, JsonObject dungeonTypes, RoomLimits limits, out JsonObject typesToAdd, out string error)
    {
        typesToAdd = new JsonObject();
        error = "";
        JsonObject? root = Read(map);
        JsonObject? drawing = (root?["floor"] as JsonObject)?["drawing"] as JsonObject;
        if (root == null || drawing == null || drawing["lines"] is not JsonArray lineArray || drawing["siStart"] == null || drawing["sjStart"] == null)
        {
            error = L.T("The map has no floor drawing to copy from.");
            return null;
        }
        var lines = lineArray.Select(l => l is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "").ToList();
        if (!FloorDrawing.TryParse(drawing["siStart"]!.GetValue<int>(), drawing["sjStart"]!.GetValue<int>(), lines, out FloorDrawing? floor, out string parseError))
        {
            error = parseError;
            return null;
        }

        // the tiles of the floor whose middle is inside the area
        var tiles = floor!.Tiles().Where(t =>
        {
            double u = 12.0 * t.A + 6.0, v = 12.0 * t.B + 6.0;
            return u >= area.MinU && u <= area.MaxU && v >= area.MinV && v <= area.MaxV;
        }).ToList();
        if (tiles.Count == 0)
        {
            error = L.T("There is no floor inside this area.");
            return null;
        }
        int minA = tiles.Min(t => t.A), maxA = tiles.Max(t => t.A), minB = tiles.Min(t => t.B), maxB = tiles.Max(t => t.B);
        int wide = maxA - minA + 1, tall = maxB - minB + 1;
        if (wide > limits.MaxRoomTiles || tall > limits.MaxRoomTiles)
        {
            error = L.F("The area is {0} x {1} tiles and a room is at most {2} x {2}: copy a smaller area.", wide, tall, limits.MaxRoomTiles);
            return null;
        }

        RoomModel model = RoomModel.NewRoom(type, id, area.Name.Replace('_', ' '));
        model.Tiles.Clear();
        model.Doors.Clear();
        model.Thickness = Math.Min(wide, tall) < 3 ? 1 : 2;
        model.Root["note"] = "Copied from the area '" + area.Name + "' of the map " + map + ".";
        foreach ((int a, int b) in tiles) model.Tiles.Add((a - minA, b - minB));

        // one door in the middle of each side that has a tile there
        int n = 0;
        foreach (Side side in new[] { Side.MinusV, Side.PlusV, Side.MinusU, Side.PlusU })
        {
            int middle = Sides.AlongU(side) ? (tall - 1) / 2 : (wide - 1) / 2;
            var mark = new RoomDoorMark { Id = "d" + (++n), Side = side, Tile = middle, Thickness = model.Thickness };
            if (model.BoundaryOf(mark, out _, out _)) model.Doors.Add(mark);
        }

        // the enemies inside the area, with the places moved to the room's own frame
        double shiftU = 12.0 * minA, shiftV = 12.0 * minB;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string unitType, double u, double v, double rot) in EnemiesIn(root, area))
        {
            model.Enemies.Add(new RoomPlacement { Type = unitType, U = Math.Round(u - shiftU, 2), V = Math.Round(v - shiftV, 2), Rot = rot });
            used.Add(unitType);
        }
        if (root["types"] is JsonObject mapTypes)
        {
            foreach (string t in used.OrderBy(x => x, StringComparer.Ordinal))
            {
                if (dungeonTypes[t] == null && mapTypes[t] != null) typesToAdd[t] = mapTypes[t]!.DeepClone();
            }
        }
        return model;
    }

    // The enemies of every encounter of the map that stand inside the area.
    private static List<(string Type, double U, double V, double Rot)> EnemiesIn(JsonObject root, MapArea area)
    {
        var found = new List<(string, double, double, double)>();
        if (root["encounters"] is not JsonArray encounters) return found;
        foreach (JsonNode? e in encounters)
        {
            if (e is not JsonObject encounter || encounter["enemies"] is not JsonArray groups) continue;
            foreach (JsonNode? g in groups)
            {
                if (g is not JsonObject group) continue;
                string type = group["type"] is JsonValue t && t.TryGetValue(out string? s) && s != null ? s : "";
                if (type.Length == 0) continue;
                foreach (JsonNode? p in group["pos"] as JsonArray ?? new JsonArray())
                {
                    if (p is not JsonObject pos) continue;
                    double u = Num(pos["u"]), v = Num(pos["v"]);
                    if (u >= area.MinU && u <= area.MaxU && v >= area.MinV && v <= area.MaxV) found.Add((type, u, v, Num(pos["rot"], 315)));
                }
            }
        }
        return found;
    }

    private static JsonObject? Read(string map)
    {
        try
        {
            string path = Path.Combine(LauncherPaths.MapsFolder, map + ".json");
            return JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) as JsonObject;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static double Num(JsonNode? node, double fallback = 0) => node is JsonValue v && v.TryGetValue(out double d) ? d : fallback;
}
