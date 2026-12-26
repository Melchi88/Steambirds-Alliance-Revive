namespace SteambirdsLauncher.UI;

// The floating note of a "?": a HelpPage in a drop-down, as tall as its words (up to a part of the screen, then it scrolls).
// The links close the note and are followed from the button it came from.
internal static class HelpPopup
{
    private const int Width96 = 430;
    private const int WideWidth96 = 540;    // with a diagram
    private const int MaxHeight96 = 560;

    public static ToolStripDropDown Show(Control origin, HelpTopic topic)
    {
        Rectangle area = Screen.FromControl(origin).WorkingArea;
        ToolStripDropDown? drop = null;
        Control frame = Build(origin, topic, area, target =>
        {
            string? scope = HelpNavigation.ScopeOf(origin);
            drop?.Close();
            if (!origin.IsDisposed && origin.IsHandleCreated)
                origin.BeginInvoke(new Action(() => HelpNavigation.Follow(origin, scope, target)));
        });
        var host = new ToolStripControlHost(frame) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = frame.Size };
        drop = new ToolStripDropDown
        {
            AutoClose = true,
            Padding = Padding.Empty,
            DropShadowEnabled = true,
            BackColor = Theme.P.Surface
        };
        drop.Items.Add(host);
        ToolStripDropDown shown = drop;
        drop.Closed += (_, _) =>
        {
            if (!origin.IsDisposed && origin.IsHandleCreated) origin.BeginInvoke(new Action(shown.Dispose));
        };

        Point at = origin.PointToScreen(new Point(0, origin.Height + 4));
        if (at.X + frame.Width > area.Right) at.X = Math.Max(area.Left, area.Right - frame.Width - 8);
        if (at.Y + frame.Height > area.Bottom)
        {
            int above = origin.PointToScreen(Point.Empty).Y - frame.Height - 4;
            at.Y = above >= area.Top ? above : Math.Max(area.Top, area.Bottom - frame.Height - 4);
        }
        drop.Show(at);
        // So the mouse wheel and the arrow keys move a long note.
        frame.Controls[0].Focus();
        return drop;
    }

    // The note itself (a frame holding the page), as tall as its words up to four fifths of the screen area.
    public static Control Build(Control origin, HelpTopic topic, Rectangle area, Action<string> follow)
    {
        bool wide = topic.Paragraphs.Any(p => p.StartsWith("{figure:", StringComparison.Ordinal));
        int width = origin.LogicalToDeviceUnits(wide ? WideWidth96 : Width96);
        width = Math.Min(width, area.Width - 16);

        var page = new HelpPage
        {
            Compact = true,
            OnCard = true,
            Font = origin.FindForm()?.Font ?? origin.Font,
            Size = new Size(width, 100),
            Padding = Padding.Empty
        };
        page.Display(topic);
        page.LinkClicked += follow;
        int max = Math.Min(origin.LogicalToDeviceUnits(MaxHeight96), area.Height * 4 / 5);
        int height = Math.Min(max, page.ContentHeight + origin.LogicalToDeviceUnits(2));
        page.Size = new Size(width, height);

        var frame = new Frame(origin.LogicalToDeviceUnits(10)) { Size = new Size(width + origin.LogicalToDeviceUnits(10) + 2, height + 2 + origin.LogicalToDeviceUnits(10)) };
        frame.Controls.Add(page);
        page.Location = new Point(origin.LogicalToDeviceUnits(10), origin.LogicalToDeviceUnits(8));
        return frame;
    }

    // The border of the note and its steam-yellow line on the left.
    private sealed class Frame : Panel
    {
        private readonly int left;

        public Frame(int left)
        {
            this.left = left;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette p = Theme.P;
            e.Graphics.Clear(p.Surface);
            using (var border = new Pen(Theme.Blend(p.Border, p.Accent, 0.35f))) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using var bar = new SolidBrush(p.Accent);
            e.Graphics.FillRectangle(bar, 0, 0, Math.Max(3, left / 3), Height);
        }
    }
}
