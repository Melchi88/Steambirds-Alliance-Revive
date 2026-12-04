using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// A way the generator could hang another room of the folder on a door of the room being edited: the neighbor (turned, moved) and what joins them.
internal sealed class RoomGhost
{
    public string NeighborId = "";
    public RoomType NeighborType;
    public int Turns;
    public ConnectorShape Shape;
    // The corridor tiles from the edited room to the neighbor (none when the rooms touch), in the frame of the edited room.
    public (int A, int B)[] Corridor = Array.Empty<(int, int)>();
    // The neighbor's floor, turned, and where it is: its own cells moved by 4 x OffA, 4 x OffB cells.
    public FloorDrawing Drawing = null!;
    public int OffA;
    public int OffB;

    public IEnumerable<(int A, int B)> NeighborTiles => Drawing.Tiles().Select(t => (t.A + OffA, t.B + OffB));

    public string Describe()
    {
        string joined = Shape switch
        {
            ConnectorShape.Touching => L.T("touching"),
            ConnectorShape.Straight => L.F("a straight corridor of {0} tile(s)", Corridor.Length),
            ConnectorShape.L => L.F("an L corridor of {0} tile(s)", Corridor.Length),
            _ => L.F("a Z corridor of {0} tile(s)", Corridor.Length)
        };
        return L.F("{0} ({1}), turned {2} time(s), {3}", NeighborId, ProceduralRules.FolderName(NeighborType), Turns, joined);
    }
}

// The ghosts of a room editor: for one door of the room, every neighbor the generator could place there, with the same builder, the same
// corridors and the same gaps it uses (LayoutBuilder.Attachments), so what the editor shows is what a layout can do. Nothing here is drawn.
internal static class RoomGhosts
{
    private const int MaxGhosts = 600;

    public static List<RoomGhost> Find(RoomFile edited, string doorId, ProceduralFolder folder, ConnectorShape? only)
    {
        var found = new List<RoomGhost>();
        GeneratorSettings g = folder.Settings.Generator;
        var builder = new LayoutBuilder(folder.Settings.ToConnectorLimits(), folder.Settings.ToLoopLimits(), g.MaxExtentTiles);
        PlacedRoom first;
        try
        {
            first = builder.AddFirst(edited, 0);
        }
        catch (InvalidOperationException)
        {
            return found;
        }
        PlacedDoor? door = first.Doors.FirstOrDefault(d => d.Door.Id == doorId);
        if (door == null) return found;

        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
        {
            foreach (RoomFile candidate in folder.Rooms(type))
            {
                foreach (Attachment attachment in builder.Attachments(door, candidate))
                {
                    if (g.OneTile && attachment.Connector.Tiles.Length != 1) continue;
                    if (only != null && attachment.Connector.Shape != only) continue;
                    found.Add(new RoomGhost
                    {
                        NeighborId = candidate.Id,
                        NeighborType = candidate.Type,
                        Turns = attachment.Rot,
                        Shape = attachment.Connector.Shape,
                        Corridor = attachment.Connector.Tiles,
                        Drawing = attachment.Variant.Drawing,
                        OffA = attachment.OffA,
                        OffB = attachment.OffB
                    });
                }
            }
        }
        // touching first, then the shortest corridors; then by room and turn, so the arrows always go through the same list
        return found
            .OrderBy(x => x.Shape)
            .ThenBy(x => x.Corridor.Length)
            .ThenBy(x => x.NeighborId, StringComparer.Ordinal)
            .ThenBy(x => x.Turns)
            .Take(MaxGhosts)
            .ToList();
    }
}
