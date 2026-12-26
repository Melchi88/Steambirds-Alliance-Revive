using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A small rounded tag in the color of a state, with its mark before the text ("✓ UDP 1111"). Without a mark it is plain gray.
internal sealed class MarkChip : Control, IThemeDrawn
{
    private readonly string shown;
    private readonly TextRole role;

    public MarkChip(string mark, string text, TextRole role)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        shown = mark.Length == 0 ? text : mark + "  " + text;
        this.role = role;
        TabStop = false;
        AccessibleName = shown;
        Margin = new Padding(0, LogicalToDeviceUnits(3), LogicalToDeviceUnits(5), LogicalToDeviceUnits(1));
        Size measured = TextMeasure.Measure(shown, Font, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        Size = new Size(measured.Width + LogicalToDeviceUnits(16), Math.Max(LogicalToDeviceUnits(21), measured.Height + LogicalToDeviceUnits(6)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        Color tone = Theme.ColorOf(role);
        g.Clear(backdrop);
        Dpi.Smooth(g);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Dpi.Rounded(bounds, Height / 2))
        using (var fill = new SolidBrush(Theme.Blend(backdrop, tone, 0.09f)))
        using (var pen = new Pen(Theme.Blend(backdrop, tone, 0.32f)))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, shown, Font, ClientRectangle, tone,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}
