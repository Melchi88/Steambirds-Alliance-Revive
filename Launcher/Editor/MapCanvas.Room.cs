using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// Room mode of the canvas (the document is a room of a procedural dungeon, RoomDocument.cs): the door markers drawn where the outer wall may open, and the neighbor
// the generator could hang on a door (RoomGhosts), drawn translucent next to the room. The Door tool is in MapCanvas.cs (PlaceWithTool).
internal sealed partial class MapCanvas
{
    private static readonly Color DoorColor = Color.FromArgb(76, 175, 80);
    private RoomGhost? ghost;

    // A neighbor to show next to the room (null: none). Its tiles are in the frame the room has when it is saved (its lowest tile at 0, 0).
    public RoomGhost? Ghost
    {
        get => ghost;
        set
        {
            ghost = value;
            Invalidate();
        }
    }

    // The ghost is drawn in the frame of the saved room: the document may have its floor anywhere.
    private (int A, int B) GhostOrigin() => Doc.Floor.GetBounds(out int minA, out _, out int minB, out _) ? (minA, minB) : (0, 0);

    private RectangleF TileScreenRect(int a, int b)
    {
        float left = ScreenX(12.0 * a), right = ScreenX(12.0 * (a + 1));
        float top = ScreenY(12.0 * (b + 1)), bottom = ScreenY(12.0 * b);
        return new RectangleF(left, top, right - left, bottom - top);
    }

    private void DrawGhost(Graphics g)
    {
        if (ghost == null || Doc.Room == null || Doc.Floor.TileCount == 0) return;
        (int offA, int offB) = GhostOrigin();
        using var fill = new SolidBrush(Color.FromArgb(70, 120, 170, 255));
        using var corridor = new SolidBrush(Color.FromArgb(70, 255, 200, 90));
        using var outline = new Pen(Color.FromArgb(150, 120, 170, 255), 1.2f);
        foreach ((int a, int b) in ghost.Corridor)
        {
            RectangleF r = TileScreenRect(a + offA, b + offB);
            g.FillRectangle(corridor, r);
            g.DrawRectangle(outline, r.X, r.Y, r.Width, r.Height);
        }
        foreach ((int a, int b) in ghost.NeighborTiles)
        {
            RectangleF r = TileScreenRect(a + offA, b + offB);
            g.FillRectangle(fill, r);
            g.DrawRectangle(outline, r.X, r.Y, r.Width, r.Height);
        }
    }

    private void DrawDoors(Graphics g)
    {
        if (Doc.Room == null) return;
        using var fill = new SolidBrush(Color.FromArgb(220, DoorColor));
        using var outline = new Pen(Color.White, 1.5f);
        foreach (JsonObject door in Json.Objects(Json.ArrOrNull(Doc.Root, "doors")))
        {
            bool known = Sides.TryParse(Json.Str(door, "side"), out Side side);
            if (!known) continue;
            bool onFloor = RoomDoors.BoundaryOf(Doc.Floor, side, Json.Int(door, "tile"), out int a, out int b);
            if (!onFloor) continue;
            float depth = Math.Max(1, Json.Int(door, "thickness", 1)) * 3f * (float)scale, wide = 6f * (float)scale;
            RectangleF tile = TileScreenRect(a, b);
            float step = 3f * (float)scale;
            RectangleF r = side switch
            {
                Side.MinusV => new RectangleF(tile.X + step, tile.Bottom - depth, wide, depth),
                Side.PlusV => new RectangleF(tile.X + step, tile.Y, wide, depth),
                Side.MinusU => new RectangleF(tile.X, tile.Y + step, depth, wide),
                _ => new RectangleF(tile.Right - depth, tile.Y + step, depth, wide)
            };
            g.FillRectangle(fill, r);
            g.DrawRectangle(outline, r.X, r.Y, r.Width, r.Height);
            if (ShowLabels && scale >= 4) g.DrawString(Json.Str(door, "id"), Font, Brushes.White, r.Right + 2, r.Y);
        }
    }
}
