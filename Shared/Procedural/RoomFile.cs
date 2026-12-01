using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using static SteambirdsProcedural.ProceduralJson;

namespace SteambirdsProcedural;

// A door marker of a room. The room is drawn closed; the marker says where the wall may open and where it leads out.
// `Boundary` is the outermost tile of the room along the door's line (a tile of the drawing's own frame); the opening is the
// cells 1 and 2 of that tile, through `Thickness` cells of wall.
public sealed class RoomDoor
{
    public string Id { get; init; } = "";
    public Side Side { get; init; }
    public int BoundaryA { get; init; }
    public int BoundaryB { get; init; }
    public int Thickness { get; init; } = 1;
    public string Gate { get; init; } = "auto";

    public (int A, int B) Boundary => (BoundaryA, BoundaryB);

    // The coordinate the file stores: b for a door on a +u / -u side, a for a +v / -v side.
    public int Tile => Sides.AlongU(Side) ? BoundaryB : BoundaryA;

    public RoomDoor Rotated90() => new RoomDoor
    {
        Id = Id, Side = Sides.Turn(Side, 1), BoundaryA = -BoundaryB - 1, BoundaryB = BoundaryA, Thickness = Thickness, Gate = Gate
    };

    public RoomDoor Shifted(int tilesA, int tilesB) => new RoomDoor
    {
        Id = Id, Side = Side, BoundaryA = BoundaryA + tilesA, BoundaryB = BoundaryB + tilesB, Thickness = Thickness, Gate = Gate
    };

    // The wall cells that open: 2 cells wide, `Thickness` deep from the outer edge of the boundary tile.
    public IEnumerable<(int Si, int Sj)> OpeningCells() => Cells(0, Thickness);

    // The cells just behind the wall (inside the room): they must be free floor.
    public IEnumerable<(int Si, int Sj)> InsideCells() => Cells(Thickness, Thickness + 1);

    private IEnumerable<(int Si, int Sj)> Cells(int fromDepth, int toDepth)
    {
        for (int depth = fromDepth; depth < toDepth; depth++)
        {
            for (int k = ProceduralRules.DoorFirstCell; k < ProceduralRules.DoorFirstCell + ProceduralRules.DoorCells; k++)
            {
                switch (Side)
                {
                    case Side.PlusU: yield return (BoundaryA * 4 + 3 - depth, BoundaryB * 4 + k); break;
                    case Side.MinusU: yield return (BoundaryA * 4 + depth, BoundaryB * 4 + k); break;
                    case Side.PlusV: yield return (BoundaryA * 4 + k, BoundaryB * 4 + 3 - depth); break;
                    default: yield return (BoundaryA * 4 + k, BoundaryB * 4 + depth); break;
                }
            }
        }
    }
}

public sealed class RoomParse
{
    public RoomFile? Room { get; set; }
    public List<string> Errors { get; } = new List<string>();
    public List<string> Warnings { get; } = new List<string>();
    public bool Ok => Room != null && Errors.Count == 0;
}

// One room of a procedural dungeon (`steambirds-room`). Only the geometry is read here (drawing and doors); every other
// section stays in `Source` for the assembler.
public sealed class RoomFile
{
    private readonly RoomFile?[] turns = new RoomFile?[4];
    private (int Si, int Sj)? center;

    public string Id { get; private set; } = "";
    public string Name { get; private set; } = "";
    public RoomType Type { get; private set; }
    public double Weight { get; private set; } = 1;
    public bool Unique { get; private set; }
    public FloorDrawing Drawing { get; private set; } = null!;
    public IReadOnlyList<RoomDoor> Doors { get; private set; } = Array.Empty<RoomDoor>();
    public JsonObject Source { get; private set; } = new JsonObject();

    // The unit types the room names (its enemies and inner gates); they have to be types of the dungeon's `_dungeonassets.json`.
    public IReadOnlyCollection<string> TypesUsed => typesUsed ??= RoomContent.TypesUsed(Source);
    private HashSet<string>? typesUsed;

    // Tiles of the drawing and their bounding box, in tiles.
    public IReadOnlyList<(int A, int B)> Footprint { get; private set; } = Array.Empty<(int, int)>();
    public int TilesA { get; private set; }
    public int TilesB { get; private set; }

    private static readonly JsonDocumentOptions Options = new JsonDocumentOptions
    {
        CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    // `id` is the file name without the extension (the name of the file wins over any id inside it); the type is the folder.
    public static RoomParse Parse(string text, string id, RoomType type, RoomLimits limits)
    {
        var result = new RoomParse();
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(text, null, Options) as JsonObject;
        }
        catch (JsonException e)
        {
            result.Errors.Add("not valid JSON: " + e.Message);
            return result;
        }
        if (root == null)
        {
            result.Errors.Add("the file is not a JSON object");
            return result;
        }
        if (Text(root["format"]) != ProceduralRules.RoomFormat)
            result.Errors.Add("\"format\" must be \"" + ProceduralRules.RoomFormat + "\"");

        JsonNode? drawingNode = (root["floor"] as JsonObject)?["drawing"];
        if (!(drawingNode is JsonObject drawingObj) || !Number(drawingObj["siStart"], out int siStart) ||
            !Number(drawingObj["sjStart"], out int sjStart) || !(drawingObj["lines"] is JsonArray lineArray))
        {
            result.Errors.Add("floor.drawing needs siStart, sjStart and lines");
            return result;
        }
        var lines = new List<string>();
        foreach (JsonNode? line in lineArray) lines.Add(Text(line));
        if (!FloorDrawing.TryParse(siStart, sjStart, lines, out FloorDrawing? drawing, out string drawError))
        {
            result.Errors.Add(drawError);
            return result;
        }

        var tiles = drawing!.Tiles();
        var tileSet = new HashSet<(int A, int B)>(tiles);
        var room = new RoomFile
        {
            Id = id,
            Name = Text(root["name"]).Length > 0 ? Text(root["name"]) : id,
            Type = type,
            Weight = root["weight"] != null && Double(root["weight"], out double w) ? w : 1,
            Unique = root["unique"] is JsonValue u && u.TryGetValue(out bool uv) && uv,
            Drawing = drawing,
            Footprint = tiles,
            Source = root
        };
        int minA = tiles.Min(t => t.A), maxA = tiles.Max(t => t.A), minB = tiles.Min(t => t.B), maxB = tiles.Max(t => t.B);
        room.TilesA = maxA - minA + 1;
        room.TilesB = maxB - minB + 1;
        if (room.Weight < 0) result.Errors.Add("\"weight\" cannot be negative");

        CheckSize(room, limits, result);
        CheckClosed(drawing, result);
        CheckConnected(tileSet, drawing, result);
        room.Doors = ReadDoors(root, drawing, tileSet, result);
        if (room.Doors.Count == 0 && result.Errors.Count == 0) result.Errors.Add("the room has no door (\"doors\")");
        RoomContent.Check(root, type, drawing, result);

        result.Room = room;
        return result;
    }

    // The room turned counterclockwise by `quarterTurns` quarter turns (cached).
    public RoomFile Rotated(int quarterTurns)
    {
        int q = quarterTurns & 3;
        if (q == 0) return this;
        if (turns[q] != null) return turns[q]!;
        RoomFile previous = Rotated(q - 1);
        var turned = new RoomFile
        {
            Id = Id, Name = Name, Type = Type, Weight = Weight, Unique = Unique, Source = Source,
            Drawing = previous.Drawing.Rotated90(),
            Doors = previous.Doors.Select(d => d.Rotated90()).ToList()
        };
        turned.Footprint = turned.Drawing.Tiles();
        turned.TilesA = previous.TilesB;
        turned.TilesB = previous.TilesA;
        turns[q] = turned;
        return turned;
    }

    // ------------------------------------------------------------------ checks

    private static void CheckSize(RoomFile room, RoomLimits limits, RoomParse result)
    {
        if (room.TilesA > limits.MaxRoomTiles || room.TilesB > limits.MaxRoomTiles)
            result.Errors.Add("the room is " + room.TilesA + " x " + room.TilesB + " tiles; the limit is " + limits.MaxRoomTiles + " x " + limits.MaxRoomTiles);
        // Every tile of the room is part of a block of MinRoomTiles x MinRoomTiles whole tiles: no part is narrower, so no arm
        // of the room is mistaken for a corridor or a dead end.
        var covered = CoveredByBlocks(room.Footprint, limits.MinRoomTiles);
        List<(int A, int B)> narrow = room.Footprint.Where(t => !covered.Contains(t)).ToList();
        if (narrow.Count == room.Footprint.Count)
            result.Errors.Add("the room is too small: it needs a block of " + limits.MinRoomTiles + " x " + limits.MinRoomTiles + " whole tiles (a narrower room is mistaken for a corridor)");
        else if (narrow.Count > 0)
            result.Errors.Add("the room is narrower than " + limits.MinRoomTiles + " tiles at " + narrow.Count + " tile(s), for instance " + narrow[0].A + "," + narrow[0].B + ": every part of a room is at least " + limits.MinRoomTiles + " tiles wide (a narrower arm looks like a dead-end corridor)");
    }

    // The tiles that belong to some block of `size` x `size` whole tiles.
    private static HashSet<(int A, int B)> CoveredByBlocks(IReadOnlyList<(int A, int B)> footprint, int size)
    {
        var tiles = new HashSet<(int A, int B)>(footprint);
        var covered = new HashSet<(int A, int B)>();
        foreach ((int a, int b) in footprint)
        {
            bool whole = true;
            for (int i = 0; i < size && whole; i++)
            {
                for (int j = 0; j < size; j++)
                {
                    if (!tiles.Contains((a + i, b + j)))
                    {
                        whole = false;
                        break;
                    }
                }
            }
            if (!whole) continue;
            for (int i = 0; i < size; i++)
            {
                for (int j = 0; j < size; j++) covered.Add((a + i, b + j));
            }
        }
        return covered;
    }

    // The middle of the room: the free cell nearest to the centre of its free floor (the first of them in a tie). The
    // start of the dungeon is always here. Each turned variant has its own, so the point turns with the room.
    public (int Si, int Sj) CenterCell()
    {
        if (center.HasValue) return center.Value;
        double sumI = 0, sumJ = 0;
        int count = 0;
        for (int si = Drawing.SiStart; si < Drawing.SiStart + Drawing.Width; si++)
        {
            for (int sj = Drawing.SjStart; sj < Drawing.SjStart + Drawing.Height; sj++)
            {
                if (Drawing.Get(si, sj) != FloorDrawing.Free) continue;
                sumI += si;
                sumJ += sj;
                count++;
            }
        }
        double ci = sumI / count, cj = sumJ / count, best = double.MaxValue;
        (int, int) cell = (Drawing.SiStart, Drawing.SjStart);
        for (int si = Drawing.SiStart; si < Drawing.SiStart + Drawing.Width; si++)
        {
            for (int sj = Drawing.SjStart; sj < Drawing.SjStart + Drawing.Height; sj++)
            {
                if (Drawing.Get(si, sj) != FloorDrawing.Free) continue;
                double d = (si - ci) * (si - ci) + (sj - cj) * (sj - cj);
                if (d < best)
                {
                    best = d;
                    cell = (si, sj);
                }
            }
        }
        center = cell;
        return cell;
    }

    // Every free cell has floor or wall on its four sides: the wall ring is complete (the doors are markers, not holes).
    private static void CheckClosed(FloorDrawing drawing, RoomParse result)
    {
        int reported = 0;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) != FloorDrawing.Free) continue;
                if (drawing.HasFloor(si - 1, sj) && drawing.HasFloor(si + 1, sj) && drawing.HasFloor(si, sj - 1) && drawing.HasFloor(si, sj + 1)) continue;
                if (reported++ < 3) result.Errors.Add("free floor next to no floor at cell " + si + "," + sj + ": the room has to be closed by wall");
            }
        }
        if (reported > 3) result.Errors.Add("... and " + (reported - 3) + " more open cells");
    }

    private static void CheckConnected(HashSet<(int A, int B)> tiles, FloorDrawing drawing, RoomParse result)
    {
        var seen = new HashSet<(int A, int B)>();
        var queue = new Queue<(int A, int B)>();
        (int A, int B) first = tiles.OrderBy(t => t.B).ThenBy(t => t.A).First();
        queue.Enqueue(first);
        seen.Add(first);
        while (queue.Count > 0)
        {
            (int a, int b) = queue.Dequeue();
            foreach (Side s in new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV })
            {
                (int da, int db) = Sides.Dir(s);
                var next = (a + da, b + db);
                if (tiles.Contains(next) && seen.Add(next)) queue.Enqueue(next);
            }
        }
        if (seen.Count != tiles.Count) result.Errors.Add("the tiles of the room are not in one piece");

        // The free cells too: a pocket the plane cannot reach is a drawing mistake.
        var free = new HashSet<(int, int)>();
        var cellQueue = new Queue<(int Si, int Sj)>();
        (int Si, int Sj)? start = null;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width && start == null; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) == FloorDrawing.Free)
                {
                    start = (si, sj);
                    break;
                }
            }
        }
        if (start == null)
        {
            result.Errors.Add("the room has no free floor");
            return;
        }
        cellQueue.Enqueue(start.Value);
        free.Add(start.Value);
        while (cellQueue.Count > 0)
        {
            (int si, int sj) = cellQueue.Dequeue();
            foreach ((int dsi, int dsj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = (si + dsi, sj + dsj);
                if (drawing.Get(next.Item1, next.Item2) == FloorDrawing.Free && free.Add(next)) cellQueue.Enqueue((next.Item1, next.Item2));
            }
        }
        int total = 0;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) == FloorDrawing.Free) total++;
            }
        }
        if (free.Count != total) result.Warnings.Add("the free floor is in more than one piece (" + (total - free.Count) + " cells cannot be reached from the first one)");
    }

    private static List<RoomDoor> ReadDoors(JsonObject root, FloorDrawing drawing, HashSet<(int A, int B)> tiles, RoomParse result)
    {
        var doors = new List<RoomDoor>();
        if (!(root["doors"] is JsonArray array)) return doors;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var used = new HashSet<(int, int)>();
        int index = 0;
        foreach (JsonNode? node in array)
        {
            index++;
            var obj = node as JsonObject;
            string label = "door " + index;
            if (obj == null)
            {
                result.Errors.Add(label + " is not an object");
                continue;
            }
            string id = Text(obj["id"]);
            if (id.Length > 0) label = "door '" + id + "'";
            else id = "door" + index;
            if (!ids.Add(id)) result.Errors.Add(label + ": the id is used twice");

            if (!Sides.TryParse(Text(obj["side"]), out Side side))
            {
                result.Errors.Add(label + ": \"side\" must be \"+u\", \"+v\", \"-u\" or \"-v\"");
                continue;
            }
            if (!Number(obj["tile"], out int tile))
            {
                result.Errors.Add(label + ": \"tile\" (the tile along the side) is missing");
                continue;
            }
            int thickness = 1;
            if (obj["thickness"] != null && !Number(obj["thickness"], out thickness))
            {
                result.Errors.Add(label + ": \"thickness\" must be a whole number");
                continue;
            }
            if (thickness < 1 || thickness > ProceduralRules.MaxDoorThickness)
            {
                result.Errors.Add(label + ": \"thickness\" is " + thickness + " (1 to " + ProceduralRules.MaxDoorThickness + " cells of wall)");
                continue;
            }
            string gate = Text(obj["gate"]);
            if (gate.Length == 0) gate = "auto";
            if (gate != "auto" && gate != "none" && gate != "lock")
            {
                result.Errors.Add(label + ": \"gate\" must be \"auto\", \"none\" or \"lock\"");
                continue;
            }

            if (!ResolveBoundary(tiles, side, tile, out int a, out int b))
            {
                result.Errors.Add(label + ": there is no tile of the room on the line " + (Sides.AlongU(side) ? "b" : "a") + " = " + tile);
                continue;
            }
            var door = new RoomDoor { Id = id, Side = side, BoundaryA = a, BoundaryB = b, Thickness = thickness, Gate = gate };
            bool good = true;
            foreach ((int si, int sj) in door.OpeningCells())
            {
                if (drawing.Get(si, sj) != FloorDrawing.Wall)
                {
                    result.Errors.Add(label + ": the cell " + si + "," + sj + " of the opening is not wall (draw the wall closed; the door opens when it joins a room)");
                    good = false;
                    break;
                }
                if (!used.Add((si, sj)))
                {
                    result.Errors.Add(label + ": it shares cells with another door");
                    good = false;
                    break;
                }
            }
            if (good)
            {
                foreach ((int si, int sj) in door.InsideCells())
                {
                    if (drawing.Get(si, sj) != FloorDrawing.Free)
                    {
                        result.Errors.Add(label + ": there is no free floor behind the wall at cell " + si + "," + sj + " (thickness " + thickness + ")");
                        good = false;
                        break;
                    }
                }
            }
            if (good) doors.Add(door);
        }
        return doors;
    }

    // The outermost tile of the room along the line of a door (one pass over the tiles; false when the line has none). The launcher draws and edits the
    // door markers with the same rule.
    public static bool ResolveBoundary(IEnumerable<(int A, int B)> tiles, Side side, int tile, out int a, out int b)
    {
        a = 0;
        b = 0;
        bool found = false;
        bool alongU = Sides.AlongU(side);
        foreach ((int ta, int tb) in tiles)
        {
            if (alongU ? tb != tile : ta != tile) continue;
            if (!found)
            {
                (a, b) = (ta, tb);
                found = true;
                continue;
            }
            bool further = side switch
            {
                Side.PlusU => ta > a,
                Side.MinusU => ta < a,
                Side.PlusV => tb > b,
                _ => tb < b
            };
            if (further) (a, b) = (ta, tb);
        }
        return found;
    }
}
