using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The line under the welcome heading: whether this launcher is current, and the buttons that check or install.
// Drawn flat (no labels) so the status color tints the whole plate and the text wraps beside the buttons.
internal sealed class UpdateBanner : Panel
{
    private string title = "";
    private string detail = "";
    private TextRole role = TextRole.Muted;
    private Rectangle textBounds;

    private readonly ThemedButton updateButton;
    private readonly ThemedButton checkButton;
    private readonly ThemedButton pageButton;

    public event EventHandler? UpdateClicked;
    public event EventHandler? CheckClicked;
    public event EventHandler? PageClicked;

    public UpdateBanner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        Margin = new Padding(0, 2, 0, 14);

        updateButton = Ui.Primary(L.T("Update"), (_, _) => UpdateClicked?.Invoke(this, EventArgs.Empty));
        checkButton = Ui.Button(L.T("Check now"), (_, _) => CheckClicked?.Invoke(this, EventArgs.Empty));
        pageButton = Ui.Quiet(L.T("Open the release page"), (_, _) => PageClicked?.Invoke(this, EventArgs.Empty));
        updateButton.Visible = false;
        Controls.Add(updateButton);
        Controls.Add(checkButton);
        Controls.Add(pageButton);
        // Height triggers layout, and layout reads the buttons, so they exist first.
        Height = Dpi.Px(this, 72);
    }

    public void Apply(string nextTitle, string nextDetail, TextRole nextRole, bool showUpdate, bool showCheck, bool checkEnabled)
    {
        bool same = title == nextTitle && detail == nextDetail && role == nextRole
            && updateButton.Visible == showUpdate && checkButton.Visible == showCheck && checkButton.Enabled == checkEnabled;
        title = nextTitle;
        detail = nextDetail;
        role = nextRole;
        updateButton.Visible = showUpdate;
        checkButton.Visible = showCheck;
        checkButton.Enabled = checkEnabled;
        AccessibleName = nextTitle;
        if (same) return;
        int h = Measure(Math.Max(Width, Dpi.Px(this, 480))).Height;
        if (Height != h) Height = h;
        PerformLayout();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int h = Measure(Math.Max(Width, 1)).Height;
        if (Height != h) Height = h;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        LayoutMetrics metrics = Measure(Math.Max(Width, 1));
        textBounds = metrics.Text;
        int x = metrics.ButtonsLeft;
        int y = metrics.ButtonsTop;
        foreach (ThemedButton button in VisibleButtons())
        {
            Size size = button.GetPreferredSize(Size.Empty);
            button.SetBounds(x, y + Math.Max(0, (metrics.ButtonsHeight - size.Height) / 2), size.Width, size.Height);
            x += size.Width + Dpi.Px(this, 6);
        }
        base.OnLayout(e);
    }

    private readonly struct LayoutMetrics
    {
        public LayoutMetrics(Rectangle text, int buttonsLeft, int buttonsTop, int buttonsHeight, int height)
        {
            Text = text;
            ButtonsLeft = buttonsLeft;
            ButtonsTop = buttonsTop;
            ButtonsHeight = buttonsHeight;
            Height = height;
        }

        public Rectangle Text { get; }
        public int ButtonsLeft { get; }
        public int ButtonsTop { get; }
        public int ButtonsHeight { get; }
        public int Height { get; }
    }

    private LayoutMetrics Measure(int width)
    {
        int padL = Dpi.Px(this, 18);
        int padR = Dpi.Px(this, 12);
        int padV = Dpi.Px(this, 12);
        int gap = Dpi.Px(this, 14);
        int buttonsWidth = 0;
        int buttonsHeight = 0;
        int count = 0;
        foreach (ThemedButton button in VisibleButtons())
        {
            Size size = button.GetPreferredSize(Size.Empty);
            buttonsWidth += size.Width;
            buttonsHeight = Math.Max(buttonsHeight, size.Height);
            count++;
        }
        if (count > 1) buttonsWidth += Dpi.Px(this, 6) * (count - 1);

        int textWidth = width - padL - padR - (buttonsWidth > 0 ? buttonsWidth + gap : 0);
        bool stack = textWidth < Dpi.Px(this, 280);
        if (stack) textWidth = Math.Max(Dpi.Px(this, 160), width - padL - padR);

        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
        Size titleSize = TextRenderer.MeasureText(title.Length == 0 ? " " : title, TitleFont, new Size(textWidth, int.MaxValue), flags);
        Size detailSize = detail.Length == 0
            ? Size.Empty
            : TextRenderer.MeasureText(detail, Font, new Size(textWidth, int.MaxValue), flags);
        int textHeight = titleSize.Height + (detailSize.Height > 0 ? Dpi.Px(this, 4) + detailSize.Height : 0);
        int block = stack ? textHeight + (buttonsHeight > 0 ? Dpi.Px(this, 8) + buttonsHeight : 0) : Math.Max(textHeight, buttonsHeight);
        int height = padV * 2 + block;

        int buttonsTop = stack ? padV + textHeight + Dpi.Px(this, 8) : padV + Math.Max(0, (block - buttonsHeight) / 2);
        int buttonsLeft = stack ? padL : width - padR - buttonsWidth;
        return new LayoutMetrics(new Rectangle(padL, padV, textWidth, textHeight), buttonsLeft, buttonsTop, buttonsHeight, height);
    }

    private IEnumerable<ThemedButton> VisibleButtons()
    {
        if (updateButton == null || checkButton == null || pageButton == null) yield break;
        if (updateButton.Visible) yield return updateButton;
        if (checkButton.Visible) yield return checkButton;
        if (pageButton.Visible) yield return pageButton;
    }

    private Font TitleFont => Theme.Heading(11f);

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(Dpi.BackdropOf(this));
        Dpi.Smooth(g);

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Color tint = role is TextRole.Muted or TextRole.Normal ? p.Surface : Theme.Blend(p.Surface, Theme.ColorOf(role), 0.14f);
        using (GraphicsPath path = Dpi.Rounded(bounds, Dpi.Px(this, 8)))
        using (var fill = new SolidBrush(tint))
        using (var border = new Pen(p.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
            g.SetClip(path);
            using var bar = new SolidBrush(Theme.ColorOf(role));
            g.FillRectangle(bar, 0, 0, Dpi.Px(this, 5), Height);
            g.ResetClip();
        }

        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
        int titleHeight = TextRenderer.MeasureText(title.Length == 0 ? " " : title, TitleFont, new Size(textBounds.Width, int.MaxValue), flags).Height;
        TextRenderer.DrawText(g, title, TitleFont, new Rectangle(textBounds.X, textBounds.Y, textBounds.Width, titleHeight), p.Text, flags);
        if (detail.Length == 0) return;
        var rest = new Rectangle(textBounds.X, textBounds.Y + titleHeight + Dpi.Px(this, 4), textBounds.Width, Math.Max(0, textBounds.Bottom - textBounds.Y - titleHeight));
        TextRenderer.DrawText(g, detail, Font, rest, p.Muted, flags);
    }
}
