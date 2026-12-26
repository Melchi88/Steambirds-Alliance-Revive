using System.Drawing.Drawing2D;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The weapons (gun mounts) of a unit, to pick which of them shoot. One control that draws itself and takes the whole width of the form:
//  - rich (the Weapons of a state): a card for each mount, with its color (the one of its bullets in the simulator), its name, a line
//    that says how it shoots and the element of its shots. A click on the card opens the rows of its data; the check box on its left says
//    whether it shoots. Above the cards: how many shoot, All / Invert, the elements (a click picks the mounts of one element, Ctrl adds
//    them), Details (open or close every card) and the wide view (the simulator steps aside).
//  - compact (the other lists of the section: burst, harmless guns, death guns): a chip for each mount, which wraps, with the data of
//    the mount in its tip.
// An empty stored list means "every mount of the unit": then every mount is on. With EmptyMeansNone it means "no mount" instead.
internal sealed class GunMountList : Control, IThemeDrawn
{
    private sealed class Item
    {
        public int Index;
        public AiGunStats? Gun;
        public bool On;
        public string Name = "";
        public string Effect = "";
        public string Stats = "";
        public string Tip = "";
        // The rows of the open card, made the first time it is opened.
        public List<GunMountDetails.Row>? Details;
    }

    private enum Part { Summary, Card, Check, Chip, All, None, Invert, Details, Wide, Element }

    private sealed class Zone
    {
        public Part Part;
        public Rectangle Bounds;
        public int Item = -1;
        public string Text = "";
        public string Key = "";
        public string Tip = "";
        public bool On;
        public bool Enabled = true;
        public Color Tone;
    }

    private sealed class RowBox
    {
        public GunMountDetails.Row Row;
        public Rectangle Key, Value, Sub;
    }

    private sealed class CardBox
    {
        public int Item;
        public Rectangle Full, Head;
        public List<RowBox> Rows = new List<RowBox>();
    }

    private struct FlowAt
    {
        public int X, Y, RowHeight, Width, Gap;
    }

    private const int HeadHeight = 46;
    private const int ToolHeight = 24;
    private const int ChipHeight = 26;
    private const int CardGap = 5;
    private const int MaxCardWidth = 860;

    private const TextFormatFlags OneLine = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private const TextFormatFlags Ellipsis = OneLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags Wrapped = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    private readonly List<Item> items = new List<Item>();
    private readonly HashSet<int> expanded = new HashSet<int>();
    private readonly ToolTip tip = Ui.StyledTip(new ToolTip { AutoPopDelay = 20000, InitialDelay = 450 });
    private List<Zone> regions = new List<Zone>();
    private List<CardBox> cards = new List<CardBox>();
    private Rectangle noticeBox;
    private Rectangle emptyBox;
    private int laidWidth = -1;
    private int laidHeight;
    private bool dirty = true;
    private int hot = -1;
    private int focus = -1;
    private int storedCount;
    private bool loading;
    private string notice = "";
    private string shownTip = "";
    private bool parentAsked;
    // Show was called: the list knows its mounts, so its height comes from them.
    private bool shown;

    // An empty stored list means "no mount" (nothing is on), and turning every mount on stores them all: the guns an AI fires on death.
    // Off: an empty list means every mount.
    public bool EmptyMeansNone { get; init; }

    // Chips in place of cards, for the lists that only pick a few of the mounts the main list already shows.
    public bool Compact { get; init; }

    // The indexes that shoot when the user changes a mount. An empty list = all the mounts of the unit.
    public event Action<List<int>>? Changed;

    public GunMountList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Margin = new Padding(3, 2, 3, 6);
        Height = Dpi.Px(this, 30);
    }

    private int Px(int pixels96) => Dpi.Px(this, pixels96);

    // ------------------------------------------------------------------ content

    // Shows the guns of the unit and which of them the file lets shoot.
    public void Show(IReadOnlyList<AiGunStats> guns, IReadOnlyList<int> stored)
    {
        loading = true;
        shown = true;
        try
        {
            items.Clear();
            storedCount = stored.Count;
            var indexes = guns.Select(g => g.Index).ToList();
            foreach (int extra in stored.Where(i => !indexes.Contains(i))) indexes.Add(extra);
            foreach (int index in indexes.Distinct().OrderBy(i => i))
            {
                AiGunStats? gun = guns.FirstOrDefault(g => g.Index == index);
                var item = new Item { Index = index, Gun = gun, On = (stored.Count == 0 && !EmptyMeansNone) || stored.Contains(index) };
                if (gun != null)
                {
                    item.Name = GunMountDetails.NameOf(gun);
                    item.Effect = GunBulletText.Effect(gun);
                    item.Stats = GunMountDetails.Stats(gun);
                }
                else
                {
                    item.Name = L.T("(this unit has no such mount)");
                }
                item.Tip = GunMountDetails.Tip(gun, index);
                items.Add(item);
            }
            if (focus >= items.Count) focus = items.Count - 1;
            notice = "";
        }
        finally
        {
            loading = false;
        }
        Rearrange();
    }

    private void Rearrange()
    {
        dirty = true;
        ApplyHeight();
        Invalidate();
    }

    private void ApplyHeight()
    {
        int height = HeightFor(Width);
        if (Height != height) Height = height;
    }

    // ------------------------------------------------------------------ the checks

    // Changes which mounts are on. A state with no weapon at all is "Shoots" off, so the list cannot go empty (unless it may be).
    private bool Apply(Action change)
    {
        bool[] before = items.Select(i => i.On).ToArray();
        change();
        if (!EmptyMeansNone && items.Count > 0 && !items.Any(i => i.On))
        {
            for (int k = 0; k < items.Count; k++) items[k].On = before[k];
            notice = L.T("At least one mount has to shoot. To stop shooting in this state, turn off \"Shoots\".");
            Rearrange();
            return false;
        }
        notice = "";
        Rearrange();
        if (!loading && before.Where((b, k) => b != items[k].On).Any()) Changed?.Invoke(Selected());
        return true;
    }

    private List<int> Selected()
    {
        List<int> on = items.Where(i => i.On).Select(i => i.Index).ToList();
        return !EmptyMeansNone && on.Count == items.Count ? new List<int>() : on;
    }

    private void Toggle(int at) => Apply(() => items[at].On = !items[at].On);

    private void SetAll(bool on) => Apply(() => items.ForEach(i => i.On = on));

    private void Invert() => Apply(() => items.ForEach(i => i.On = !i.On));

    // The mounts of one element, and nothing else; with Ctrl they are added to the ones that are on.
    private void PickElement(string effect, bool add) =>
        Apply(() => items.ForEach(i =>
        {
            bool match = i.Effect.Equals(effect, StringComparison.OrdinalIgnoreCase);
            i.On = add ? i.On || match : match;
        }));

    private void ToggleOpen(int at)
    {
        int index = items[at].Index;
        if (!expanded.Add(index)) expanded.Remove(index);
        Rearrange();
    }

    private void ToggleAllOpen()
    {
        bool openAll = items.Any(i => i.Gun != null && !expanded.Contains(i.Index));
        foreach (Item item in items)
        {
            if (item.Gun == null) continue;
            if (openAll) expanded.Add(item.Index);
            else expanded.Remove(item.Index);
        }
        Rearrange();
    }

    // ------------------------------------------------------------------ layout

    private int TextW(string text, Font font) =>
        TextMeasure.Measure(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

    private int WrappedH(string text, Font font, int width) =>
        TextMeasure.Measure(text, font, new Size(Math.Max(20, width), 4000), Wrapped).Height;

    private static Rectangle Next(ref FlowAt f, int width, int height)
    {
        if (f.X > 0 && f.X + width > f.Width)
        {
            f.X = 0;
            f.Y += f.RowHeight + f.Gap;
            f.RowHeight = 0;
        }
        var rect = new Rectangle(f.X, f.Y, Math.Min(width, f.Width), height);
        f.X += width + f.Gap;
        f.RowHeight = Math.Max(f.RowHeight, height);
        return rect;
    }

    private Zone Add(Part part, Rectangle bounds, string text = "", string tipText = "", int item = -1, bool on = false)
    {
        var region = new Zone { Part = part, Bounds = bounds, Text = text, Tip = tipText, Item = item, On = on };
        regions.Add(region);
        return region;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 && proposedSize.Width < int.MaxValue / 2 ? proposedSize.Width : Width;
        return new Size(width, HeightFor(width));
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        int before = Height;
        // Once it has been given its mounts (even none: the message of an unarmed unit) the list's height is its own: a form that squeezes the
        // row of a hidden list must not squeeze the list with it.
        base.SetBoundsCore(x, y, width, shown ? HeightFor(width) : height, specified);
        // A new width can change the height (the chips wrap in another number of rows) while the form is laying itself out: its row
        // keeps the old height unless it is asked once more.
        if (Height != before && Parent != null && IsHandleCreated && !parentAsked)
        {
            parentAsked = true;
            BeginInvoke(new Action(() =>
            {
                parentAsked = false;
                Parent?.PerformLayout(this, "Bounds");
            }));
        }
    }

    private int HeightFor(int width)
    {
        width = Math.Max(Px(180), width);
        if (dirty || width != laidWidth) Relayout(width);
        return laidHeight;
    }

    private string SummaryText()
    {
        int on = items.Count(i => i.On);
        return EmptyMeansNone ? L.F("{0} of {1} mounts picked", on, items.Count) : L.F("{0} of {1} mounts shoot", on, items.Count);
    }

    private string HintText() => Compact
        ? L.T("Click a mount to pick or drop it. Hover over one to see its data.")
        : EmptyMeansNone
            ? L.T("Only the checked mounts fire. Click a name to open the data of the mount.")
            : storedCount == 0
                ? L.T("Every mount shoots. Uncheck the ones that should stay quiet in this state; click a name to open its data.")
                : L.T("Click a name to open the data of the mount. Check all of them to go back to \"every mount shoots\".");

    private void Relayout(int width)
    {
        dirty = false;
        laidWidth = width;
        regions = new List<Zone>();
        cards = new List<CardBox>();
        noticeBox = emptyBox = Rectangle.Empty;
        int gap = Px(6);
        int y = 0;

        if (items.Count == 0)
        {
            int h = WrappedH(L.T("This unit has no weapons, so there is nothing to choose."), Font, width);
            emptyBox = new Rectangle(0, 0, width, h);
            laidHeight = h + gap;
            return;
        }

        y = LayoutToolbar(width, y, gap);
        if (!Compact) y = LayoutElements(width, y, gap);
        if (notice.Length > 0)
        {
            int h = WrappedH(notice, Font, width);
            noticeBox = new Rectangle(0, y, width, h);
            y += h + gap;
        }
        y = Compact ? LayoutChips(width, y, gap) : LayoutCards(Math.Min(width, Px(MaxCardWidth)), y);
        laidHeight = Math.Max(Px(28), y);
    }

    private int LayoutToolbar(int width, int y, int gap)
    {
        var f = new FlowAt { Y = y, Width = width, Gap = gap };
        string summary = SummaryText();
        Add(Part.Summary, Next(ref f, TextW(summary, Font) + Px(6), Px(ToolHeight)), summary, HintText());

        Button(ref f, Part.All, L.T("All"), L.T("Every mount shoots."));
        if (EmptyMeansNone) Button(ref f, Part.None, L.T("None"), L.T("No mount fires."));
        Button(ref f, Part.Invert, L.T("Invert"), L.T("The mounts that shoot stop, and the ones that did not start."));
        if (!Compact)
        {
            bool allOpen = items.Count(i => i.Gun != null) > 0 && items.Where(i => i.Gun != null).All(i => expanded.Contains(i.Index));
            Button(ref f, Part.Details, L.T("Details"), L.T("Opens the data of every mount, or closes them all."), allOpen);
            if (WideEditor.Available(this))
            {
                bool wide = WideEditor.IsWide(this);
                Button(ref f, Part.Wide, wide ? L.T("Show simulator") : L.T("Wide view"),
                    L.T("Gives the editor the whole width of the window: the simulator is hidden until you click again."), wide);
            }
        }
        return f.Y + f.RowHeight + gap;
    }

    private void Button(ref FlowAt f, Part part, string text, string tipText, bool on = false)
    {
        Add(part, Next(ref f, TextW(text, Font) + Px(24), Px(ToolHeight)), text, tipText, on: on);
    }

    // The elements of the shots (Burn, Slow...): a click picks the mounts of one element.
    private int LayoutElements(int width, int y, int gap)
    {
        var groups = items.Where(i => i.Effect.Length > 0)
            .GroupBy(i => i.Effect, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0 || items.Count < 2) return y;

        var f = new FlowAt { Y = y, Width = width, Gap = gap };
        string label = L.T("Pick by element");
        Add(Part.Summary, Next(ref f, TextW(label, Font) + Px(6), Px(ToolHeight)), label, L.T("A click picks the mounts whose shots carry that element and no others. Ctrl adds them to the ones that are on."));
        foreach (var group in groups)
        {
            string text = group.Count() > 1 ? group.Key + " x" + group.Count() : group.Key;
            bool exactly = items.All(i => i.On == group.Contains(i));
            Zone region = Add(Part.Element, Next(ref f, TextW(text, Font) + Px(40), Px(ToolHeight)), text,
                L.F("Only the {0} mounts shoot. Ctrl adds them to the ones that are on.", group.Key), on: exactly);
            region.Key = group.Key;
            region.Tone = GunPalette.Element(group.Key);
        }
        return f.Y + f.RowHeight + gap;
    }

    private int LayoutChips(int width, int y, int gap)
    {
        var f = new FlowAt { Y = y, Width = width, Gap = gap };
        for (int i = 0; i < items.Count; i++)
        {
            string text = "#" + items[i].Index + "  " + items[i].Name;
            Zone region = Add(Part.Chip, Next(ref f, TextW(text, Font) + Px(46), Px(ChipHeight)), text, items[i].Tip, i, items[i].On);
            region.Tone = GunPalette.Of(items[i].Index);
        }
        return f.Y + f.RowHeight + gap;
    }

    private int LayoutCards(int width, int y)
    {
        int head = Px(HeadHeight);
        int left = Px(54), keyWidth = Px(78), valueLeft = left + keyWidth;
        int valueWidth = Math.Max(Px(80), width - valueLeft - Px(12));
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            var card = new CardBox { Item = i, Head = new Rectangle(0, y, width, head) };
            int height = head;
            if (item.Gun != null && expanded.Contains(item.Index))
            {
                item.Details ??= GunMountDetails.Rows(item.Gun);
                int rowY = y + head + Px(8);
                foreach (GunMountDetails.Row row in item.Details)
                {
                    var box = new RowBox { Row = row };
                    int valueHeight = WrappedH(row.Value, Font, valueWidth);
                    box.Key = new Rectangle(left, rowY, keyWidth - Px(6), Px(18));
                    box.Value = new Rectangle(valueLeft, rowY, valueWidth, valueHeight);
                    int rowHeight = valueHeight;
                    if (row.Sub.Length > 0)
                    {
                        int subHeight = WrappedH(row.Sub, Font, valueWidth);
                        box.Sub = new Rectangle(valueLeft, rowY + rowHeight, valueWidth, subHeight);
                        rowHeight += subHeight;
                    }
                    card.Rows.Add(box);
                    rowY += rowHeight + Px(5);
                }
                height = rowY - y + Px(4);
            }
            card.Full = new Rectangle(0, y, width, height);
            cards.Add(card);

            Zone headZone = Add(Part.Card, card.Head, item.Name, item.Gun != null ? item.Tip : "", i, item.On);
            headZone.Enabled = item.Gun != null;
            int box16 = Px(16);
            Add(Part.Check, new Rectangle(Px(4), y + (head - box16) / 2 - Px(4), box16 + Px(12), box16 + Px(8)), "", L.T("Shoots in this state"), i, item.On);
            y += height + Px(CardGap);
        }
        return y;
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        if (dirty || laidWidth != Width) Relayout(Math.Max(Px(180), Width));
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Dpi.Smooth(g);

        if (emptyBox != Rectangle.Empty)
        {
            TextRenderer.DrawText(g, L.T("This unit has no weapons, so there is nothing to choose."), Font, emptyBox, p.Muted, Wrapped);
            return;
        }

        for (int i = 0; i < regions.Count; i++)
        {
            Zone r = regions[i];
            bool over = i == hot && Enabled;
            switch (r.Part)
            {
                case Part.Summary:
                    TextRenderer.DrawText(g, r.Text, Font, r.Bounds, p.Muted, OneLine);
                    break;
                case Part.All:
                case Part.None:
                case Part.Invert:
                case Part.Details:
                case Part.Wide:
                    PaintButton(g, p, backdrop, r, over);
                    break;
                case Part.Element:
                    PaintPill(g, p, backdrop, r, over, Math.Max(Px(18), r.Bounds.Height - Px(6)));
                    break;
                case Part.Chip:
                    PaintPill(g, p, backdrop, r, over, Px(18));
                    break;
            }
        }

        if (noticeBox != Rectangle.Empty) TextRenderer.DrawText(g, notice, Font, noticeBox, p.Warn, Wrapped);
        foreach (CardBox card in cards) PaintCard(g, p, backdrop, card);
    }

    private static GraphicsPath Round(Rectangle rect, int radius) => Dpi.Rounded(rect, radius);

    private void PaintButton(Graphics g, Theme.Palette p, Color backdrop, Zone r, bool over)
    {
        var rect = new Rectangle(r.Bounds.X, r.Bounds.Y, r.Bounds.Width - 1, r.Bounds.Height - 1);
        Color fill = r.On ? Theme.Blend(backdrop, p.Accent, Theme.Dark ? 0.2f : 0.36f) : over ? p.SurfaceAlt : p.Input;
        using (GraphicsPath path = Round(rect, rect.Height / 2))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(r.On ? p.Accent : over ? p.BorderStrong : p.Border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, r.Text, Font, rect, Enabled ? p.Text : p.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    // A pill with a dot of the tone of the mount or of the element, then its text.
    private void PaintPill(Graphics g, Theme.Palette p, Color backdrop, Zone r, bool over, int dotSize)
    {
        var rect = new Rectangle(r.Bounds.X, r.Bounds.Y, r.Bounds.Width - 1, r.Bounds.Height - 1);
        bool chip = r.Part == Part.Chip;
        Color fill = r.On ? Theme.Blend(backdrop, p.Accent, Theme.Dark ? 0.18f : 0.34f) : over ? p.SurfaceAlt : p.Input;
        using (GraphicsPath path = Round(rect, rect.Height / 2))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(r.On ? p.Accent : over ? p.BorderStrong : p.Border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        int d = Px(chip ? 10 : 9);
        int x = rect.X + Px(12);
        using (var dot = new SolidBrush(chip ? GunPalette.Of(items[r.Item].Index, r.On ? 255 : 120) : r.Tone))
            g.FillEllipse(dot, x, rect.Y + (rect.Height - d) / 2, d, d);
        x += d + Px(8);
        var textRect = new Rectangle(x, rect.Y, rect.Right - x - Px(10), rect.Height);
        TextRenderer.DrawText(g, r.Text, Font, textRect, r.On || over ? p.Text : p.Muted, Ellipsis);
        if (chip && Focused && ShowFocusCues && focus == r.Item)
        {
            using var ring = new Pen(p.AccentText) { DashStyle = DashStyle.Dot };
            using GraphicsPath inner = Round(Rectangle.Inflate(rect, -2, -2), Math.Max(2, rect.Height - 4) / 2);
            g.DrawPath(ring, inner);
        }
    }

    private void PaintCard(Graphics g, Theme.Palette p, Color backdrop, CardBox card)
    {
        Item item = items[card.Item];
        bool on = item.On;
        int headIndex = regions.FindIndex(r => r.Part == Part.Card && r.Item == card.Item);
        int checkIndex = regions.FindIndex(r => r.Part == Part.Check && r.Item == card.Item);
        bool over = Enabled && (hot == headIndex || hot == checkIndex) && item.Gun != null;
        bool open = item.Gun != null && expanded.Contains(item.Index);

        Rectangle full = new Rectangle(card.Full.X, card.Full.Y, card.Full.Width - 1, card.Full.Height - 1);
        Color fill = on ? Theme.Blend(p.Surface, p.Accent, Theme.Dark ? 0.11f : 0.16f) : p.Surface;
        if (over) fill = Theme.Blend(fill, p.Text, 0.05f);
        using (GraphicsPath path = Round(full, Px(7)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(on ? Theme.Blend(p.Border, p.Accent, 0.55f) : p.Border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        if (on)
        {
            using var bar = new SolidBrush(p.Accent);
            g.FillRectangle(bar, new Rectangle(full.X + 1, full.Y + Px(7), Px(3), card.Head.Height - Px(14)));
        }

        Color text = Enabled ? (on ? p.Text : p.Muted) : p.Muted;
        int midY = card.Head.Y + card.Head.Height / 2;

        // The check box.
        int box = Px(16);
        var boxRect = new Rectangle(Px(12), midY - box / 2, box, box);
        using (GraphicsPath path = Round(boxRect, Px(4)))
        using (var brush = new SolidBrush(on ? p.Accent : p.Input))
        using (var pen = new Pen(on ? p.Accent : p.BorderStrong))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        if (on)
        {
            using var mark = new Pen(p.AccentInk, Math.Max(1.6f, Px(2))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float s = box / 16f;
            g.DrawLines(mark, new[]
            {
                new PointF(boxRect.X + 3.6f * s, boxRect.Y + 8.4f * s), new PointF(boxRect.X + 6.8f * s, boxRect.Y + 11.6f * s),
                new PointF(boxRect.X + 12.4f * s, boxRect.Y + 4.8f * s)
            });
        }

        // The color of its bullets in the simulator.
        int dot = Px(10);
        using (var brush = new SolidBrush(GunPalette.Of(item.Index, on ? 255 : 110)))
            g.FillEllipse(brush, Px(36), card.Head.Y + Px(11) + (Px(14) - dot) / 2, dot, dot);

        // The chevron: closed points right, open points down.
        if (item.Gun != null)
        {
            using var pen = new Pen(over || open ? p.Text : p.Muted, Math.Max(1.5f, Px(2) * 0.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            int cx = card.Head.Right - Px(20), cy = midY;
            int a = Px(4);
            if (open) g.DrawLines(pen, new[] { new Point(cx - a, cy - a / 2), new Point(cx, cy + a / 2), new Point(cx + a, cy - a / 2) });
            else g.DrawLines(pen, new[] { new Point(cx - a / 2, cy - a), new Point(cx + a / 2, cy), new Point(cx - a / 2, cy + a) });
        }

        int textLeft = Px(54);
        int right = card.Head.Right - Px(36);
        // The element of its shots, a small pill at the right of the name.
        if (item.Effect.Length > 0)
        {
            int w = TextW(item.Effect, Font) + Px(34);
            var pill = new Rectangle(right - w, card.Head.Y + Px(8), w, Px(20));
            Color tone = GunPalette.Element(item.Effect);
            using (GraphicsPath path = Round(pill, pill.Height / 2))
            using (var brush = new SolidBrush(Theme.Blend(fill, tone, on ? 0.22f : 0.1f)))
            using (var pen = new Pen(Theme.Blend(fill, tone, on ? 0.6f : 0.3f)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            int d = Px(8);
            using (var brush = new SolidBrush(Color.FromArgb(on ? 255 : 150, tone)))
                g.FillEllipse(brush, pill.X + Px(9), pill.Y + (pill.Height - d) / 2, d, d);
            TextRenderer.DrawText(g, item.Effect, Font, new Rectangle(pill.X + Px(9) + d + Px(6), pill.Y, pill.Width - Px(24), pill.Height), text, OneLine);
            right -= w + Px(8);
        }

        // "#0" and the name, then the line that says how it shoots.
        string index = "#" + item.Index;
        int indexWidth = TextW(index, Font) + Px(6);
        var line1 = new Rectangle(textLeft, card.Head.Y + Px(7), Math.Max(Px(40), right - textLeft), Px(20));
        TextRenderer.DrawText(g, index, Font, new Rectangle(line1.X, line1.Y, indexWidth, line1.Height), p.Muted, OneLine);
        TextRenderer.DrawText(g, item.Name, Ui.BoldFont, new Rectangle(line1.X + indexWidth, line1.Y, Math.Max(Px(30), line1.Width - indexWidth), line1.Height), text, Ellipsis);
        if (item.Stats.Length > 0)
            TextRenderer.DrawText(g, item.Stats, Font, new Rectangle(textLeft, card.Head.Y + Px(26), Math.Max(Px(40), card.Head.Right - textLeft - Px(36)), Px(16)), p.Muted, Ellipsis);

        if (Focused && ShowFocusCues && focus == card.Item)
        {
            using var ring = new Pen(p.AccentText) { DashStyle = DashStyle.Dot };
            using GraphicsPath path = Round(Rectangle.Inflate(full, -2, -2), Px(6));
            g.DrawPath(ring, path);
        }

        if (!open) return;
        using (var line = new Pen(p.Border))
            g.DrawLine(line, textLeft, card.Head.Bottom, card.Full.Right - Px(12), card.Head.Bottom);
        foreach (RowBox row in card.Rows)
        {
            if (row.Row.Key.Length > 0) TextRenderer.DrawText(g, row.Row.Key, Font, row.Key, p.Muted, Ellipsis);
            TextRenderer.DrawText(g, row.Row.Value, Font, row.Value, p.Text, Wrapped);
            if (row.Row.Sub.Length > 0) TextRenderer.DrawText(g, row.Row.Sub, Font, row.Sub, p.Muted, Wrapped);
        }
    }

    // ------------------------------------------------------------------ mouse and keys

    private int RegionAt(Point point)
    {
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            Zone r = regions[i];
            if (r.Part != Part.Summary && r.Enabled && r.Bounds.Contains(point)) return i;
        }
        return -1;
    }

    private void ShowTip(int at)
    {
        string text = "";
        if (at >= 0) text = regions[at].Tip;
        else
        {
            // The summary has the hint of the list.
            Zone? summary = regions.FirstOrDefault(r => r.Part == Part.Summary);
            Point cursor = PointToClient(Cursor.Position);
            if (summary != null && summary.Bounds.Contains(cursor)) text = summary.Tip;
        }
        if (text == shownTip) return;
        shownTip = text;
        tip.SetToolTip(this, text);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int at = Enabled ? RegionAt(e.Location) : -1;
        if (at != hot)
        {
            hot = at;
            Cursor = at >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        ShowTip(at);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hot < 0) return;
        hot = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        int at = RegionAt(e.Location);
        if (at < 0) return;
        Zone r = regions[at];
        if (r.Item >= 0) focus = r.Item;
        switch (r.Part)
        {
            case Part.Check:
            case Part.Chip:
                Toggle(r.Item);
                break;
            case Part.Card:
                ToggleOpen(r.Item);
                break;
            case Part.All:
                SetAll(true);
                break;
            case Part.None:
                SetAll(false);
                break;
            case Part.Invert:
                Invert();
                break;
            case Part.Details:
                ToggleAllOpen();
                break;
            case Part.Wide:
                WideEditor.Toggle(this);
                Rearrange();
                break;
            case Part.Element:
                PickElement(r.Key, (ModifierKeys & Keys.Control) != 0);
                break;
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (items.Count == 0) return;
        switch (e.KeyCode)
        {
            case Keys.Down:
                focus = Math.Min(items.Count - 1, focus + 1);
                break;
            case Keys.Up:
                focus = Math.Max(0, focus - 1);
                break;
            case Keys.Right when Compact:
                focus = Math.Min(items.Count - 1, focus + 1);
                break;
            case Keys.Left when Compact:
                focus = Math.Max(0, focus - 1);
                break;
            case Keys.Space when focus >= 0:
                Toggle(focus);
                break;
            case Keys.Enter when focus >= 0 && !Compact:
                ToggleOpen(focus);
                break;
            case Keys.Right when focus >= 0 && !Compact && items[focus].Gun != null && !expanded.Contains(items[focus].Index):
                ToggleOpen(focus);
                break;
            case Keys.Left when focus >= 0 && !Compact && expanded.Contains(items[focus].Index):
                ToggleOpen(focus);
                break;
            default:
                return;
        }
        e.Handled = true;
        Invalidate();
        if (IsHandleCreated) BeginInvoke(new Action(ScrollFocusIntoView));
    }

    // The list is taller than the window, so a key that moves the focus (or opens a card) scrolls the form to keep that card in view. A card
    // taller than the window shows its top.
    private void ScrollFocusIntoView()
    {
        if (IsDisposed || focus < 0 || focus >= items.Count) return;
        Rectangle box = Rectangle.Empty;
        CardBox? card = cards.FirstOrDefault(c => c.Item == focus);
        if (card != null) box = card.Full;
        else
        {
            Zone? chip = regions.FirstOrDefault(r => r.Part == Part.Chip && r.Item == focus);
            if (chip != null) box = chip.Bounds;
        }
        if (box.IsEmpty) return;

        ScrollableControl? scroller = null;
        for (Control? c = Parent; c != null; c = c.Parent)
        {
            if (c is ScrollableControl s && s.AutoScroll) { scroller = s; break; }
        }
        if (scroller == null) return;

        Rectangle inScroller = scroller.RectangleToClient(RectangleToScreen(box));
        int view = scroller.ClientSize.Height;
        int margin = Px(6);
        int shift = 0;
        if (inScroller.Top < 0 || inScroller.Height + 2 * margin > view) shift = inScroller.Top - margin;
        else if (inScroller.Bottom + margin > view) shift = inScroller.Bottom + margin - view;
        if (shift == 0) return;
        scroller.AutoScrollPosition = new Point(-scroller.AutoScrollPosition.X, -scroller.AutoScrollPosition.Y + shift);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        if (focus < 0 && items.Count > 0) focus = 0;
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Rearrange();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Rearrange();
    }

    // The wide view lasts while the list is in view: when the section closes or the editor goes away, the simulator comes back.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible && WideEditor.IsWide(this)) WideEditor.Set(this, false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }
}
