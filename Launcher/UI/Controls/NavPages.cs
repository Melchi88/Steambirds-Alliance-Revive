namespace SteambirdsLauncher.UI;

// Side navigation: a list of pages grouped under small headings on the left, the selected page on the right.
// Used where there are many pages (Server, Settings). Similar pages sit together under one heading.
internal sealed class NavPages : Control, IPageSwitcher, SteambirdsLauncher.Controller.IPadFocusArea
{
    private sealed class Entry
    {
        public string Title = "";
        public Control? Page;
        public string Icon = "";
        public bool IsGroup => Page == null;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private int selected = -1;
    private int hot = -1;

    public event EventHandler? SelectedPageChanged;

    public NavPages()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.ContainerControl, true);
        TabStop = true;
        Padding = new Padding(LogicalToDeviceUnits(NavWidth96), 0, 0, 0);
    }

    private const int NavWidth96 = 214;

    private int NavWidth => Dpi.Px(this, NavWidth96);

    // A plain Control does not take its Padding into account when it docks its children: the pages start after the list.
    public override Rectangle DisplayRectangle
    {
        get
        {
            Rectangle area = base.DisplayRectangle;
            return new Rectangle(area.X + Padding.Left, area.Y + Padding.Top, Math.Max(0, area.Width - Padding.Horizontal), Math.Max(0, area.Height - Padding.Vertical));
        }
    }

    // ------------------------------------------------------------------ pages

    public void AddGroup(string title) => entries.Add(new Entry { Title = title });

    public void AddPage(string title, Control page, string icon = "")
    {
        page.Dock = DockStyle.Fill;
        page.Visible = false;
        Controls.Add(page);
        entries.Add(new Entry { Title = title, Page = page, Icon = icon });
        if (selected < 0) SelectEntry(entries.Count - 1);
        Invalidate();
    }

    // A page made when it is first shown (LazyPage): `make` runs the first time the page is selected, not now.
    public void AddPage(string title, Func<Control> make, string icon = "") => AddPage(title, new LazyPage(make), icon);

    public int PageCount => entries.Count(e => !e.IsGroup);

    // The game controller (Controller\PadFocus): the list on the left is what takes the focus, not the page beside it.
    public Rectangle PadArea => new Rectangle(0, 0, Math.Min(Width, NavWidth), Height);

    // True when Up (-1) or Down (1) would select another page: the controller sends the arrow while it can, and moves the focus away at the ends.
    public bool CanStep(int direction)
    {
        for (int i = selected + direction; i >= 0 && i < entries.Count; i += direction)
            if (!entries[i].IsGroup) return true;
        return false;
    }

    public int SelectedPage
    {
        get => selected < 0 ? -1 : entries.Take(selected).Count(e => !e.IsGroup);
        set
        {
            int seen = -1;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].IsGroup) continue;
                if (++seen == value)
                {
                    SelectEntry(i);
                    return;
                }
            }
        }
    }

    public string PageTitle(int index) => entries.Where(e => !e.IsGroup).ElementAtOrDefault(index)?.Title ?? "";

    public Control? PageControl(int index) => entries.Where(e => !e.IsGroup).ElementAtOrDefault(index)?.Page;

    private void SelectEntry(int index)
    {
        if (index == selected || index < 0 || index >= entries.Count || entries[index].IsGroup) return;
        if (selected >= 0) entries[selected].Page!.Visible = false;
        selected = index;
        entries[index].Page!.Visible = true;
        // Before the first layout the list has no height yet: the page is brought into view when it gets one (OnResize).
        if (IsHandleCreated && Height > 0) ScrollIntoView(index);
        else revealSelected = true;
        Invalidate();
        SelectedPageChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------------ layout

    private int GroupGap => Dpi.Px(this, 14);
    private int GroupHeight => Dpi.Px(this, 26);
    private int ItemHeight => Dpi.Px(this, 34);

    // Rectangle of every entry, from the top of the list, moved up by how far the list is scrolled.
    private List<Rectangle> Rows() => Rows(out _, scrollY);

    // contentHeight is the height of the whole list (what the scroll bar scrolls over), whatever the window shows.
    private List<Rectangle> Rows(out int contentHeight, int offset)
    {
        var rows = new List<Rectangle>(entries.Count);
        int y = Dpi.Px(this, 10);
        int width = NavWidth - Dpi.Px(this, 18);
        bool first = true;
        foreach (Entry entry in entries)
        {
            if (entry.IsGroup)
            {
                if (!first) y += GroupGap;
                rows.Add(new Rectangle(Dpi.Px(this, 10), y - offset, width, GroupHeight));
                y += GroupHeight;
            }
            else
            {
                rows.Add(new Rectangle(Dpi.Px(this, 10), y - offset, width, ItemHeight));
                y += ItemHeight + Dpi.Px(this, 2);
            }
            first = false;
        }
        contentHeight = y + Dpi.Px(this, 10);
        return rows;
    }

    private int EntryAt(Point point)
    {
        List<Rectangle> rows = Rows();
        for (int i = 0; i < rows.Count; i++)
        {
            if (!entries[i].IsGroup && rows[i].Contains(point)) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ scrolling
    // When the window is too short for the whole list (a window that is not maximized), the list scrolls: the mouse wheel over it,
    // the thin bar at its right edge (drag it, or click the track), and the arrow keys, which keep the selected page in view.

    private int scrollY;
    private bool draggingBar;

    // How far the list on the left is scrolled. The picture of a help page shows it from the top and then puts it back.
    public int ScrollOffset
    {
        get => scrollY;
        set => SetScroll(value);
    }
    private int dragGrabY;

    private int ContentHeight
    {
        get
        {
            Rows(out int height, 0);
            return height;
        }
    }

    private int MaxScroll => Math.Max(0, ContentHeight - Height);

    private void SetScroll(int value)
    {
        value = Math.Max(0, Math.Min(MaxScroll, value));
        if (value == scrollY) return;
        scrollY = value;
        hot = -1;
        Invalidate();
    }

    // Keeps the scroll inside its range after the window or the DPI changes, so a taller window never leaves a gap above the list.
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        SetScroll(scrollY);
        if (Height > 0 && revealSelected)
        {
            revealSelected = false;
            ScrollIntoView(selected);
        }
        Invalidate();
    }

    private bool revealSelected;
    private bool barHot;

    private void ScrollIntoView(int index)
    {
        if (index < 0 || index >= entries.Count) return;
        Rectangle row = Rows()[index];
        // A page that opens a group scrolls its heading into view too, so the group is named.
        int top = row.Top;
        if (!entries[index].IsGroup && index > 0 && entries[index - 1].IsGroup)
        {
            top = Rows()[index - 1].Top;
            // The first heading is brought up to the very top of the list (its own padding included), not only into view.
            if (index == 1) top -= Dpi.Px(this, 10);
        }
        int margin = Dpi.Px(this, 6);
        if (top < margin) SetScroll(scrollY + top - margin);
        else if (row.Bottom > Height - margin) SetScroll(scrollY + row.Bottom - Height + margin);
    }

    private Rectangle BarTrack => new Rectangle(NavWidth - Dpi.Px(this, 9), Dpi.Px(this, 4), Dpi.Px(this, 8), Math.Max(0, Height - Dpi.Px(this, 8)));

    // The thumb of the bar: as tall as the part of the list that is visible, at the place the scroll is.
    private Rectangle BarThumb
    {
        get
        {
            Rectangle track = BarTrack;
            int max = MaxScroll;
            if (max <= 0 || track.Height <= 0) return Rectangle.Empty;
            int content = ContentHeight;
            int height = Math.Max(Dpi.Px(this, 28), (int)((long)track.Height * Height / content));
            height = Math.Min(height, track.Height);
            int top = track.Top + (int)((long)(track.Height - height) * scrollY / max);
            return new Rectangle(track.Left, top, track.Width, height);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e.X < NavWidth && MaxScroll > 0)
        {
            SetScroll(scrollY - e.Delta * Dpi.Px(this, 56) / 120);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            return;
        }
        base.OnMouseWheel(e);
    }

    // The wheel goes to the control that has the focus, and the list is rarely it: a filter sends the wheel to the list while the
    // pointer is over it, in the window that owns it.
    private sealed class WheelFilter : IMessageFilter
    {
        private const int WmMouseWheel = 0x020A;
        private readonly NavPages owner;

        public WheelFilter(NavPages owner) => this.owner = owner;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WmMouseWheel || !owner.IsHandleCreated || !owner.Visible || owner.MaxScroll <= 0) return false;
            int lParam = unchecked((int)(long)m.LParam);
            var screen = new Point((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));
            Point local = owner.PointToClient(screen);
            if (local.X < 0 || local.Y < 0 || local.X >= owner.NavWidth || local.Y >= owner.Height) return false;
            if (WindowFromPoint(screen) != owner.Handle) return false;
            int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
            owner.SetScroll(owner.scrollY - delta * Dpi.Px(owner, 56) / 120);
            return true;
        }
    }

    private WheelFilter? wheelFilter;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        wheelFilter = new WheelFilter(this);
        Application.AddMessageFilter(wheelFilter);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (wheelFilter != null)
        {
            Application.RemoveMessageFilter(wheelFilter);
            wheelFilter = null;
        }
        base.OnHandleDestroyed(e);
    }

    // ------------------------------------------------------------------ input

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (draggingBar)
        {
            Rectangle track = BarTrack;
            Rectangle thumb = BarThumb;
            int travel = track.Height - thumb.Height;
            if (travel > 0) SetScroll((int)((long)(e.Y - dragGrabY - track.Top) * MaxScroll / travel));
            base.OnMouseMove(e);
            return;
        }
        bool overBar = MaxScroll > 0 && BarThumb.Contains(e.Location);
        if (overBar != barHot)
        {
            barHot = overBar;
            Invalidate();
        }
        int index = EntryAt(e.Location);
        if (index != hot)
        {
            hot = index;
            Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hot != -1 || barHot)
        {
            hot = -1;
            barHot = false;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && MaxScroll > 0 && e.X >= BarTrack.Left - Dpi.Px(this, 2) && e.X < NavWidth)
        {
            Rectangle thumb = BarThumb;
            if (thumb.Contains(e.Location))
            {
                draggingBar = true;
                dragGrabY = e.Y - thumb.Top;
                Capture = true;
            }
            else
            {
                // A click on the track moves one window up or down, like the scroll bars of Windows.
                SetScroll(scrollY + (e.Y < thumb.Top ? -1 : 1) * (Height - Dpi.Px(this, 40)));
            }
            base.OnMouseDown(e);
            return;
        }
        int index = EntryAt(e.Location);
        if (e.Button == MouseButtons.Left && index >= 0)
        {
            Focus();
            SelectEntry(index);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (draggingBar)
        {
            draggingBar = false;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int direction = e.KeyCode switch { Keys.Down => 1, Keys.Up => -1, _ => 0 };
        if (direction != 0)
        {
            for (int i = selected + direction; i >= 0 && i < entries.Count; i += direction)
            {
                if (entries[i].IsGroup) continue;
                SelectEntry(i);
                break;
            }
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
        {
            int start = e.KeyCode == Keys.Home ? 0 : entries.Count - 1;
            int step = e.KeyCode == Keys.Home ? 1 : -1;
            for (int i = start; i >= 0 && i < entries.Count; i += step)
            {
                if (entries[i].IsGroup) continue;
                SelectEntry(i);
                break;
            }
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(p.Back);
        int navWidth = NavWidth;
        using (var line = new Pen(p.Border)) g.DrawLine(line, navWidth - 1, 0, navWidth - 1, Height);

        List<Rectangle> rows = Rows();
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            Rectangle row = rows[i];
            if (entry.IsGroup)
            {
                TextRenderer.DrawText(g, entry.Title.ToUpperInvariant(), Theme.Heading(8f), new Rectangle(row.X + Dpi.Px(this, 10), row.Y, row.Width, row.Height), p.Muted,
                    TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                continue;
            }

            bool isSelected = i == selected;
            bool isHot = i == hot;
            Dpi.Smooth(g);
            if (isSelected || isHot)
            {
                Color fill = isSelected ? Theme.Blend(p.Back, p.Accent, Theme.Dark ? 0.13f : 0.22f) : p.Surface;
                using var path = Dpi.Rounded(row, Dpi.Px(this, 6));
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
            }
            if (isSelected)
            {
                using var bar = new SolidBrush(p.Accent);
                int barHeight = row.Height - Dpi.Px(this, 14);
                g.FillRectangle(bar, row.X, row.Y + (row.Height - barHeight) / 2, Dpi.Px(this, 3), barHeight);
            }
            Color fore = isSelected || isHot ? p.Text : p.Muted;
            int textLeft = row.X + Dpi.Px(this, 14);
            if (Icons.Available && entry.Icon.Length > 0)
            {
                Icons.Draw(g, entry.Icon, new Rectangle(row.X + Dpi.Px(this, 10), row.Y, Dpi.Px(this, 22), row.Height), isSelected ? p.AccentText : fore, 11f);
                textLeft = row.X + Dpi.Px(this, 38);
            }
            TextRenderer.DrawText(g, entry.Title, Font, new Rectangle(textLeft, row.Y, row.Right - textLeft - Dpi.Px(this, 4), row.Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (isSelected && Focused && ShowFocusCues)
            {
                using var ring = new Pen(p.AccentText) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
                g.DrawRectangle(ring, row.X + 1, row.Y + 1, row.Width - 3, row.Height - 3);
            }
        }

        // The scroll bar, only when the window is too short for the whole list.
        Rectangle thumb = BarThumb;
        if (!thumb.IsEmpty)
        {
            Dpi.Smooth(g);
            Rectangle shown = Rectangle.Inflate(thumb, -Dpi.Px(this, 2), 0);
            Color color = draggingBar ? p.Accent : Theme.Blend(p.Back, p.Muted, barHot ? 0.7f : 0.4f);
            using var path = Dpi.Rounded(shown, shown.Width / 2);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }
    }
}
