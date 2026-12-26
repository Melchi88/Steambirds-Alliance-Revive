using System.Drawing.Drawing2D;
using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// One product of the game's stores as a card: its tile (StoreProductArt), its name, its prices in gold and iron and, when the host's rules
// say something about it, a small tag ("Not sold", "On the list"). Used by the product picker. Click toggles the pick, double-click takes it,
// the arrow keys move between cards, Space toggles and Enter takes.
internal sealed class StoreProductCard : Control, IThemeDrawn
{
    // The two currencies of the game, as the dots before the prices.
    internal static readonly Color GoldColor = Color.FromArgb(226, 178, 44);
    internal static readonly Color IronColor = Color.FromArgb(132, 150, 176);

    private bool hover;
    private bool selected;
    private bool interactive = true;

    public StoreProductCard(GameConfig.StoreProduct product)
    {
        Product = product;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 8, 8);
        Size = new Size(Dpi.Px(this, 264), Dpi.Px(this, 76));
        BackColor = Theme.P.Back;
    }

    public GameConfig.StoreProduct Product { get; }

    // What the card says beside the name: "" for nothing; the text is already in the launcher language.
    public string Note { get; set; } = "";

    // The note is a warning (red) instead of plain (muted).
    public bool NoteIsWarning { get; set; }

    // A product that is not for sale or is not what the host wants shown: drawn paler.
    public bool Dim { get; set; }

    // The discount of the store, taken off the prices drawn (0 = none).
    public int Discount { get; set; }

    // False for a card that only shows a product (the preview of the Sales tab): no hover, no pick, no focus.
    public bool Interactive
    {
        get => interactive;
        set
        {
            interactive = value;
            TabStop = value;
            Cursor = value ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Invalidate();
        }
    }

    // The card asks its owner to move the focus (dx, dy in cards), to toggle itself or to be taken.
    public event Action<StoreProductCard, int, int>? MoveRequested;
    public event Action<StoreProductCard>? Toggle;
    public event Action<StoreProductCard>? Take;

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = interactive;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (interactive && e.Button == MouseButtons.Left) Focus();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (interactive) Toggle?.Invoke(this);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        if (interactive) Take?.Invoke(this);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: MoveRequested?.Invoke(this, -1, 0); break;
            case Keys.Right: MoveRequested?.Invoke(this, 1, 0); break;
            case Keys.Up: MoveRequested?.Invoke(this, 0, -1); break;
            case Keys.Down: MoveRequested?.Invoke(this, 0, 1); break;
            case Keys.Home: MoveRequested?.Invoke(this, -100000, 0); break;
            case Keys.End: MoveRequested?.Invoke(this, 100000, 0); break;
            case Keys.Space: Toggle?.Invoke(this); break;
            case Keys.Enter: Take?.Invoke(this); break;
            default: return;
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Palette p = Theme.P;
        Dpi.Smooth(g);
        g.Clear(Dpi.BackdropOf(this));

        Rectangle bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        int radius = Dpi.Px(this, 8);
        Color back = selected ? Theme.Blend(p.Surface, p.Accent, 0.14f) : hover ? p.SurfaceAlt : p.Surface;
        using (GraphicsPath path = Dpi.Rounded(bounds, radius))
        {
            using var fill = new SolidBrush(back);
            g.FillPath(fill, path);
            using var border = new Pen(selected ? p.Accent : Focused && interactive ? p.AccentText : p.Border, selected || (Focused && interactive) ? 2f : 1f);
            g.DrawPath(border, path);
        }

        int pad = Dpi.Px(this, 10);
        int tile = Height - pad * 2 - 2;
        var tileRect = new Rectangle(bounds.Left + pad, bounds.Top + pad, tile, tile);
        StoreProductArt.Draw(g, tileRect, Product, Dim);

        int textX = tileRect.Right + Dpi.Px(this, 10);
        int textWidth = bounds.Right - textX - pad;
        Color text = Dim ? p.Muted : p.Text;

        // The note ("Not sold", "On the list", "-30%") is a small pill in the top right corner; the name makes room for it.
        int noteWidth = 0;
        if (Note.Length > 0) noteWidth = TextMeasure.Measure(Note, Font).Width + Dpi.Px(this, 12);
        var nameRect = new Rectangle(textX, bounds.Top + pad - 2, textWidth - (noteWidth > 0 ? noteWidth + Dpi.Px(this, 6) : 0), Dpi.Px(this, 36));
        TextRenderer.DrawText(g, Product.Name, Ui.BoldFont, nameRect, text,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top);

        // Prices: one dot and one number per currency; a price that grows with what the account owns says "from".
        int y = bounds.Bottom - pad - Dpi.Px(this, 16);
        int x = textX;
        foreach ((string currency, Color color) in new[] { ("gold", GoldColor), ("iron", IronColor) })
        {
            GameConfig.StorePrice? price = Product.Price(currency);
            if (price == null) continue;
            int amount = price.Escalating ? price.FirstUnit(Discount) : price.Amount - price.Amount * Discount / 100;
            string label = (price.Escalating ? L.T("from") + " " : "") + amount.ToString("N0", CultureInfo.CurrentCulture);
            int dot = Dpi.Px(this, 9);
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x, y + Dpi.Px(this, 4), dot, dot);
            var numberRect = new Rectangle(x + dot + Dpi.Px(this, 4), y, Dpi.Px(this, 80), Dpi.Px(this, 18));
            Size size = TextMeasure.Measure(label, Font);
            TextRenderer.DrawText(g, label, Font, numberRect, Dim ? p.Muted : p.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            x = numberRect.Left + size.Width + Dpi.Px(this, 12);
        }

        if (Note.Length > 0)
        {
            var tagRect = new Rectangle(bounds.Right - pad - noteWidth, bounds.Top + pad - 2, noteWidth, Dpi.Px(this, 18));
            Color tagColor = NoteIsWarning ? p.Bad : p.Muted;
            using (GraphicsPath pill = Dpi.Rounded(tagRect, Dpi.Px(this, 8)))
            {
                using var fill = new SolidBrush(Theme.Blend(back, tagColor, 0.16f));
                g.FillPath(fill, pill);
            }
            TextRenderer.DrawText(g, Note, Font, tagRect, tagColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        if (selected)
        {
            // The check mark on the corner of the picture.
            int s = Dpi.Px(this, 18);
            var mark = new Rectangle(tileRect.Left - Dpi.Px(this, 5), tileRect.Top - Dpi.Px(this, 5), s, s);
            using var fill = new SolidBrush(p.Accent);
            g.FillEllipse(fill, mark);
            using var pen = new Pen(p.AccentInk, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[]
            {
                new PointF(mark.Left + s * 0.26f, mark.Top + s * 0.54f), new PointF(mark.Left + s * 0.44f, mark.Top + s * 0.72f), new PointF(mark.Left + s * 0.76f, mark.Top + s * 0.30f)
            });
        }
    }
}
