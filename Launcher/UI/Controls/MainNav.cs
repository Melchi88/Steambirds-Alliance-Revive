using SteambirdsLauncher.Core;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace SteambirdsLauncher.UI;

// Header of the main window: the project mark and name on the left, the server/game pills, the main tabs (and PLAY /
// CREATE before they open), and Settings on the right. Always plate black, in both themes. The page of the selected
// tab fills the rest of the window. The divider between the PLAY group and the CREATE group stays at a fixed place:
// the PLAY side reserves the width of Client + Server from the start.
internal sealed class MainNav : Control, IPageSwitcher
{
    internal enum Side { Left, Right }

    private sealed class Item
    {
        public string Key = "";
        public string Title = "";
        public Control? Page;            // null for a group button
        public Side Side;
        public bool DividerBefore;
        public string Icon = "";
        public bool Hidden;              // a page that is selected by its key but has no place in the header (the welcome page)
        public Action? Click;            // a group button: what it does (it is then replaced by the tabs of its group)
        public bool Primary;             // a group button drawn filled
        public bool Busy;                // show "LOADING..." in place; the button keeps its reserved width
        public bool IsButton => Click != null;
    }

    // One tab of a group: what a group button is replaced with.
    internal sealed record NavPage(string Key, string Title, Control Page, string Icon = "");

    private sealed class HeaderLayout
    {
        public Rectangle Emblem;
        public Point BrandText;
        public readonly List<Rectangle> Items = new List<Rectangle>();
        public readonly List<int> Dividers = new List<int>();
        public readonly List<Rectangle> Pills = new List<Rectangle>();
        public bool CompactPills;
        public bool ShowBrand = true;
        public bool ShowIcons = true;
        public int RightStart;           // where the right tabs begin: the tabs on the left must end before it
    }

    private readonly List<Item> items = new List<Item>();
    private readonly string[] pillText = { "", "" };
    private readonly TextRole[] pillRole = { TextRole.Muted, TextRole.Muted };
    private readonly string[] pillShort = { "", "" };
    private Item? current;
    private int hot = -1;

    // Index of the selected page in `items` (-1 = none).
    private int selected => current == null ? -1 : items.IndexOf(current);
    private Bitmap? emblem;
    private Size emblemSize;

    public event EventHandler? SelectedPageChanged;

    public MainNav()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.ContainerControl, true);
        TabStop = true;
        Padding = new Padding(0, LogicalToDeviceUnits(HeaderHeight96), 0, 0);
    }

    private const int HeaderHeight96 = 58;

    private int HeaderHeight => Dpi.Px(this, HeaderHeight96);

    // A plain Control does not take its Padding into account when it docks its children: the pages start under the header.
    public override Rectangle DisplayRectangle
    {
        get
        {
            Rectangle area = base.DisplayRectangle;
            return new Rectangle(area.X + Padding.Left, area.Y + Padding.Top, Math.Max(0, area.Width - Padding.Horizontal), Math.Max(0, area.Height - Padding.Vertical));
        }
    }

    // "0.4.0" in "REVIVE · 0.4.0".
    public string Version { get; set; } = "";

    // ------------------------------------------------------------------ pages

    // A page is put in the control only when it is shown for the first time (EnsureAttached): adding it makes Windows Forms lay out everything in it at the size of
    // the window, which takes half a second for a big editor, and the tabs of a group the user may never open would pay for it when the group is built.
    private void Attach(Control page)
    {
        page.Dock = DockStyle.Fill;
        page.Visible = false;
    }

    private void EnsureAttached(Control page)
    {
        if (!ReferenceEquals(page.Parent, this)) Controls.Add(page);
    }

    public void AddPage(string key, string title, Control page, Side side = Side.Left, bool dividerBefore = false, string icon = "")
    {
        Attach(page);
        items.Add(new Item { Key = key, Title = title, Page = page, Side = side, DividerBefore = dividerBefore, Icon = icon });
        if (current == null) Select(items.Count - 1);
        Invalidate();
    }

    // Tabs one after the other (the first one has a divider before it when asked).
    public void AddPages(IReadOnlyList<NavPage> pages, bool dividerBefore = false)
    {
        for (int n = 0; n < pages.Count; n++) AddPage(pages[n].Key, pages[n].Title, pages[n].Page, Side.Left, dividerBefore && n == 0, pages[n].Icon);
    }

    // The page shown while nothing has been opened: it is not a tab of the header.
    public void AddWelcome(Control page)
    {
        Attach(page);
        items.Add(new Item { Key = "welcome", Page = page, Hidden = true });
        if (current == null) Select(items.Count - 1);
    }

    // A big button in the header (PLAY, CREATE). Clicking it does `click`, which replaces it with the tabs of its group (ReplaceButton).
    public void AddGroupButton(string key, string title, bool primary, Action click, bool dividerBefore = false)
    {
        items.Add(new Item { Key = key, Title = title, Side = Side.Left, DividerBefore = dividerBefore, Click = click, Primary = primary });
        Invalidate();
    }

    // Shows "LOADING..." on a group button without changing its size (CREATE takes a few seconds to build).
    public void SetButtonBusy(string key, bool busy)
    {
        Item? button = items.FirstOrDefault(i => i.IsButton && i.Key == key);
        if (button == null || button.Busy == busy) return;
        button.Busy = busy;
        Invalidate();
        Update();
    }

    // Puts the tabs of a group where its button was and opens the first one. The tabs do not go back to a button.
    public void ReplaceButton(string key, IReadOnlyList<NavPage> pages)
    {
        int at = items.FindIndex(i => i.IsButton && i.Key == key);
        if (at < 0 || pages.Count == 0) return;
        Item button = items[at];
        items.RemoveAt(at);
        for (int n = 0; n < pages.Count; n++)
        {
            Attach(pages[n].Page);
            items.Insert(at + n, new Item
            {
                Key = pages[n].Key, Title = pages[n].Title, Page = pages[n].Page, Side = button.Side,
                DividerBefore = n == 0 && button.DividerBefore, Icon = pages[n].Icon
            });
        }
        hot = -1;
        Select(at);
        Invalidate();
    }

    // IPageSwitcher (the screenshot tool walks the pages): the pages in the order they have, the welcome page included; the group buttons are not pages.
    public int PageCount => items.Count(i => i.Page != null);

    public int SelectedPage
    {
        get => current == null ? -1 : items.Where(i => i.Page != null).ToList().IndexOf(current);
        set
        {
            List<Item> pages = items.Where(i => i.Page != null).ToList();
            if (value >= 0 && value < pages.Count) Select(items.IndexOf(pages[value]));
        }
    }

    public string PageTitle(int index)
    {
        List<Item> pages = items.Where(i => i.Page != null).ToList();
        return index >= 0 && index < pages.Count ? (pages[index].Hidden ? L.T("Welcome") : pages[index].Title) : "";
    }

    public bool Has(string key) => items.Any(i => i.Page != null && i.Key == key);

    // Makes a tab that is made when it is first opened (LazyPage) now, without showing it. False when there is no such tab.
    public bool EnsureBuilt(string key)
    {
        Item? item = items.FirstOrDefault(i => i.Page != null && i.Key == key);
        if (item?.Page is LazyPage lazy) lazy.Build();
        return item != null;
    }

    public string SelectedKey => current?.Key ?? "";

    // The page on screen (a lazy page holds the real one inside it).
    public Control? CurrentPage => current?.Page;

    // The next (1) or previous (-1) main tab, as Ctrl+Tab does. The game controller uses it for LB and RB.
    public void SelectRelative(int step)
    {
        List<int> tabs = Enumerable.Range(0, items.Count).Where(i => items[i].Page != null && !items[i].Hidden).ToList();
        if (tabs.Count < 2) return;
        int position = tabs.IndexOf(selected);
        Select(tabs[(Math.Max(0, position) + step + tabs.Count) % tabs.Count]);
    }

    public void Select(string key)
    {
        int index = items.FindIndex(i => i.Page != null && i.Key == key);
        if (index >= 0) Select(index);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= items.Count) return;
        Item next = items[index];
        if (next.Page == null || ReferenceEquals(next, current)) return;
        if (current?.Page != null) current.Page.Visible = false;
        current = next;
        EnsureAttached(next.Page);
        next.Page.Visible = true;
        Invalidate();
        SelectedPageChanged?.Invoke(this, EventArgs.Empty);
    }

    // The server and game pills of the header are hidden until PLAY is opened.
    private bool showPills;

    public bool ShowPills
    {
        get => showPills;
        set
        {
            if (showPills == value) return;
            showPills = value;
            Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
        }
    }

    // Slot 0 = server, slot 1 = game. "shortText" is shown when the window is too narrow for the full text.
    public void SetStatus(int slot, string text, string shortText, TextRole role)
    {
        if (pillText[slot] == text && pillRole[slot] == role && pillShort[slot] == shortText) return;
        pillText[slot] = text;
        pillShort[slot] = shortText;
        pillRole[slot] = role;
        Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
    }

    // ------------------------------------------------------------------ layout

    private Font ItemFont => Theme.Heading(10.5f);
    private Font ButtonFont => Theme.Heading(12f);
    private Font BrandFont => Theme.Heading(11.5f);
    private Font SmallFont => Theme.Heading(8f);

    // The header gives up things in steps until everything fits: first the pills shrink to a dot and a word, then the
    // tabs get closer, then the name goes away and only the emblem stays, then the icons of the tabs, then more space.
    private HeaderLayout Arrange()
    {
        HeaderLayout layout = Build(0);
        for (int stage = 1; stage <= 5 && !Fits(layout); stage++) layout = Build(stage);
        return layout;
    }

    // The last tab on the left must end before the tabs on the right.
    private bool Fits(HeaderLayout layout)
    {
        int lastLeftEnd = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Side == Side.Left && !items[i].Hidden) lastLeftEnd = Math.Max(lastLeftEnd, layout.Items[i].Right);
        }
        return lastLeftEnd + Dpi.Px(this, 12) <= layout.RightStart;
    }

    private HeaderLayout Build(int stage)
    {
        var layout = new HeaderLayout { CompactPills = stage >= 1, ShowBrand = stage < 3, ShowIcons = stage < 4 };
        int itemPadding = Dpi.Px(this, stage >= 5 ? 14 : stage >= 2 ? 22 : 34);
        int h = HeaderHeight;
        int x = Dpi.Px(this, 16);

        layout.Emblem = new Rectangle(x, (h - Dpi.Px(this, 40)) / 2, Dpi.Px(this, 56), Dpi.Px(this, 40));
        x = layout.Emblem.Right + Dpi.Px(this, 12);
        layout.BrandText = new Point(x, h / 2 - Dpi.Px(this, 18));
        if (layout.ShowBrand) x += TrackedWidth("STEAMBIRDS ALLIANCE", BrandFont, Dpi.Px(this, 1)) + Dpi.Px(this, 30);
        else x += Dpi.Px(this, 4);

        int leftEnd = x;

        // The state pills (server, game) sit on the left, between the name and the first tab. Space is reserved from
        // the first status text so turning ShowPills on does not move the PLAY / CREATE divider.
        int pillHeight = Dpi.Px(this, 26);
        int pillTop = (h - pillHeight) / 2;
        int serverPillWidth = PillWidth(0, layout.CompactPills);
        int gamePillWidth = PillWidth(1, layout.CompactPills);
        if (serverPillWidth > 0 || gamePillWidth > 0 || ShowPills)
        {
            // Game first, then server: the same order as the Client and Server tabs. Slot 0 is still the server, slot 1 the game.
            var gamePill = new Rectangle(leftEnd, pillTop, gamePillWidth, pillHeight);
            leftEnd += gamePillWidth + Dpi.Px(this, 8);
            var serverPill = new Rectangle(leftEnd, pillTop, serverPillWidth, pillHeight);
            leftEnd += serverPillWidth + Dpi.Px(this, 18);
            if (ShowPills)
            {
                layout.Pills.Add(serverPill);
                layout.Pills.Add(gamePill);
            }
            else
            {
                layout.Pills.Add(Rectangle.Empty);
                layout.Pills.Add(Rectangle.Empty);
            }
        }
        else
        {
            layout.Pills.Add(Rectangle.Empty);
            layout.Pills.Add(Rectangle.Empty);
        }

        // Right side, from the edge inwards: Settings.
        int right = Width - Dpi.Px(this, 10);
        var rightRects = new List<Rectangle>();
        foreach (Item item in items.Where(i => i.Side == Side.Right && !i.Hidden).Reverse())
        {
            int width = ItemWidth(item, itemPadding, stage);
            right -= width;
            rightRects.Insert(0, new Rectangle(right, 0, width, h));
        }
        if (rightRects.Count > 0)
        {
            layout.Dividers.Add(right - Dpi.Px(this, 4));
            right -= Dpi.Px(this, 12);
        }
        layout.RightStart = right;

        // Left tabs: PLAY group, fixed divider, CREATE group. The PLAY side keeps the width of Client + Server so the
        // divider does not move when PLAY becomes those tabs.
        List<Item> leftItems = items.Where(i => i.Side == Side.Left && !i.Hidden).ToList();
        int createAt = leftItems.FindIndex(i => i.DividerBefore);
        List<Item> playItems = createAt < 0 ? leftItems : leftItems.Take(createAt).ToList();
        List<Item> createItems = createAt < 0 ? new List<Item>() : leftItems.Skip(createAt).ToList();

        int playContent = 0;
        foreach (Item item in playItems) playContent += ItemWidth(item, itemPadding, stage);
        int playGroup = Math.Max(playContent, ReservedPlayGroupWidth(itemPadding, stage));
        int playStart = leftEnd;
        // The spare width is on the left of PLAY, so the button sits against the divider at the same distance as CREATE.
        // Client + Server fill the slot and the divider does not move.
        int playX = playStart + Math.Max(0, playGroup - playContent);
        foreach (Item item in playItems)
        {
            int width = ItemWidth(item, itemPadding, stage);
            layout.Items.Add(new Rectangle(playX, 0, width, h));
            playX += width;
        }

        if (createItems.Count > 0)
        {
            int dividerGap = Dpi.Px(this, 12);
            leftEnd = playStart + playGroup + dividerGap;
            layout.Dividers.Add(leftEnd);
            leftEnd += dividerGap;
            foreach (Item item in createItems)
            {
                // DividerBefore was already used to split the groups; do not add another gap per item.
                int width = ItemWidth(item, itemPadding, stage);
                layout.Items.Add(new Rectangle(leftEnd, 0, width, h));
                leftEnd += width;
            }
        }

        // Items in the order they were added: left ones, then right ones.
        var all = new List<Rectangle>();
        int li = 0, ri = 0;
        foreach (Item item in items) all.Add(item.Hidden ? Rectangle.Empty : item.Side == Side.Left ? layout.Items[li++] : rightRects[ri++]);
        layout.Items.Clear();
        layout.Items.AddRange(all);
        return layout;
    }

    private int ItemWidth(Item item, int itemPadding, int stage)
    {
        if (item.IsButton) return GroupButtonWidth(stage);
        return TextMeasure.Measure(item.Title, ItemFont, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + itemPadding + (stage < 4 ? IconSlot(item) : 0);
    }

    // Every group button (PLAY, CREATE, and the loading state) uses the same width so the header does not jump.
    private int GroupButtonWidth(int stage)
    {
        int pad = Dpi.Px(this, stage >= 2 ? 36 : 56);
        int text = 0;
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var unlimited = new Size(int.MaxValue, int.MaxValue);
        foreach (string key in new[] { "PLAY", "CREATE", "LOADING..." })
            text = Math.Max(text, TextMeasure.Measure(L.T(key), ButtonFont, unlimited, flags).Width);
        return text + pad;
    }

    // Width the PLAY side keeps empty until Client + Server replace the PLAY button (keeps the CREATE divider still).
    private int ReservedPlayGroupWidth(int itemPadding, int stage) =>
        TabWidth(L.T("Client"), stage < 4 ? Icons.Play : "", itemPadding) + TabWidth(L.T("Server"), stage < 4 ? Icons.Server : "", itemPadding);

    private int TabWidth(string title, string icon, int itemPadding)
    {
        int text = TextMeasure.Measure(title, ItemFont, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        int iconSlot = Icons.Available && icon.Length > 0 ? Dpi.Px(this, 25) : 0;
        return text + itemPadding + iconSlot;
    }

    // Room an item gives to its icon (icon and gap), 0 when it has none.
    private int IconSlot(Item item) => Icons.Available && item.Icon.Length > 0 ? Dpi.Px(this, 25) : 0;

    // The icon and the name, centered together in the tab.
    private void DrawItemContent(Graphics g, Item item, Rectangle rect, int headerHeight, Color fore, bool icons)
    {
        int slot = icons ? IconSlot(item) : 0;
        int textWidth = TextMeasure.Measure(item.Title, ItemFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        int x = rect.X + (rect.Width - slot - textWidth) / 2;
        int height = headerHeight - Dpi.Px(this, 3);
        if (slot > 0) Icons.Draw(g, item.Icon, new Rectangle(x, 0, slot - Dpi.Px(this, 7), height), fore, 12f);
        TextRenderer.DrawText(g, item.Title, ItemFont, new Rectangle(x + slot, 0, textWidth + 4, height), fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    private int PillWidth(int slot, bool compact)
    {
        string text = compact ? pillShort[slot] : pillText[slot];
        if (text.Length == 0) text = pillText[slot];
        if (text.Length == 0) return 0;
        return StatusPill.Measure(this, text, Font).Width;
    }

    private int TrackedWidth(string text, Font font, int tracking)
    {
        int width = 0;
        foreach (char c in text) width += CharWidth(c, font) + tracking;
        return width;
    }

    private int CharWidth(char c, Font font) => c == ' '
        ? Dpi.Px(this, 6)
        : TextMeasure.Measure(c.ToString(), font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    private int DrawTracked(Graphics g, string text, Font font, Color color, int x, int y, int tracking)
    {
        foreach (char c in text)
        {
            if (c != ' ')
                TextRenderer.DrawText(g, c.ToString(), font, new Point(x, y), color, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            x += CharWidth(c, font) + tracking;
        }
        return x;
    }

    // ------------------------------------------------------------------ input

    private int ItemAt(Point point, HeaderLayout layout)
    {
        if (point.Y > HeaderHeight) return -1;
        for (int i = 0; i < layout.Items.Count; i++)
        {
            if (!items[i].Hidden && layout.Items[i].Contains(point)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = ItemAt(e.Location, Arrange());
        if (index != hot)
        {
            hot = index;
            Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hot != -1)
        {
            hot = -1;
            Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int index = ItemAt(e.Location, Arrange());
        if (e.Button == MouseButtons.Left && index >= 0)
        {
            if (items[index].IsButton) items[index].Click!();
            else Select(index);
        }
        base.OnMouseDown(e);
    }

    // Ctrl+Tab and Ctrl+Shift+Tab go through the main tabs, like the old tab control did. A tab control or a side
    // navigation inside a page gets the keys first.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        List<int> tabs = Enumerable.Range(0, items.Count).Where(i => items[i].Page != null && !items[i].Hidden).ToList();
        if (tabs.Count > 1 && (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab)))
        {
            int step = keyData.HasFlag(Keys.Shift) ? -1 : 1;
            int position = tabs.IndexOf(selected);
            Select(tabs[(Math.Max(0, position) + step + tabs.Count) % tabs.Count]);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(p.Back);
        int h = HeaderHeight;
        using (var band = new SolidBrush(p.NavBack)) g.FillRectangle(band, 0, 0, Width, h);
        using (var baseLine = new Pen(Theme.Blend(p.NavBack, p.NavText, 0.10f))) g.DrawLine(baseLine, 0, h - 1, Width, h - 1);

        HeaderLayout layout = Arrange();
        DrawEmblem(g, layout.Emblem);

        if (layout.ShowBrand)
        {
            int y = layout.BrandText.Y;
            DrawTracked(g, "STEAMBIRDS ALLIANCE", BrandFont, p.NavText, layout.BrandText.X, y, Dpi.Px(this, 1));
            int x = DrawTracked(g, "REVIVE", SmallFont, p.Ember, layout.BrandText.X + Dpi.Px(this, 1), y + Dpi.Px(this, 21), Dpi.Px(this, 3));
            if (Version.Length > 0)
                TextRenderer.DrawText(g, "  ·  " + Version, SmallFont, new Point(x, y + Dpi.Px(this, 21)), p.NavMuted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        using (var divider = new Pen(Theme.Blend(p.NavBack, p.NavText, 0.16f)))
        {
            foreach (int dx in layout.Dividers) g.DrawLine(divider, dx, h / 2 - Dpi.Px(this, 11), dx, h / 2 + Dpi.Px(this, 11));
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Hidden) continue;
            Rectangle rect = layout.Items[i];
            if (items[i].IsButton)
            {
                DrawGroupButton(g, items[i], rect, h, i == hot);
                continue;
            }
            bool isSelected = i == selected;
            bool isHot = i == hot;
            Color fore = isSelected || isHot ? p.NavText : p.NavMuted;
            if (isHot && !isSelected)
            {
                using var back = new SolidBrush(Theme.Blend(p.NavBack, p.NavText, 0.06f));
                g.FillRectangle(back, rect.X, 0, rect.Width, h - 1);
            }
            DrawItemContent(g, items[i], rect, h, fore, layout.ShowIcons);
            if (isSelected)
            {
                int thickness = Math.Max(3, Dpi.Px(this, 3));
                using var accent = new SolidBrush(p.Accent);
                g.FillRectangle(accent, rect.X + Dpi.Px(this, 8), h - thickness, rect.Width - Dpi.Px(this, 16), thickness);
            }
        }

        for (int slot = 0; slot < 2; slot++)
        {
            string text = layout.CompactPills && pillShort[slot].Length > 0 ? pillShort[slot] : pillText[slot];
            if (!ShowPills || text.Length == 0) continue;
            StatusPill.Draw(g, this, layout.Pills[slot], text, pillRole[slot], Font, p.NavBack, p.NavText);
        }
    }

    // PLAY and CREATE: a big rounded button. PLAY is filled with the accent color, CREATE is an outline.
    private void DrawGroupButton(Graphics g, Item item, Rectangle rect, int headerHeight, bool isHot)
    {
        Theme.Palette p = Theme.P;
        int height = Dpi.Px(this, 36);
        var pill = new Rectangle(rect.X + Dpi.Px(this, 4), (headerHeight - height) / 2, rect.Width - Dpi.Px(this, 8), height);
        using GraphicsPath path = Dpi.Rounded(pill, Dpi.Px(this, 9));
        Color text;
        if (item.Primary)
        {
            using var fill = new SolidBrush(isHot ? p.AccentHover : p.Accent);
            g.FillPath(fill, path);
            text = p.AccentInk;
        }
        else
        {
            if (isHot)
            {
                using var tint = new SolidBrush(Theme.Blend(p.NavBack, p.NavText, 0.10f));
                g.FillPath(tint, path);
            }
            using var outline = new Pen(isHot ? p.AccentHover : p.Accent, Math.Max(1.5f, Dpi.Px(this, 2)));
            g.DrawPath(outline, path);
            text = p.NavText;
        }
        string label = item.Busy ? L.T("LOADING...") : item.Title;
        TextRenderer.DrawText(g, label, ButtonFont, pill, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    private void DrawEmblem(Graphics g, Rectangle target)
    {
        Image? source = LoadEmblem();
        if (source == null) return;
        if (emblem == null || emblemSize != target.Size)
        {
            emblem?.Dispose();
            emblem = new Bitmap(target.Width, target.Height);
            using Graphics scaled = Graphics.FromImage(emblem);
            scaled.InterpolationMode = InterpolationMode.HighQualityBicubic;
            scaled.CompositingQuality = CompositingQuality.HighQuality;
            scaled.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // The picture has empty margins: only the part with the emblem is used.
            scaled.DrawImage(source, new Rectangle(0, 0, target.Width, target.Height), 10, 150, 1004, 720, GraphicsUnit.Pixel);
            emblemSize = target.Size;
        }
        g.DrawImageUnscaled(emblem, target.Location);
    }

    // The emblem of the project (Branding\icon.png, our own drawing), compiled into the exe.
    private static Image? emblemSource;
    private static bool emblemTried;

    private static Image? LoadEmblem()
    {
        if (emblemTried) return emblemSource;
        emblemTried = true;
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("brand-emblem.png");
            if (stream != null) emblemSource = new Bitmap(stream);
        }
        catch
        {
            emblemSource = null;
        }
        return emblemSource;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            emblem?.Dispose();
            // the pages that were never shown are not children of this control: they are disposed here (they hold timers and events of the launcher)
            foreach (Item item in items)
            {
                if (item.Page != null && item.Page.Parent == null) item.Page.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}
