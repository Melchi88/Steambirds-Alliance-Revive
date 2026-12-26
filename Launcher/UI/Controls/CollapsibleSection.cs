using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A titled part of a long page that opens and closes: a chevron, the title, a gray summary of what is inside, and optional
// controls at the right of the title. The body grows with its content (no scroll bar of its own: the page scrolls). With a
// memory key, whether it is open is kept between sessions (LayoutMemory).
internal sealed class CollapsibleSection : StackPanel
{
    private readonly SectionBar bar;
    private readonly StackPanel body;
    private bool expanded = true;
    private string memoryKey = "";

    public CollapsibleSection(string title, string summary = "")
    {
        bar = new SectionBar(this) { Title = title, Summary = summary, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
        Controls.Add(bar);

        body = new StackPanel
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            Padding = new Padding(LogicalToDeviceUnits(18), 0, 0, LogicalToDeviceUnits(8))
        };
        Controls.Add(body);
    }

    public string Title
    {
        get => bar.Title;
        set => bar.Title = value;
    }

    // What the section holds, in a few words ("hold · speed 0.70"). Shown after the title.
    public string Summary
    {
        get => bar.Summary;
        set => bar.Summary = value ?? "";
    }

    // The summary is drawn in this color (a warning in it, say). Normal = the gray of a hint.
    public TextRole SummaryRole
    {
        get => bar.SummaryRole;
        set => bar.SummaryRole = value;
    }

    // Controls at the right end of the title row (small buttons). They do not open or close the section.
    public FlowLayoutPanel Tools => bar.Tools;

    public bool Expanded
    {
        get => expanded;
        set
        {
            if (expanded == value) return;
            expanded = value;
            body.Visible = value;
            bar.Invalidate();
            if (memoryKey.Length > 0) LayoutMemory.SetFlag(memoryKey, value);
            ExpandedChanged?.Invoke();
        }
    }

    public event Action? ExpandedChanged;

    // Keeps whether the section is open under this key; reads it now (open when nothing is kept).
    public string MemoryKey
    {
        get => memoryKey;
        set
        {
            memoryKey = value ?? "";
            if (memoryKey.Length == 0) return;
            bool open = LayoutMemory.Flag(memoryKey, expanded);
            if (open == expanded) return;
            expanded = open;
            body.Visible = open;
            bar.Invalidate();
        }
    }

    // Adds a control under the others, as wide as the section.
    public T Add<T>(T control) where T : Control
    {
        if (control.Dock == DockStyle.None) control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        body.Controls.Add(control);
        return control;
    }

    // Opens the section and scrolls the page so its title is at the top (the problems list and the links of other tabs go here).
    public void Reveal()
    {
        Expanded = true;
        for (Control? parent = Parent; parent != null; parent = parent.Parent)
        {
            if (parent is ScrollableControl { AutoScroll: true } scroll)
            {
                scroll.PerformLayout();
                int top = scroll.PointToClient(bar.PointToScreen(Point.Empty)).Y - scroll.AutoScrollPosition.Y;
                scroll.AutoScrollPosition = new Point(-scroll.AutoScrollPosition.X, Math.Max(0, top - LogicalToDeviceUnits(4)));
                break;
            }
        }
    }

    // After the user opens the section: scrolls the page just enough to show as much of the body as fits, and never so far that the title
    // leaves the view. (A section opened near the bottom of the page used to grow below the edge, out of sight.)
    private void ShowOpened()
    {
        if (!expanded || !IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed) return;
            for (Control? parent = Parent; parent != null; parent = parent.Parent)
            {
                if (parent is not ScrollableControl { AutoScroll: true } scroll) continue;
                scroll.PerformLayout();
                int top = scroll.PointToClient(bar.PointToScreen(Point.Empty)).Y;
                int bottom = scroll.PointToClient(PointToScreen(new Point(0, Height))).Y;
                int shift = Math.Min(bottom - scroll.ClientSize.Height, top - LogicalToDeviceUnits(4));
                if (shift > 0) scroll.AutoScrollPosition = new Point(-scroll.AutoScrollPosition.X, -scroll.AutoScrollPosition.Y + shift);
                break;
            }
        }));
    }

    public void FocusTitle() => bar.Focus();

    // The title row: a button-like strip that opens and closes the section.
    private sealed class SectionBar : Panel, IThemeDrawn
    {
        private readonly CollapsibleSection owner;
        private string title = "";
        private string summary = "";
        private TextRole summaryRole = TextRole.Normal;
        private bool hover;

        public SectionBar(CollapsibleSection owner)
        {
            this.owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Margin = new Padding(0, LogicalToDeviceUnits(2), 0, 0);
            Height = LogicalToDeviceUnits(30);
            Cursor = Cursors.Hand;
            Tools = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Dock = DockStyle.Right,
                Margin = new Padding(0),
                Padding = new Padding(0, LogicalToDeviceUnits(1), 0, 0),
                Cursor = Cursors.Default
            };
            Controls.Add(Tools);
        }

        public FlowLayoutPanel Tools { get; }

        public string Title
        {
            get => title;
            set
            {
                title = value ?? "";
                Invalidate();
            }
        }

        public string Summary
        {
            get => summary;
            set
            {
                summary = value;
                Invalidate();
            }
        }

        public TextRole SummaryRole
        {
            get => summaryRole;
            set
            {
                summaryRole = value;
                Invalidate();
            }
        }

        public override Size GetPreferredSize(Size proposedSize) => new Size(proposedSize.Width, LogicalToDeviceUnits(30));

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            owner.Expanded = !owner.Expanded;
            owner.ShowOpened();
        }

        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter or Keys.Left or Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Space or Keys.Enter) owner.Expanded = !owner.Expanded;
            else if (e.KeyCode == Keys.Left) owner.Expanded = false;
            else if (e.KeyCode == Keys.Right) owner.Expanded = true;
            else return;
            owner.ShowOpened();
            e.Handled = true;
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Palette p = Theme.P;
            Graphics g = e.Graphics;
            Color backdrop = Dpi.BackdropOf(this);
            g.Clear(backdrop);
            using (var line = new Pen(p.Border)) g.DrawLine(line, 0, 0, Width, 0);

            int x = Dpi.Px(this, 2);
            var chevron = new Rectangle(x, 0, Dpi.Px(this, 16), Height);
            Icons.Draw(g, owner.Expanded ? "" : "", chevron, hover ? p.Text : p.Muted, 8f);
            x = chevron.Right + Dpi.Px(this, 4);

            Font font = Theme.Heading(10f);
            int right = Width - Tools.Width - Dpi.Px(this, 6);
            Size titleSize = TextRenderer.MeasureText(g, title, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            var titleBounds = new Rectangle(x, 0, Math.Min(titleSize.Width + 2, Math.Max(0, right - x)), Height);
            TextRenderer.DrawText(g, title, font, titleBounds, hover ? p.AccentText : p.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            x = titleBounds.Right + Dpi.Px(this, 10);
            if (summary.Length > 0 && x < right)
            {
                Color tone = summaryRole is TextRole.Normal or TextRole.Muted ? p.Muted : Theme.ColorOf(summaryRole);
                TextRenderer.DrawText(g, summary, Font, new Rectangle(x, 0, right - x, Height), tone,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }

            if (Focused && ShowFocusCues)
            {
                var ring = new Rectangle(1, 2, Width - 3, Height - 4);
                Dpi.Smooth(g);
                using GraphicsPath path = Dpi.Rounded(ring, Dpi.Px(this, 4));
                using var pen = new Pen(p.AccentText, 1.4f);
                g.DrawPath(pen, path);
            }
        }
    }
}
