using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The tiles of an asset picker: one picture with its name under it, grouped under headings, drawn by hand so a tile can be as big
// as the asset needs to be recognized. Click a tile (or move with the arrow keys and press Enter) to choose; in the multiple mode a
// click ticks and unticks. The size is the user's: Ctrl + the mouse wheel, or + and -, go from big pictures down to a plain list (a
// row with a small picture, the name and the extra text) and back. The picture sits on a dark square in both themes: effects are
// light (glows, rings) and read only on a dark ground, and floor pieces look the same on it whatever the theme.
internal sealed class AssetGrid : UserControl
{
    private sealed class Tile
    {
        public string Name = "";
        public string Group = "";
        public Rectangle Bounds;
        public string Label = "";
        public string[] Lines = Array.Empty<string>();
        public string[] Extra = Array.Empty<string>();
        public TextRole Role = TextRole.Normal;
    }

    private sealed class Heading
    {
        public string Text = "";
        public Rectangle Bounds;
    }

    // The dark square behind every picture.
    public static readonly Color Well = Color.FromArgb(18, 22, 30);

    // The sizes of the dark square, in pixels at 96 dpi; 0 is the list view.
    public static readonly int[] ZoomWells = { 0, 40, 56, 72, 96, 128, 160, 208 };

    // The size each kind of list was left at (kept while the launcher is open).
    private static readonly Dictionary<string, int> Remembered = new Dictionary<string, int>(StringComparer.Ordinal);

    private readonly AssetCatalog catalog;
    private readonly bool multi;
    private readonly List<Tile> tiles = new List<Tile>();
    private readonly List<Heading> headings = new List<Heading>();
    private readonly HashSet<string> selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private List<string> allNames = new List<string>();
    private string filter = "";
    private Func<string, bool> include = _ => true;
    private Func<string, string> groupOf;
    private IReadOnlyList<string> groupOrder;
    // The headings are names already in the language of the launcher (the unit folders), not texts to translate.
    private bool groupsTranslated;
    private string emptyText = "";
    private bool allowEmpty;
    private int hot = -1;
    private int laidOutWidth = -1;
    private int zoom;
    private Point lastMouse = new Point(-1, -1);

    public AssetGrid(AssetCatalog catalog, bool multi)
    {
        this.catalog = catalog;
        this.multi = multi;
        groupOf = catalog.GroupOf;
        groupOrder = catalog.GroupOrder;
        groupsTranslated = catalog.SectionsTranslated;
        zoom = catalog.Key.Length > 0 && Remembered.TryGetValue(catalog.Key, out int saved) ? saved : NearestZoom(catalog.DefaultWell >= 0 ? catalog.DefaultWell : catalog.Well);
        DoubleBuffered = true;
        AutoScroll = true;
        TabStop = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    // The tile the user clicked ("" = the empty choice). Single mode only.
    public event Action<string>? Chosen;

    // The tile the user ticked or unticked. Multiple mode only.
    public event Action<string>? Toggled;

    // The tile under the pointer or the keyboard (null = none), for the line under the grid.
    public event Action<string?>? HotChanged;

    public event Action? ZoomChanged;

    public int Count => tiles.Count;

    public bool IsList => ZoomWells[zoom] == 0;

    private static int NearestZoom(int well)
    {
        int best = 0;
        for (int i = 0; i < ZoomWells.Length; i++)
            if (Math.Abs(ZoomWells[i] - well) < Math.Abs(ZoomWells[best] - well)) best = i;
        return best;
    }

    // Bigger (+1) or smaller (-1) tiles; the list is the smallest. The tile at the top of the view stays at the top.
    public void ChangeZoom(int step)
    {
        int next = Math.Clamp(zoom + step, 0, ZoomWells.Length - 1);
        if (next == zoom) return;
        string anchor = tiles.FirstOrDefault(t => t.Bounds.Bottom > -AutoScrollPosition.Y)?.Name ?? "";
        zoom = next;
        if (catalog.Key.Length > 0) Remembered[catalog.Key] = zoom;
        Rebuild(false);
        if (anchor.Length > 0)
        {
            Tile? same = tiles.FirstOrDefault(t => t.Name == anchor);
            if (same != null) AutoScrollPosition = new Point(0, Math.Max(0, same.Bounds.Top - Margin_));
        }
        ZoomChanged?.Invoke();
    }

    // What the tiles show: the assets to list (the empty choice comes first when allowEmpty) and the ones that are chosen now.
    public void Set(IEnumerable<string> names, IEnumerable<string> chosen, bool allowEmpty, string emptyText)
    {
        allNames = names.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        SetSelected(chosen);
        this.allowEmpty = allowEmpty;
        this.emptyText = emptyText;
        hot = -1;
        Rebuild(true);
    }

    public void SetSelected(IEnumerable<string> chosen)
    {
        selected.Clear();
        foreach (string name in chosen) selected.Add(name);
        Invalidate();
    }

    // Which names to show, how they are grouped and the text filter. groupsTranslated: the group names are already in the language
    // of the launcher (folders of the unit catalog), so they are shown as they are.
    public void SetView(string text, Func<string, bool> include, Func<string, string> groupOf, IReadOnlyList<string> groupOrder,
        bool groupsTranslated = false)
    {
        filter = (text ?? "").Trim();
        this.include = include;
        this.groupOf = groupOf;
        this.groupOrder = groupOrder;
        this.groupsTranslated = groupsTranslated;
        hot = -1;
        Rebuild(false);
    }

    // The name of the only asset the view leaves ("" when there are none or several).
    public string OnlyMatch => tiles.Count(t => t.Name.Length > 0) == 1 ? tiles.First(t => t.Name.Length > 0).Name : "";

    // Whether the view lists this name now.
    public bool Contains(string name) => tiles.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public void FocusFirst()
    {
        Focus();
        if (tiles.Count > 0) SetHot(0);
    }

    // Scrolls to the first chosen tile (the value the field holds), so the picker opens on it.
    public void ScrollToSelected()
    {
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].Name.Length > 0 && selected.Contains(tiles[i].Name))
            {
                ShowTile(i);
                return;
            }
        }
    }

    // ------------------------------------------------------------------ layout

    private int WellSize => Dpi.Px(this, Math.Max(ZoomWells[zoom], 32));
    private int TileWidth => WellSize + Dpi.Px(this, ZoomWells[zoom] < 72 ? 40 : 32);
    private int Gap => Dpi.Px(this, 6);
    private int Margin_ => Dpi.Px(this, 8);
    private int LineHeight => Math.Max(12, Font.Height);
    private int HeadingHeight => Dpi.Px(this, 30);
    private int ListRowHeight => WellSize + Dpi.Px(this, 8);

    // A tile is as tall as the longest name of its row needs.
    private int TileHeightFor(int lines) => Dpi.Px(this, 6) + WellSize + Dpi.Px(this, 4) + LineHeight * Math.Max(1, lines) + Dpi.Px(this, 6);

    private string GroupText(string group) => groupsTranslated ? group : L.T(group);

    private bool Matches(string name, string group)
    {
        if (!include(name)) return false;
        if (filter.Length == 0) return true;
        string text = catalog.FilterText != null ? catalog.FilterText(name) : name;
        return text.Contains(filter, StringComparison.OrdinalIgnoreCase) || GroupText(group).Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    // Lists the assets under their headings and lays the tiles out for the width of the control.
    private void Rebuild(bool keepScroll)
    {
        Point scroll = keepScroll ? new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y) : Point.Empty;
        tiles.Clear();
        headings.Clear();

        bool list = IsList;
        int usable = Math.Max(TileWidth, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Margin_ * 2);
        int columns = list ? 1 : Math.Max(1, (usable + Gap) / (TileWidth + Gap));
        laidOutWidth = ClientSize.Width;
        int y = Margin_;

        if (allowEmpty && (filter.Length == 0 || emptyText.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        {
            Tile none = NewTile("", "", 0, y, usable);
            SetHeight(none, list ? ListRowHeight : TileHeightFor(LinesOf(none)), usable);
            tiles.Add(none);
            y += none.Bounds.Height + Gap;
        }

        var byGroup = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string name in allNames)
        {
            string group = groupOf(name);
            if (!Matches(name, group)) continue;
            if (!byGroup.TryGetValue(group, out List<string>? members)) byGroup[group] = members = new List<string>();
            members.Add(name);
        }

        var order = new List<string>();
        foreach (string group in groupOrder)
            if (byGroup.ContainsKey(group)) order.Add(group);
        foreach (string group in byGroup.Keys.OrderBy(g => g, StringComparer.OrdinalIgnoreCase))
            if (!order.Contains(group)) order.Add(group);

        // One heading over everything adds nothing when the whole list is one group with no name.
        bool headed = !(order.Count == 1 && order[0].Length == 0);
        foreach (string group in order)
        {
            List<string> members = byGroup[group];
            members.Sort((a, b) => NaturalCompare(catalog.Label(a), catalog.Label(b)));
            if (headed)
            {
                headings.Add(new Heading
                {
                    Text = GroupText(group) + "  (" + members.Count + ")",
                    Bounds = new Rectangle(Margin_, y, Math.Max(10, usable), HeadingHeight)
                });
                y += HeadingHeight;
            }
            for (int first = 0; first < members.Count; first += columns)
            {
                var row = new List<Tile>();
                for (int c = 0; c < columns && first + c < members.Count; c++) row.Add(NewTile(members[first + c], group, c, y, usable));
                int height = list ? ListRowHeight : TileHeightFor(row.Max(LinesOf));
                foreach (Tile tile in row) SetHeight(tile, height, usable);
                tiles.AddRange(row);
                y += height + (list ? Dpi.Px(this, 2) : Gap);
            }
            y += Gap;
        }

        AutoScrollMinSize = new Size(0, y + Margin_);
        if (keepScroll) AutoScrollPosition = scroll;
        else AutoScrollPosition = Point.Empty;
        Invalidate();
    }

    private static int LinesOf(Tile tile) => tile.Lines.Length + tile.Extra.Length;

    private void SetHeight(Tile tile, int height, int usable)
    {
        tile.Bounds = new Rectangle(tile.Bounds.X, tile.Bounds.Y, IsList ? usable : TileWidth, height);
    }

    // The height is set by the caller, once the whole row is known.
    private Tile NewTile(string name, string group, int column, int y, int usable)
    {
        int x = Margin_ + column * (TileWidth + Gap);
        var tile = new Tile { Name = name, Group = group, Bounds = new Rectangle(x, y, TileWidth, 0) };
        tile.Label = name.Length == 0 ? emptyText : catalog.Label(name);
        tile.Role = name.Length == 0 ? TextRole.Muted : catalog.Role(name);
        string extra = name.Length == 0 ? "" : catalog.Secondary(name);
        string[] extraLines = extra.Length == 0 ? Array.Empty<string>() : extra.Split('\n').Where(l => l.Length > 0).ToArray();
        if (IsList)
        {
            tile.Extra = extraLines;
            tile.Lines = new[] { tile.Label };
            return tile;
        }
        int width = TileWidth - Dpi.Px(this, 8);
        tile.Extra = extraLines.Take(2).ToArray();
        tile.Lines = Wrap(tile.Label, width, extraLines.Length > 0 ? 2 : 3);
        return tile;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // The scroll bar appearing changes the width too: only a change the columns can feel re-lays the tiles out.
        if (IsHandleCreated && Math.Abs(ClientSize.Width - laidOutWidth) > 2 && allNames.Count + (allowEmpty ? 1 : 0) > 0) Rebuild(true);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (IsHandleCreated && allNames.Count > 0) Rebuild(true);
    }

    // Breaks a name into at most "maxLines" lines (the game's names have no spaces) after an underscore, a space or a hyphen and
    // before a capital letter that follows a small one (enemyShield / WaterZone_1); a piece that is still too wide is cut by letters,
    // and the last line ends with an ellipsis when the name does not fit.
    private string[] Wrap(string text, int width, int maxLines)
    {
        var pieces = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            bool after = text[i] == '_' || text[i] == ' ' || text[i] == '-';
            bool before = i + 1 < text.Length && char.IsLower(text[i]) && char.IsUpper(text[i + 1]);
            if (after || before)
            {
                pieces.Add(text.Substring(start, i + 1 - start));
                start = i + 1;
            }
        }
        if (start < text.Length) pieces.Add(text.Substring(start));

        var lines = new List<string>();
        string current = "";
        foreach (string whole in pieces)
        {
            string piece = whole;
            // A piece wider than a line on its own is cut by letters.
            while (Measure(piece.TrimEnd()) > width && piece.Length > 1)
            {
                int cut = piece.Length - 1;
                while (cut > 1 && Measure(piece.Substring(0, cut)) > width) cut--;
                if (current.Length > 0)
                {
                    lines.Add(current.TrimEnd());
                    current = "";
                }
                lines.Add(piece.Substring(0, cut));
                piece = piece.Substring(cut);
            }
            string trial = current + piece;
            if (current.Length == 0 || Measure(trial.TrimEnd()) <= width)
            {
                current = trial;
                continue;
            }
            lines.Add(current.TrimEnd());
            current = piece;
        }
        if (current.Length > 0) lines.Add(current.TrimEnd());

        if (lines.Count > maxLines)
        {
            lines = lines.Take(maxLines).ToList();
            lines[maxLines - 1] += "...";
        }
        return lines.ToArray();
    }

    private int Measure(string text) => TextRenderer.MeasureText(text, Font, new Size(10000, 100), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    private static int NaturalCompare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                long na = long.TryParse(a.AsSpan(si, i - si), out long x) ? x : 0;
                long nb = long.TryParse(b.AsSpan(sj, j - sj), out long y) ? y : 0;
                if (na != nb) return na.CompareTo(nb);
                continue;
            }
            int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
            if (c != 0) return c;
            i++;
            j++;
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    // ------------------------------------------------------------------ drawing

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(p.Input);
        Dpi.Smooth(g);
        // The content is laid out in its own coordinates and moved by the scroll position here: TextRenderer ignores a transform on
        // the Graphics, so the drawing is shifted by hand.
        Point shift = AutoScrollPosition;
        Rectangle view = new Rectangle(-shift.X, -shift.Y, ClientSize.Width, ClientSize.Height);

        foreach (Heading heading in headings)
        {
            if (!heading.Bounds.IntersectsWith(view)) continue;
            Rectangle at = Shifted(heading.Bounds, shift);
            Rectangle text = new Rectangle(at.X, at.Y, at.Width, at.Height - Dpi.Px(this, 4));
            TextRenderer.DrawText(g, heading.Text, Ui.BoldFont, text, p.AccentText,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using var line = new Pen(p.Border);
            g.DrawLine(line, at.X, at.Bottom - 1, at.Right, at.Bottom - 1);
        }

        bool list = IsList;
        for (int i = 0; i < tiles.Count; i++)
        {
            if (!tiles[i].Bounds.IntersectsWith(view)) continue;
            if (list) PaintRow(g, tiles[i], Shifted(tiles[i].Bounds, shift), i == hot, p);
            else PaintTile(g, tiles[i], Shifted(tiles[i].Bounds, shift), i == hot, p);
        }
    }

    private static Rectangle Shifted(Rectangle r, Point shift) => new Rectangle(r.X + shift.X, r.Y + shift.Y, r.Width, r.Height);

    // The picture on its dark square (or the crossed square of the empty choice).
    private void PaintWell(Graphics g, Tile tile, Rectangle box, bool isHot, bool isSelected, Theme.Palette p)
    {
        int radius = Dpi.Px(this, box.Width < Dpi.Px(this, 48) ? 4 : 6);
        using (GraphicsPath path = Dpi.Rounded(box, radius))
        {
            using (var fill = new SolidBrush(Well)) g.FillPath(fill, path);
            using var border = new Pen(isSelected ? p.Accent : isHot ? p.BorderStrong : p.Border, isSelected ? Math.Max(2f, Dpi.Px(this, 2f)) : 1f);
            g.DrawPath(border, path);
        }

        if (tile.Name.Length == 0)
        {
            // The empty choice: a crossed square.
            using var pen = new Pen(Color.FromArgb(150, 160, 170, 190), Math.Max(1.5f, Dpi.Px(this, 1.5f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            int inset = box.Width / 3;
            g.DrawLine(pen, box.X + inset, box.Y + inset, box.Right - inset, box.Bottom - inset);
            g.DrawLine(pen, box.Right - inset, box.Y + inset, box.X + inset, box.Bottom - inset);
            return;
        }
        AssetPicture? picture = catalog.Picture(tile.Name);
        int inner = box.Width - Dpi.Px(this, 6);
        Image image = picture != null ? picture.Thumb(inner) : AssetPicture.Placeholder(inner);
        g.DrawImage(image, box.X + (box.Width - inner) / 2, box.Y + (box.Height - inner) / 2, inner, inner);
    }

    private void PaintTile(Graphics g, Tile tile, Rectangle b, bool isHot, Theme.Palette p)
    {
        bool isSelected = selected.Contains(tile.Name);
        if (isHot)
        {
            using GraphicsPath path = Dpi.Rounded(b, Dpi.Px(this, 6));
            using var fill = new SolidBrush(p.SurfaceAlt);
            g.FillPath(fill, path);
        }

        int well = WellSize;
        var box = new Rectangle(b.X + (b.Width - well) / 2, b.Y + Dpi.Px(this, 6), well, well);
        PaintWell(g, tile, box, isHot, isSelected, p);
        if (multi && isSelected && tile.Name.Length > 0) PaintCheck(g, box, p);

        int top = box.Bottom + Dpi.Px(this, 4);
        Color fore = tile.Name.Length == 0 ? p.Muted : Theme.ColorOf(tile.Role);
        const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int row = 0;
        foreach (string line in tile.Lines)
            TextRenderer.DrawText(g, line, Font, new Rectangle(b.X + Dpi.Px(this, 2), top + row++ * LineHeight, b.Width - Dpi.Px(this, 4), LineHeight), fore, flags);
        foreach (string line in tile.Extra)
            TextRenderer.DrawText(g, line, Font, new Rectangle(b.X + Dpi.Px(this, 2), top + row++ * LineHeight, b.Width - Dpi.Px(this, 4), LineHeight), p.Muted, flags);
    }

    // The list view: a small picture, the name and, after it, the extra text in the muted color.
    private void PaintRow(Graphics g, Tile tile, Rectangle b, bool isHot, Theme.Palette p)
    {
        bool isSelected = selected.Contains(tile.Name);
        if (isHot || isSelected)
        {
            using GraphicsPath path = Dpi.Rounded(b, Dpi.Px(this, 4));
            using var fill = new SolidBrush(isHot ? p.SurfaceAlt : Theme.Blend(p.Input, p.Selection, 0.55f));
            g.FillPath(fill, path);
        }
        int well = WellSize;
        var box = new Rectangle(b.X + Dpi.Px(this, 4), b.Y + (b.Height - well) / 2, well, well);
        PaintWell(g, tile, box, isHot, false, p);
        if (multi && isSelected && tile.Name.Length > 0) PaintCheck(g, box, p);

        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int x = box.Right + Dpi.Px(this, 10);
        int room = b.Right - x - Dpi.Px(this, 6);
        string name = tile.Lines.Length > 0 ? tile.Lines[0] : tile.Label;
        int nameWidth = Math.Min(room, Measure(name) + Dpi.Px(this, 4));
        TextRenderer.DrawText(g, name, Font, new Rectangle(x, b.Y, Math.Max(0, nameWidth), b.Height), tile.Name.Length == 0 ? p.Muted : Theme.ColorOf(tile.Role), flags);
        if (tile.Extra.Length > 0 && room - nameWidth > Dpi.Px(this, 30))
        {
            int extraX = x + nameWidth + Dpi.Px(this, 10);
            TextRenderer.DrawText(g, string.Join("   |   ", tile.Extra), Font, new Rectangle(extraX, b.Y, Math.Max(0, b.Right - extraX - Dpi.Px(this, 6)), b.Height), p.Muted, flags);
        }
    }

    // The tick of a chosen tile (multiple mode).
    private void PaintCheck(Graphics g, Rectangle box, Theme.Palette p)
    {
        int size = Math.Min(Dpi.Px(this, 22), Math.Max(Dpi.Px(this, 12), box.Width / 2));
        var badge = new Rectangle(box.Right - size - Dpi.Px(this, 2), box.Y + Dpi.Px(this, 2), size, size);
        using (var fill = new SolidBrush(p.Accent)) g.FillEllipse(fill, badge);
        using var pen = new Pen(p.AccentInk, Math.Max(1.5f, size / 10f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[]
        {
            new PointF(badge.X + size * 0.26f, badge.Y + size * 0.54f),
            new PointF(badge.X + size * 0.44f, badge.Y + size * 0.72f),
            new PointF(badge.X + size * 0.76f, badge.Y + size * 0.30f)
        });
    }

    // ------------------------------------------------------------------ pointer and keys

    private int TileAt(Point client)
    {
        Point content = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].Bounds.Contains(content)) return i;
        }
        return -1;
    }

    private void SetHot(int index)
    {
        if (index == hot) return;
        hot = index;
        Invalidate();
        HotChanged?.Invoke(hot >= 0 && hot < tiles.Count ? tiles[hot].Name : null);
    }

    private void Pick(int index)
    {
        if (index < 0 || index >= tiles.Count) return;
        string name = tiles[index].Name;
        if (!multi)
        {
            Chosen?.Invoke(name);
            return;
        }
        if (name.Length == 0) return;
        Toggled?.Invoke(name);
        Invalidate();
    }

    private void ShowTile(int index)
    {
        if (index < 0 || index >= tiles.Count) return;
        Rectangle b = tiles[index].Bounds;
        int top = -AutoScrollPosition.Y;
        int height = ClientSize.Height;
        // Show the heading above the first tile of a row when it is the first row of its group, so scrolling up does not hide it.
        int want = b.Top - Margin_ - HeadingHeight;
        if (b.Top < top + HeadingHeight || want < top)
            AutoScrollPosition = new Point(0, Math.Max(0, b.Top - Margin_ - (headings.Any(h => h.Bounds.Bottom == b.Top) ? HeadingHeight : 0)));
        else if (b.Bottom + Margin_ > top + height)
            AutoScrollPosition = new Point(0, b.Bottom + Margin_ - height);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        // Scrolling under a pointer that does not move makes Windows send a move at the same place: that is not the user
        // pointing, and it must not take the tile away from the arrow keys.
        if (e.Location == lastMouse) return;
        lastMouse = e.Location;
        SetHot(TileAt(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        lastMouse = new Point(-1, -1);
        SetHot(-1);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Pick(TileAt(e.Location));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    // Ctrl + the wheel changes the size of the tiles instead of scrolling.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0)
        {
            if (e.Delta != 0) ChangeZoom(e.Delta > 0 ? 1 : -1);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            return;
        }
        base.OnMouseWheel(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.Home:
            case Keys.End:
            case Keys.Enter:
            case Keys.Space:
                return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // + and - (also the ones of the number pad) change the size of the tiles.
        if (e.KeyCode is Keys.Add or Keys.Oemplus)
        {
            ChangeZoom(1);
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Subtract or Keys.OemMinus)
        {
            ChangeZoom(-1);
            e.Handled = true;
            return;
        }
        if (tiles.Count == 0) return;
        int current = hot < 0 ? 0 : hot;
        int next = current;
        switch (e.KeyCode)
        {
            case Keys.Left: next = IsList ? Vertical(current, -1) : Math.Max(0, current - 1); break;
            case Keys.Right: next = IsList ? Vertical(current, 1) : Math.Min(tiles.Count - 1, current + 1); break;
            case Keys.Home: next = 0; break;
            case Keys.End: next = tiles.Count - 1; break;
            case Keys.Up: next = Vertical(current, -1); break;
            case Keys.Down: next = Vertical(current, 1); break;
            case Keys.Enter:
            case Keys.Space:
                if (hot >= 0) Pick(hot);
                e.Handled = true;
                return;
            default:
                return;
        }
        e.Handled = true;
        if (hot < 0) next = 0;
        SetHot(next);
        ShowTile(next);
    }

    // The tile above or below: the nearest one in the next row up or down that is at the same horizontal place.
    private int Vertical(int from, int direction)
    {
        Rectangle b = tiles[from].Bounds;
        int best = from;
        int bestScore = int.MaxValue;
        for (int i = 0; i < tiles.Count; i++)
        {
            int rowDelta = (tiles[i].Bounds.Top - b.Top) * direction;
            if (rowDelta <= 0) continue;
            int score = rowDelta * 1000 + Math.Abs(tiles[i].Bounds.Left - b.Left);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }
}
