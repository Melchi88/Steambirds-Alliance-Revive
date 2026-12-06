using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Controller;

// A strip at the bottom of the main window that says what the buttons of the controller do. It shows once a controller was used (or
// when RecompLauncher started the launcher in Big Picture mode) and hides again when the controller setting is switched off.
internal sealed class ControllerHintBar : Control
{
    private (string Key, string Text)[] hints = Array.Empty<(string, string)>();

    public ControllerHintBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Dock = DockStyle.Bottom;
        Visible = false;
        Rebuild();
    }

    // Texts in the current language and the names of the buttons the pad has (Xbox or PlayStation).
    public void Rebuild()
    {
        bool ps = ControllerHost.PlayStationLabels;
        hints = new[]
        {
            (L.T("D-pad"), L.T("Move")),
            (ps ? "Cross" : "A", L.T("Select")),
            (ps ? "Circle" : "B", L.T("Back")),
            (ps ? "L1 / R1" : "LB / RB", L.T("Tabs")),
            (ps ? "Options" : "Menu", L.T("Play game")),
            (L.T("Right stick"), L.T("Scroll"))
        };
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        Height = Dpi.Px(this, 32);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(p.Surface);
        Dpi.Smooth(g);
        using (var line = new Pen(p.Border)) g.DrawLine(line, 0, 0, Width, 0);

        int x = Dpi.Px(this, 14);
        int pad = Dpi.Px(this, 6);
        int gap = Dpi.Px(this, 20);
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        foreach ((string key, string text) in hints)
        {
            Size keySize = TextRenderer.MeasureText(key, Font, Size.Empty, flags);
            var cap = new Rectangle(x, (Height - keySize.Height - pad) / 2, keySize.Width + pad * 2, keySize.Height + pad);
            using (GraphicsPath path = Dpi.Rounded(cap, Dpi.Px(this, 5)))
            using (var fill = new SolidBrush(p.SurfaceAlt))
            using (var edge = new Pen(p.BorderStrong))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            TextRenderer.DrawText(g, key, Font, cap, p.Text, flags | TextFormatFlags.HorizontalCenter);
            x = cap.Right + pad;

            Size textSize = TextRenderer.MeasureText(text, Font, Size.Empty, flags);
            TextRenderer.DrawText(g, text, Font, new Rectangle(x, 0, textSize.Width, Height), p.Muted, flags);
            x += textSize.Width + gap;
            if (x > Width) break;
        }
    }
}
