using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The room selected in the Rooms page, drawn cell by cell at the right (u to the right, v up, 12 units to a tile): the floor and the wall, the doors, the middle
// of the room and its enemies. Read only: the room is edited in the Map editor tab. The wheel zooms, dragging with the right or the middle button moves the view
// and a double-click fits the room in the window again.
internal sealed class RoomPreview : Control
{
    private static readonly Color FloorColor = Color.FromArgb(104, 116, 136);
    private static readonly Color WallColor = Color.FromArgb(62, 66, 84);
    private static readonly Color DoorColor = Color.FromArgb(76, 175, 80);

    // The pens and brushes are made once: a repaint (every mouse move while panning) only draws.
    private readonly SolidBrush floorBrush = new SolidBrush(FloorColor);
    private readonly SolidBrush wallBrush = new SolidBrush(WallColor);
    private readonly SolidBrush doorBrush = new SolidBrush(Color.FromArgb(220, DoorColor));
    private readonly Pen doorEdge = new Pen(Color.White, 1.5f);
    private readonly Pen gridPen = new Pen(Color.FromArgb(46, 255, 255, 255), 1f);
    private readonly Pen centerPen = new Pen(Color.FromArgb(120, 255, 255, 255), 1f);
    private readonly Pen enemyEdge = new Pen(Color.FromArgb(200, 0, 0, 0), 1.2f);
    private readonly Dictionary<string, SolidBrush> enemyBrushes = new Dictionary<string, SolidBrush>(StringComparer.Ordinal);

    private RoomSummary? room;
    private float scale = 4f;
    private PointF origin;
    private bool manual;
    private bool panning;
    private System.Drawing.Point panLast;

    public RoomPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public RoomSummary? Room
    {
        get => room;
        set
        {
            room = value;
            manual = false;
            Invalidate();
        }
    }

    public void ResetView()
    {
        manual = false;
        Invalidate();
    }

    // The same color for the same unit type, from its name.
    private SolidBrush BrushOf(string type)
    {
        if (enemyBrushes.TryGetValue(type, out SolidBrush? brush)) return brush;
        int h = 17;
        foreach (char c in type) h = h * 31 + c;
        brush = new SolidBrush(FromHsv(Math.Abs(h) % 360, 0.65, 0.95));
        enemyBrushes[type] = brush;
        return brush;
    }

    private static Color FromHsv(double hue, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(hue / 60.0 % 2 - 1)), m = v - c;
        (double r, double g, double b) = hue switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x) };
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    // ------------------------------------------------------------------ view

    private void Fit()
    {
        if (room?.Room == null) return;
        int tilesA = room.MaxA - room.MinA + 1, tilesB = room.MaxB - room.MinB + 1;
        scale = Math.Clamp(Math.Min((Width - 16f) / (tilesA * 12f), (Height - 16f) / (tilesB * 12f)), 1f, 12f);
        origin = new PointF((Width - tilesA * 12f * scale) / 2f - room.MinA * 12f * scale, (Height + tilesB * 12f * scale) / 2f + room.MinB * 12f * scale);
    }

    private PointF ToScreen(double u, double v) => new PointF(origin.X + (float)u * scale, origin.Y - (float)v * scale);

    private RectangleF TileRect(int a, int b)
    {
        PointF p = ToScreen(12.0 * a, 12.0 * (b + 1));
        return new RectangleF(p.X, p.Y, 12f * scale, 12f * scale);
    }

    // ------------------------------------------------------------------ paint

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.P.Surface);
        if (room?.Room == null) return;
        RoomFile file = room.Room;
        if (!manual) Fit();

        // the floor, cell by cell (3 units); only the cells that are on the screen
        FloorDrawing drawing = file.Drawing;
        float cell = 3f * scale;
        for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
        {
            for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
            {
                char c = drawing.Get(si, sj);
                if (c == FloorDrawing.NoFloor) continue;
                PointF p = ToScreen(3.0 * si, 3.0 * (sj + 1));
                if (p.X > Width || p.Y > Height || p.X + cell < 0 || p.Y + cell < 0) continue;
                g.FillRectangle(c == FloorDrawing.Wall ? wallBrush : floorBrush, p.X, p.Y, cell + 0.6f, cell + 0.6f);
            }
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach ((int a, int b) in file.Footprint)
        {
            RectangleF r = TileRect(a, b);
            g.DrawRectangle(gridPen, r.X, r.Y, r.Width, r.Height);
        }

        DrawDoors(g, file);
        PointF center = ToScreen(6.0 * (room.MinA + room.MaxA + 1), 6.0 * (room.MinB + room.MaxB + 1));
        g.DrawLine(centerPen, center.X - 6, center.Y, center.X + 6, center.Y);
        g.DrawLine(centerPen, center.X, center.Y - 6, center.X, center.Y + 6);
        DrawEnemies(g);
    }

    private void DrawDoors(Graphics g, RoomFile file)
    {
        foreach (RoomDoor door in file.Doors)
        {
            float depth = Math.Max(1, door.Thickness) * 3f * scale, wide = 6f * scale;
            RectangleF tile = TileRect(door.BoundaryA, door.BoundaryB);
            RectangleF r = door.Side switch
            {
                Side.MinusV => new RectangleF(tile.X + 3f * scale, tile.Bottom - depth, wide, depth),
                Side.PlusV => new RectangleF(tile.X + 3f * scale, tile.Y, wide, depth),
                Side.MinusU => new RectangleF(tile.X, tile.Y + 3f * scale, depth, wide),
                _ => new RectangleF(tile.Right - depth, tile.Y + 3f * scale, depth, wide)
            };
            g.FillRectangle(doorBrush, r);
            g.DrawRectangle(doorEdge, r.X, r.Y, r.Width, r.Height);
        }
    }

    private void DrawEnemies(Graphics g)
    {
        if (room == null || room.Enemies.Count == 0) return;
        float radius = Math.Max(4f, 2.2f * scale);
        using var font = new Font(Font.FontFamily, Math.Clamp(radius * 0.62f, 6f, 12f), FontStyle.Bold);
        foreach (RoomPlacement enemy in room.Enemies)
        {
            PointF p = ToScreen(enemy.U, enemy.V);
            g.FillEllipse(BrushOf(enemy.Type), p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
            g.DrawEllipse(enemyEdge, p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
            // the way it faces: rot 0 is +v, clockwise
            double rad = enemy.Rot * Math.PI / 180.0;
            g.DrawLine(enemyEdge, p.X, p.Y, p.X + (float)Math.Sin(rad) * radius * 1.5f, p.Y - (float)Math.Cos(rad) * radius * 1.5f);
            string letter = enemy.Type.Length > 1 ? (enemy.Type.Substring(0, 1) + enemy.Type.Substring(enemy.Type.Length - 1)).ToUpperInvariant() : enemy.Type.ToUpperInvariant();
            TextRenderer.DrawText(g, letter, font, new Rectangle((int)(p.X - radius), (int)(p.Y - radius), (int)(2 * radius), (int)(2 * radius)), Color.Black,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // ------------------------------------------------------------------ mouse

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (room?.Room == null) return;
        if (!manual) Fit();
        float next = Math.Clamp(scale * MathF.Pow(1.2f, e.Delta / 120f), 0.8f, 60f);
        float factor = next / scale;
        origin = new PointF(e.X - (e.X - origin.X) * factor, e.Y - (e.Y - origin.Y) * factor);
        scale = next;
        manual = true;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (room?.Room == null || (e.Button != MouseButtons.Right && e.Button != MouseButtons.Middle)) return;
        panning = true;
        panLast = e.Location;
        if (!manual) Fit();
        manual = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!panning) return;
        origin = new PointF(origin.X + e.X - panLast.X, origin.Y + e.Y - panLast.Y);
        panLast = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        panning = false;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left) ResetView();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            floorBrush.Dispose();
            wallBrush.Dispose();
            doorBrush.Dispose();
            doorEdge.Dispose();
            gridPen.Dispose();
            centerPen.Dispose();
            enemyEdge.Dispose();
            foreach (SolidBrush brush in enemyBrushes.Values) brush.Dispose();
        }
        base.Dispose(disposing);
    }
}
