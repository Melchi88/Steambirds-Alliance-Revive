using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// The door markers of a room (`doors` of the room file) as the Map editor works on them in room mode: a click on the outer wall of the floor puts a marker there
// or takes it away, and the marker is drawn where the wall may open. A marker is `{ id, side, tile, thickness, gate }`: the side of the room it is on, the
// tile along that side (b for a door on a +u / -u side, a for a +v / -v side), how many cells of wall it opens through and how the gate in it works
// (Shared\Procedural\RoomFile.cs reads and checks them). Positions are in tiles of the document (the room is moved to the origin when it is saved).
internal static class RoomDoors
{
    private static readonly Side[] AllSides = { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV };

    // The tile of the room a marker is on: the outermost tile of its line (the way RoomFile finds it). False when the line has no tile.
    public static bool BoundaryOf(FloorGrid floor, Side side, int tile, out int a, out int b) => RoomFile.ResolveBoundary(floor.Tiles, side, tile, out a, out b);

    // The exposed tile edge nearest to the point (within 4 units), as a marker with no id yet. Null when the point is not near the outer wall of a tile.
    public static (Side Side, int Tile)? PickEdge(FloorGrid floor, double u, double v)
    {
        (Side, int)? best = null;
        double bestDistance = 4.0;
        int ca = (int)Math.Floor(u / 12), cb = (int)Math.Floor(v / 12);
        for (int a = ca - 1; a <= ca + 1; a++)
        {
            for (int b = cb - 1; b <= cb + 1; b++)
            {
                if (!floor.HasTile(a, b)) continue;
                foreach (Side side in AllSides)
                {
                    (int da, int db) = Sides.Dir(side);
                    if (floor.HasTile(a + da, b + db)) continue;
                    double edgeU = side == Side.PlusU ? 12.0 * (a + 1) : side == Side.MinusU ? 12.0 * a : double.NaN;
                    double edgeV = side == Side.PlusV ? 12.0 * (b + 1) : side == Side.MinusV ? 12.0 * b : double.NaN;
                    double distance = Sides.AlongU(side) ? Math.Abs(u - edgeU) : Math.Abs(v - edgeV);
                    bool along = Sides.AlongU(side) ? v >= 12.0 * b && v <= 12.0 * (b + 1) : u >= 12.0 * a && u <= 12.0 * (a + 1);
                    if (!along || distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = (side, Sides.AlongU(side) ? b : a);
                }
            }
        }
        return best;
    }

    // How many cells of wall the opening has to go through at this tile: the wall the floor already has there (1 to 3).
    public static int WallThickness(FloorGrid floor, Side side, int a, int b)
    {
        int per = MapCoords.SubsPerTile;
        int count = 0;
        // the two central cells of the tile along the side are the opening; look at the first of them, from the outside in
        for (int depth = 0; depth < 3; depth++)
        {
            int along = 1;
            int si, sj;
            switch (side)
            {
                case Side.PlusU: si = a * per + (per - 1 - depth); sj = b * per + along; break;
                case Side.MinusU: si = a * per + depth; sj = b * per + along; break;
                case Side.PlusV: si = a * per + along; sj = b * per + (per - 1 - depth); break;
                default: si = a * per + along; sj = b * per + depth; break;
            }
            if (!floor.IsWall(si, sj)) break;
            count++;
        }
        return Math.Max(1, count);
    }

    // Puts a door at the point, or takes the one that is there away. Returns what happened (null: nothing near enough; a text for the status bar otherwise)
    // and whether the markers changed.
    public static bool Toggle(FloorGrid floor, JsonArray doors, double u, double v, Action beforeChange, out string message)
    {
        message = "";
        (Side Side, int Tile)? edge = PickEdge(floor, u, v);
        if (edge == null)
        {
            message = L.T("Click the outer wall of the room to put a door there or take it away.");
            return false;
        }
        (Side side, int tile) = edge.Value;
        string name = Sides.Name(side);
        foreach (JsonObject door in Json.Objects(doors))
        {
            if (Json.Str(door, "side") != name || Json.Int(door, "tile", int.MinValue) != tile) continue;
            beforeChange();
            doors.Remove(door);
            message = L.T("Door taken away.");
            return true;
        }
        if (!BoundaryOf(floor, side, tile, out int a, out int b))
        {
            message = L.T("A door goes on the outermost tile of its line.");
            return false;
        }
        int n = 1;
        var ids = new HashSet<string>(Json.Objects(doors).Select(d => Json.Str(d, "id")));
        while (ids.Contains("d" + n)) n++;
        beforeChange();
        doors.Add(new JsonObject { ["id"] = "d" + n, ["side"] = name, ["tile"] = tile, ["thickness"] = WallThickness(floor, side, a, b) });
        message = L.T("Door put on the wall.");
        return true;
    }

    // The markers whose line has no tile left (the floor changed under them).
    public static List<JsonObject> Orphans(FloorGrid floor, JsonArray? doors)
    {
        var list = new List<JsonObject>();
        foreach (JsonObject door in Json.Objects(doors))
        {
            if (!Sides.TryParse(Json.Str(door, "side"), out Side side) || !BoundaryOf(floor, side, Json.Int(door, "tile"), out _, out _)) list.Add(door);
        }
        return list;
    }
}
