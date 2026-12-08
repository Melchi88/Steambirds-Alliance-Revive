namespace SteambirdsLauncher.UI;

// A line under the top of a screen for something that needs saying now (a pick that turned a formation off, edits going to a
// new AI): a colored edge, the text, an optional link and a close button. It wraps to as many lines as the text needs.
internal sealed class NoticeStrip : Control, IThemeDrawn
{
    private string text = "";
    private string link = "";
    private TextRole role = TextRole.Warn;
    private Rectangle linkBounds;
    private Rectangle closeBounds;
    private bool overLink;
    private bool overClose;

    public NoticeStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Dock = DockStyle.Top;
        Visible = false;
    }

    private string dismissed = "";

    // Shows the strip with this text (empty hides it). A text the user closed stays closed until another one comes.
    public void Set(string message, TextRole tone, string linkText = "")
    {
        text = message ?? "";
        role = tone;
        link = linkText ?? "";
        if (text != dismissed) dismissed = "";
        Visible = text.Length > 0 && dismissed.Length == 0;
        UpdateHeight();
        Invalidate();
    }

    public void Clear() => Set("", TextRole.Normal);

    public override string Text => text;

    public event Action? LinkClicked;
    public event Action? Closed;

    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    private int TextWidth => Math.Max(40, Width - Dpi.Px(this, 18 + 36) - LinkWidth);

    private int LinkWidth => link.Length == 0 ? 0 : TextRenderer.MeasureText(link, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + Dpi.Px(this, 16);

    private void UpdateHeight()
    {
        if (Width <= 0) return;
        int textHeight = TextRenderer.MeasureText(text, Font, new Size(TextWidth, int.MaxValue), Wrap).Height;
        int height = Math.Max(Dpi.Px(this, 30), textHeight + Dpi.Px(this, 12));
        if (Height != height) Height = height;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateHeight();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool link = linkBounds.Contains(e.Location);
        bool close = closeBounds.Contains(e.Location);
        Cursor = link || close ? Cursors.Hand : Cursors.Default;
        if (link == overLink && close == overClose) return;
        overLink = link;
        overClose = close;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        overLink = overClose = false;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (closeBounds.Contains(e.Location))
        {
            dismissed = text;
            Visible = false;
            Closed?.Invoke();
        }
        else if (linkBounds.Contains(e.Location)) LinkClicked?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        Color tone = role is TextRole.Normal or TextRole.Muted ? p.AccentText : Theme.ColorOf(role);
        g.Clear(Theme.Blend(backdrop, tone, 0.12f));
        using (var edge = new SolidBrush(tone)) g.FillRectangle(edge, 0, 0, Dpi.Px(this, 4), Height);
        using (var line = new Pen(Theme.Blend(backdrop, tone, 0.35f))) g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        int x = Dpi.Px(this, 14);
        int top = Dpi.Px(this, 6);
        TextRenderer.DrawText(g, text, Font, new Rectangle(x, top, TextWidth, Height - top), p.Text, Wrap);
        int right = Width - Dpi.Px(this, 32);
        if (link.Length > 0)
        {
            int w = LinkWidth;
            linkBounds = new Rectangle(right - w, 0, w, Height);
            using var underline = new Font(Font, overLink ? FontStyle.Underline : FontStyle.Regular);
            TextRenderer.DrawText(g, link, underline, linkBounds, p.AccentText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        else linkBounds = Rectangle.Empty;
        closeBounds = new Rectangle(Width - Dpi.Px(this, 30), 0, Dpi.Px(this, 26), Height);
        Icons.Draw(g, "", closeBounds, overClose ? p.Text : p.Muted, 8f);
    }
}
