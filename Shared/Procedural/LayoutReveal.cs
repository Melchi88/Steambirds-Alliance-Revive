using System;
using System.Collections.Generic;
using System.Linq;

namespace SteambirdsProcedural;

// One piece of the floor the player gets to see all at once: a room with the corridor it is entered through, or the corridor of
// a loop on its own.
public sealed class RevealGroup
{
    public int Id { get; init; }
    public int Room { get; init; } = -1;          // the room (-1 for the corridor of a loop)
    public int Connection { get; init; } = -1;    // the connection whose corridor tiles are in the group (-1 when there are none)
    public int Parent { get; init; } = -1;        // the group the way here comes from; -1 for the start and for loop corridors
    public IReadOnlyList<(int A, int B)> Tiles { get; init; } = Array.Empty<(int A, int B)>();
}

// What the minimap shows of a generated dungeon, step by step. The player sees the way from the start to the rooms visited so
// far, and the branches visited; a branch not visited stays off the map, and so does the rest of the route. The server sends the
// tiles of a group (the floor message of the client may come in pieces, as in the open world) when a player reaches it.
//
//   - Groups 0 .. rooms-1 are the rooms, in the order of the layout (group i is room i); each holds the footprint of the room and
//     the tiles of the corridor it hangs on, so the way into a room shows up with it.
//   - The corridors of loops come after, one group each. A loop corridor shows up when a player gets near it: it leads to a room
//     that may not be known yet, and that room then shows up in its turn.
//   - Every tile of the layout is in exactly one group.
public sealed class LayoutReveal
{
    private readonly List<RevealGroup> groups = new List<RevealGroup>();
    private readonly int rooms;

    public IReadOnlyList<RevealGroup> Groups => groups;
    public int RoomCount => rooms;

    // The group of a room.
    public RevealGroup OfRoom(int room) => groups[room];

    // The way from the start to a room: the group of each room on it, the start first. This is what a jump straight to a room
    // (a /room command, a respawn at a far checkpoint) shows.
    public List<int> WayTo(int room)
    {
        var way = new List<int>();
        for (int g = room; g >= 0; g = groups[g].Parent) way.Add(g);
        way.Reverse();
        return way;
    }

    // The groups that a visit to `room` adds to what is already known: the room itself, or all the way to it when `fromStart`.
    public List<int> VisitAdds(int room, ISet<int> known, bool fromStart)
    {
        var added = new List<int>();
        foreach (int g in fromStart ? WayTo(room) : new List<int> { room })
        {
            if (known.Add(g)) added.Add(g);
        }
        return added;
    }

    // The loop corridors that end in a room.
    public IEnumerable<RevealGroup> LoopsOf(GeneratedLayout layout, int room)
    {
        foreach (RevealGroup group in groups.Skip(rooms))
        {
            PlacedConnection c = layout.Builder.Connections[group.Connection];
            if (c.From.Owner.Index == room || c.To.Owner.Index == room) yield return group;
        }
    }

    public static LayoutReveal Build(GeneratedLayout layout)
    {
        LayoutBuilder builder = layout.Builder;
        var reveal = new LayoutReveal(builder.Rooms.Count);
        for (int i = 0; i < builder.Rooms.Count; i++)
        {
            var tiles = new List<(int A, int B)>(builder.Rooms[i].Footprint);
            int entering = -1;
            if (i > 0)
            {
                // the corridor between this room and the one it hangs on
                PlacedConnection? c = builder.Connections.FirstOrDefault(x => !x.IsLoop && x.To.Owner.Index == i);
                if (c != null)
                {
                    entering = c.Index;
                    tiles.AddRange(c.Connector.Tiles);
                }
            }
            tiles.Sort();
            reveal.groups.Add(new RevealGroup { Id = i, Room = i, Connection = entering, Parent = i == 0 ? -1 : layout.Roles[i].Parent, Tiles = tiles });
        }
        foreach (PlacedConnection c in builder.Connections.Where(x => x.IsLoop && x.Connector.Tiles.Length > 0))
        {
            var tiles = new List<(int A, int B)>(c.Connector.Tiles);
            tiles.Sort();
            reveal.groups.Add(new RevealGroup { Id = reveal.groups.Count, Connection = c.Index, Tiles = tiles });
        }
        return reveal;
    }

    private LayoutReveal(int rooms)
    {
        this.rooms = rooms;
    }
}
