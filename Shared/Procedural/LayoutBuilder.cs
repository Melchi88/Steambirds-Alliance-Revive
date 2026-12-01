using System;
using System.Collections.Generic;
using System.Linq;

namespace SteambirdsProcedural;

public sealed class PlacedRoom
{
    public int Index { get; init; }
    public RoomFile Room { get; init; } = null!;      // the variant already turned (Rot quarter turns)
    public int Rot { get; init; }
    public int OffA { get; init; }                    // the room's own frame moved by this many tiles
    public int OffB { get; init; }
    public List<PlacedDoor> Doors { get; } = new List<PlacedDoor>();
    public HashSet<(int A, int B)> Footprint { get; } = new HashSet<(int A, int B)>();
}

public sealed class PlacedDoor
{
    public PlacedRoom Owner { get; init; } = null!;
    public int Index { get; init; }                   // index in Owner.Doors
    public RoomDoor Door { get; init; } = null!;      // in the world frame
    public PlacedConnection? Connection { get; set; }
    public bool Connected => Connection != null;

    // One exit per tile: when another door of the same tile (a corner tile has two, one on each side) is already joined, this one
    // stays a wall, even if a room or a corridor would fit there. A door is free to use when it is neither joined nor blocked.
    public bool Blocked => !Connected && Owner.Doors.Any(o => o != this && o.Connected && o.Boundary == Boundary);
    public bool Available => !Connected && !Blocked;
    public Side Side => Door.Side;
    public (int A, int B) Boundary => Door.Boundary;
}

public sealed class PlacedConnection
{
    public int Index { get; init; }
    public PlacedDoor From { get; init; } = null!;
    public PlacedDoor To { get; init; } = null!;
    public Connector Connector { get; init; } = null!;
    public bool IsLoop { get; init; }
}

// One way to hang a candidate room on a free door.
public sealed class Attachment
{
    public RoomFile Variant { get; init; } = null!;
    public int Rot { get; init; }
    public int OffA { get; init; }
    public int OffB { get; init; }
    public int DoorIndex { get; init; }               // the door of the candidate that faces the free door
    public Connector Connector { get; init; } = null!;
}

// Places rooms and corridors on the tile grid, joins doors, and draws the result. It makes no random choices: the generator
// asks for the options (Attachments, LoopConnectors) and picks one.
public sealed class LayoutBuilder
{
    private readonly ConnectorLimits limits;
    private readonly ConnectorLimits loopLimits;
    private readonly int maxExtentTiles;
    // tile -> room index (>= 0) or -(connection index + 1) for a corridor tile
    private readonly Dictionary<(int A, int B), int> occupied = new Dictionary<(int A, int B), int>();
    private int minA = int.MaxValue, maxA = int.MinValue, minB = int.MaxValue, maxB = int.MinValue;

    // What was added, in order, so the generator can take back the last step (a room with its connection, or a loop).
    private readonly List<(PlacedRoom? Room, PlacedConnection Connection)> history = new List<(PlacedRoom?, PlacedConnection)>();

    public List<PlacedRoom> Rooms { get; } = new List<PlacedRoom>();
    public List<PlacedConnection> Connections { get; } = new List<PlacedConnection>();

    // `limits` are the corridors between rooms that are hung one on the other; `loopLimits` the longer ones of the loops.
    public LayoutBuilder(ConnectorLimits limits, ConnectorLimits loopLimits, int maxExtentTiles)
    {
        this.limits = limits;
        this.loopLimits = loopLimits;
        this.maxExtentTiles = maxExtentTiles;
    }

    public int ExtentA => Rooms.Count == 0 ? 0 : maxA - minA + 1;
    public int ExtentB => Rooms.Count == 0 ? 0 : maxB - minB + 1;

    // ------------------------------------------------------------------ placing

    public PlacedRoom AddFirst(RoomFile room, int rotation)
    {
        RoomFile variant = room.Rotated(rotation);
        PlacedRoom placed = CreateRoom(variant, rotation & 3, 0, 0);
        if (!Fits(placed.Footprint, Array.Empty<(int, int)>())) throw new InvalidOperationException("the first room does not fit");
        Register(placed);
        return placed;
    }

    // Every way to hang `candidate` (turned four ways, through each of its doors) on the free door `from`, within the limits.
    public IEnumerable<Attachment> Attachments(PlacedDoor from, RoomFile candidate)
    {
        if (!from.Available) yield break;
        for (int rot = 0; rot < 4; rot++)
        {
            RoomFile variant = candidate.Rotated(rot);
            for (int d = 0; d < variant.Doors.Count; d++)
            {
                RoomDoor door = variant.Doors[d];
                Side endTravel = Sides.Opposite(door.Side);
                foreach (Connector connector in ConnectorRouter.PathsFrom(from.Boundary, from.Side, endTravel, limits))
                {
                    int offA = connector.TargetBoundary.A - door.BoundaryA;
                    int offB = connector.TargetBoundary.B - door.BoundaryB;
                    var footprint = new HashSet<(int A, int B)>(variant.Footprint.Select(t => (t.A + offA, t.B + offB)));
                    if (!Fits(footprint, connector.Tiles)) continue;
                    yield return new Attachment { Variant = variant, Rot = rot, OffA = offA, OffB = offB, DoorIndex = d, Connector = connector };
                }
            }
        }
    }

    // Places the candidate of an attachment and joins it to `from`.
    public PlacedRoom Attach(PlacedDoor from, Attachment attachment)
    {
        PlacedRoom placed = CreateRoom(attachment.Variant, attachment.Rot, attachment.OffA, attachment.OffB);
        Register(placed);
        PlacedConnection connection = Join(from, placed.Doors[attachment.DoorIndex], attachment.Connector, isLoop: false);
        history.Add((placed, connection));
        return placed;
    }

    // The corridors (or the touching) that can join two free doors of rooms already placed.
    public IEnumerable<Connector> LoopConnectors(PlacedDoor a, PlacedDoor b)
    {
        if (!a.Available || !b.Available || a.Owner == b.Owner) yield break;
        Side endTravel = Sides.Opposite(b.Side);
        foreach (Connector connector in ConnectorRouter.PathsFrom(a.Boundary, a.Side, endTravel, loopLimits, b.Boundary))
        {
            if (connector.Tiles.Length == 0 || Fits(new HashSet<(int A, int B)>(), connector.Tiles)) yield return connector;
        }
    }

    public PlacedConnection ConnectLoop(PlacedDoor a, PlacedDoor b, Connector connector)
    {
        PlacedConnection connection = Join(a, b, connector, isLoop: true);
        history.Add((null, connection));
        return connection;
    }

    // Takes back the last Attach (the room and its connection) or the last ConnectLoop. The first room cannot be undone.
    public void Undo()
    {
        if (history.Count == 0) throw new InvalidOperationException("nothing to undo");
        (PlacedRoom? room, PlacedConnection connection) = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        Connections.RemoveAt(Connections.Count - 1);
        connection.From.Connection = null;
        connection.To.Connection = null;
        foreach ((int A, int B) tile in connection.Connector.Tiles) occupied.Remove(tile);
        if (room != null)
        {
            Rooms.RemoveAt(Rooms.Count - 1);
            foreach ((int A, int B) tile in room.Footprint) occupied.Remove(tile);
        }
        minA = int.MaxValue;
        maxA = int.MinValue;
        minB = int.MaxValue;
        maxB = int.MinValue;
        foreach ((int A, int B) tile in occupied.Keys) Extend(tile);
    }

    private PlacedConnection Join(PlacedDoor from, PlacedDoor to, Connector connector, bool isLoop)
    {
        var connection = new PlacedConnection { Index = Connections.Count, From = from, To = to, Connector = connector, IsLoop = isLoop };
        Connections.Add(connection);
        from.Connection = connection;
        to.Connection = connection;
        foreach ((int A, int B) tile in connector.Tiles)
        {
            occupied[tile] = -(connection.Index + 1);
            Extend(tile);
        }
        return connection;
    }

    private PlacedRoom CreateRoom(RoomFile variant, int rotation, int offA, int offB)
    {
        var placed = new PlacedRoom { Index = Rooms.Count, Room = variant, Rot = rotation, OffA = offA, OffB = offB };
        foreach ((int A, int B) tile in variant.Footprint) placed.Footprint.Add((tile.A + offA, tile.B + offB));
        for (int i = 0; i < variant.Doors.Count; i++)
            placed.Doors.Add(new PlacedDoor { Owner = placed, Index = i, Door = variant.Doors[i].Shifted(offA, offB) });
        return placed;
    }

    private void Register(PlacedRoom placed)
    {
        Rooms.Add(placed);
        foreach ((int A, int B) tile in placed.Footprint)
        {
            occupied[tile] = placed.Index;
            Extend(tile);
        }
    }

    private void Extend((int A, int B) tile)
    {
        if (tile.A < minA) minA = tile.A;
        if (tile.A > maxA) maxA = tile.A;
        if (tile.B < minB) minB = tile.B;
        if (tile.B > maxB) maxB = tile.B;
    }

    // The tiles of a new room and of a new corridor are free, the corridor keeps off the tiles of other corridors (side by
    // side they would merge into one floor), and the whole layout stays inside the extent limit.
    private bool Fits(HashSet<(int A, int B)> roomTiles, (int A, int B)[] corridor)
    {
        foreach ((int A, int B) tile in roomTiles)
        {
            if (occupied.ContainsKey(tile)) return false;
        }
        foreach ((int A, int B) tile in corridor)
        {
            if (occupied.ContainsKey(tile) || roomTiles.Contains(tile)) return false;
            foreach (Side side in new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV })
            {
                (int da, int db) = Sides.Dir(side);
                if (occupied.TryGetValue((tile.A + da, tile.B + db), out int owner) && owner < 0) return false;
            }
        }

        int lowA = minA, highA = maxA, lowB = minB, highB = maxB;
        foreach ((int A, int B) tile in roomTiles.Concat(corridor))
        {
            lowA = Math.Min(lowA, tile.A);
            highA = Math.Max(highA, tile.A);
            lowB = Math.Min(lowB, tile.B);
            highB = Math.Max(highB, tile.B);
        }
        return lowA > highA || (highA - lowA + 1 <= maxExtentTiles && highB - lowB + 1 <= maxExtentTiles);
    }

    // ------------------------------------------------------------------ drawing

    // The floor of the whole layout: the rooms (closed), the corridor tiles, and the door openings of every connection.
    public FloorDrawing Assemble()
    {
        FloorDrawing drawing = FloorDrawing.Cover(occupied.Keys);
        foreach (PlacedRoom room in Rooms) drawing.Stamp(room.Room.Drawing, room.OffA, room.OffB);

        foreach (PlacedConnection connection in Connections)
        {
            for (int t = 0; t < connection.Connector.Tiles.Length; t++)
            {
                (int a, int b) = connection.Connector.Tiles[t];
                (Side back, Side forward) = connection.Connector.TileSides(t);
                bool minusU = back == Side.MinusU || forward == Side.MinusU;
                bool plusU = back == Side.PlusU || forward == Side.PlusU;
                bool minusV = back == Side.MinusV || forward == Side.MinusV;
                bool plusV = back == Side.PlusV || forward == Side.PlusV;
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        bool wall = (i == 0 && !minusU) || (i == 3 && !plusU) || (j == 0 && !minusV) || (j == 3 && !plusV);
                        drawing.Set(a * 4 + i, b * 4 + j, wall ? FloorDrawing.Wall : FloorDrawing.Free);
                    }
                }
            }
        }

        foreach (PlacedConnection connection in Connections)
        {
            foreach (PlacedDoor door in new[] { connection.From, connection.To })
            {
                foreach ((int si, int sj) in door.Door.OpeningCells()) drawing.Set(si, sj, FloorDrawing.Free);
            }
        }
        return drawing;
    }
}
