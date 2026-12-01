using System;
using System.Collections.Generic;
using System.Linq;

namespace SteambirdsProcedural;

// The number of each room, as the checkpoints show it (`/room 5b2`):
//   - route rooms are numbered along the route: 0 is the start, the last one is the boss;
//   - a branch room is `<n><letter><step>`: n is the route room the branch hangs on, the letter is the branch (a, b, c... in the
//     order of its door from the left to the right of the way the route runs through that room: left, ahead, right, behind) and
//     the step counts the rooms along the branch (5b2 is the second room of the second branch off route room 5).
// The way the route runs through a room is the direction it was entered in (for the start, the direction it is left in).
public sealed class RoomLabels
{
    public IReadOnlyList<string> Label { get; private set; } = Array.Empty<string>();      // by room index
    public IReadOnlyList<string> Side { get; private set; } = Array.Empty<string>();       // "left", "ahead", "right", "behind" for a branch room; "" on the route
    public IReadOnlyList<int> Order { get; private set; } = Array.Empty<int>();            // room indexes in checkpoint order: 0 1 2 3 3a1 3a2 3b1 4 ...

    private static readonly string[] Words = { "ahead", "left", "behind", "right" };      // by quarter turns counterclockwise from the heading

    // How a branch is told apart from the heading: 0 left, 1 ahead, 2 right, 3 behind (the order of the letters).
    private static int Rank(int turns) => turns switch { 1 => 0, 0 => 1, 3 => 2, _ => 3 };

    public static RoomLabels Build(GeneratedLayout layout)
    {
        IReadOnlyList<RoomRole> roles = layout.Roles;
        LayoutBuilder builder = layout.Builder;
        int count = roles.Count;
        var label = new string[count];
        var side = new string[count];
        var order = new List<int>();

        for (int i = 0; i < count; i++) side[i] = "";
        for (int i = 0; i < layout.RouteLength; i++) label[i] = i.ToString();

        for (int route = 0; route < layout.RouteLength; route++)
        {
            order.Add(route);
            var firsts = roles.Where(r => r.BranchStep == 1 && r.BranchAt == route).ToList();
            if (firsts.Count == 0) continue;

            Side heading;
            PlacedConnection? entry = builder.Connections.FirstOrDefault(c => !c.IsLoop && c.To.Owner.Index == route);
            if (entry != null) heading = Sides.Opposite(entry.To.Side);
            else heading = builder.Connections.First(c => !c.IsLoop && c.From.Owner.Index == route && c.To.Owner.Index == route + 1).From.Side;

            var doors = firsts.Select(first =>
            {
                Side door = builder.Connections.First(c => !c.IsLoop && c.From.Owner.Index == route && c.To.Owner.Index == first.RoomIndex).From.Side;
                int turns = ((int)door - (int)heading + 4) & 3;
                return (First: first, Turns: turns);
            }).OrderBy(d => Rank(d.Turns)).ThenBy(d => d.First.RoomIndex).ToList();

            for (int k = 0; k < doors.Count; k++)
            {
                char letter = (char)('a' + k);
                RoomRole? role = doors[k].First;
                int step = 1;
                while (role != null)
                {
                    label[role.RoomIndex] = route.ToString() + letter + step;
                    side[role.RoomIndex] = Words[doors[k].Turns];
                    order.Add(role.RoomIndex);
                    int parent = role.RoomIndex, at = route, next = step + 1;
                    role = roles.FirstOrDefault(r => r.Parent == parent && r.BranchStep == next && r.BranchAt == at);
                    step++;
                }
            }
        }
        return new RoomLabels { Label = label, Side = side, Order = order };
    }
}
