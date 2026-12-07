using System.Drawing.Drawing2D;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The equipment of the test loadout as a column of cards, one per place (main gun, alternate main gun, secondary attack, engine,
// armor). Each card says what that place wears right now, so the whole loadout is visible at once while the list of the selected
// place is searched on the right. A bar on the left of a card means "not the default"; the selected card has a yellow frame.
// Up and Down move between the cards.
internal sealed class LoadoutSlotList : Control
{
    internal sealed class Card
    {
        public Card(string key, string title)
        {
            Key = key;
            Title = title;
        }

        public string Key { get; }
        public string Title { get; set; }
        public string ItemText { get; set; } = "";
        public string DetailText { get; set; } = "";
        // Not the default: the card gets the bar.
        public bool Changed { get; set; }
    }

    private readonly List<Card> cards = new List<Card>();
    private int selected;
    private int hot = -1;

    public event Action<string>? SelectedKeyChanged;

    // The user clicked a card, or pressed Enter or Right on it: the window moves the focus to the list of that place.
    public event Action<string>? Activated;

    public LoadoutSlotList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
    }

    public IReadOnlyList<Card> Cards => cards;

    public string SelectedKey => selected >= 0 && selected < cards.Count ? cards[selected].Key : "";

    public void Add(Card card)
    {
        cards.Add(card);
        Invalidate();
    }

    public Card? Find(string key) => cards.FirstOrDefault(c => c.Key == key);

    public void Select(string key)
    {
        int index = cards.FindIndex(c => c.Key == key);
        if (index < 0 || index == selected) return;
        selected = index;
        Invalidate();
        SelectedKeyChanged?.Invoke(key);
    }

    // ------------------------------------------------------------------ layout

    private int CardHeight => Dpi.Px(this, 66);
    private int Gap => Dpi.Px(this, 8);

    private Rectangle CardBounds(int index) =>
        new Rectangle(0, index * (CardHeight + Gap), Math.Max(1, Width - 1), CardHeight);

    public override Size GetPreferredSize(Size proposedSize) =>
        new Size(Math.Max(proposedSize.Width, Dpi.Px(this, 220)), Math.Max(1, cards.Count) * (CardHeight + Gap));

    private int CardAt(Point point)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (CardBounds(i).Contains(point)) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ input

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = CardAt(e.Location);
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
        hot = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int index = CardAt(e.Location);
        if (e.Button == MouseButtons.Left && index >= 0)
        {
            Focus();
            Select(cards[index].Key);
            Activated?.Invoke(cards[index].Key);
        }
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & ~Keys.Shift) is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (cards.Count > 0)
        {
            int target = e.KeyCode switch
            {
                Keys.Up => Math.Max(0, selected - 1),
                Keys.Down => Math.Min(cards.Count - 1, selected + 1),
                Keys.Home => 0,
                Keys.End => cards.Count - 1,
                _ => -1
            };
            if (target >= 0)
            {
                Select(cards[target].Key);
                e.Handled = true;
            }
            else if (e.KeyCode is Keys.Right or Keys.Enter && selected >= 0 && selected < cards.Count)
            {
                Activated?.Invoke(cards[selected].Key);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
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
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Dpi.Smooth(g);

        Font nameFont = Ui.BoldFont;
        int pad = Dpi.Px(this, 12);
        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            Rectangle rect = CardBounds(i);
            bool isSelected = i == selected;
            Color fill = isSelected ? Theme.Blend(p.Input, p.Accent, Theme.Dark ? 0.12f : 0.20f) : i == hot ? Theme.Blend(p.Input, p.SurfaceAlt, 0.6f) : p.Input;
            Color border = isSelected ? p.Accent : i == hot ? p.BorderStrong : p.Border;
            using (GraphicsPath path = Dpi.Rounded(rect, Dpi.Px(this, 8)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border, isSelected ? Math.Max(2f, Dpi.Px(this, 2f)) : 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            if (card.Changed)
            {
                using GraphicsPath bar = Dpi.Rounded(new Rectangle(rect.X + Dpi.Px(this, 5), rect.Y + Dpi.Px(this, 9), Dpi.Px(this, 4), rect.Height - Dpi.Px(this, 18)), Dpi.Px(this, 2));
                using var brush = new SolidBrush(p.Accent);
                g.FillPath(brush, bar);
            }

            int x = rect.X + pad + Dpi.Px(this, 4);
            int width = rect.Width - (x - rect.X) - pad;
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                          TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int line = Dpi.Px(this, 20);
            int top = rect.Y + Dpi.Px(this, 7);
            TextRenderer.DrawText(g, card.Title, Font, new Rectangle(x, top, width, line), p.Muted, flags);
            TextRenderer.DrawText(g, card.ItemText, nameFont, new Rectangle(x, top + line, width, line), p.Text, flags);
            TextRenderer.DrawText(g, card.DetailText, Font, new Rectangle(x, top + line * 2 - Dpi.Px(this, 2), width, line), p.Muted, flags);

            if (Focused && ShowFocusCues && isSelected)
            {
                using var ring = new Pen(p.AccentText) { DashStyle = DashStyle.Dot };
                using GraphicsPath path = Dpi.Rounded(Rectangle.Inflate(rect, -3, -3), Dpi.Px(this, 6));
                g.DrawPath(ring, path);
            }
        }
    }
}
