using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// One address to give to players: the network it is for, the address and a button that copies it. The main one has an accent
// border. Without a button it is a placeholder (dashed): the text says why there is no address yet.
internal sealed class AddressTile : Panel, IThemeDrawn
{
    private readonly string kind;
    private readonly string text;
    private readonly bool main;
    private readonly Control? button;

    public AddressTile(string kind, string text, bool main, Control? button)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        // "local network" reads as a title here.
        kind = kind.Length == 0 ? kind : char.ToUpper(kind[0]) + kind.Substring(1);
        this.kind = kind;
        this.text = text;
        this.main = main;
        this.button = button;
        AccessibleName = kind + ": " + text;
        Margin = new Padding(0, LogicalToDeviceUnits(3), LogicalToDeviceUnits(6), LogicalToDeviceUnits(5));

        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var unlimited = new Size(int.MaxValue, int.MaxValue);
        int textWidth = Math.Max(TextMeasure.Measure(kind, Font, unlimited, flags).Width, TextMeasure.Measure(text, TextFont, unlimited, flags).Width);
        int width = LogicalToDeviceUnits(11) + textWidth + LogicalToDeviceUnits(11);
        if (button != null)
        {
            Controls.Add(button);
            button.Location = new Point(width, (LogicalToDeviceUnits(50) - button.Height) / 2);
            width += button.Width + LogicalToDeviceUnits(8);
        }
        Size = new Size(width, LogicalToDeviceUnits(50));
    }

    private Font TextFont => button == null ? Font : Theme.Heading(11f);

    protected override void OnPaint(PaintEventArgs e)
    {
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Dpi.Smooth(g);
        using (GraphicsPath path = Dpi.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Dpi.Px(this, 7)))
        using (var pen = new Pen(main ? p.Accent : p.Border, main ? Dpi.Px(this, 1.6f) : 1f))
        {
            if (button == null) pen.DashStyle = DashStyle.Dash;
            g.DrawPath(pen, path);
        }
        int left = Dpi.Px(this, 11);
        TextRenderer.DrawText(g, kind, Font, new Point(left, Dpi.Px(this, 7)), main ? p.AccentText : p.Muted, flags);
        TextRenderer.DrawText(g, text, TextFont, new Point(left, Dpi.Px(this, 25)), button == null ? p.Muted : p.Text, flags);
    }
}
