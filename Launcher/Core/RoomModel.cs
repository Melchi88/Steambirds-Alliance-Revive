using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

internal sealed class RoomPlacement
{
    public string Type = "";
    public double U;
    public double V;
    public double Rot = 315;
}

internal sealed class RoomDoorMark
{
    public string Id = "";
    public Side Side;
    public int Tile;                  // the tile along the side: b for a door on a +u / -u side, a for a +v / -v side
    public int Thickness = 1;
    public string Gate = "auto";
}

// A room file (procedural_dungeons\<dungeon>\<type>\<id>.json) as the room editor works on it: the floor as a set of whole tiles (the
// drawing is made from it: closed by a wall ring of `Thickness` cells), the door markers and the enemies of the room's encounter.
// Everything else of the file (waves, gates, decoration, script, notes of the enemies...) stays in `Root` and is written back as it is.
// What the editor cannot represent is left alone: a drawing with inner walls keeps its drawing (`ShapeEditable` is false), and an
// encounter with more than types and positions keeps its enemies (`EnemiesEditable` is false).
internal sealed class RoomModel
{
    public JsonObject Root { get; private set; } = new JsonObject();
    public string Id = "";
    public RoomType Type;
    public string Name = "";
    public string Author = "";
    public string Note = "";
    public double Weight = 1;
    public bool Unique;
    public HashSet<(int A, int B)> Tiles = new HashSet<(int A, int B)>();
    public int Thickness = 1;
    public bool ShapeEditable = true;
    public bool EnemiesEditable = true;
    public List<RoomDoorMark> Doors = new List<RoomDoorMark>();
    public List<RoomPlacement> Enemies = new List<RoomPlacement>();
    private FloorDrawing? keptDrawing;      // the drawing as it was, when the shape is not editable

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ------------------------------------------------------------------ reading

    public static RoomModel Load(string path, RoomType type) =>
        FromText(TextFiles.ReadKeepingBom(path, out _), Path.GetFileNameWithoutExtension(path), type);

    // The model of a room file's text. Throws (FormatException, JsonException) with the reason when the text is not a room the editor can open.
    public static RoomModel FromText(string text, string id, RoomType type)
    {
        JsonNode? node = JsonNode.Parse(text, null, JsoncFile.ParseOptions);
        if (node is not JsonObject root) throw new FormatException(L.T("The file is not a JSON object."));
        var model = new RoomModel { Root = root, Id = id, Type = type };
        model.Name = Str(root["name"]);
        model.Author = Str(root["author"]);
        model.Note = Str(root["note"]);
        model.Weight = root["weight"] is JsonValue w && w.TryGetValue(out double weight) ? weight : 1;
        model.Unique = root["unique"] is JsonValue u && u.TryGetValue(out bool unique) && unique;

        JsonObject? drawing = (root["floor"] as JsonObject)?["drawing"] as JsonObject;
        if (drawing == null || drawing["lines"] is not JsonArray lineArray || drawing["siStart"] is not JsonValue si || drawing["sjStart"] is not JsonValue sj)
            throw new FormatException(L.T("The room has no floor drawing."));
        var lines = lineArray.Select(l => Str(l)).ToList();
        if (!FloorDrawing.TryParse(si.GetValue<int>(), sj.GetValue<int>(), lines, out FloorDrawing? parsed, out string error)) throw new FormatException(error);
        model.Tiles = new HashSet<(int A, int B)>(parsed!.Tiles());
        // can the drawing be made again from the tiles? Then the shape is edited as tiles; if not (inner walls, odd thickness) it stays as it is
        model.ShapeEditable = false;
        for (int t = 1; t <= 3; t++)
        {
            if (!SameLines(lines, parsed.SiStart, parsed.SjStart, model.Tiles, t, false)) continue;
            model.Thickness = t;
            model.ShapeEditable = true;
            break;
        }
        if (!model.ShapeEditable) model.keptDrawing = parsed;

        if (root["doors"] is JsonArray doors)
        {
            foreach (JsonNode? d in doors)
            {
                if (d is not JsonObject o || !Sides.TryParse(Str(o["side"]), out Side side)) continue;
                model.Doors.Add(new RoomDoorMark
                {
                    Id = Str(o["id"]), Side = side, Tile = o["tile"] is JsonValue t ? t.GetValue<int>() : 0,
                    Thickness = o["thickness"] is JsonValue th ? th.GetValue<int>() : 1, Gate = Str(o["gate"]).Length > 0 ? Str(o["gate"]) : "auto"
                });
            }
        }

        // the enemies of the first encounter (the room's own: "hall"); others are left alone
        if (root["encounters"] is JsonArray encounters && encounters.Count > 0 && encounters[0] is JsonObject encounter)
        {
            foreach (JsonNode? g in encounter["enemies"] as JsonArray ?? new JsonArray())
            {
                if (g is not JsonObject group) continue;
                if (group.Any(p => p.Key != "type" && p.Key != "pos" && p.Key != "note")) model.EnemiesEditable = false;
                foreach (JsonNode? p in group["pos"] as JsonArray ?? new JsonArray())
                {
                    if (p is not JsonObject pos) continue;
                    model.Enemies.Add(new RoomPlacement { Type = Str(group["type"]), U = Num(pos["u"]), V = Num(pos["v"]), Rot = Num(pos["rot"], 315) });
                }
            }
            if (encounters.Count > 1) model.EnemiesEditable = true;       // the others are not touched
        }
        return model;
    }

    // Takes everything of another model (the editor window keeps its own object; the text editor of the room hands it a new one). The id stays.
    public void ReplaceWith(RoomModel other)
    {
        Root = other.Root;
        Type = other.Type;
        Name = other.Name;
        Author = other.Author;
        Note = other.Note;
        Weight = other.Weight;
        Unique = other.Unique;
        Tiles = other.Tiles;
        Thickness = other.Thickness;
        ShapeEditable = other.ShapeEditable;
        EnemiesEditable = other.EnemiesEditable;
        Doors = other.Doors;
        Enemies = other.Enemies;
        keptDrawing = other.keptDrawing;
    }

    // A new room: a floor of 3 x 3 tiles with a door in the middle of each side.
    public static RoomModel NewRoom(RoomType type, string id, string name)
    {
        var model = new RoomModel { Id = id, Type = type, Name = name, Author = "" };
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

    // ------------------------------------------------------------------ the drawing

    // The drawing of the tiles: every cell of a tile is floor, except the wall ring that closes the shape (`thickness` cells along an edge
    // that has no tile behind it, and the corner square at a corner where the diagonal tile is missing).
    private static List<string> MakeLines(HashSet<(int A, int B)> tiles, int minA, int maxA, int minB, int maxB, int t)
    {
        bool Has(int a, int b) => tiles.Contains((a, b));
        var lines = new List<string>();
        for (int sj = 4 * (maxB + 1) - 1; sj >= 4 * minB; sj--)
        {
            var row = new System.Text.StringBuilder();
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

    private static bool SameLines(List<string> lines, int siStart, int sjStart, HashSet<(int A, int B)> tiles, int t, bool unused)
    {
        if (tiles.Count == 0) return false;
        int minA = tiles.Min(x => x.A), maxA = tiles.Max(x => x.A), minB = tiles.Min(x => x.B), maxB = tiles.Max(x => x.B);
        if (siStart != 4 * minA || sjStart != 4 * minB) return false;
        List<string> made = MakeLines(tiles, minA, maxA, minB, maxB, t);
        return made.Count == lines.Count && made.Zip(lines, (x, y) => x == y).All(same => same);
    }

    private static int FloorDiv(int value, int by) => (int)Math.Floor(value / (double)by);

    // The floor as it is now (made from the tiles, or the kept drawing when the shape is not editable).
    public FloorDrawing Drawing()
    {
        if (!ShapeEditable && keptDrawing != null) return keptDrawing;
        if (Tiles.Count == 0) return FloorDrawing.Cover(new[] { (0, 0) });
        int minA = Tiles.Min(x => x.A), maxA = Tiles.Max(x => x.A), minB = Tiles.Min(x => x.B), maxB = Tiles.Max(x => x.B);
        FloorDrawing.TryParse(4 * minA, 4 * minB, MakeLines(Tiles, minA, maxA, minB, maxB, Thickness), out FloorDrawing? drawing, out _);
        return drawing ?? FloorDrawing.Cover(new[] { (0, 0) });
    }

    // The tile a door marker is on: the outermost tile of the room on its line (the way RoomFile.ReadDoors finds it).
    public bool BoundaryOf(RoomDoorMark door, out int a, out int b)
    {
        a = b = 0;
        IEnumerable<(int A, int B)> line = Sides.AlongU(door.Side) ? Tiles.Where(t => t.B == door.Tile) : Tiles.Where(t => t.A == door.Tile);
        var list = line.ToList();
        if (list.Count == 0) return false;
        (int A, int B) pick = door.Side switch
        {
            Side.PlusU => list.OrderByDescending(t => t.A).First(),
            Side.MinusU => list.OrderBy(t => t.A).First(),
            Side.PlusV => list.OrderByDescending(t => t.B).First(),
            _ => list.OrderBy(t => t.B).First()
        };
        (a, b) = pick;
        return true;
    }

    // ------------------------------------------------------------------ writing

    // The file as text. The room is moved so its lowest tile is 0, 0 (everything that has a place moves with it).
    public string ToJson()
    {
        JsonObject root = (JsonObject)Root.DeepClone();
        int minA = Tiles.Count > 0 ? Tiles.Min(x => x.A) : 0, minB = Tiles.Count > 0 ? Tiles.Min(x => x.B) : 0;
        int maxA = Tiles.Count > 0 ? Tiles.Max(x => x.A) : 0, maxB = Tiles.Count > 0 ? Tiles.Max(x => x.B) : 0;
        double shiftU = 12.0 * minA, shiftV = 12.0 * minB;

        root["format"] = ProceduralRules.RoomFormat;
        root["version"] = 1;
        root["id"] = Id;
        root["weight"] = Weight;
        root["unique"] = Unique;
        root["name"] = Name;
        if (Author.Length > 0 || root["author"] != null) root["author"] = Author;
        if (Note.Length > 0 || root["note"] != null) root["note"] = Note;

        // floor
        if (root["floor"] is not JsonObject floor) root["floor"] = floor = new JsonObject();
        FloorDrawing drawing = Drawing();
        int shiftSi = ShapeEditable ? 4 * minA : 0, shiftSj = ShapeEditable ? 4 * minB : 0;
        floor["drawing"] = new JsonObject
        {
            ["siStart"] = drawing.SiStart - shiftSi,
            ["sjStart"] = drawing.SjStart - shiftSj,
            ["lines"] = new JsonArray(drawing.ToLines().Select(l => (JsonNode)JsonValue.Create(l)!).ToArray())
        };
        if (!ShapeEditable) { shiftU = 0; shiftV = 0; minA = minB = 0; }

        // doors
        var doors = new JsonArray();
        foreach (RoomDoorMark d in Doors)
        {
            var o = new JsonObject { ["id"] = d.Id, ["side"] = Sides.Name(d.Side), ["tile"] = d.Tile - (Sides.AlongU(d.Side) ? minB : minA), ["thickness"] = d.Thickness };
            if (d.Gate != "auto") o["gate"] = d.Gate;
            doors.Add(o);
        }
        root["doors"] = doors;

        // the room's own area and center follow the shape
        double cu = (12.0 * (maxA + 1) + shiftU * 0 + 12.0 * minA) / 2.0 - shiftU, cv = (12.0 * (maxB + 1) + 12.0 * minB) / 2.0 - shiftV;
        if (!ShapeEditable) { cu = Num((root["points"] as JsonObject)?["center"]?["u"], 6); cv = Num((root["points"] as JsonObject)?["center"]?["v"], 6); }
        if (root["points"] is not JsonObject points) root["points"] = points = new JsonObject();
        if (ShapeEditable || points["center"] == null) points["center"] = new JsonObject { ["u"] = Round(cu), ["v"] = Round(cv), ["rot"] = 45 };
        if (ShapeEditable && root["areas"] is JsonObject areas && areas["hall"] is JsonObject)
            areas["hall"] = new JsonObject { ["minU"] = 0, ["maxU"] = 12 * (maxA - minA + 1), ["minV"] = 0, ["maxV"] = 12 * (maxB - minB + 1) };

        // the places: what the editor does not draw does not move, but a shifted room must not leave its enemies behind
        if (ShapeEditable && (shiftU != 0 || shiftV != 0)) ShiftPlaces(root, -shiftU, -shiftV);

        if (EnemiesEditable) WriteEnemies(root, ShapeEditable ? shiftU : 0, ShapeEditable ? shiftV : 0);

        if (Type == RoomType.Boss && root["exit"] == null)
        {
            points["exit"] = new JsonObject { ["u"] = Round(cu), ["v"] = Round(cv * 0.6), ["rot"] = 135 };
            // the exit opens when the room's own encounter is cleared; a boss room with no enemies yet has none, so its exit has no condition
            bool hasHall = root["encounters"] is JsonArray found && found.Any(e => e is JsonObject o && Str(o["room"]) == "hall");
            root["exit"] = hasHall ? new JsonObject { ["point"] = "exit", ["when"] = "cleared:hall" } : new JsonObject { ["point"] = "exit" };
        }
        return root.ToJsonString(WriteOptions) + "\n";
    }

    // The enemies of the editor go into the first encounter (made if there is none, with the area "hall").
    private void WriteEnemies(JsonObject root, double shiftU, double shiftV)
    {
        if (root["encounters"] is not JsonArray encounters) root["encounters"] = encounters = new JsonArray();
        JsonObject encounter;
        if (encounters.Count > 0 && encounters[0] is JsonObject first) encounter = first;
        else
        {
            if (Enemies.Count == 0) return;
            encounter = new JsonObject { ["room"] = "hall", ["area"] = "hall", ["wakes"] = "onEnter" };
            if (Type == RoomType.Miniboss) encounter["miniboss"] = true;
            if (Type == RoomType.Boss) encounter["boss"] = true;
            encounters.Add(encounter);
            if (root["areas"] is not JsonObject areas) root["areas"] = areas = new JsonObject();
            if (areas["hall"] == null)
            {
                int minA = Tiles.Min(x => x.A), maxA = Tiles.Max(x => x.A), minB = Tiles.Min(x => x.B), maxB = Tiles.Max(x => x.B);
                areas["hall"] = new JsonObject { ["minU"] = 0, ["maxU"] = 12 * (maxA - minA + 1), ["minV"] = 0, ["maxV"] = 12 * (maxB - minB + 1) };
            }
        }
        var notes = new Dictionary<string, string>();
        foreach (JsonNode? g in encounter["enemies"] as JsonArray ?? new JsonArray())
            if (g is JsonObject old && Str(old["note"]).Length > 0) notes[Str(old["type"])] = Str(old["note"]);
        var groups = new JsonArray();
        foreach (IGrouping<string, RoomPlacement> byType in Enemies.GroupBy(e => e.Type))
        {
            var group = new JsonObject { ["type"] = byType.Key };
            if (notes.TryGetValue(byType.Key, out string? note)) group["note"] = note;
            var pos = new JsonArray();
            foreach (RoomPlacement e in byType) pos.Add(new JsonObject { ["u"] = Round(e.U - shiftU), ["v"] = Round(e.V - shiftV), ["rot"] = Round(e.Rot) });
            group["pos"] = pos;
            groups.Add(group);
        }
        encounter["enemies"] = groups;
    }

    // Moves the other places of a room (points, groups, route points, decor, areas' inner rooms are not touched: they are in the editor's frame).
    private static void ShiftPlaces(JsonObject root, double du, double dv)
    {
        void Move(JsonObject? o)
        {
            if (o == null) return;
            if (o["u"] is JsonValue u && u.TryGetValue(out double x)) o["u"] = Round(x + du);
            if (o["v"] is JsonValue v && v.TryGetValue(out double y)) o["v"] = Round(y + dv);
        }
        // the center point and the areas were just written in the new frame; the rest of the file keeps its own frame
        if (root["points"] is JsonObject points)
            foreach ((string key, JsonNode? p) in points) if (key != "center") Move(p as JsonObject);
        if (root["groups"] is JsonObject groups)
            foreach ((string _, JsonNode? list) in groups) foreach (JsonNode? p in list as JsonArray ?? new JsonArray()) Move(p as JsonObject);
        if (root["decor"] is JsonArray decor) foreach (JsonNode? p in decor) Move(p as JsonObject);
        if (root["routes"] is JsonObject routes)
            foreach ((string _, JsonNode? list) in routes) foreach (JsonNode? p in list as JsonArray ?? new JsonArray()) Move(p as JsonObject);
    }

    // What the server would say about this room (the same parser as the generator's).
    public RoomParse Validate(RoomLimits limits) => RoomFile.Parse(ToJson(), Id, Type, limits);

    public void Save(string path) => TextFiles.WriteAtomic(path, ToJson(), false);

    // ------------------------------------------------------------------ helpers

    private static string Str(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    private static double Num(JsonNode? node, double fallback = 0) => node is JsonValue v && v.TryGetValue(out double d) ? d : fallback;

    private static double Round(double value) => Math.Round(value, 2);
}
