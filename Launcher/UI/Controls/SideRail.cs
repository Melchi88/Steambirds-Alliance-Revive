using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A side panel folded to a narrow strip: a chevron and its title written top to bottom. A click opens the panel again.
internal sealed class SideRail : Control, IThemeDrawn
{
    private readonly string title;
    private bool hover;

    public SideRail(string title, string tip)
    {
        this.title = title;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Left;
        Width = LogicalToDeviceUnits(28);
        Cursor = Cursors.Hand;
        TabStop = false;
        ThemedButton.SharedTip.SetToolTip(this, tip);
    }

    public event Action? Opened;

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = false;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Opened?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color back = Dpi.BackdropOf(this);
        g.Clear(hover ? Theme.Blend(back, p.AccentText, 0.10f) : back);
        using (var line = new Pen(p.Border)) g.DrawLine(line, Width - 1, 0, Width - 1, Height);
        var chevron = new Rectangle(0, LogicalToDeviceUnits(6), Width, LogicalToDeviceUnits(22));
        Icons.Draw(g, "", chevron, hover ? p.Text : p.Muted, 8f);
        var state = g.Save();
        g.TranslateTransform(Width / 2f + LogicalToDeviceUnits(7), LogicalToDeviceUnits(36));
        g.RotateTransform(90);
        using (var brush = new SolidBrush(hover ? p.Text : p.Muted)) g.DrawString(title, Font, brush, 0, 0);
        g.Restore(state);
    }
}
