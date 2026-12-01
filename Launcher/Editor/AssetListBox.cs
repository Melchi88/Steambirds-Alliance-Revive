using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The field of a list of assets (the floor pieces of a map): a row of the pictures of the ones chosen and a count; clicking it opens the
// asset picker in its multiple mode, where a click ticks and unticks, and the order they were ticked in is kept.
internal sealed class AssetListBox : Control
{
    private List<string> values = new List<string>();
    private bool hover;
    private bool open;

    public AssetListBox(AssetCatalog catalog)
    {
        Catalog = catalog;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Size = new Size(200, 44);
    }

    public AssetCatalog Catalog { get; }

    // Raised when the user changes the list (not when the code sets Values).
    public event Action? ValuesChanged;

    public IReadOnlyList<string> Values
    {
        get => values;
        set
        {
            values = new List<string>(value);
            Invalidate();
        }
    }

    protected override Size DefaultSize => new Size(200, 44);

    public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(160, proposedSize.Width), LogicalToDeviceUnits(44));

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

        string count = values.Count == 0 ? L.T("(none chosen)") : L.F("{0} chosen", values.Count);
        int textWidth = TextRenderer.MeasureText(count, Font).Width + Dpi.Px(this, 40);
        int pad = Dpi.Px(this, 4);
        int chip = Height - pad * 2 - 2;
        int x = pad + 1;
        int room = Width - textWidth - pad;
        int shown = 0;
        foreach (string name in values)
        {
            if (x + chip > room) break;
            var box = new Rectangle(x, pad + 1, chip, chip);
            using (GraphicsPath path = Dpi.Rounded(box, Dpi.Px(this, 3)))
            using (var brush = new SolidBrush(Enabled ? AssetGrid.Well : Theme.Blend(backdrop, AssetGrid.Well, 0.5f)))
                g.FillPath(brush, path);
            AssetPicture? picture = Catalog.Picture(name);
            int inner = chip - Dpi.Px(this, 4);
            Image image = picture != null ? picture.Thumb(inner) : AssetPicture.Placeholder(inner);
            g.DrawImage(image, box.X + (chip - inner) / 2, box.Y + (chip - inner) / 2, inner, inner);
            x += chip + Dpi.Px(this, 3);
            shown++;
        }
        string text = count;
        var textBounds = new Rectangle(Width - textWidth - pad, 0, textWidth, Height);
        TextRenderer.DrawText(g, text, Font, textBounds, values.Count == 0 ? Theme.Blend(fore, backdrop, 0.35f) : fore,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    public void ShowPicker()
    {
        if (!Enabled || open) return;
        open = true;
        Invalidate();
        try
        {
            using var picker = new AssetPickerForm(Catalog, values);
            picker.PlaceUnder(this);
            if (picker.ShowDialog(FindForm()) == DialogResult.OK)
            {
                List<string> next = picker.ChosenList;
                if (!next.SequenceEqual(values, StringComparer.Ordinal))
                {
                    values = next;
                    Invalidate();
                    ValuesChanged?.Invoke();
                }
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
        if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4 or Keys.Down)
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
}
