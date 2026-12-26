using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A card that folds down to its title row. Folded, the row still answers what the card is for: a state pill and a "peek"
// (the main thing inside) with its button. A click on the row, Space, Enter or the left and right arrows fold and open it;
// with a memory key the choice is kept between sessions (LayoutMemory). A help link that points inside opens it.
internal sealed class FoldCard : Card
{
    private readonly FoldBar bar;
    private readonly StackPanel body;
    private Control? peekButton;
    private bool expanded = true;
    private string peek = "";
    private string shortPeek = "";
    private string memoryKey = "";

    public FoldCard(string title)
    {
        // The children stay clear of the rounded corners of the plate.
        ContentPadding = new Padding(3);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        body = new StackPanel
        {
            Dock = DockStyle.Top,
            Padding = new Padding(LogicalToDeviceUnits(11), LogicalToDeviceUnits(2), LogicalToDeviceUnits(11), LogicalToDeviceUnits(3))
        };
        bar = new FoldBar(this, title) { Dock = DockStyle.Top };
        // Docked from the last to the first: the title row ends up on top.
        Controls.Add(body);
        Controls.Add(bar);
    }

    // Controls at the right end of the title row (a "?"). They do not fold the card.
    public FlowLayoutPanel Tools => bar.Tools;

    public void SetStatus(string text, TextRole role) => bar.SetStatus(text, role);

    // What the folded row shows at its right, with the button that goes with it: "label:  value", or the value alone when the
    // row has no room for both ("Radmin VPN:  26.1.2.3"). An empty value shows neither.
    public void SetPeek(string label, string value)
    {
        string full = value.Length == 0 ? "" : label + ":  " + value;
        if (peek == full) return;
        peek = full;
        shortPeek = value;
        ShowPeekButton();
        bar.Invalidate();
    }

    public Control PeekButton
    {
        set
        {
            peekButton = value;
            bar.Tools.Controls.Add(value);
            bar.Tools.Controls.SetChildIndex(value, 0);
            ShowPeekButton();
        }
    }

    // What the user chooses (kept under the memory key).
    public bool Expanded
    {
        get => expanded;
        set
        {
            if (SetExpanded(value) && memoryKey.Length > 0) LayoutMemory.SetFlag(memoryKey, value);
        }
    }

    // Opens or folds without keeping the choice (a help link, a picture for the help). Says whether it changed.
    public bool SetExpanded(bool value)
    {
        if (expanded == value) return false;
        expanded = value;
        SuspendLayout();
        body.Visible = value;
        ShowPeekButton();
        ResumeLayout(true);
        Parent?.PerformLayout();
        bar.Invalidate();
        return true;
    }

    public string MemoryKey
    {
        get => memoryKey;
        set
        {
            memoryKey = value ?? "";
            if (memoryKey.Length > 0) SetExpanded(LayoutMemory.Flag(memoryKey, expanded));
        }
    }

    // Adds a control under the others, as wide as the card.
    public T Add<T>(T control) where T : Control
    {
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        body.Controls.Add(control);
        return control;
    }

    private void ShowPeekButton()
    {
        if (peekButton != null) peekButton.Visible = !expanded && peek.Length > 0;
    }

    // The title row: a chevron, the title, the pill, the peek when folded, and the tools.
    private sealed class FoldBar : Panel, IThemeDrawn
    {
        private readonly FoldCard card;
        private readonly string title;
        private string status = "";
        private TextRole statusRole = TextRole.Muted;
        private bool hover;

        public FoldBar(FoldCard card, string title)
        {
            this.card = card;
            this.title = title;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Height = LogicalToDeviceUnits(40);
            Margin = new Padding(0);
            // The docked tools stop short of the line under the row.
            Padding = new Padding(0, 0, 0, 1);
            Cursor = Cursors.Hand;
            AccessibleName = title;
            AccessibleRole = AccessibleRole.PushButton;
            Tools = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Dock = DockStyle.Right,
                Margin = new Padding(0),
                Padding = new Padding(0, LogicalToDeviceUnits(5), LogicalToDeviceUnits(5), 0),
                Cursor = Cursors.Default
            };
            Tools.SizeChanged += (_, _) => Invalidate();
            Controls.Add(Tools);
        }

        public FlowLayoutPanel Tools { get; }

        public void SetStatus(string text, TextRole role)
        {
            if (status == text && statusRole == role) return;
            status = text;
            statusRole = role;
            AccessibleDescription = text;
            Invalidate();
        }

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
            card.Expanded = !card.Expanded;
        }

        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter or Keys.Left or Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Space or Keys.Enter) card.Expanded = !card.Expanded;
            else if (e.KeyCode == Keys.Left) card.Expanded = false;
            else if (e.KeyCode == Keys.Right) card.Expanded = true;
            else return;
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
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                          TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            Theme.Palette p = Theme.P;
            Graphics g = e.Graphics;
            Color backdrop = Dpi.BackdropOf(this);
            g.Clear(backdrop);

            var chevron = new Rectangle(Dpi.Px(this, 7), 0, Dpi.Px(this, 18), Height);
            Icons.Draw(g, card.expanded ? "\uE70D" : "\uE76C", chevron, hover ? p.AccentText : p.Muted, 9f);
            int x = chevron.Right + Dpi.Px(this, 6);
            int right = Width - Tools.Width - Dpi.Px(this, 6);

            Font font = Theme.Heading(10f);
            int titleWidth = TextRenderer.MeasureText(g, title, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2;
            var titleBounds = new Rectangle(x, 0, Math.Min(titleWidth, Math.Max(0, right - x)), Height);
            TextRenderer.DrawText(g, title, font, titleBounds, hover ? p.AccentText : p.Text, TextFormatFlags.Left | flags);
            x = titleBounds.Right + Dpi.Px(this, 12);

            // When the row is narrow, what gives way is first the label of the peek, then the pill; the value of the peek stays.
            bool peeking = !card.expanded && card.peek.Length > 0;
            int TextWidth(string text) => TextRenderer.MeasureText(g, text, Ui.BoldFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2;
            if (status.Length > 0)
            {
                Size pill = StatusPill.Measure(this, status, Font);
                int needed = pill.Width + (peeking ? TextWidth(card.shortPeek) + Dpi.Px(this, 12) : 0);
                if (x + needed <= right)
                {
                    StatusPill.Draw(g, this, new Rectangle(x, (Height - pill.Height) / 2, pill.Width, pill.Height), status, statusRole, Font, backdrop, p.Text);
                    x += pill.Width + Dpi.Px(this, 12);
                }
            }

            if (peeking && right - x > Dpi.Px(this, 70))
            {
                string shown = TextWidth(card.peek) <= right - x ? card.peek : card.shortPeek;
                TextRenderer.DrawText(g, shown, Ui.BoldFont, new Rectangle(x, 0, right - x, Height), p.Text, TextFormatFlags.Right | flags);
            }

            if (card.expanded)
                using (var line = new Pen(p.Border)) g.DrawLine(line, Dpi.Px(this, 11), Height - 1, Width - Dpi.Px(this, 11), Height - 1);

            if (Focused && ShowFocusCues)
            {
                Dpi.Smooth(g);
                using GraphicsPath path = Dpi.Rounded(new Rectangle(1, 1, Width - 3, Height - 3), Dpi.Px(this, 6));
                using var pen = new Pen(p.AccentText, 1.4f);
                g.DrawPath(pen, path);
            }
        }
    }
}
