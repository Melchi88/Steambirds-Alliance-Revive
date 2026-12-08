namespace SteambirdsLauncher.UI;

// The fixed line at the top of an editor that says what is open and in what state: texts and chips on the left (they wrap to a
// second line on a narrow window), the main action on the right. A thin line closes it at the bottom. It lays itself out (a
// TableLayoutPanel would measure the wrapping row at its narrowest and come out too tall).
internal sealed class ContextBar : Panel
{
    private bool arranging;

    public ContextBar()
    {
        Dock = DockStyle.Top;
        Margin = new Padding(0);
        Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4), LogicalToDeviceUnits(8), LogicalToDeviceUnits(5));
        SetStyle(ControlStyles.ResizeRedraw, true);

        Start = new FlowLayoutPanel { AutoSize = false, WrapContents = true, Margin = new Padding(0), Padding = new Padding(0) };
        End = new FlowLayoutPanel { AutoSize = false, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
        Controls.Add(Start);
        Controls.Add(End);
        Start.Layout += (_, _) => Arrange();
        End.Layout += (_, _) => Arrange();
        Height = LogicalToDeviceUnits(40);
    }

    // The texts and chips, left to right.
    public FlowLayoutPanel Start { get; }

    // The main action (Save), at the right end.
    public FlowLayoutPanel End { get; }

    // A text of the bar: bold for the name of what is open, gray for the details.
    public static Label Item(string text, bool bold = false, bool gray = false)
    {
        Label label = bold ? Ui.Bold(text) : Ui.Text(text);
        label.Margin = new Padding(3, label.LogicalToDeviceUnits(9), 6, 3);
        if (gray) Ui.SetRole(label, TextRole.Muted);
        return label;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Arrange();
    }

    private void Arrange()
    {
        // Setting the padding in the constructor lays the bar out before its two parts exist.
        if (arranging || Width <= 0 || Start == null || End == null) return;
        arranging = true;
        try
        {
            Size end = End.GetPreferredSize(Size.Empty);
            int inner = Math.Max(0, ClientSize.Width - Padding.Horizontal);
            int startWidth = Math.Max(LogicalToDeviceUnits(40), inner - end.Width - LogicalToDeviceUnits(8));
            int startHeight = Start.GetPreferredSize(new Size(startWidth, 0)).Height;
            Start.SetBounds(Padding.Left, Padding.Top, startWidth, startHeight);
            End.SetBounds(Padding.Left + inner - end.Width, Padding.Top, end.Width, end.Height);
            int height = Math.Max(startHeight, end.Height) + Padding.Vertical;
            if (Height != height) Height = height;
        }
        finally
        {
            arranging = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var line = new Pen(Theme.P.Border);
        e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}
