using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

internal enum RoomTool { Shape, Doors, Enemies }

// A room drawn cell by cell (u to the right, v up, 12 units to a tile) and edited with the mouse: the Shape tool paints whole tiles (the wall ring
// closes the shape by itself), the Doors tool puts or takes away a door marker on the outer wall, the Enemies tool places, moves (drag), turns
// (Q and E) and removes (Delete) the enemies of the room. The wheel zooms, dragging with the right or the middle button moves the view and a
// double-click on empty ground fits it. Read-only, it is the thumbnail of the room sheet. The model is changed in place and `Edited` says so.
internal sealed class RoomCanvas : Control
{
    private static readonly Color FloorColor = Color.FromArgb(104, 116, 136);
    private static readonly Color WallColor = Color.FromArgb(62, 66, 84);
    private static readonly Color DoorColor = Color.FromArgb(76, 175, 80);

    private RoomModel? model;
    private float scale = 4f;
    private PointF origin;
    private bool manual;
    private bool frozen;                 // while the mouse paints, the view does not refit under it
    private bool panning;
    private System.Drawing.Point panLast;
    private bool painting;
    private bool paintAdd;
    private int selected = -1;
    private bool dragging;
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 8000 };

    public RoomCanvas()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
    }

    public bool ReadOnly { get; set; }
    public RoomTool Tool { get; set; } = RoomTool.Shape;
    // The enemy type the Enemies tool places.
    public string EnemyType { get; set; } = "";
    public event Action? Edited;
    public event Action<string>? Hint;

    private RoomGhost? ghost;

    // A neighbor the generator could hang on a door (RoomGhosts), drawn translucent next to the room with the corridor that joins them. Its tiles are in
    // the frame the room has when it is saved (its lowest tile at 0, 0), so they are moved by the lowest tile of the model.
    public RoomGhost? Ghost
    {
        get => ghost;
        set
        {
            ghost = value;
            Invalidate();
        }
    }

    public RoomModel? Model
    {
        get => model;
        set
        {
            model = value;
            selected = -1;
            manual = false;
            Invalidate();
        }
    }

    public void ResetView()
    {
        manual = false;
        Invalidate();
    }

    public static Color ColorOf(string type)
    {
        int h = 17;
        foreach (char c in type) h = h * 31 + c;
        double hue = (Math.Abs(h) % 360);
        return FromHsv(hue, 0.65, 0.95);
    }

    private static Color FromHsv(double hue, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(hue / 60.0 % 2 - 1)), m = v - c;
        (double r, double g, double b) = hue switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x) };
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    // ------------------------------------------------------------------ view

    private (int MinA, int MaxA, int MinB, int MaxB) Extent()
    {
        if (model == null || model.Tiles.Count == 0) return (0, 2, 0, 2);
        int pad = ReadOnly ? 0 : 1;
        int minA = model.Tiles.Min(t => t.A), maxA = model.Tiles.Max(t => t.A), minB = model.Tiles.Min(t => t.B), maxB = model.Tiles.Max(t => t.B);
        if (ghost != null && !ReadOnly)
        {
            foreach ((int a, int b) in ghost.NeighborTiles.Concat(ghost.Corridor))
            {
                minA = Math.Min(minA, a + minA0()); maxA = Math.Max(maxA, a + minA0());
                minB = Math.Min(minB, b + minB0()); maxB = Math.Max(maxB, b + minB0());
            }
        }
        return (minA - pad, maxA + pad, minB - pad, maxB + pad);
    }

    // The lowest tile of the model: where the saved room's tile 0, 0 is on this canvas.
    private int minA0() => model == null || model.Tiles.Count == 0 ? 0 : model.Tiles.Min(t => t.A);
    private int minB0() => model == null || model.Tiles.Count == 0 ? 0 : model.Tiles.Min(t => t.B);

    private void Fit()
    {
        var r = Extent();
        int tilesA = r.MaxA - r.MinA + 1, tilesB = r.MaxB - r.MinB + 1;
        scale = Math.Clamp(Math.Min((Width - 16f) / (tilesA * 12f), (Height - 16f) / (tilesB * 12f)), 1f, ReadOnly ? 12f : 40f);
        origin = new PointF((Width - tilesA * 12f * scale) / 2f - r.MinA * 12f * scale, (Height + tilesB * 12f * scale) / 2f + r.MinB * 12f * scale);
    }

    private PointF ToScreen(double u, double v) => new PointF(origin.X + (float)u * scale, origin.Y - (float)v * scale);
    private (double U, double V) ToWorld(System.Drawing.Point p) => ((p.X - origin.X) / scale, (origin.Y - p.Y) / scale);
    private static int FloorDiv(double value, double by) => (int)Math.Floor(value / by);

    // ------------------------------------------------------------------ paint

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.P.Surface);
        if (model == null) return;
        if (!manual && !frozen) Fit();
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // the tiles around the room, where the Shape tool can paint
        var region = Extent();
        if (!ReadOnly)
        {
            using var faint = new Pen(Color.FromArgb(34, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot };
            for (int a = region.MinA; a <= region.MaxA; a++)
                for (int b = region.MinB; b <= region.MaxB; b++)
                    if (!model.Tiles.Contains((a, b))) g.DrawRectangle(faint, Rectangle.Round(TileRect(a, b)));
        }

        // the floor, cell by cell (3 units)
        FloorDrawing drawing = model.Drawing();
        using var floorBrush = new SolidBrush(FloorColor);
        using var wallBrush = new SolidBrush(WallColor);
        for (int sj = drawing.SjStart; sj < drawing.SjStart + drawing.Height; sj++)
        {
            for (int si = drawing.SiStart; si < drawing.SiStart + drawing.Width; si++)
            {
                char c = drawing.Get(si, sj);
                if (c == FloorDrawing.NoFloor) continue;
                PointF p = ToScreen(3.0 * si, 3.0 * (sj + 1));
                g.FillRectangle(c == FloorDrawing.Wall ? wallBrush : floorBrush, p.X, p.Y, 3f * scale + 0.6f, 3f * scale + 0.6f);
            }
        }
        using (var grid = new Pen(Color.FromArgb(46, 255, 255, 255), 1f))
        {
            foreach ((int a, int b) in drawing.Tiles()) g.DrawRectangle(grid, Rectangle.Round(TileRect(a, b)));
        }

        DrawGhost(g);
        DrawDoors(g);
        DrawCenter(g);
        DrawEnemies(g);
    }

    private void DrawGhost(Graphics g)
    {
        if (ghost == null || model == null || model.Tiles.Count == 0 || ReadOnly) return;
        int shiftA = minA0(), shiftB = minB0();
        using var corridor = new SolidBrush(Color.FromArgb(120, 90, 170, 255));
        using var corridorEdge = new Pen(Color.FromArgb(200, 140, 200, 255), 1.4f);
        foreach ((int a, int b) in ghost.Corridor)
        {
            RectangleF r = TileRect(a + shiftA, b + shiftB);
            g.FillRectangle(corridor, r);
            g.DrawRectangle(corridorEdge, r.X, r.Y, r.Width, r.Height);
        }
        FloorDrawing d = ghost.Drawing;
        using var floorBrush = new SolidBrush(Color.FromArgb(105, 90, 170, 255));
        using var wallBrush = new SolidBrush(Color.FromArgb(120, 34, 48, 110));
        int offSi = 4 * (ghost.OffA + shiftA), offSj = 4 * (ghost.OffB + shiftB);
        for (int sj = d.SjStart; sj < d.SjStart + d.Height; sj++)
        {
            for (int si = d.SiStart; si < d.SiStart + d.Width; si++)
            {
                char c = d.Get(si, sj);
                if (c == FloorDrawing.NoFloor) continue;
                PointF p = ToScreen(3.0 * (si + offSi), 3.0 * (sj + offSj + 1));
                g.FillRectangle(c == FloorDrawing.Wall ? wallBrush : floorBrush, p.X, p.Y, 3f * scale + 0.6f, 3f * scale + 0.6f);
            }
        }
        using var edge = new Pen(Color.FromArgb(200, 140, 200, 255), 1.4f) { DashStyle = DashStyle.Dash };
        foreach ((int a, int b) in ghost.NeighborTiles)
        {
            RectangleF r = TileRect(a + shiftA, b + shiftB);
            g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
        }
    }

    private RectangleF TileRect(int a, int b)
    {
        PointF p = ToScreen(12.0 * a, 12.0 * (b + 1));
        return new RectangleF(p.X, p.Y, 12f * scale, 12f * scale);
    }

    private void DrawDoors(Graphics g)
    {
        if (model == null) return;
        using var fill = new SolidBrush(Color.FromArgb(220, DoorColor));
        using var outline = new Pen(Color.White, 1.5f);
        foreach (RoomDoorMark door in model.Doors)
        {
            if (!model.BoundaryOf(door, out int a, out int b)) continue;
            float depth = Math.Max(1, door.Thickness) * 3f * scale, wide = 6f * scale;
            RectangleF tile = TileRect(a, b);
            RectangleF r = door.Side switch
            {
                Side.MinusV => new RectangleF(tile.X + 3f * scale, tile.Bottom - depth, wide, depth),
                Side.PlusV => new RectangleF(tile.X + 3f * scale, tile.Y, wide, depth),
                Side.MinusU => new RectangleF(tile.X, tile.Y + 3f * scale, depth, wide),
                _ => new RectangleF(tile.Right - depth, tile.Y + 3f * scale, depth, wide)
            };
            g.FillRectangle(fill, r);
            g.DrawRectangle(outline, r.X, r.Y, r.Width, r.Height);
        }
    }

    private void DrawCenter(Graphics g)
    {
        if (model == null || model.Tiles.Count == 0) return;
        int minA = model.Tiles.Min(t => t.A), maxA = model.Tiles.Max(t => t.A), minB = model.Tiles.Min(t => t.B), maxB = model.Tiles.Max(t => t.B);
        PointF c = ToScreen(6.0 * (minA + maxA + 1), 6.0 * (minB + maxB + 1));
        using var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1f);
        g.DrawLine(pen, c.X - 6, c.Y, c.X + 6, c.Y);
        g.DrawLine(pen, c.X, c.Y - 6, c.X, c.Y + 6);
    }

    private void DrawEnemies(Graphics g)
    {
        if (model == null) return;
        float radius = Math.Max(4f, 2.2f * scale);
        using var font = new Font(Font.FontFamily, Math.Clamp(radius * 0.62f, 6f, 12f), FontStyle.Bold);
        for (int i = 0; i < model.Enemies.Count; i++)
        {
            RoomPlacement enemy = model.Enemies[i];
            PointF p = ToScreen(enemy.U, enemy.V);
            using var brush = new SolidBrush(ColorOf(enemy.Type));
            g.FillEllipse(brush, p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
            using var edge = new Pen(i == selected ? Color.White : Color.FromArgb(200, 0, 0, 0), i == selected ? 2.5f : 1.2f);
            g.DrawEllipse(edge, p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
            // the way it faces: rot 0 is +v, clockwise
            double rad = enemy.Rot * Math.PI / 180.0;
            g.DrawLine(edge, p.X, p.Y, p.X + (float)Math.Sin(rad) * radius * 1.5f, p.Y - (float)Math.Cos(rad) * radius * 1.5f);
            string letter = enemy.Type.Length > 1 ? (enemy.Type.Substring(0, 1) + enemy.Type.Substring(enemy.Type.Length - 1)).ToUpperInvariant() : enemy.Type.ToUpperInvariant();
            TextRenderer.DrawText(g, letter, font, new Rectangle((int)(p.X - radius), (int)(p.Y - radius), (int)(2 * radius), (int)(2 * radius)), Color.Black,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // ------------------------------------------------------------------ mouse and keys

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (model == null) return;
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
        Focus();
        if (model == null) return;
        if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
        {
            panning = true;
            panLast = e.Location;
            if (!manual) Fit();
            manual = true;
            return;
        }
        if (e.Button != MouseButtons.Left || ReadOnly) return;
        frozen = true;
        switch (Tool)
        {
            case RoomTool.Shape: PaintTile(e.Location, true); break;
            case RoomTool.Doors: ToggleDoor(e.Location); break;
            case RoomTool.Enemies: PressEnemy(e.Location); break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (panning)
        {
            origin = new PointF(origin.X + e.X - panLast.X, origin.Y + e.Y - panLast.Y);
            panLast = e.Location;
            Invalidate();
            return;
        }
        if (model == null || ReadOnly) return;
        if (painting) PaintTile(e.Location, false);
        else if (dragging && selected >= 0) MoveEnemy(e.Location);
        else if (Tool == RoomTool.Enemies) tip.SetToolTip(this, EnemyAt(e.Location) is int hit ? model.Enemies[hit].Type : "");
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        panning = false;
        if (painting || dragging) Edited?.Invoke();
        painting = false;
        dragging = false;
        frozen = false;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && (ReadOnly || (Tool != RoomTool.Enemies && Tool != RoomTool.Shape))) ResetView();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Delete or Keys.Q or Keys.E || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (model == null || ReadOnly || selected < 0 || selected >= model.Enemies.Count) return;
        if (e.KeyCode == Keys.Delete)
        {
            model.Enemies.RemoveAt(selected);
            selected = -1;
        }
        else if (e.KeyCode == Keys.Q || e.KeyCode == Keys.E)
        {
            RoomPlacement enemy = model.Enemies[selected];
            enemy.Rot = ((enemy.Rot + (e.KeyCode == Keys.E ? 45 : -45)) % 360 + 360) % 360;
        }
        else return;
        Edited?.Invoke();
        Invalidate();
    }

    // ------------------------------------------------------------------ the tools

    private void PaintTile(System.Drawing.Point point, bool first)
    {
        if (model == null || !model.ShapeEditable)
        {
            if (first) Hint?.Invoke(L.T("This room has inner walls that the tiles cannot draw: its shape is kept as it is (edit the file by hand to change it)."));
            return;
        }
        (double u, double v) = ToWorld(point);
        var tile = (FloorDiv(u, 12), FloorDiv(v, 12));
        if (first)
        {
            paintAdd = !model.Tiles.Contains(tile);
            painting = true;
        }
        if (paintAdd)
        {
            if (!model.Tiles.Add(tile)) return;
        }
        else
        {
            if (model.Tiles.Count <= 1 || !model.Tiles.Remove(tile)) return;
            model.Doors.RemoveAll(d => !model.BoundaryOf(d, out _, out _));      // a door whose line has no tile left goes with it
        }
        Invalidate();
    }

    private void ToggleDoor(System.Drawing.Point point)
    {
        if (model == null) return;
        (double u, double v) = ToWorld(point);
        // the exposed tile edge nearest to the click, within 4 units
        RoomDoorMark? best = null;
        double bestDistance = 4.0;
        int ca = FloorDiv(u, 12), cb = FloorDiv(v, 12);
        for (int a = ca - 1; a <= ca + 1; a++)
        {
            for (int b = cb - 1; b <= cb + 1; b++)
            {
                if (!model.Tiles.Contains((a, b))) continue;
                foreach (Side side in new[] { Side.PlusU, Side.PlusV, Side.MinusU, Side.MinusV })
                {
                    (int da, int db) = Sides.Dir(side);
                    if (model.Tiles.Contains((a + da, b + db))) continue;
                    double edgeU = side == Side.PlusU ? 12.0 * (a + 1) : side == Side.MinusU ? 12.0 * a : double.NaN;
                    double edgeV = side == Side.PlusV ? 12.0 * (b + 1) : side == Side.MinusV ? 12.0 * b : double.NaN;
                    double distance = Sides.AlongU(side) ? Math.Abs(u - edgeU) : Math.Abs(v - edgeV);
                    bool along = Sides.AlongU(side) ? v >= 12.0 * b && v <= 12.0 * (b + 1) : u >= 12.0 * a && u <= 12.0 * (a + 1);
                    if (!along || distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = new RoomDoorMark { Side = side, Tile = Sides.AlongU(side) ? b : a };
                }
            }
        }
        if (best == null)
        {
            Hint?.Invoke(L.T("Click the outer wall of the room to put a door there or take it away."));
            return;
        }
        RoomDoorMark? existing = model.Doors.FirstOrDefault(d => d.Side == best.Side && d.Tile == best.Tile);
        if (existing != null)
        {
            model.Doors.Remove(existing);
        }
        else
        {
            if (!model.BoundaryOf(best, out int a, out int b) || !model.Tiles.Contains((a, b)))
            {
                Hint?.Invoke(L.T("A door goes on the outermost tile of its line."));
                return;
            }
            int n = 1;
            while (model.Doors.Any(d => d.Id == "d" + n)) n++;
            best.Id = "d" + n;
            best.Thickness = model.ShapeEditable ? model.Thickness : Math.Max(1, model.Doors.FirstOrDefault()?.Thickness ?? 1);
            model.Doors.Add(best);
        }
        Edited?.Invoke();
        Invalidate();
    }

    private int? EnemyAt(System.Drawing.Point point)
    {
        if (model == null) return null;
        (double u, double v) = ToWorld(point);
        int? best = null;
        double bestDistance = Math.Max(2.5, 5.0 / scale);
        for (int i = 0; i < model.Enemies.Count; i++)
        {
            double d = Math.Sqrt(Math.Pow(model.Enemies[i].U - u, 2) + Math.Pow(model.Enemies[i].V - v, 2));
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = i;
        }
        return best;
    }

    private bool IsFree(double u, double v) => model != null && model.Drawing().Get(FloorDiv(u, 3), FloorDiv(v, 3)) == FloorDrawing.Free;

    private void PressEnemy(System.Drawing.Point point)
    {
        if (model == null) return;
        if (!model.EnemiesEditable)
        {
            Hint?.Invoke(L.T("The enemies of this room have more than a type and places (waves, wake rules...): edit them in the file."));
            return;
        }
        int? hit = EnemyAt(point);
        if (hit.HasValue)
        {
            selected = hit.Value;
            dragging = true;
            Invalidate();
            return;
        }
        (double u, double v) = ToWorld(point);
        if (EnemyType.Length == 0)
        {
            Hint?.Invoke(L.T("Pick an enemy type in the list first."));
            return;
        }
        if (!IsFree(u, v))
        {
            Hint?.Invoke(L.T("An enemy goes on free floor, not on a wall."));
            return;
        }
        model.Enemies.Add(new RoomPlacement { Type = EnemyType, U = Math.Round(u * 2) / 2.0, V = Math.Round(v * 2) / 2.0, Rot = 315 });
        selected = model.Enemies.Count - 1;
        dragging = true;
        Edited?.Invoke();
        Invalidate();
    }

    private void MoveEnemy(System.Drawing.Point point)
    {
        if (model == null || selected < 0 || selected >= model.Enemies.Count) return;
        (double u, double v) = ToWorld(point);
        u = Math.Round(u * 2) / 2.0;
        v = Math.Round(v * 2) / 2.0;
        if (!IsFree(u, v)) return;
        model.Enemies[selected].U = u;
        model.Enemies[selected].V = v;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }
}
