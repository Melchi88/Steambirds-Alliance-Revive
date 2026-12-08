using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A panel docked at the bottom of a tab with a row of tabs ("Problems (2)", "Log", "Routes"). Closed, only the row of tabs
// shows; a click on a tab opens the panel on it, a click on the open tab closes it, and the top edge is dragged to resize it.
// The height and whether it is open are kept between sessions (LayoutMemory) under its key.
internal sealed class BottomPanel : Panel
{
    private readonly string memoryKey;
    private readonly int defaultHeight;
    private readonly FlowLayoutPanel tabRow;
    private readonly ThemedButton toggleButton;
    private readonly Panel header;
    private readonly Panel host;
    private readonly List<(string Key, ThemedButton Button, Control Content)> tabs = new List<(string, ThemedButton, Control)>();
    private string selected = "";
    private bool open;
    private bool restored;
    private readonly bool openByDefault;
    private int openHeight;
    private bool dragging;
    private int dragStartY;
    private int dragStartHeight;

    private int Grip => LogicalToDeviceUnits(5);

    // openByDefault: false keeps it closed the first time even in a tall window (a panel with only the problems in it).
    public BottomPanel(string memoryKey, int defaultHeight, bool openByDefault = true)
    {
        this.memoryKey = memoryKey;
        this.defaultHeight = defaultHeight;
        this.openByDefault = openByDefault;
        Dock = DockStyle.Bottom;
        SetStyle(ControlStyles.ResizeRedraw, true);
        Padding = new Padding(0, Grip, 0, 0);

        tabRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoSize = false, Padding = new Padding(LogicalToDeviceUnits(4), 0, 0, 0), Margin = new Padding(0) };
        toggleButton = new ThemedButton { Glyph = "", Compact = true, Dock = DockStyle.Right, Tip = L.T("Show or hide the panel (Ctrl+J)") };
        toggleButton.Click += (_, _) => Open = !open;
        header = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(30) };
        header.Controls.Add(tabRow);
        header.Controls.Add(toggleButton);
        host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(4), LogicalToDeviceUnits(4)) };
        Controls.Add(host);
        Controls.Add(header);
        openHeight = LogicalToDeviceUnits(defaultHeight);
        ApplyOpen();
    }

    // Opened or closed (by the user or by the code).
    public event Action? OpenChanged;

    public bool Open
    {
        get => open;
        set
        {
            if (open == value) return;
            open = value;
            ApplyOpen();
            LayoutMemory.SetFlag(memoryKey + ".open", open);
            OpenChanged?.Invoke();
        }
    }

    public string SelectedKey => selected;

    // Adds a tab; the first one is selected.
    public void AddTab(string key, string text, Control content)
    {
        var button = new ThemedButton { Text = text, Compact = true, Margin = new Padding(0, LogicalToDeviceUnits(2), LogicalToDeviceUnits(2), 0) };
        button.Click += (_, _) =>
        {
            if (open && selected == key) Open = false;
            else ShowTab(key);
        };
        content.Dock = DockStyle.Fill;
        content.Visible = false;
        host.Controls.Add(content);
        tabs.Add((key, button, content));
        tabRow.Controls.Add(button);
        if (selected.Length == 0) Select(key);
    }

    public void SetTabText(string key, string text)
    {
        foreach (var tab in tabs)
            if (tab.Key == key && tab.Button.Text != text) tab.Button.Text = text;
    }

    // Opens the panel on this tab.
    public void ShowTab(string key)
    {
        Select(key);
        Open = true;
    }

    private void Select(string key)
    {
        selected = key;
        foreach (var tab in tabs)
        {
            tab.Content.Visible = tab.Key == key;
            tab.Button.Checked = open && tab.Key == key;
        }
    }

    private void ApplyOpen()
    {
        int closed = Padding.Top + header.Height;
        Height = open ? Math.Max(closed + LogicalToDeviceUnits(60), openHeight) : closed;
        host.Visible = open;
        toggleButton.Glyph = open ? "" : "";
        foreach (var tab in tabs) tab.Button.Checked = open && tab.Key == selected;
        Cursor = Cursors.Default;
        Invalidate();
    }

    // The first time it is in the launcher window: the kept height and state, or the default (open when the window is tall,
    // closed at 768). Its window may be made earlier, before the tab is placed in the launcher, so that is not the moment.
    private void Restore()
    {
        if (restored) return;
        Form? form = FindForm();
        if (form == null || !form.IsHandleCreated) return;
        restored = true;
        openHeight = LogicalToDeviceUnits(LayoutMemory.Get(memoryKey + ".height", defaultHeight));
        int room = Screen.FromControl(form).WorkingArea.Height;
        if (form.WindowState != FormWindowState.Maximized) room = Math.Min(room, form.Height);
        open = LayoutMemory.Flag(memoryKey + ".open", openByDefault && room >= LogicalToDeviceUnits(900));
        ApplyOpen();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        Restore();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        Restore();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Restore();
    }

    // ------------------------------------------------------------------ resizing by the top edge

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            int max = Parent == null ? 600 : Math.Max(LogicalToDeviceUnits(120), Parent.ClientSize.Height - LogicalToDeviceUnits(200));
            int height = Math.Clamp(dragStartHeight + dragStartY - Cursor.Position.Y, Padding.Top + header.Height + LogicalToDeviceUnits(60), max);
            if (height != Height)
            {
                openHeight = height;
                Height = height;
            }
            return;
        }
        Cursor = open && e.Y < Grip ? Cursors.SizeNS : Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!open || e.Button != MouseButtons.Left || e.Y >= Grip) return;
        dragging = true;
        dragStartY = Cursor.Position.Y;
        dragStartHeight = Height;
        Capture = true;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging) return;
        dragging = false;
        Capture = false;
        LayoutMemory.Set(memoryKey + ".height", (int)Math.Round(openHeight * 96.0 / DeviceDpi));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.P.Border);
        e.Graphics.DrawLine(pen, 0, Grip / 2, Width, Grip / 2);
    }
}
