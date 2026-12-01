using System;
using System.Collections.Generic;

namespace SteambirdsProcedural;

public enum ConnectorShape { Touching, Straight, L, Z }

// What joins two doors: nothing (the rooms touch) or a corridor of whole tiles, one tile wide.
public sealed class Connector
{
    public ConnectorShape Shape { get; init; }

    // The corridor tiles from the first room to the second (empty when the rooms touch).
    public (int A, int B)[] Tiles { get; init; } = Array.Empty<(int, int)>();

    // Direction of travel into each tile (Into[0] is the side of the first door), and into the second room.
    public Side[] Into { get; init; } = Array.Empty<Side>();
    public Side EndTravel { get; init; }

    // The boundary tile the second room's door must have.
    public (int A, int B) TargetBoundary { get; init; }

    public int Bends { get; init; }

    // The two sides of a corridor tile that continue to the room or the next tile.
    public (Side Back, Side Forward) TileSides(int index) =>
        (Sides.Opposite(Into[index]), index < Tiles.Length - 1 ? Into[index + 1] : EndTravel);
}

// Finds the corridors that can join a door to another door of a given facing, within the limits (ConnectorLimits).
//   straight  1..2 tiles       L  1..3 tiles (1 = only the corner)       Z  2..3 tiles
// A U turn (two bends that come back) is not a shape of the plan and is never produced.
public static class ConnectorRouter
{
    // `boundary` and `startSide` are the door being left; `endTravel` is the direction of travel into the other room, which
    // is the opposite of that room's door side. With `target` (the boundary tile of the other door) only the corridors that end
    // there are searched, which keeps long corridors (the loops, up to 10 tiles) cheap to find.
    public static List<Connector> PathsFrom((int A, int B) boundary, Side startSide, Side endTravel, ConnectorLimits limits, (int A, int B)? target = null)
    {
        var output = new List<Connector>();
        (int da, int db) = Sides.Dir(startSide);
        (int A, int B) start = (boundary.A + da, boundary.B + db);

        if (endTravel == startSide && (target == null || target.Value == start))
        {
            output.Add(new Connector { Shape = ConnectorShape.Touching, TargetBoundary = start, EndTravel = endTravel });
        }

        // The last corridor tile when there is a target: the tile just before the other room.
        (int A, int B)? goal = null;
        if (target != null)
        {
            (int ea, int eb) = Sides.Dir(endTravel);
            goal = (target.Value.A - ea, target.Value.B - eb);
        }

        var path = new List<(int A, int B)> { start };
        var into = new List<Side> { startSide };
        Walk(path, into, endTravel, limits, limits.MaxTiles, goal, output);
        return output;
    }

    private static void Walk(List<(int A, int B)> path, List<Side> into, Side endTravel, ConnectorLimits limits, int maxTiles, (int A, int B)? goal, List<Connector> output)
    {
        int count = path.Count;
        if (goal != null)
        {
            (int A, int B) here = path[count - 1];
            if (Math.Abs(goal.Value.A - here.A) + Math.Abs(goal.Value.B - here.B) > maxTiles - count) return;   // too far to get there in time
        }
        int bends = 0;
        for (int i = 1; i < count; i++)
        {
            if (into[i] != into[i - 1]) bends++;
        }
        if (endTravel != into[count - 1]) bends++;
        if (bends > limits.MaxBends) return;   // more bends only get worse as the path grows

        ConnectorShape? shape = null;
        if (bends == 0 && count <= limits.StraightMaxTiles) shape = ConnectorShape.Straight;
        else if (bends == 1 && count <= limits.LMaxTiles) shape = ConnectorShape.L;
        else if (bends == 2 && endTravel == into[0] && count <= limits.ZMaxTiles) shape = ConnectorShape.Z;

        if (shape.HasValue && (goal == null || path[count - 1] == goal.Value))
        {
            (int ea, int eb) = Sides.Dir(endTravel);
            (int A, int B) last = path[count - 1];
            output.Add(new Connector
            {
                Shape = shape.Value,
                Tiles = path.ToArray(),
                Into = into.ToArray(),
                EndTravel = endTravel,
                TargetBoundary = (last.A + ea, last.B + eb),
                Bends = bends
            });
        }

        if (count >= maxTiles) return;
        foreach (Side side in new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV })
        {
            if (side == Sides.Opposite(into[count - 1])) continue;
            (int da, int db) = Sides.Dir(side);
            (int A, int B) next = (path[count - 1].A + da, path[count - 1].B + db);
            if (path.Contains(next)) continue;
            path.Add(next);
            into.Add(side);
            Walk(path, into, endTravel, limits, maxTiles, goal, output);
            path.RemoveAt(path.Count - 1);
            into.RemoveAt(into.Count - 1);
        }
    }
}
