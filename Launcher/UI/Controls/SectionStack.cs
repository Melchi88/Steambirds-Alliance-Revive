namespace SteambirdsLauncher.UI;

// A scrolling page of parts stacked from the top (CollapsibleSection, notes, buttons), each one as wide as the page. The parts
// grow with their content and the page scrolls as one: no part has a scroll bar of its own.
internal sealed class SectionStack : Panel
{
    private readonly StackPanel column;

    public SectionStack()
    {
        AutoScroll = true;
        Dock = DockStyle.Fill;
        column = new StackPanel
        {
            Dock = DockStyle.Top,
            Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4), LogicalToDeviceUnits(8), LogicalToDeviceUnits(12))
        };
        Controls.Add(column);
    }

    public T Add<T>(T control) where T : Control
    {
        if (control.Dock == DockStyle.None) control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        column.Controls.Add(control);
        return control;
    }

    public void BeginUpdate() => column.SuspendLayout();

    public void EndUpdate() => column.ResumeLayout(true);

    // Clicking into a tall part must not jump the page to that part's top: keep the scroll where it is unless the control is out of sight.
    protected override Point ScrollToControl(Control activeControl)
    {
        Rectangle shown = ClientRectangle;
        Rectangle bounds = RectangleToClient(activeControl.RectangleToScreen(activeControl.ClientRectangle));
        if (bounds.Top >= shown.Top && bounds.Top < shown.Bottom) return DisplayRectangle.Location;
        return base.ScrollToControl(activeControl);
    }
}
