namespace SteambirdsLauncher.UI;

// The state of one line of a checklist: its mark and color.
internal enum RowState { Off, Busy, Ok, Warn, Bad, Unknown }

// One line of a checklist: a round state mark, a title, what is the case (it wraps), optional controls under it, and its
// actions at the right (under the text when the row is narrow). A thin line at its top separates it from what is above.
internal sealed class CheckRow : Panel, IThemeDrawn
{
    private readonly StateMark mark = new StateMark();
    private readonly StackPanel text = new StackPanel();
    private readonly FlowLayoutPanel titleLine;
    private readonly Label detail;
    private bool arranging;
    private int lastHeight;

    public CheckRow(string title)
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);

        Label name = Ui.Bold(title);
        name.Margin = new Padding(0, LogicalToDeviceUnits(3), 3, 0);
        titleLine = Ui.Flow(name);
        detail = Ui.Text("");
        detail.Margin = new Padding(0, LogicalToDeviceUnits(2), 0, LogicalToDeviceUnits(2));
        detail.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        text.Controls.Add(titleLine);
        text.Controls.Add(detail);
        Actions = Ui.Flow();

        Controls.Add(mark);
        Controls.Add(text);
        Controls.Add(Actions);
    }

    public FlowLayoutPanel Actions { get; }

    // A "?" right after the title.
    public void AddToTitle(Control control) => titleLine.Controls.Add(control);

    // A control under the text, as wide as it.
    public T AddUnder<T>(T control) where T : Control
    {
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        text.Controls.Add(control);
        return control;
    }

    public void Set(RowState state, string what, TextRole role)
    {
        mark.State = state;
        bool changed = detail.Text != what;
        Ui.SetStatus(detail, what, role);
        if (changed) Refit();
    }

    // The height changed with the content: the row and what holds it are laid out again.
    public void Refit()
    {
        PerformLayout();
        Parent?.PerformLayout();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 1 && proposedSize.Width < int.MaxValue / 2 ? proposedSize.Width : Width;
        if (!Visible) return new Size(width, lastHeight);
        lastHeight = Arrange(width, false);
        return new Size(width, lastHeight);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (arranging || !Visible || mark == null || Actions == null) return;
        arranging = true;
        int height = Arrange(ClientSize.Width, true);
        arranging = false;
        if (height == Height) return;
        lastHeight = height;
        Parent?.PerformLayout();
    }

    private int Arrange(int width, bool apply)
    {
        int pad = LogicalToDeviceUnits(7);
        int side = LogicalToDeviceUnits(22);
        int gap = LogicalToDeviceUnits(10);
        Size actions = Actions.GetPreferredSize(Size.Empty);
        if (actions.Width <= LogicalToDeviceUnits(4)) actions = Size.Empty;
        bool below = actions.Width > 0 && width - side - gap * 2 - actions.Width < LogicalToDeviceUnits(300);
        int textWidth = Math.Max(1, width - side - gap - (actions.Width == 0 || below ? 0 : actions.Width + gap));
        int textHeight = text.GetPreferredSize(new Size(textWidth, 0)).Height;
        int content = below ? textHeight + actions.Height : Math.Max(textHeight, actions.Height);

        if (apply)
        {
            mark.SetBounds(0, pad + LogicalToDeviceUnits(1), side, side);
            text.SetBounds(side + gap, pad, textWidth, textHeight);
            Actions.SetBounds(below ? side + gap - 3 : width - actions.Width, below ? pad + textHeight : pad, actions.Width, actions.Height);
        }
        return pad * 2 + Math.Max(content, side);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var line = new Pen(Theme.P.Border)) e.Graphics.DrawLine(line, 0, 0, Width, 0);
    }

    // The mark in a circle tinted with the color of the state.
    private sealed class StateMark : Control, IThemeDrawn
    {
        private RowState state = RowState.Off;

        public StateMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public RowState State
        {
            set
            {
                if (state == value) return;
                state = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            (string glyph, TextRole role) = state switch
            {
                RowState.Ok => ("✓", TextRole.Good),
                RowState.Warn => ("!", TextRole.Warn),
                RowState.Bad => ("✕", TextRole.Bad),
                RowState.Unknown => ("?", TextRole.Warn),
                RowState.Busy => ("…", TextRole.Muted),
                _ => ("–", TextRole.Muted)
            };
            Graphics g = e.Graphics;
            Color backdrop = Dpi.BackdropOf(this);
            Color tone = Theme.ColorOf(role);
            g.Clear(backdrop);
            Dpi.Smooth(g);
            var circle = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var fill = new SolidBrush(Theme.Blend(backdrop, tone, 0.15f))) g.FillEllipse(fill, circle);
            using (var pen = new Pen(Theme.Blend(backdrop, tone, 0.45f))) g.DrawEllipse(pen, circle);
            TextRenderer.DrawText(g, glyph, Theme.Heading(9.5f), ClientRectangle, tone,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
}
