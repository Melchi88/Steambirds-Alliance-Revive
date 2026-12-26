using System;
using System.Collections.Generic;
using System.Linq;
using SteambirdsShared;

namespace SteambirdsProcedural;

// Checks a drawn layout against the rules, on the real cells. Used by the harness and by "Check dungeon" in the editor.
//   - nothing free touches no-floor (every room and corridor is closed by wall);
//   - the free floor is in exactly as many pieces as the layout has connected groups of rooms (no leak between rooms that
//     touch but are not joined, no door that failed to open), and each piece holds the rooms of one group;
//   - every connection really joins its two doors.
public static class LayoutVerifier
{
    public static List<string> Check(LayoutBuilder layout, FloorDrawing drawing)
    {
        var problems = new List<string>();
        CheckSealed(drawing, problems);
        CheckPieces(layout, drawing, problems);
        CheckBoundaries(layout, drawing, problems);
        CheckOneExitPerTile(layout, problems);
        return problems;
    }

    // A tile of a room has at most one door that opens (a corner tile has two door spots, one on each side; only one is used).
    private static void CheckOneExitPerTile(LayoutBuilder layout, List<string> problems)
    {
        foreach (PlacedRoom room in layout.Rooms)
        {
            foreach (var group in room.Doors.Where(d => d.Connected).GroupBy(d => d.Boundary))
            {
                if (group.Count() > 1) problems.Add(Msg.F("room {0} ({1}) has {2} exits on the tile {3},{4}", room.Index, room.Room.Id, group.Count(), group.Key.A, group.Key.B));
            }
        }
    }

    // The owner of a tile: "r<room index>" or "c<connection index>" for a corridor tile.
    public static Dictionary<(int A, int B), string> Owners(LayoutBuilder layout)
    {
        var owners = new Dictionary<(int A, int B), string>();
        foreach (PlacedRoom room in layout.Rooms)
        {
            foreach ((int A, int B) tile in room.Footprint) owners[tile] = "r" + room.Index;
        }
        foreach (PlacedConnection connection in layout.Connections)
        {
            foreach ((int A, int B) tile in connection.Connector.Tiles) owners[tile] = "c" + connection.Index;
        }
        return owners;
    }

    // Two free cells side by side in tiles of different owners are only allowed where a connection opens a door: the owners
    // must be the two ends of that connection (room and room, or room and its corridor), and one of the cells is an opening.
    // This is what catches a leak between two rooms that touch without being joined, even when other doors join them.
    private static void CheckBoundaries(LayoutBuilder layout, FloorDrawing drawing, List<string> problems)
    {
        Dictionary<(int A, int B), string> owners = Owners(layout);
        var allowed = new HashSet<(string, string)>();
        var openings = new HashSet<(int, int)>();
        foreach (PlacedConnection c in layout.Connections)
        {
            string from = "r" + c.From.Owner.Index, to = "r" + c.To.Owner.Index, corridor = "c" + c.Index;
            if (c.Connector.Tiles.Length == 0)
            {
                allowed.Add((from, to));
                allowed.Add((to, from));
            }
            else
            {
                allowed.Add((from, corridor));
                allowed.Add((corridor, from));
                allowed.Add((to, corridor));
                allowed.Add((corridor, to));
            }
            foreach (PlacedDoor door in new[] { c.From, c.To })
            {
                foreach ((int si, int sj) in door.Door.OpeningCells()) openings.Add((si, sj));
            }
        }

        int bad = 0;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) != FloorDrawing.Free) continue;
                foreach ((int dsi, int dsj) in new[] { (1, 0), (0, 1) })
                {
                    int ni = si + dsi, nj = sj + dsj;
                    if (drawing.Get(ni, nj) != FloorDrawing.Free) continue;
                    (int A, int B) tile = (si >> 2, sj >> 2), other = (ni >> 2, nj >> 2);
                    if (tile == other) continue;
                    if (!owners.TryGetValue(tile, out string? ownerA) || !owners.TryGetValue(other, out string? ownerB))
                    {
                        if (bad++ < 3) problems.Add(Msg.F("free floor in a tile that belongs to nothing at cell {0},{1}", si, sj));
                        continue;
                    }
                    if (ownerA == ownerB) continue;
                    if (!allowed.Contains((ownerA, ownerB)) || (!openings.Contains((si, sj)) && !openings.Contains((ni, nj))))
                    {
                        if (bad++ < 3) problems.Add(Msg.F("floor of {0} runs into floor of {1} at cell {2},{3} without a door", ownerA, ownerB, si, sj));
                    }
                }
            }
        }
        if (bad > 3) problems.Add(Msg.F("... and {0} more places where floors meet without a door", (bad - 3)));
    }

    private static void CheckSealed(FloorDrawing drawing, List<string> problems)
    {
        int leaks = 0;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) != FloorDrawing.Free) continue;
                if (!drawing.HasFloor(si - 1, sj) || !drawing.HasFloor(si + 1, sj) || !drawing.HasFloor(si, sj - 1) || !drawing.HasFloor(si, sj + 1))
                {
                    if (leaks++ < 3) problems.Add(Msg.F("free floor next to no floor at cell {0},{1}", si, sj));
                }
            }
        }
        if (leaks > 3) problems.Add(Msg.F("... and {0} more leaks", (leaks - 3)));
    }

    private static void CheckPieces(LayoutBuilder layout, FloorDrawing drawing, List<string> problems)
    {
        // piece id of every free cell
        var piece = new Dictionary<(int, int), int>();
        int pieces = 0;
        for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
        {
            for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
            {
                if (drawing.Get(si, sj) != FloorDrawing.Free || piece.ContainsKey((si, sj))) continue;
                int id = pieces++;
                var queue = new Queue<(int, int)>();
                queue.Enqueue((si, sj));
                piece[(si, sj)] = id;
                while (queue.Count > 0)
                {
                    (int x, int y) = queue.Dequeue();
                    foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        var next = (x + dx, y + dy);
                        if (drawing.Get(next.Item1, next.Item2) == FloorDrawing.Free && !piece.ContainsKey(next))
                        {
                            piece[next] = id;
                            queue.Enqueue(next);
                        }
                    }
                }
            }
        }

        // groups of rooms by the connections
        int[] group = Enumerable.Range(0, layout.Rooms.Count).ToArray();
        int Find(int x) { while (group[x] != x) x = group[x] = group[group[x]]; return x; }
        foreach (PlacedConnection c in layout.Connections) group[Find(c.From.Owner.Index)] = Find(c.To.Owner.Index);

        var pieceOfGroup = new Dictionary<int, int>();
        var groupOfPiece = new Dictionary<int, int>();
        foreach (PlacedRoom room in layout.Rooms)
        {
            // a free cell of the room: the inside of its first door
            (int si, int sj) = room.Doors[0].Door.InsideCells().First();
            if (!piece.TryGetValue((si, sj), out int p))
            {
                problems.Add(Msg.F("room {0} has no free floor behind its first door", room.Index));
                continue;
            }
            int g = Find(room.Index);
            if (pieceOfGroup.TryGetValue(g, out int known) && known != p)
                problems.Add(Msg.F("room {0} is joined to its group but its floor is a separate piece", room.Index));
            pieceOfGroup[g] = p;
            if (groupOfPiece.TryGetValue(p, out int other) && other != g)
                problems.Add(Msg.F("room {0} shares its floor with a room it is not joined to (a leak between touching rooms)", room.Index));
            groupOfPiece[p] = g;
        }
        if (pieces != pieceOfGroup.Count)
            problems.Add(Msg.F("the layout has {0} pieces of free floor and {1} groups of rooms", pieces, pieceOfGroup.Count));

        foreach (PlacedConnection c in layout.Connections)
        {
            (int a, int b) = c.From.Door.InsideCells().First();
            (int x, int y) = c.To.Door.InsideCells().First();
            if (!piece.TryGetValue((a, b), out int pa) || !piece.TryGetValue((x, y), out int pb) || pa != pb)
                problems.Add(Msg.F("connection {0} does not join its two doors", c.Index));
        }
    }
}
