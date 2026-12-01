using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// A layout of a procedural dungeon drawn tile by tile, for the full preview window: the rooms colored by type and numbered as the
// checkpoints are (0 the start ... the boss, 5b2 a branch room), the corridors, the loops highlighted (a corridor of a loop in
// orange, rooms that touch and open by themselves with an orange bar on the wall), the gates at the entrance of the rooms that have
// one, and the main route as a line from the start to the boss. The map is drawn with u to the right and v up, like the editor.
// Click a room to select it (RoomClicked); the selected room has a bright outline. The mouse wheel zooms around the pointer, dragging with the left or
// the middle button moves the drawing and a double-click fits it to the window again. No picture of the game is used.
internal sealed class ProceduralLayoutView : Control
{
    private static readonly Dictionary<RoomType, Color> TypeColors = new Dictionary<RoomType, Color>
    {
        [RoomType.Start] = Color.FromArgb(76, 175, 80),
        [RoomType.Common] = Color.FromArgb(96, 125, 139),
        [RoomType.Loot] = Color.FromArgb(255, 193, 7),
        [RoomType.Miniboss] = Color.FromArgb(255, 112, 67),
        [RoomType.Boss] = Color.FromArgb(229, 57, 53),
        [RoomType.Trophy] = Color.FromArgb(171, 71, 188)
    };

    private static readonly Color CorridorColor = Color.FromArgb(144, 164, 174);
    private static readonly Color LoopColor = Color.FromArgb(255, 160, 0);

    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 15000 };
    private readonly Dictionary<(int A, int B), int> roomAt = new Dictionary<(int A, int B), int>();
    private GeneratedLayout? layout;
    private int minA, maxA, minB, maxB;
    private float size, offsetX, offsetY;
    private int selected = -1;
    private int hover = -1;
    private bool manual;                 // the host zoomed or moved the drawing: Fit() leaves it alone until ResetView
    private bool dragging;
    private bool moved;
    private System.Drawing.Point last;

    public ProceduralLayoutView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    // The room index the host clicked.
    public event Action<int>? RoomClicked;

    // Describes a room for the tooltip (the window knows the files and the roles).
    public Func<int, string>? Describe { get; set; }

    public int Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Invalidate();
        }
    }

    public void SetLayout(GeneratedLayout? next)
    {
        layout = next;
        selected = -1;
        hover = -1;
        manual = false;
        roomAt.Clear();
        if (next != null)
        {
            minA = int.MaxValue; maxA = int.MinValue; minB = int.MaxValue; maxB = int.MinValue;
            foreach (PlacedRoom room in next.Builder.Rooms)
            {
                foreach ((int a, int b) in room.Footprint)
                {
                    roomAt[(a, b)] = room.Index;
                    Extend(a, b);
                }
            }
            foreach (PlacedConnection connection in next.Builder.Connections)
            {
                foreach ((int a, int b) in connection.Connector.Tiles) Extend(a, b);
            }
        }
        Invalidate();
    }

    private void Extend(int a, int b)
    {
        minA = Math.Min(minA, a); maxA = Math.Max(maxA, a);
        minB = Math.Min(minB, b); maxB = Math.Max(maxB, b);
    }

    // ------------------------------------------------------------------ geometry

    private const int Pad = 28;
    private const int LegendHeight = 30;

    // Back to the drawing that fits the window.
    public void ResetView()
    {
        manual = false;
        Invalidate();
    }

    private void Fit()
    {
        int tilesA = maxA - minA + 1, tilesB = maxB - minB + 1;
        float availableW = Math.Max(40, Width - 2 * Pad);
        float availableH = Math.Max(40, Height - 2 * Pad - LegendHeight);
        size = Math.Min(Math.Min(availableW / tilesA, availableH / tilesB), 64f);
        offsetX = (Width - size * tilesA) / 2f;
        offsetY = Pad + (availableH - size * tilesB) / 2f;
    }

    private RectangleF TileRect(int a, int b) => new RectangleF(offsetX + (a - minA) * size, offsetY + (maxB - b) * size, size, size);

    // A point of the tile plane (tile units, u to the right, v up) on the screen.
    private PointF ToScreen(float u, float v) => new PointF(offsetX + (u - minA) * size, offsetY + (maxB + 1 - v) * size);

    private PointF CenterOf(PlacedRoom room)
    {
        (int si, int sj) = room.Room.CenterCell();
        return ToScreen((si + 4 * room.OffA + 0.5f) / 4f, (sj + 4 * room.OffB + 0.5f) / 4f);
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.P.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (layout == null || roomAt.Count == 0)
        {
            using var font = new Font(Font.FontFamily, 10f);
            TextRenderer.DrawText(g, L.T("No layout."), font, ClientRectangle, Theme.P.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        if (!manual) Fit();
        GeneratedLayout lay = layout;

        // corridors, then rooms (a corridor of a loop in orange)
        foreach (PlacedConnection connection in lay.Builder.Connections)
        {
            using var brush = new SolidBrush(connection.IsLoop ? LoopColor : CorridorColor);
            foreach ((int a, int b) in connection.Connector.Tiles) g.FillRectangle(brush, TileRect(a, b));
        }
        foreach (PlacedRoom room in lay.Builder.Rooms)
        {
            Color color = TypeColors.TryGetValue(lay.Roles[room.Index].Type, out Color known) ? known : CorridorColor;
            using var brush = new SolidBrush(color);
            foreach ((int a, int b) in room.Footprint) g.FillRectangle(brush, TileRect(a, b));
        }

        // faint tile lines on the floor, then the walls of the rooms and the corridors
        using (var grid = new Pen(Color.FromArgb(40, 0, 0, 0), 1f))
        {
            foreach (PlacedRoom room in lay.Builder.Rooms)
                foreach ((int a, int b) in room.Footprint) g.DrawRectangle(grid, Rectangle.Round(TileRect(a, b)));
        }
        DrawWalls(g, lay);

        DrawRoute(g, lay);
        DrawConnections(g, lay);
        DrawLabels(g, lay);

        if (selected >= 0 && selected < lay.Builder.Rooms.Count)
        {
            using var pen = new Pen(Color.White, 3f) { LineJoin = LineJoin.Round };
            using var inner = new Pen(Color.Black, 1f);
            foreach ((int a, int b) in lay.Builder.Rooms[selected].Footprint)
            {
                foreach (Side side in new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV })
                {
                    (int da, int db) = Sides.Dir(side);
                    if (lay.Builder.Rooms[selected].Footprint.Contains((a + da, b + db))) continue;
                    (PointF p, PointF q) = Edge(a, b, side);
                    g.DrawLine(pen, p, q);
                    g.DrawLine(inner, p, q);
                }
            }
        }
        DrawLegend(g);
    }

    // The edge of a tile on one side, from corner to corner.
    private (PointF From, PointF To) Edge(int a, int b, Side side)
    {
        RectangleF r = TileRect(a, b);
        return side switch
        {
            Side.PlusU => (new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom)),
            Side.MinusU => (new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom)),
            Side.PlusV => (new PointF(r.Left, r.Top), new PointF(r.Right, r.Top)),
            _ => (new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom))
        };
    }

    // Walls: the edge of a tile of a room that does not lead to another tile of the same room (the openings of the doors are
    // drawn over it by DrawConnections), and the sides of a corridor tile that are not the way in or out.
    private void DrawWalls(Graphics g, GeneratedLayout lay)
    {
        using var pen = new Pen(Color.FromArgb(230, 20, 20, 24), Math.Max(2f, size / 12f)) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        var sides = new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV };
        foreach (PlacedRoom room in lay.Builder.Rooms)
        {
            foreach ((int a, int b) in room.Footprint)
            {
                foreach (Side side in sides)
                {
                    (int da, int db) = Sides.Dir(side);
                    if (room.Footprint.Contains((a + da, b + db))) continue;
                    (PointF p, PointF q) = Edge(a, b, side);
                    g.DrawLine(pen, p, q);
                }
            }
        }
        foreach (PlacedConnection connection in lay.Builder.Connections)
        {
            for (int t = 0; t < connection.Connector.Tiles.Length; t++)
            {
                (int a, int b) = connection.Connector.Tiles[t];
                (Side back, Side forward) = connection.Connector.TileSides(t);
                foreach (Side side in sides)
                {
                    if (side == back || side == forward) continue;
                    (PointF p, PointF q) = Edge(a, b, side);
                    g.DrawLine(pen, p, q);
                }
            }
        }
    }

    // The main route as a line through the rooms from the start to the boss, and the branches as thin lines to the room they hang on.
    private void DrawRoute(Graphics g, GeneratedLayout lay)
    {
        using var thin = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1.5f, size / 14f)) { DashStyle = DashStyle.Dot };
        foreach (RoomRole role in lay.Roles)
        {
            if (role.RouteIndex >= 0 || role.Parent < 0) continue;
            g.DrawLine(thin, CenterOf(lay.Builder.Rooms[role.Parent]), CenterOf(lay.Builder.Rooms[role.RoomIndex]));
        }
        using var route = new Pen(Color.FromArgb(210, 255, 255, 255), Math.Max(2.5f, size / 8f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i + 1 < lay.RouteLength; i++)
            g.DrawLine(route, CenterOf(lay.Builder.Rooms[i]), CenterOf(lay.Builder.Rooms[i + 1]));
    }

    // Doors: a gate is a dark bar across the entrance of the room it closes (with a small lock), and a loop that opens by itself
    // (rooms that touch) is an orange bar on the shared wall.
    private void DrawConnections(Graphics g, GeneratedLayout lay)
    {
        float bar = Math.Max(5f, size / 3.2f);
        foreach (PlacedConnection connection in lay.Builder.Connections)
        {
            if (connection.IsLoop && connection.Connector.Tiles.Length == 0)
            {
                PointF a = DoorPoint(connection.From), b = DoorPoint(connection.To);
                var mid = new PointF((a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
                DrawDoorBar(g, mid, connection.From.Side, bar, LoopColor);
            }
        }
        for (int room = 0; room < lay.Builder.Rooms.Count; room++)
        {
            if (room >= lay.Gated.Count || !lay.Gated[room]) continue;
            PlacedConnection? entrance = lay.Builder.Connections.FirstOrDefault(c => !c.IsLoop && c.To.Owner.Index == room);
            if (entrance == null) continue;
            PointF at = DoorPoint(entrance.To);
            DrawDoorBar(g, at, entrance.To.Side, bar + 3f, Color.White);          // a white edge, so the gate shows on any color
            DrawDoorBar(g, at, entrance.To.Side, bar, Color.FromArgb(240, 30, 30, 34));
            using var font = new Font(Font.FontFamily, Math.Clamp(size / 3f, 8f, 16f), FontStyle.Bold);
            TextRenderer.DrawText(g, "#", font, Rectangle.Round(new RectangleF(at.X - size / 2f, at.Y - size / 2f, size, size)), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // The middle of the edge of a door's boundary tile that the door opens through.
    private PointF DoorPoint(PlacedDoor door)
    {
        (int a, int b) = door.Boundary;
        RectangleF r = TileRect(a, b);
        (int da, int db) = Sides.Dir(door.Side);
        return new PointF(r.X + r.Width / 2f + da * r.Width / 2f, r.Y + r.Height / 2f - db * r.Height / 2f);
    }

    // A short bar across the opening, as wide as the opening (half a tile, the two central cells).
    private void DrawDoorBar(Graphics g, PointF at, Side side, float thickness, Color color)
    {
        float half = size * 0.25f;
        using var pen = new Pen(color, thickness) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        if (Sides.AlongU(side)) g.DrawLine(pen, at.X, at.Y - half, at.X, at.Y + half);
        else g.DrawLine(pen, at.X - half, at.Y, at.X + half, at.Y);
    }

    // The number of every room (the checkpoint of the dungeon), with a mark for the start and the boss.
    private void DrawLabels(Graphics g, GeneratedLayout lay)
    {
        float fontSize = Math.Clamp(size / 2.3f, 9f, 24f);
        using var font = new Font(Font.FontFamily, fontSize, FontStyle.Bold);
        var shadow = Color.FromArgb(200, 0, 0, 0);
        for (int i = 0; i < lay.Builder.Rooms.Count; i++)
        {
            string text = lay.Labels.Label[i];
            PointF c = CenterOf(lay.Builder.Rooms[i]);
            Size measured = TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            var box = new Rectangle((int)(c.X - measured.Width / 2f), (int)(c.Y - measured.Height / 2f), measured.Width, measured.Height);
            TextRenderer.DrawText(g, text, font, new Rectangle(box.X + 1, box.Y + 1, box.Width, box.Height), shadow, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, text, font, box, Color.White, TextFormatFlags.NoPadding);
        }
    }

    private void DrawLegend(Graphics g)
    {
        using (var strip = new SolidBrush(Theme.P.Surface)) g.FillRectangle(strip, 0, Height - LegendHeight, Width, LegendHeight);     // the drawing can be zoomed under the legend
        int x = 10, y = Height - LegendHeight + 6;
        using var font = new Font(Font.FontFamily, 8.5f);
        void Item(Color color, string text)
        {
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, x, y + 2, 12, 12);
            Size measured = TextRenderer.MeasureText(text, font);
            TextRenderer.DrawText(g, text, font, new Point(x + 16, y), Theme.P.Text);
            x += 16 + measured.Width + 12;
        }
        Item(TypeColors[RoomType.Start], L.T("Start"));
        Item(TypeColors[RoomType.Common], L.T("Common"));
        Item(TypeColors[RoomType.Loot], L.T("Loot"));
        Item(TypeColors[RoomType.Miniboss], L.T("Miniboss"));
        Item(TypeColors[RoomType.Boss], L.T("Boss"));
        Item(TypeColors[RoomType.Trophy], L.T("Trophy"));
        Item(CorridorColor, L.T("Corridor"));
        Item(LoopColor, L.T("Loop"));
        Item(Color.FromArgb(40, 40, 44), L.T("Gate (#)"));
    }

    // ------------------------------------------------------------------ mouse

    private int RoomAtPoint(System.Drawing.Point point)
    {
        if (layout == null || roomAt.Count == 0 || size <= 0) return -1;
        int a = (int)Math.Floor((point.X - offsetX) / size) + minA;
        int b = maxB - (int)Math.Floor((point.Y - offsetY) / size);
        return roomAt.TryGetValue((a, b), out int index) ? index : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (layout == null || roomAt.Count == 0) return;
        if (!manual) Fit();
        float next = Math.Clamp(size * MathF.Pow(1.2f, e.Delta / 120f), 3f, 320f);
        float factor = next / size;
        offsetX = e.X - (e.X - offsetX) * factor;
        offsetY = e.Y - (e.Y - offsetY) * factor;
        size = next;
        manual = true;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Middle) return;
        dragging = true;
        moved = false;
        last = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
        Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        ResetView();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            int dx = e.X - last.X, dy = e.Y - last.Y;
            if (!moved && Math.Abs(dx) + Math.Abs(dy) < 4) return;
            moved = true;
            if (!manual) Fit();
            offsetX += dx;
            offsetY += dy;
            last = e.Location;
            manual = true;
            Cursor = Cursors.SizeAll;
            Invalidate();
            return;
        }
        int index = RoomAtPoint(e.Location);
        if (index == hover) return;
        hover = index;
        tip.SetToolTip(this, index >= 0 && Describe != null ? Describe(index) : "");
        Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (moved) { moved = false; return; }     // the click that ends a drag selects nothing
        int index = RoomAtPoint(e.Location);
        if (index < 0) return;
        Selected = index;
        RoomClicked?.Invoke(index);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }
}
