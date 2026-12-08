using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A few choices side by side, one of them picked ("States | Whole AI", "List | Graph"). Left and Right move the pick.
internal sealed class SegmentedSwitch : Control, IThemeDrawn
{
    private string[] segments = Array.Empty<string>();
    private int selected;
    private int hover = -1;

    public SegmentedSwitch(params string[] segments)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Margin = new Padding(3);
        Cursor = Cursors.Hand;
        Segments = segments;
    }

    public string[] Segments
    {
        get => segments;
        set
        {
            segments = value ?? Array.Empty<string>();
            selected = Math.Clamp(selected, 0, Math.Max(0, segments.Length - 1));
            Size = GetPreferredSize(Size.Empty);
            Invalidate();
        }
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            value = Math.Clamp(value, 0, Math.Max(0, segments.Length - 1));
            if (value == selected) return;
            selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke();
        }
    }

    public event Action? SelectedIndexChanged;

    // Tooltip of each segment (its key, what it shows).
    public string[] Tips { get; set; } = Array.Empty<string>();

    private static readonly ToolTip SharedTip = new ToolTip { AutoPopDelay = 12000, InitialDelay = 400 };

    private int SegmentWidth(int i) =>
        TextRenderer.MeasureText(segments[i], Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + Dpi.Px(this, 26);

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = 0;
        for (int i = 0; i < segments.Length; i++) width += SegmentWidth(i);
        return new Size(Math.Max(Dpi.Px(this, 40), width + 2), Dpi.Px(this, 28));
    }

    private Rectangle SegmentBounds(int index)
    {
        int x = 1;
        for (int i = 0; i < index; i++) x += SegmentWidth(i);
        return new Rectangle(x, 1, SegmentWidth(index), Height - 2);
    }

    private int SegmentAt(Point point)
    {
        for (int i = 0; i < segments.Length; i++)
            if (SegmentBounds(i).Contains(point)) return i;
        return -1;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int at = SegmentAt(e.Location);
        if (at == hover) return;
        hover = at;
        SharedTip.SetToolTip(this, at >= 0 && at < Tips.Length ? Tips[at] : null);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        int at = SegmentAt(e.Location);
        if (at >= 0) SelectedIndex = at;
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left) SelectedIndex = selected - 1;
        else if (e.KeyCode == Keys.Right) SelectedIndex = selected + 1;
        else return;
        e.Handled = true;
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

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Dpi.Smooth(g);
        int radius = Dpi.Px(this, 6);
        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Dpi.Rounded(outer, radius))
        using (var brush = new SolidBrush(p.Input))
        using (var pen = new Pen(p.Border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        for (int i = 0; i < segments.Length; i++)
        {
            Rectangle bounds = SegmentBounds(i);
            bool on = i == selected;
            if (on)
            {
                var plate = Rectangle.Inflate(bounds, -Dpi.Px(this, 2), -Dpi.Px(this, 2));
                using GraphicsPath path = Dpi.Rounded(plate, Math.Max(2, radius - 2));
                using var brush = new SolidBrush(Enabled ? Theme.Blend(p.Input, p.Accent, 0.26f) : p.Button);
                using var pen = new Pen(Enabled ? Theme.Blend(p.Input, p.Accent, 0.62f) : p.Border);
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            Color fore = !Enabled ? Theme.Blend(backdrop, p.Muted, 0.5f) : on || i == hover ? p.Text : p.Muted;
            TextRenderer.DrawText(g, segments[i], Font, bounds, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        if (Focused && ShowFocusCues && segments.Length > 0)
        {
            Rectangle ring = Rectangle.Inflate(SegmentBounds(selected), -Dpi.Px(this, 4), -Dpi.Px(this, 4));
            using GraphicsPath path = Dpi.Rounded(ring, Math.Max(2, radius - 3));
            using var pen = new Pen(p.AccentText, 1.2f);
            g.DrawPath(pen, path);
        }
    }
}
