using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "New here?": a line at the top of an editor, or of the Server and Client tabs, that offers its tutorial, until it is closed
// or the tutorial is opened.
internal sealed class HelpBanner : Panel, IThemeDrawn
{
    private readonly ThemedButton open;
    private readonly ThemedButton close;
    private readonly string key;
    private readonly string text = L.T("New here? A step-by-step tutorial with pictures shows you around.");

    private HelpBanner(string key, Action openTutorial)
    {
        this.key = key;
        Dock = DockStyle.Top;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        open = Ui.Primary(L.T("Open the tutorial"), (_, _) =>
        {
            Dismiss();
            openTutorial();
        });
        open.Compact = true;
        close = Ui.Quiet("✕", (_, _) => Dismiss());
        close.Compact = true;
        close.Tip = L.T("Hides this line for good. F1 still opens the help.");
        close.AccessibleName = L.T("Close");
        Controls.Add(open);
        Controls.Add(close);
        Height = Math.Max(LogicalToDeviceUnits(36), open.GetPreferredSize(Size.Empty).Height + LogicalToDeviceUnits(8));
    }

    // Adds the line to the editor, under "below" (its menu bar) when one is given.
    public static void Add(Control editor, Control? below, string key, Action openTutorial)
    {
        if (!LayoutMemory.Flag(Setting(key), true)) return;
        var banner = new HelpBanner(key, openTutorial);
        editor.Controls.Add(banner);
        if (below != null && below.Parent == editor) editor.Controls.SetChildIndex(banner, editor.Controls.GetChildIndex(below));
    }

    private static string Setting(string key) => "help.banner." + key;

    private void Dismiss()
    {
        LayoutMemory.SetFlag(Setting(key), false);
        Control? parent = Parent;
        parent?.Controls.Remove(this);
        BeginDispose();
    }

    private void BeginDispose()
    {
        // The click that closes it is still being handled by one of its buttons.
        var later = new System.Windows.Forms.Timer { Interval = 1 };
        later.Tick += (_, _) =>
        {
            later.Dispose();
            Dispose();
        };
        later.Start();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (close == null) return;
        int right = ClientSize.Width - LogicalToDeviceUnits(8);
        Size size = close.GetPreferredSize(Size.Empty);
        close.SetBounds(right - size.Width, (ClientSize.Height - size.Height) / 2, size.Width, size.Height);
        right = close.Left - LogicalToDeviceUnits(6);
        size = open.GetPreferredSize(Size.Empty);
        open.SetBounds(right - size.Width, (ClientSize.Height - size.Height) / 2, size.Width, size.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        e.Graphics.Clear(Theme.Blend(p.Surface, p.Accent, 0.16f));
        using (var bar = new SolidBrush(p.Accent)) e.Graphics.FillRectangle(bar, 0, 0, LogicalToDeviceUnits(4), Height);
        var area = new Rectangle(LogicalToDeviceUnits(14), 0, Math.Max(10, open.Left - LogicalToDeviceUnits(22)), Height);
        TextRenderer.DrawText(e.Graphics, text, Font, area, p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
