namespace SteambirdsLauncher.UI;

// Small round "?" button. Click it to read a longer explanation in a floating note, so the screens stay short.
// The text takes the marks of the help pages (UI\Help\HelpTopic.cs): lists, icons, diagrams and links, one paragraph per line.
internal sealed class HelpButton : Control
{
    private bool hover;
    private ToolStripDropDown? open;

    // A press on the "?" while its note is open closes the note before the button gets it (the drop-down sees the press first).
    // The click that follows must not open the note again.
    private long closedByClickAt = -1000;
    private bool closedByThisClick;

    public HelpButton(string text, string? title = null)
    {
        HelpText = text;
        HelpTitle = title ?? "";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        TabStop = false;
        Margin = new Padding(4, 4, 3, 3);
        Size = new Size(LogicalToDeviceUnits(20), LogicalToDeviceUnits(20));
    }

    public string HelpText { get; set; }
    public string HelpTitle { get; set; }

    // Short facts shown under the title, worked out each time the note opens (the default value of a setting).
    public Func<IReadOnlyList<HelpBadge>>? Badges { get; set; }

    protected override Size DefaultSize => new Size(20, 20);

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
        closedByThisClick = Environment.TickCount64 - closedByClickAt < 200;
        base.OnMouseDown(e);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (closedByThisClick)
        {
            closedByThisClick = false;
            return;
        }
        Toggle();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) Toggle();
        base.OnKeyDown(e);
    }

    private void Toggle()
    {
        if (open != null && !open.IsDisposed && open.Visible)
        {
            open.Close();
            return;
        }
        open = HelpPopup.Show(this, Note());
        open.Closed += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked) closedByClickAt = Environment.TickCount64;
            Invalidate();
        };
        Invalidate();
    }

    // The note as a help page, with the badges as they are now.
    public HelpTopic Note() =>
        new HelpTopic(HelpTitle, Paragraphs(HelpText)) { Translated = true, Badges = Badges?.Invoke() ?? Array.Empty<HelpBadge>() };

    // The lines of a note are its paragraphs; empty lines only separate them.
    private static string[] Paragraphs(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToArray();

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(Dpi.BackdropOf(this));
        Dpi.Smooth(g);
        bool lit = hover || (open != null && !open.IsDisposed && open.Visible);
        var circle = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var fill = new SolidBrush(lit ? p.ButtonHover : p.Button)) g.FillEllipse(fill, circle);
        using (var pen = new Pen(lit ? p.Accent : p.BorderStrong)) g.DrawEllipse(pen, circle);
        TextRenderer.DrawText(g, "?", Theme.Heading(8.5f), ClientRectangle, lit ? p.AccentText : p.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}
