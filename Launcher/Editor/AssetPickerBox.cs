using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The field that picks one asset of the game (a visual effect, a ground asset): it shows the picture of the one it holds next to its
// name and opens the asset picker (pictures of every one, AssetPickerForm) when it is clicked. Drawn like the launcher's combo boxes,
// so it fits in a form between them. Value "" is the empty choice, which each field names for itself (EmptyText).
internal sealed class AssetPickerBox : Control
{
    private string value = "";
    private bool hover;
    private bool open;

    public AssetPickerBox(AssetCatalog catalog)
    {
        Catalog = catalog;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Size = new Size(200, 30);
    }

    public AssetCatalog Catalog { get; }

    // Raised when the user picks another one (not when the code sets Value).
    public event Action? ValueChanged;

    // What the empty choice is called ("(none)", "(no bubble)"...). Already translated.
    public string EmptyText { get; set; } = "(none)";

    // The empty choice is offered in the picker.
    public bool AllowEmpty { get; set; } = true;

    public string Value
    {
        get => value;
        set
        {
            string next = (value ?? "").Trim();
            if (this.value == next) return;
            this.value = next;
            // Raises TextChanged: a note that follows the field (the formation editor's) refreshes on any change, the user's or the code's.
            Text = next;
            Invalidate();
        }
    }

    protected override Size DefaultSize => new Size(200, 30);

    public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(160, proposedSize.Width), LogicalToDeviceUnits(30));

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Dpi.Smooth(g);
        Color backdrop = Dpi.BackdropOf(this);
        Color fill = Enabled ? p.Input : Theme.Blend(backdrop, p.Input, 0.25f);
        Color border = !Enabled ? Theme.Blend(backdrop, p.Border, 0.3f) : open || Focused ? p.Accent : hover ? p.BorderStrong : p.Border;
        Color fore = Enabled ? p.Text : Theme.Blend(backdrop, p.Muted, 0.4f);

        g.Clear(backdrop);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Dpi.Rounded(bounds, Dpi.Px(this, 4)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        // The picture of the effect on its dark square.
        int pad = Dpi.Px(this, 3);
        int chip = Height - pad * 2 - 2;
        var chipBox = new Rectangle(pad + 1, pad + 1, chip, chip);
        using (GraphicsPath path = Dpi.Rounded(chipBox, Dpi.Px(this, 3)))
        using (var brush = new SolidBrush(Enabled ? AssetGrid.Well : Theme.Blend(backdrop, AssetGrid.Well, 0.5f)))
            g.FillPath(brush, path);
        if (value.Length > 0)
        {
            AssetPicture? picture = Catalog.Picture(value);
            int inner = chip - Dpi.Px(this, 4);
            Image image = picture != null ? picture.Thumb(inner) : AssetPicture.Placeholder(inner);
            if (Enabled) g.DrawImage(image, chipBox.X + (chip - inner) / 2, chipBox.Y + (chip - inner) / 2, inner, inner);
            else DrawFaded(g, image, new Rectangle(chipBox.X + (chip - inner) / 2, chipBox.Y + (chip - inner) / 2, inner, inner));
        }

        int arrowWidth = Dpi.Px(this, 24);
        int textLeft = chipBox.Right + Dpi.Px(this, 8);
        var textBounds = new Rectangle(textLeft, 0, Math.Max(0, Width - arrowWidth - textLeft), Height);
        bool empty = value.Length == 0;
        TextRenderer.DrawText(g, empty ? EmptyText : value, Font, textBounds, empty ? Theme.Blend(fore, backdrop, 0.35f) : fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Chevron, as on the combo boxes.
        float cx = Width - arrowWidth / 2f - 1;
        float cy = Height / 2f;
        float half = Dpi.Px(this, 4f);
        using var chevron = new Pen(Enabled ? (hover || open ? p.Text : p.Muted) : fore, Math.Max(1.5f, Dpi.Px(this, 1.6f)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(chevron, new[] { new PointF(cx - half, cy - half / 2), new PointF(cx, cy + half / 2), new PointF(cx + half, cy - half / 2) });
    }

    private static void DrawFaded(Graphics g, Image image, Rectangle target)
    {
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.4f });
        g.DrawImage(image, target, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
    }

    // ------------------------------------------------------------------ picking

    public void ShowPicker()
    {
        if (!Enabled || open) return;
        open = true;
        Invalidate();
        try
        {
            using var picker = new AssetPickerForm(Catalog, value, AllowEmpty, EmptyText);
            picker.PlaceUnder(this);
            if (picker.ShowDialog(FindForm()) == DialogResult.OK && picker.Chosen != null && !picker.Chosen.Equals(value, StringComparison.Ordinal))
            {
                Value = picker.Chosen;
                ValueChanged?.Invoke();
            }
        }
        finally
        {
            open = false;
            if (!IsDisposed) Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) ShowPicker();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Down or Keys.Up || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4 or Keys.Down || (e.Alt && e.KeyCode == Keys.Down))
        {
            e.Handled = true;
            ShowPicker();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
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

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }
}
