using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// One room of the sheet: what the view draws and says about it.
internal sealed class RoomSheetItem
{
    public object? Tag;
    public string Title = "";
    public string Subtitle = "";
    public string Extra = "";          // more for the tooltip (the enemies)
    public RoomType Type;
    public RoomSummary? Summary;
    public string Problem = "";        // why the room is out of the draw ("" = it is in)
    public string Warning = "";
}

// The rooms of a dungeon as a sheet: one row per type (start, common, loot, miniboss, boss, trophy), every room drawn at the same scale (a tile is
// the same size in all of them, so a 6 x 6 room really looks bigger than a 2 x 2 one), the name under it, a red or yellow dot when the server leaves it
// out of the draw or warns about it and, at the end of each row, an empty frame "+ New <type> room". A click selects, a double-click edits, a click on a
// frame makes a room of that type.
internal sealed class RoomSheetView : Panel
{
    private const int PxPerTile = 16;
    private const int Frame = 6 * PxPerTile + 8;       // a frame holds the biggest room (6 x 6 tiles)
    private const int LabelHeight = 30;
    private const int Gap = 12;
    private const int HeaderHeight = 28;

    private static readonly Color FloorColor = Color.FromArgb(104, 116, 136);
    private static readonly Color WallColor = Color.FromArgb(62, 66, 84);
    private static readonly Color DoorColor = Color.FromArgb(76, 175, 80);

    private sealed class Cell
    {
        public Rectangle Bounds;
        public RoomSheetItem? Item;     // null = the "+ New room" frame
        public RoomType Type;
    }

    private readonly List<RoomSheetItem> items = new List<RoomSheetItem>();
    private readonly List<Cell> cells = new List<Cell>();
    private readonly List<(Rectangle Bounds, RoomType Type, int Count)> headers = new List<(Rectangle, RoomType, int)>();
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
    private RoomType? filter;
    private object? selectedTag;
    private Cell? hover;
    private int laidOutWidth = -1;

    public RoomSheetView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AutoScroll = true;
    }

    public event Action<RoomSheetItem?>? SelectionChanged;
    public event Action<RoomSheetItem>? EditRequested;
    public event Action<RoomType>? NewRequested;

    public RoomSheetItem? Selected => items.FirstOrDefault(i => ReferenceEquals(i.Tag, selectedTag));

    // Only the rooms of one type (null = all of them).
    public RoomType? Filter
    {
        get => filter;
        set
        {
            filter = value;
            laidOutWidth = -1;
            Invalidate();
        }
    }

    public void SetItems(IEnumerable<RoomSheetItem> list)
    {
        items.Clear();
        items.AddRange(list);
        if (selectedTag != null && !items.Any(i => ReferenceEquals(i.Tag, selectedTag))) selectedTag = null;
        laidOutWidth = -1;
        Invalidate();
    }

    public void Select(object? tag, bool notify = true)
    {
        selectedTag = tag;
        Invalidate();
        if (notify) SelectionChanged?.Invoke(Selected);
    }

    // ------------------------------------------------------------------ layout

    private void Layout_()
    {
        cells.Clear();
        headers.Clear();
        int width = Math.Max(Frame + 2 * Gap, ClientSize.Width);
        int y = Gap;
        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
        {
            if (filter != null && filter != type) continue;
            List<RoomSheetItem> row = items.Where(i => i.Type == type).OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase).ToList();
            headers.Add((new Rectangle(Gap, y, width - 2 * Gap, HeaderHeight), type, row.Count));
            y += HeaderHeight;
            int x = Gap;
            int rowHeight = Frame + LabelHeight;
            // the rooms, then the frame that makes a new one
            for (int n = 0; n <= row.Count; n++)
            {
                if (x + Frame > width - Gap && x > Gap)
                {
                    x = Gap;
                    y += rowHeight + Gap;
                }
                cells.Add(new Cell { Bounds = new Rectangle(x, y, Frame, Frame + LabelHeight), Item = n < row.Count ? row[n] : null, Type = type });
                x += Frame + Gap;
            }
            y += rowHeight + Gap + 8;
        }
        AutoScrollMinSize = new Size(0, y);
        laidOutWidth = ClientSize.Width;
    }

    protected override void OnResize(EventArgs eventargs)
    {
        laidOutWidth = -1;
        base.OnResize(eventargs);
        Invalidate();
    }

    // ------------------------------------------------------------------ paint

    protected override void OnPaint(PaintEventArgs e)
    {
        if (laidOutWidth != ClientSize.Width) Layout_();
        Graphics g = e.Graphics;
        g.Clear(Theme.P.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // Laid out in content coordinates and shifted by the scroll here. TextRenderer ignores a transform on the
        // Graphics, so a TranslateTransform scrolled the frames and left the names, the headers and the "New room" labels behind.
        Point shift = AutoScrollPosition;
        Rectangle view = new Rectangle(-shift.X, -shift.Y, ClientSize.Width, ClientSize.Height);

        using var headerFont = new Font(Font, FontStyle.Bold);
        foreach ((Rectangle bounds, RoomType type, int count) in headers)
        {
            if (!bounds.IntersectsWith(view)) continue;
            Rectangle at = Shifted(bounds, shift);
            string text = ProceduralRules.FolderName(type) + "  (" + count + ")";
            TextRenderer.DrawText(g, text, headerFont, at, Theme.P.AccentText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using var rule = new Pen(Theme.P.Border, 1f);
            g.DrawLine(rule, at.Left, at.Bottom - 3, at.Right, at.Bottom - 3);
        }
        foreach (Cell cell in cells)
        {
            if (!cell.Bounds.IntersectsWith(view)) continue;
            DrawCell(g, cell, Shifted(cell.Bounds, shift));
        }
    }

    private static Rectangle Shifted(Rectangle bounds, Point shift) => new Rectangle(bounds.X + shift.X, bounds.Y + shift.Y, bounds.Width, bounds.Height);

    private void DrawCell(Graphics g, Cell cell, Rectangle bounds)
    {
        var frame = new Rectangle(bounds.X, bounds.Y, Frame, Frame);
        bool isHover = ReferenceEquals(hover, cell);
        if (cell.Item == null)
        {
            using var dash = new Pen(isHover ? Theme.P.AccentText : Theme.P.BorderStrong, 1.5f) { DashStyle = DashStyle.Dash };
            using GraphicsPath path = Rounded(frame, 8);
            g.DrawPath(dash, path);
            string plus = "+";
            using var big = new Font(Font.FontFamily, 22f, FontStyle.Bold);
            TextRenderer.DrawText(g, plus, big, new Rectangle(frame.X, frame.Y + 6, frame.Width, frame.Height / 2), isHover ? Theme.P.AccentText : Theme.P.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, L.F("New {0} room", ProceduralRules.FolderName(cell.Type)), Font, new Rectangle(frame.X + 4, frame.Y + frame.Height / 2 + 8, frame.Width - 8, 36), isHover ? Theme.P.AccentText : Theme.P.Muted,
                TextFormatFlags.HorizontalCenter | TextFlagsWrap());
            return;
        }

        RoomSheetItem item = cell.Item;
        bool selected = ReferenceEquals(item.Tag, selectedTag);
        using (GraphicsPath path = Rounded(frame, 8))
        {
            using var back = new SolidBrush(selected ? Theme.P.SurfaceAlt : Theme.P.Back);
            g.FillPath(back, path);
            using var border = new Pen(selected ? Theme.P.Accent : isHover ? Theme.P.BorderStrong : Theme.P.Border, selected ? 2f : 1f);
            g.DrawPath(border, path);
        }

        if (item.Summary?.Room != null) DrawRoom(g, item.Summary, frame);

        // the dot: red = out of the draw, yellow = a warning
        if (item.Problem.Length > 0 || item.Warning.Length > 0)
        {
            Color dot = item.Problem.Length > 0 ? Theme.ColorOf(TextRole.Bad) : Theme.ColorOf(TextRole.Warn);
            using var brush = new SolidBrush(dot);
            g.FillEllipse(brush, frame.Right - 16, frame.Y + 6, 10, 10);
        }
        string title = item.Title;
        TextRenderer.DrawText(g, title, Font, new Rectangle(bounds.X, frame.Bottom + 1, Frame, 15), item.Problem.Length > 0 ? Theme.ColorOf(TextRole.Bad) : Theme.P.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        using var small = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1.5f));
        TextRenderer.DrawText(g, item.Subtitle, small, new Rectangle(bounds.X, frame.Bottom + 15, Frame, 14), Theme.P.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private static TextFormatFlags TextFlagsWrap() => TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Top;

    // The room's floor at the sheet's scale, in the middle of its frame, with a mark where each door is.
    private static void DrawRoom(Graphics g, RoomSummary summary, Rectangle frame)
    {
        RoomFile room = summary.Room!;
        FloorDrawing drawing = room.Drawing;
        int minA = summary.MinA, maxB = summary.MaxB;
        float widthPx = summary.TilesA * PxPerTile, heightPx = summary.TilesB * PxPerTile;
        float left = frame.X + (frame.Width - widthPx) / 2f, top = frame.Y + (frame.Height - heightPx) / 2f;
        float cell = PxPerTile / 4f;

        using var floor = new SolidBrush(FloorColor);
        using var wall = new SolidBrush(WallColor);
        for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
        {
            for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
            {
                char c = drawing.Get(si, sj);
                if (c == FloorDrawing.NoFloor) continue;
                float x = left + (si - 4 * minA) * cell, y = top + (4 * (maxB + 1) - 1 - sj) * cell;
                g.FillRectangle(c == FloorDrawing.Wall ? wall : floor, x, y, cell + 0.5f, cell + 0.5f);
            }
        }
        using var door = new SolidBrush(DoorColor);
        foreach (RoomDoor mark in room.Doors)
        {
            float tx = left + (mark.BoundaryA - minA) * PxPerTile, ty = top + (maxB - mark.BoundaryB) * PxPerTile;
            float depth = Math.Max(1, mark.Thickness) * cell, wide = PxPerTile / 2f;
            RectangleF r = mark.Side switch
            {
                Side.MinusV => new RectangleF(tx + PxPerTile / 4f, ty + PxPerTile - depth, wide, depth),
                Side.PlusV => new RectangleF(tx + PxPerTile / 4f, ty, wide, depth),
                Side.MinusU => new RectangleF(tx, ty + PxPerTile / 4f, depth, wide),
                _ => new RectangleF(tx + PxPerTile - depth, ty + PxPerTile / 4f, depth, wide)
            };
            g.FillRectangle(door, r);
        }
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ------------------------------------------------------------------ mouse and keys

    private Cell? CellAt(Point p)
    {
        var virtualPoint = new Point(p.X - AutoScrollPosition.X, p.Y - AutoScrollPosition.Y);
        return cells.FirstOrDefault(c => c.Bounds.Contains(virtualPoint));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cell? now = CellAt(e.Location);
        if (!ReferenceEquals(now, hover))
        {
            hover = now;
            Cursor = now != null ? Cursors.Hand : Cursors.Default;
            string text = now == null ? "" : now.Item == null ? L.F("Click to make a new {0} room.", ProceduralRules.FolderName(now.Type)) :
                now.Item.Title + "\n" + now.Item.Subtitle + (now.Item.Extra.Length > 0 ? ", " + now.Item.Extra : "") + (now.Item.Problem.Length > 0 ? "\n" + L.T("Left out of the draw:") + " " + now.Item.Problem : now.Item.Warning.Length > 0 ? "\n" + L.T("Warning:") + " " + now.Item.Warning : "");
            tip.SetToolTip(this, text);
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = null;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        Cell? cell = CellAt(e.Location);
        if (cell == null || e.Button != MouseButtons.Left) return;
        if (cell.Item == null) NewRequested?.Invoke(cell.Type);
        else Select(cell.Item.Tag);
        base.OnMouseDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        Cell? cell = CellAt(e.Location);
        if (cell?.Item != null) EditRequested?.Invoke(cell.Item);
        base.OnMouseDoubleClick(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        List<Cell> rooms = cells.Where(c => c.Item != null).ToList();
        int at = rooms.FindIndex(c => ReferenceEquals(c.Item!.Tag, selectedTag));
        if (e.KeyCode is Keys.Right or Keys.Down && rooms.Count > 0) Select(rooms[Math.Min(rooms.Count - 1, at + 1)].Item!.Tag);
        else if (e.KeyCode is Keys.Left or Keys.Up && rooms.Count > 0) Select(rooms[Math.Max(0, at - 1)].Item!.Tag);
        else if (e.KeyCode == Keys.Enter && at >= 0) EditRequested?.Invoke(rooms[at].Item!);
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }
}
