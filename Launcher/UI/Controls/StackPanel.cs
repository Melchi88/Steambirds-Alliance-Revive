using System.Windows.Forms.Layout;

namespace SteambirdsLauncher.UI;

// Controls stacked from the top in the order they were added, each as wide as the panel (less its margins) and as tall as it asks
// to be at that width, so a wrapping row of buttons or a wrapping note gets its real height. A child that is not AutoSize keeps its
// own height; a child anchored to only one side keeps its preferred width. The panel is as tall as its children.
// Why not a one-column TableLayoutPanel: it measures wrapping content at the column's smallest width (a row of buttons comes out
// one button per row, too tall), and tables inside tables measure every child several times per level. This measures each child
// once per layout. While the panel is hidden nothing is measured; it lays itself out again when it is shown.
internal class StackPanel : Panel
{
    private readonly StackLayoutEngine engine = new StackLayoutEngine();
    private int lastHeight;

    public StackPanel()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);
        Padding = new Padding(0);
    }

    public override LayoutEngine LayoutEngine => engine;

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 1 && proposedSize.Width < int.MaxValue / 2 ? proposedSize.Width : Width;
        if (!Visible) return new Size(width, lastHeight);
        lastHeight = Arrange(width, false);
        return new Size(width, lastHeight);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) PerformLayout();
    }

    // Lays the children out (apply) or only adds up their heights. Returns the height the panel needs at that width.
    private int Arrange(int width, bool apply)
    {
        Padding pad = Padding;
        int inner = Math.Max(1, width - pad.Horizontal);
        int y = pad.Top;
        foreach (Control child in Controls)
        {
            if (!child.Visible) continue;
            Padding margin = child.Margin;
            int room = Math.Max(1, inner - margin.Horizontal);
            int w = room;
            int h;
            if (Stretches(child))
            {
                h = child.AutoSize ? child.GetPreferredSize(new Size(room, 0)).Height : child.Height;
            }
            else
            {
                Size preferred = child.AutoSize ? child.GetPreferredSize(new Size(room, 0)) : child.Size;
                w = Math.Min(room, preferred.Width);
                h = preferred.Height;
            }
            if (apply) child.SetBounds(pad.Left + margin.Left, y + margin.Top, w, h);
            y += margin.Top + h + margin.Bottom;
        }
        return y + pad.Bottom;
    }

    private static bool Stretches(Control child)
    {
        if (child.Dock is DockStyle.Fill or DockStyle.Top or DockStyle.Bottom) return true;
        return (child.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right);
    }

    private sealed class StackLayoutEngine : LayoutEngine
    {
        // True asks the parent to lay out again: the panel's height changed with its content.
        public override bool Layout(object container, LayoutEventArgs layoutEventArgs)
        {
            var panel = (StackPanel)container;
            if (!panel.Visible) return false;
            int height = panel.Arrange(panel.ClientSize.Width, true);
            bool changed = height != panel.lastHeight;
            panel.lastHeight = height;
            return panel.AutoSize && (changed || height != panel.Height);
        }
    }
}
