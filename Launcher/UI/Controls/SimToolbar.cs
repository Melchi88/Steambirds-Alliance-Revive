using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The bar over a simulator canvas, shared by the Enemy AI simulator and the Formation preview: the transport (play / pause,
// restart, speed), the actions on the tested unit, toggles for what is drawn (layers), an edit group, buttons that open a panel
// of settings under the bar (one at a time: the same button, Esc or another panel closes it; the button says what is set), and
// the "?" with what the mouse does on the canvas. A group never splits when the bar wraps; an empty group is hidden.
internal sealed class SimToolbar : StackPanel
{
    private static readonly string[] Speeds = { "0.25x", "0.5x", "1x", "2x", "4x" };

    private readonly FlowLayoutPanel transport;
    private readonly FlowLayoutPanel actions;
    private readonly FlowLayoutPanel layers;
    private readonly FlowLayoutPanel edit;
    private readonly FlowLayoutPanel panels;
    private readonly ThemedButton playButton;
    private readonly ThemedButton restartButton;
    private readonly ThemedComboBox speedBox;
    private readonly HelpButton help;
    private readonly PanelFrame panelHost;
    private readonly List<PanelEntry> entries = new List<PanelEntry>();
    // What each action and toggle does, and its name in a menu: the Simulator menu of a tab runs the same thing as the button.
    private readonly Dictionary<ThemedButton, (string MenuText, Action Run)> commands = new Dictionary<ThemedButton, (string, Action)>();
    private PanelEntry? open;
    private bool playing = true;
    private bool running = true;

    private sealed class PanelEntry
    {
        public ThemedButton Button = null!;
        public Control Content = null!;
        public Func<string> Caption = null!;
    }

    public SimToolbar()
    {
        Padding = new Padding(LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), LogicalToDeviceUnits(2));

        playButton = IconButton("", L.T("Pause (F5)"), (_, _) => TogglePlay());
        restartButton = IconButton("", L.T("Restart from the first state (Ctrl+R)"), (_, _) => Restart());
        speedBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(64), Margin = new Padding(3, 4, 3, 3) };
        speedBox.Items.AddRange(Speeds);
        speedBox.SelectedIndex = 2;
        speedBox.SelectedIndexChanged += (_, _) => SpeedChanged?.Invoke();
        TipOf(speedBox, L.T("How fast the test runs."));
        transport = Group(playButton, restartButton, speedBox);
        actions = Group();
        layers = Group();
        edit = Group();
        panels = Group();
        help = Ui.Help("", L.T("The mouse on the canvas"));
        help.Margin = new Padding(6, 7, 3, 3);

        FlowLayoutPanel row = Ui.WrapFlow(transport, actions, layers, edit, panels, help);
        row.Margin = new Padding(0);
        row.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        Controls.Add(row);

        panelHost = new PanelFrame
        {
            Visible = false,
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            Margin = new Padding(LogicalToDeviceUnits(2), LogicalToDeviceUnits(2), LogicalToDeviceUnits(2), LogicalToDeviceUnits(4)),
            Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(6), LogicalToDeviceUnits(8), LogicalToDeviceUnits(6))
        };
        Controls.Add(panelHost);
        UpdateGroups();
    }

    // ------------------------------------------------------------------ transport

    public bool Playing
    {
        get => playing;
        set
        {
            playing = value;
            playButton.Glyph = playing ? "" : "";
            playButton.Tip = playing ? L.T("Pause (F5)") : L.T("Play (F5)");
        }
    }

    // The user paused or played (the button or F5).
    public event Action? PlayingChanged;

    public event Action? RestartClicked;

    public event Action? SpeedChanged;

    // 0.25 to 4.
    public float Speed => float.TryParse((speedBox.SelectedItem?.ToString() ?? "1x").TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 1f;

    public void TogglePlay()
    {
        if (!playButton.Enabled) return;
        Playing = !playing;
        PlayingChanged?.Invoke();
    }

    public void Restart()
    {
        if (!restartButton.Enabled) return;
        RestartClicked?.Invoke();
    }

    // Off while there is nothing to run: the transport and the actions on the unit are gray.
    public bool Running
    {
        get => running;
        set
        {
            if (running == value) return;
            running = value;
            foreach (Control c in transport.Controls) c.Enabled = value;
            foreach (Control c in actions.Controls) c.Enabled = value;
        }
    }

    // What the mouse does on the canvas (the "?" of the bar).
    public string MouseHelp
    {
        get => help.HelpText;
        set => help.HelpText = value;
    }

    // ------------------------------------------------------------------ groups

    // An action on the tested unit (Hit, Heal, Destroy summons). menuText: its name in the Simulator menu (default: the text).
    public ThemedButton AddAction(string text, string tip, Action click, string? menuText = null)
    {
        ThemedButton button = Ui.Button(text, (_, _) => click());
        button.Compact = true;
        button.Tip = tip;
        button.Enabled = running;
        commands[button] = (menuText ?? text, click);
        actions.Controls.Add(button);
        UpdateGroups();
        return button;
    }

    // A toggle of what is drawn (ways out, weapon range): drawn pressed while on.
    public ThemedButton AddLayer(string text, string tip, bool on, Action<bool> changed) => Toggle(layers, text, tip, on, changed);

    // A toggle that changes what the mouse does on the canvas (edit points).
    public ThemedButton AddEditToggle(string text, string tip, bool on, Action<bool> changed) => Toggle(edit, text, tip, on, changed);

    private ThemedButton Toggle(FlowLayoutPanel group, string text, string tip, bool on, Action<bool> changed)
    {
        var button = new ThemedButton { Text = text, Compact = true, Checked = on, Tip = tip };
        void Flip()
        {
            button.Checked = !button.Checked;
            changed(button.Checked);
        }
        button.Click += (_, _) => Flip();
        commands[button] = (text, Flip);
        group.Controls.Add(button);
        UpdateGroups();
        return button;
    }

    // A button that opens this panel under the bar. Its text is the caption (it says what is set); call RefreshCaptions when
    // something it shows changed.
    public void AddPanel(Func<string> caption, string tip, Control content)
    {
        var entry = new PanelEntry { Caption = caption, Content = content };
        entry.Button = new ThemedButton { Compact = true, Tip = tip };
        entry.Button.Click += (_, _) => ShowPanel(open == entry ? null : entry);
        content.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        content.Visible = false;
        panelHost.Controls.Add(content);
        entries.Add(entry);
        panels.Controls.Add(entry.Button);
        RefreshCaptions();
        UpdateGroups();
    }

    public void RefreshCaptions()
    {
        foreach (PanelEntry entry in entries)
        {
            string text = entry.Caption() + "  ▾";
            if (entry.Button.Text != text) entry.Button.Text = text;
        }
    }

    public void ClosePanel() => ShowPanel(null);

    // The same commands as menu items (the Simulator menu of a tab), made when the menu opens so the checks and the gray items
    // are current: play or pause, restart, the actions, the toggles (checked while on) and the panels (checked while open).
    public void FillMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(playing ? L.T("Pause") : L.T("Play"), "F5", playButton.Enabled, false, TogglePlay));
        items.Add(MenuItem(L.T("Restart"), "Ctrl+R", restartButton.Enabled, false, Restart));
        foreach (FlowLayoutPanel group in new[] { actions, layers, edit })
        {
            if (group.Controls.Count == 0) continue;
            items.Add(new ToolStripSeparator());
            foreach (ThemedButton button in group.Controls.OfType<ThemedButton>())
            {
                if (!commands.TryGetValue(button, out (string MenuText, Action Run) command)) continue;
                bool toggle = group != actions;
                items.Add(MenuItem(command.MenuText, null, toggle || button.Enabled, toggle && button.Checked, command.Run));
            }
        }
        if (entries.Count == 0) return;
        items.Add(new ToolStripSeparator());
        foreach (PanelEntry entry in entries)
        {
            PanelEntry captured = entry;
            items.Add(MenuItem(entry.Caption(), null, true, open == entry, () => ShowPanel(open == captured ? null : captured)));
        }
    }

    private static ToolStripMenuItem MenuItem(string text, string? keys, bool enabled, bool check, Action run)
    {
        var item = new ToolStripMenuItem(text) { Enabled = enabled, Checked = check };
        if (keys != null) item.ShortcutKeyDisplayString = keys;
        item.Click += (_, _) => run();
        return item;
    }

    private void ShowPanel(PanelEntry? entry)
    {
        SuspendLayout();
        foreach (PanelEntry e in entries)
        {
            e.Button.Checked = e == entry;
            e.Content.Visible = e == entry;
        }
        open = entry;
        panelHost.Visible = entry != null;
        ResumeLayout(true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && open != null)
        {
            ShowPanel(null);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void UpdateGroups()
    {
        foreach (FlowLayoutPanel group in new[] { actions, layers, edit, panels })
            group.Visible = group.Controls.Count > 0;
    }

    // ------------------------------------------------------------------ helpers for the panels

    // A label and its field, kept together when the panel wraps.
    public static FlowLayoutPanel Pair(string label, Control control)
    {
        Label caption = Ui.Text(label);
        caption.Margin = new Padding(3, 7, 3, 3);
        FlowLayoutPanel pair = Ui.Flow(caption, control);
        pair.Margin = new Padding(0, 0, 10, 0);
        return pair;
    }

    // The fields of a panel: a row that wraps.
    public static FlowLayoutPanel Fields(params Control[] controls)
    {
        FlowLayoutPanel flow = Ui.WrapFlow(controls);
        flow.Margin = new Padding(0);
        return flow;
    }

    private static FlowLayoutPanel Group(params Control[] controls)
    {
        FlowLayoutPanel group = Ui.Flow(controls);
        group.WrapContents = false;
        group.Margin = new Padding(0, 0, 10, 0);
        return group;
    }

    private static ThemedButton IconButton(string glyph, string tip, EventHandler click)
    {
        var button = new ThemedButton { Glyph = glyph, Compact = true, Tip = tip };
        button.Click += click;
        return button;
    }

    private static void TipOf(Control control, string text) => ThemedButton.SharedTip.SetToolTip(control, text);

    // The frame of the open panel: a line around it, in the palette (the background is the theme's, like its fields).
    private sealed class PanelFrame : StackPanel
    {
        public PanelFrame()
        {
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Theme.P.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
