using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The table of the terrain picker: one row per territory, with its color palette, number, name, floor, walls and where the game uses it.
// The header sorts. Clicking a row selects it; double-click or Enter chooses it.
internal sealed class TerrainTable : ScrollableControl
{
    private enum Column
    {
        Palette,
        Number,
        Name,
        Floor,
        Walls,
        UsedBy
    }

    private const int RowHeight = 48;
    private const int HeaderHeight = 28;

    private List<TerrainRow> source = new List<TerrainRow>();
    private List<TerrainRow> shown = new List<TerrainRow>();
    private Column sortColumn = Column.Number;
    private bool sortDescending;
    private int hot = -1;
    private int selected = -1;
    private int hotHeader = -1;
    private int tipRow = -1;
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 15000 };

    public TerrainTable()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AutoScroll = true;
    }

    // The row the user chose (double-click or Enter).
    public event Action<TerrainRow>? RowChosen;

    // The selected row changed.
    public event Action? SelectionChanged;

    // The territory the map has now: its row is marked.
    public int CurrentNumber { get; set; }

    public TerrainRow? Selected => selected >= 0 && selected < shown.Count ? shown[selected] : null;

    public int ShownCount => shown.Count;

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    // The rows to list (already filtered). The selection stays on the same territory when it is still there.
    public void SetRows(IEnumerable<TerrainRow> rows, int keepNumber)
    {
        source = rows.ToList();
        Sort();
        selected = shown.FindIndex(r => r.Number == keepNumber);
        Rebuild();
        if (selected >= 0) EnsureVisible(selected);
        SelectionChanged?.Invoke();
    }

    private void Sort()
    {
        IOrderedEnumerable<TerrainRow> ordered = sortColumn switch
        {
            Column.Name => source.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase),
            Column.Floor => source.OrderBy(r => r.FloorTag.Length == 0 ? 1 : 0).ThenBy(r => r.FloorTag, StringComparer.OrdinalIgnoreCase),
            Column.Walls => source.OrderBy(r => r.WallTag.Length == 0 ? 1 : 0).ThenBy(r => r.WallTag, StringComparer.OrdinalIgnoreCase),
            Column.UsedBy => source.OrderBy(r => r.Unused ? 1 : 0).ThenBy(r => r.UsedBy, StringComparer.OrdinalIgnoreCase),
            _ => source.OrderBy(r => r.Number)
        };
        List<TerrainRow> list = ordered.ThenBy(r => r.Number).ToList();
        if (sortDescending) list.Reverse();
        shown = list;
    }

    private void Rebuild()
    {
        AutoScrollMinSize = new Size(0, Header + shown.Count * Row);
        Invalidate();
    }

    // ------------------------------------------------------------------ layout

    private int Row => Dpi.Px(this, RowHeight);
    private int Header => Dpi.Px(this, HeaderHeight);
    private int Pad => Dpi.Px(this, 10);

    private int Offset => -AutoScrollPosition.Y;

    private int Usable => ClientSize.Width;

    // x and width of a column. The used-by column takes what the others leave.
    private (int X, int Width) Span(Column column)
    {
        int paletteW = Dpi.Px(this, 104);
        int numberW = Dpi.Px(this, 56);
        int nameW = Dpi.Px(this, 190);
        int floorW = Dpi.Px(this, 150);
        int wallsW = Dpi.Px(this, 150);
        int x = Pad;
        switch (column)
        {
            case Column.Palette: return (x, paletteW);
            case Column.Number: return (x + paletteW + Pad, numberW);
            case Column.Name: return (x + paletteW + Pad + numberW, nameW);
            case Column.Floor: return (x + paletteW + Pad + numberW + nameW, floorW);
            case Column.Walls: return (x + paletteW + Pad + numberW + nameW + floorW, wallsW);
            default:
            {
                int start = x + paletteW + Pad + numberW + nameW + floorW + wallsW;
                return (start, Math.Max(Dpi.Px(this, 120), Usable - start - Pad));
            }
        }
    }

    private int HeaderAt(int x)
    {
        foreach (Column column in Enum.GetValues<Column>())
        {
            (int cx, int cw) = Span(column);
            if (x >= cx && x < cx + cw + (column == Column.Palette ? Pad : 0)) return (int)column;
        }
        return -1;
    }

    private int RowAt(int y)
    {
        if (y < Header) return -1;
        int index = (y - Header + Offset) / Row;
        return index >= 0 && index < shown.Count ? index : -1;
    }

    // Brings the selected row into view, in the middle of the table so the rows around it show (the window asks once it is on
    // screen, when the table has its real size).
    public void ScrollToSelected()
    {
        if (selected < 0) return;
        int visible = Math.Max(1, ClientSize.Height - Header);
        int middle = selected * Row - (visible - Row) / 2;
        int most = Math.Max(0, shown.Count * Row - visible);
        AutoScrollPosition = new Point(0, Math.Clamp(middle, 0, most));
        Invalidate();
    }

    private void EnsureVisible(int index)
    {
        int top = index * Row;
        int bottom = top + Row;
        int visible = Math.Max(1, ClientSize.Height - Header);
        int offset = Offset;
        if (top < offset) offset = top;
        else if (bottom > offset + visible) offset = bottom - visible;
        else return;
        AutoScrollPosition = new Point(0, offset);
        Invalidate();
    }

    // ------------------------------------------------------------------ painting

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Dpi.Smooth(g);
        g.Clear(p.Input);

        int offset = Offset;
        int first = Math.Max(0, offset / Row);
        int last = Math.Min(shown.Count - 1, (offset + ClientSize.Height) / Row);

        if (shown.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("No terrain matches these filters."), Font, new Rectangle(Pad, Header, ClientSize.Width - Pad * 2, Row * 2), p.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        for (int i = first; i <= last; i++) PaintRow(g, p, i, Header + i * Row - offset);

        // The header stays where it is, over the rows.
        PaintHeader(g, p);
    }

    private void PaintHeader(Graphics g, Theme.Palette p)
    {
        var area = new Rectangle(0, 0, ClientSize.Width, Header);
        using (var fill = new SolidBrush(p.SurfaceAlt)) g.FillRectangle(fill, area);
        using (var pen = new Pen(p.Border)) g.DrawLine(pen, 0, Header - 1, ClientSize.Width, Header - 1);

        (Column Column, string Text)[] titles =
        {
            (Column.Palette, L.T("Colors")),
            (Column.Number, L.T("#")),
            (Column.Name, L.T("Terrain")),
            (Column.Floor, L.T("Floor")),
            (Column.Walls, L.T("Walls")),
            (Column.UsedBy, L.T("Used by"))
        };
        foreach ((Column column, string text) in titles)
        {
            (int x, int w) = Span(column);
            bool sortable = column != Column.Palette;
            string label = text;
            if (column == sortColumn) label += sortDescending ? "  ▼" : "  ▲";
            Color color = column == sortColumn ? p.AccentText : sortable && hotHeader == (int)column ? p.Text : p.Muted;
            TextRenderer.DrawText(g, label, Font, new Rectangle(x, 0, w, Header), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private void PaintRow(Graphics g, Theme.Palette p, int index, int y)
    {
        TerrainRow row = shown[index];
        var area = new Rectangle(0, y, ClientSize.Width, Row);
        bool isSelected = index == selected;
        bool isCurrent = row.Number == CurrentNumber;

        if (isSelected)
        {
            using var brush = new SolidBrush(Theme.Blend(p.Input, p.Selection, 0.55f));
            g.FillRectangle(brush, area);
        }
        else if (index == hot)
        {
            using var brush = new SolidBrush(Theme.Blend(p.Input, p.SurfaceAlt, 0.9f));
            g.FillRectangle(brush, area);
        }
        using (var pen = new Pen(Theme.Blend(p.Input, p.Border, 0.5f)))
            g.DrawLine(pen, 0, area.Bottom - 1, area.Right, area.Bottom - 1);
        if (isCurrent)
        {
            using var brush = new SolidBrush(p.Accent);
            g.FillRectangle(brush, 0, y + 2, Dpi.Px(this, 4), Row - 4);
        }

        Color fore = isSelected ? p.SelectionText : p.Text;
        Color muted = isSelected ? Theme.Blend(p.SelectionText, p.Selection, 0.25f) : p.Muted;
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        // The colors.
        (int px, int pw) = Span(Column.Palette);
        var strip = new Rectangle(px, y + Dpi.Px(this, 8), pw, Row - Dpi.Px(this, 16));
        AssetPicture? palette = WorldFloors.Palette(row.Name);
        using (GraphicsPath path = Dpi.Rounded(strip, Dpi.Px(this, 4)))
        {
            GraphicsState state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            if (palette != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(palette.Image, strip);
            }
            else
            {
                using var none = new SolidBrush(p.Border);
                g.FillRectangle(none, strip);
            }
            g.Restore(state);
            using var pen = new Pen(p.Border);
            g.DrawPath(pen, path);
        }

        // The number and, when it is the map's own, a "current" mark.
        (int nx, int nw) = Span(Column.Number);
        int line = Font.Height;
        int pairTop = y + (Row - line * 2) / 2;
        if (isCurrent)
        {
            TextRenderer.DrawText(g, "#" + row.Number, Font, new Rectangle(nx, pairTop, nw, line), fore, flags);
            using var small = new Font(Font.FontFamily, Font.Size - 1.5f);
            TextRenderer.DrawText(g, L.T("current"), small, new Rectangle(nx, pairTop + line, nw, line), p.AccentText, flags);
        }
        else
        {
            TextRenderer.DrawText(g, "#" + row.Number, Font, new Rectangle(nx, y, nw, Row), fore, flags);
        }

        // The name, with the game's name of the zone under it.
        (int mx, int mw) = Span(Column.Name);
        if (row.Zone.Length > 0)
        {
            TextRenderer.DrawText(g, row.Name, Font, new Rectangle(mx, pairTop, mw - Pad, line), fore, flags);
            TextRenderer.DrawText(g, row.Zone, Font, new Rectangle(mx, pairTop + line, mw - Pad, line), muted, flags);
        }
        else
        {
            TextRenderer.DrawText(g, row.Name, Font, new Rectangle(mx, y, mw - Pad, Row), fore, flags);
        }

        // The floor and the walls, each with a picture.
        PaintPiece(g, p, Span(Column.Floor), y, row.FloorTag, TerrainCard.FloorPicture(row), fore, muted);
        PaintPiece(g, p, Span(Column.Walls), y, row.WallTag, TerrainCard.WallPicture(row), fore, muted);

        // Where it is used.
        (int ux, int uw) = Span(Column.UsedBy);
        TextRenderer.DrawText(g, row.UsedBy, Font, new Rectangle(ux, y, uw, Row), row.Unused ? Theme.Blend(p.Input, muted, 0.8f) : muted, flags);
    }

    private void PaintPiece(Graphics g, Theme.Palette p, (int X, int Width) span, int y, string tag, AssetPicture? picture, Color fore, Color muted)
    {
        int size = Dpi.Px(this, 34);
        var box = new Rectangle(span.X, y + (Row - size) / 2, size, size);
        using (GraphicsPath path = Dpi.Rounded(box, Dpi.Px(this, 4)))
        using (var well = new SolidBrush(AssetGrid.Well))
            g.FillPath(well, path);
        if (picture != null)
        {
            int inner = size - Dpi.Px(this, 4);
            g.DrawImage(picture.Thumb(inner), box.X + (size - inner) / 2, box.Y + (size - inner) / 2, inner, inner);
        }
        var text = new Rectangle(box.Right + Dpi.Px(this, 8), y, Math.Max(10, span.Width - size - Dpi.Px(this, 12)), Row);
        TextRenderer.DrawText(g, tag.Length > 0 ? tag : "—", Font, text, tag.Length > 0 ? fore : muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // ------------------------------------------------------------------ mouse and keys

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int header = e.Y < Header ? HeaderAt(e.X) : -1;
        int index = RowAt(e.Y);
        if (index != hot || header != hotHeader)
        {
            hot = index;
            hotHeader = header;
            Cursor = header > 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        if (index != tipRow)
        {
            tipRow = index;
            tip.SetToolTip(this, index < 0 ? "" : Describe(shown[index]));
        }
    }

    private static string Describe(TerrainRow row) =>
        "#" + row.Number + "  " + row.Name + (row.Zone.Length > 0 ? "  (" + row.Zone + ")" : "") + "\n" +
        L.T("Floor") + ": " + (row.FloorTag.Length > 0 ? row.FloorTag : L.T("none")) + "    " + L.T("Walls") + ": " + (row.WallTag.Length > 0 ? row.WallTag : L.T("none")) + "\n" +
        row.UsedBy;

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hot = -1;
        hotHeader = -1;
        tipRow = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (e.Y < Header)
        {
            int header = HeaderAt(e.X);
            if (header <= 0) return;
            var column = (Column)header;
            sortDescending = column == sortColumn && !sortDescending;
            sortColumn = column;
            int keep = Selected?.Number ?? -1;
            Sort();
            selected = shown.FindIndex(r => r.Number == keep);
            Invalidate();
            return;
        }
        int index = RowAt(e.Y);
        if (index < 0) return;
        Select(index);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        int index = e.Y < Header ? -1 : RowAt(e.Y);
        if (index >= 0 && e.Button == MouseButtons.Left) RowChosen?.Invoke(shown[index]);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (shown.Count == 0) return;
        int page = Math.Max(1, (ClientSize.Height - Header) / Row - 1);
        switch (e.KeyCode)
        {
            case Keys.Down: Select(Math.Min(shown.Count - 1, selected + 1)); break;
            case Keys.Up: Select(Math.Max(0, selected < 0 ? 0 : selected - 1)); break;
            case Keys.PageDown: Select(Math.Min(shown.Count - 1, Math.Max(0, selected) + page)); break;
            case Keys.PageUp: Select(Math.Max(0, selected - page)); break;
            case Keys.Home: Select(0); break;
            case Keys.End: Select(shown.Count - 1); break;
            case Keys.Enter:
                if (Selected != null) RowChosen?.Invoke(Selected);
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Select(int index)
    {
        if (index == selected) return;
        selected = index;
        EnsureVisible(index);
        Invalidate();
        SelectionChanged?.Invoke();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }
}
