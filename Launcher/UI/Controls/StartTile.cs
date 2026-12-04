using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A large choice on the welcome page (PLAY, CREATE). The whole plate is the button: one job, one sentence, a chevron.
internal sealed class StartTile : Control
{
    private readonly bool primary;
    private readonly Action click;
    private bool hover;
    private bool pressed;

    public StartTile(string title, string detail, bool primary, Action click)
    {
        Title = title;
        Detail = detail;
        Text = title;
        this.primary = primary;
        this.click = click;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 0, 10);
        AccessibleName = title;
        AccessibleRole = AccessibleRole.PushButton;
        Height = Dpi.Px(this, 84);
    }

    public string Title { get; }
    public string Detail { get; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(Width, Dpi.Px(this, 300));
        return new Size(width, WantedHeight(width));
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        int want = WantedHeight(Width);
        if (want > 0 && Height != want) Height = want;
    }

    private int WantedHeight(int width)
    {
        if (width < 40) width = Dpi.Px(this, 300);
        int textWidth = Math.Max(40, width - TextLeft() - Dpi.Px(this, 36));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        int titleH = TextRenderer.MeasureText(Title, TitleFont, new Size(textWidth, int.MaxValue), flags).Height;
        int detailH = TextRenderer.MeasureText(Detail, Font, new Size(textWidth, int.MaxValue), flags).Height;
        return Dpi.Px(this, 14) + titleH + Dpi.Px(this, 4) + detailH + Dpi.Px(this, 14);
    }

    private int TextLeft() => Dpi.Px(this, 18);

    private Font TitleFont => Theme.Heading(13f);

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(Dpi.BackdropOf(this));
        Dpi.Smooth(g);

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = pressed ? Theme.Blend(p.Surface, p.Back, 0.35f)
            : hover || Focused ? Theme.Blend(p.Surface, p.SurfaceAlt, 0.65f)
            : p.Surface;
        Color edge = Focused || hover ? (primary ? p.Accent : p.BorderStrong) : p.Border;
        using (GraphicsPath path = Dpi.Rounded(bounds, Dpi.Px(this, 8)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(edge))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
            g.SetClip(path);
            using var bar = new SolidBrush(primary ? p.Accent : p.Ember);
            g.FillRectangle(bar, 0, 0, Dpi.Px(this, 5), Height);
            g.ResetClip();
        }

        int left = TextLeft();
        int textWidth = Math.Max(40, Width - left - Dpi.Px(this, 36));
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        int top = Dpi.Px(this, 12);
        int titleH = TextRenderer.MeasureText(Title, TitleFont, new Size(textWidth, int.MaxValue), flags).Height;
        TextRenderer.DrawText(g, Title, TitleFont, new Rectangle(left, top, textWidth, titleH), primary ? p.AccentText : p.Text, flags);
        TextRenderer.DrawText(g, Detail, Font, new Rectangle(left, top + titleH + Dpi.Px(this, 4), textWidth, Height), p.Muted, flags);

        int s = Dpi.Px(this, 5);
        int cx = Width - Dpi.Px(this, 18);
        int cy = Height / 2;
        using var chevron = new Pen(primary ? p.AccentText : p.Muted, Math.Max(1f, Dpi.Px(this, 1.4f)));
        chevron.StartCap = LineCap.Round;
        chevron.EndCap = LineCap.Round;
        g.DrawLines(chevron, new[]
        {
            new Point(cx - s, cy - s),
            new Point(cx, cy),
            new Point(cx - s, cy + s)
        });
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
        pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool fire = pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        pressed = false;
        Invalidate();
        base.OnMouseUp(e);
        if (fire) click();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            click();
            return;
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
}
