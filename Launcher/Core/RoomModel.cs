using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

internal sealed class RoomDoorMark
{
    public string Id = "";
    public Side Side;
    public int Tile;                  // the tile along the side: b for a door on a +u / -u side, a for a +v / -v side
    public int Thickness = 1;
}

// A NEW room, made by the launcher before it is opened in the Map editor: a rectangle of whole tiles (or the floor of an area of a map, MapRegionCopier) with
// a door marker on some sides and maybe the enemies of that area. ToJson writes it as a room file (`steambirds-room`): the floor drawing closed by a wall ring
// of `Thickness` cells, the doors, the middle of the room and, when there are enemies, the room's own encounter (area "hall"). A room that already exists is
// never loaded into this class: the Rooms page reads it with RoomSummary and the Map editor edits it as a document (Editor\RoomDocument.cs).
internal sealed class RoomModel
{
    public JsonObject Root { get; private set; } = new JsonObject();
    public string Id = "";
    public RoomType Type;
    public string Name = "";
    public int Thickness = 1;
    public HashSet<(int A, int B)> Tiles = new HashSet<(int A, int B)>();
    public List<RoomDoorMark> Doors = new List<RoomDoorMark>();
    public List<RoomPlacement> Enemies = new List<RoomPlacement>();

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // A new room: a floor of 3 x 3 tiles with a door in the middle of each side.
    public static RoomModel NewRoom(RoomType type, string id, string name)
    {
        var model = new RoomModel { Id = id, Type = type, Name = name };
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++) model.Tiles.Add((a, b));
        int n = 0;
        foreach (Side side in new[] { Side.MinusV, Side.PlusV, Side.MinusU, Side.PlusU })
            model.Doors.Add(new RoomDoorMark { Id = "d" + (++n), Side = side, Tile = 1, Thickness = 1 });
        model.Root = new JsonObject
        {
            ["format"] = ProceduralRules.RoomFormat,
            ["version"] = 1,
            ["id"] = id,
            ["weight"] = 1,
            ["unique"] = false
        };
        return model;
    }

    // The tile a door marker is on: the outermost tile of the room on its line.
    public bool BoundaryOf(RoomDoorMark door, out int a, out int b) => RoomFile.ResolveBoundary(Tiles, door.Side, door.Tile, out a, out b);

    // The floor as a drawing: every cell of a tile is floor, except the wall ring that closes the shape (`Thickness` cells along an edge that has no tile
    // behind it, and the corner square at a corner where the diagonal tile is missing).
    private static List<string> MakeLines(HashSet<(int A, int B)> tiles, int minA, int maxA, int minB, int maxB, int t)
    {
        bool Has(int a, int b) => tiles.Contains((a, b));
        var lines = new List<string>();
        var row = new StringBuilder();
        for (int sj = 4 * (maxB + 1) - 1; sj >= 4 * minB; sj--)
        {
            row.Clear();
            for (int si = 4 * minA; si < 4 * (maxA + 1); si++)
            {
                int a = FloorDiv(si, 4), b = FloorDiv(sj, 4), i = si - 4 * a, j = sj - 4 * b;
                if (!Has(a, b)) { row.Append(FloorDrawing.NoFloor); continue; }
                bool left = i < t, right = i >= 4 - t, down = j < t, up = j >= 4 - t;
                bool wall = (left && !Has(a - 1, b)) || (right && !Has(a + 1, b)) || (down && !Has(a, b - 1)) || (up && !Has(a, b + 1)) ||
                            (left && down && !Has(a - 1, b - 1)) || (right && down && !Has(a + 1, b - 1)) ||
                            (left && up && !Has(a - 1, b + 1)) || (right && up && !Has(a + 1, b + 1));
                row.Append(wall ? FloorDrawing.Wall : FloorDrawing.Free);
            }
            lines.Add(row.ToString());
        }
        return lines;
    }

    private static int FloorDiv(int value, int by) => (int)Math.Floor(value / (double)by);

    // The file as text. The room is moved so its lowest tile is 0, 0 (the doors and the enemies move with it).
    public string ToJson()
    {
        JsonObject root = (JsonObject)Root.DeepClone();
        int minA = Tiles.Count > 0 ? Tiles.Min(x => x.A) : 0, minB = Tiles.Count > 0 ? Tiles.Min(x => x.B) : 0;
        int maxA = Tiles.Count > 0 ? Tiles.Max(x => x.A) : 0, maxB = Tiles.Count > 0 ? Tiles.Max(x => x.B) : 0;
        double shiftU = 12.0 * minA, shiftV = 12.0 * minB;
        double cu = 6.0 * (maxA - minA + 1), cv = 6.0 * (maxB - minB + 1);

        root["format"] = ProceduralRules.RoomFormat;
        root["version"] = 1;
        root["id"] = Id;
        root["name"] = Name;

        FloorDrawing drawing = Tiles.Count == 0 ? FloorDrawing.Cover(new[] { (0, 0) }) : MakeDrawing(minA, maxA, minB, maxB);
        if (root["floor"] is not JsonObject floor) root["floor"] = floor = new JsonObject();
        floor["drawing"] = new JsonObject
        {
            ["siStart"] = 0,
            ["sjStart"] = 0,
            ["lines"] = new JsonArray(drawing.ToLines().Select(l => (JsonNode)JsonValue.Create(l)!).ToArray())
        };

        var doors = new JsonArray();
        foreach (RoomDoorMark d in Doors)
        {
            var o = new JsonObject { ["id"] = d.Id, ["side"] = Sides.Name(d.Side), ["tile"] = d.Tile - (Sides.AlongU(d.Side) ? minB : minA), ["thickness"] = d.Thickness };
            doors.Add(o);
        }
        root["doors"] = doors;

        if (root["points"] is not JsonObject points) root["points"] = points = new JsonObject();
        points["center"] = new JsonObject { ["u"] = Round(cu), ["v"] = Round(cv), ["rot"] = 45 };

        if (Enemies.Count > 0) WriteEnemies(root, shiftU, shiftV, maxA - minA + 1, maxB - minB + 1);

        if (Type == RoomType.Boss && root["exit"] == null)
        {
            points["exit"] = new JsonObject { ["u"] = Round(cu), ["v"] = Round(cv * 0.6), ["rot"] = 135 };
            // the exit opens when the room's own encounter is cleared; a boss room with no enemies has none, so its exit has no condition
            root["exit"] = Enemies.Count > 0 ? new JsonObject { ["point"] = "exit", ["when"] = "cleared:hall" } : new JsonObject { ["point"] = "exit" };
        }
        return root.ToJsonString(WriteOptions) + "\n";
    }

    private FloorDrawing MakeDrawing(int minA, int maxA, int minB, int maxB)
    {
        var moved = new HashSet<(int A, int B)>(Tiles.Select(t => (t.A - minA, t.B - minB)));
        FloorDrawing.TryParse(0, 0, MakeLines(moved, 0, maxA - minA, 0, maxB - minB, Thickness), out FloorDrawing? drawing, out _);
        return drawing ?? FloorDrawing.Cover(new[] { (0, 0) });
    }

    // The enemies go into the room's own encounter (area "hall", the whole room).
    private void WriteEnemies(JsonObject root, double shiftU, double shiftV, int tilesA, int tilesB)
    {
        var encounter = new JsonObject { ["room"] = "hall", ["area"] = "hall", ["wakes"] = "onEnter" };
        if (Type == RoomType.Miniboss) encounter["miniboss"] = true;
        if (Type == RoomType.Boss) encounter["boss"] = true;
        var groups = new JsonArray();
        foreach (IGrouping<string, RoomPlacement> byType in Enemies.GroupBy(e => e.Type))
        {
            var pos = new JsonArray();
            foreach (RoomPlacement e in byType) pos.Add(new JsonObject { ["u"] = Round(e.U - shiftU), ["v"] = Round(e.V - shiftV), ["rot"] = Round(e.Rot) });
            groups.Add(new JsonObject { ["type"] = byType.Key, ["pos"] = pos });
        }
        encounter["enemies"] = groups;
        root["encounters"] = new JsonArray { encounter };
        root["areas"] = new JsonObject { ["hall"] = new JsonObject { ["minU"] = 0, ["maxU"] = 12 * tilesA, ["minV"] = 0, ["maxV"] = 12 * tilesB } };
    }

    public void Save(string path) => TextFiles.WriteAtomic(path, ToJson(), false);

    private static double Round(double value) => Math.Round(value, 2);
}
