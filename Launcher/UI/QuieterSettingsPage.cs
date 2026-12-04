using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Client tab, Quieter sub-tab: the switches of the Quieter plugin. Each one is a key of
// BepInEx\config\local.steambirds.quieter.cfg. The plugin reads that file when the game opens.
internal sealed class QuieterSettingsPage : UserControl
{
    private readonly LauncherContext context;
    private readonly Label status;
    private readonly ThemedButton restore;
    private readonly List<Row> rows = new();
    private bool updating;

    private sealed class Row
    {
        public Row(QuieterConfig.Setting setting, ThemedCheckBox box)
        {
            Setting = setting;
            Box = box;
        }

        public QuieterConfig.Setting Setting { get; }
        public ThemedCheckBox Box { get; }
    }

    public QuieterSettingsPage(LauncherContext context)
    {
        this.context = context;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = Padding.Empty;

        status = Ui.Wrapping("", 760, gray: true);
        restore = Ui.Button(L.T("Restore defaults"), (_, _) => Restore());
        context.ToolTip.SetToolTip(restore, L.T("Turns every option on, which is how the plugin ships."));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        status.Dock = DockStyle.Fill;
        status.Margin = new Padding(3, 6, 12, 3);
        restore.Anchor = AnchorStyles.Right;
        header.Controls.Add(status, 0, 0);
        header.Controls.Add(restore, 1, 0);

        Control fixes = Group(L.T("Fixes"),
            L.T("What the plugin changes in the game. Off, that part stays as this client build ships it."),
            "Fixes");
        Control logs = Group(L.T("Logs"),
            L.T("What the plugin hides in the game logs."),
            "Logs");
        Control diagnostics = Group(L.T("Diagnostics"),
            L.T("Files the plugin writes in the BepInEx folder. The unit, action, map info and portrait exports are what SteambirdsGameFiles.exe copies for the server. The others are logs for debugging."),
            "Diagnostics");

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Add(stack, header);
        Add(stack, fixes);
        Add(stack, logs);
        Add(stack, diagnostics);
        Controls.Add(stack);

        RefreshState();
    }

    // Called every second from the Client tab. Reads the config only to paint the switches.
    public void RefreshState()
    {
        string folder = context.GameFolder;
        bool hasGame = GameInstall.HasGame(folder);
        bool hasBepInEx = hasGame && GameInstall.HasBepInEx(folder);
        bool running = hasGame && context.Game.IsRunning(folder);
        bool canEdit = hasBepInEx && !running;

        string note;
        if (!hasGame)
            note = L.T("Choose the game folder first. It is set in the Settings tab, and the Game page of this tab links there.");
        else if (!hasBepInEx)
            note = L.T("BepInEx is not installed in this game folder, so these options have nowhere to be saved. SteambirdsGameFiles.exe installs BepInEx and the plugin.");
        else if (running)
            note = L.T("The game is open. Close it to change these options: the plugin reads them when the game opens and writes the file again when it closes.");
        else if (!QuieterConfig.HasFile(folder))
            note = L.T("The plugin has not written its config file yet. These switches start at the plugin defaults. The first change creates the file, and it applies the next time the game opens.");
        else
            note = L.T("These options are saved in the game folder, in BepInEx\\config\\local.steambirds.quieter.cfg. They apply the next time the game opens.");
        if (status.Text != note) status.Text = note;

        Dictionary<string, bool> values;
        try
        {
            values = hasBepInEx ? QuieterConfig.Read(folder) : QuieterConfig.All.ToDictionary(s => s.Key, s => s.Default);
        }
        catch
        {
            // The game, or another program, still has the file open. The switches keep what they show.
            foreach (Row row in rows)
                if (row.Box.Enabled != canEdit) row.Box.Enabled = canEdit;
            if (restore.Enabled != canEdit) restore.Enabled = canEdit;
            return;
        }
        updating = true;
        try
        {
            foreach (Row row in rows)
            {
                bool on = values.TryGetValue(row.Setting.Key, out bool value) ? value : row.Setting.Default;
                if (row.Box.Checked != on) row.Box.Checked = on;
                if (row.Box.Enabled != canEdit) row.Box.Enabled = canEdit;
            }
            if (restore.Enabled != canEdit) restore.Enabled = canEdit;
        }
        finally
        {
            updating = false;
        }
    }

    private void OnToggled(QuieterConfig.Setting setting, ThemedCheckBox box)
    {
        if (updating) return;
        try
        {
            QuieterConfig.Set(context.GameFolder, setting, box.Checked);
        }
        catch (UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("No permission to write to:\n{0}\n\nOpen the launcher as administrator and try again.", QuieterConfig.FilePath(context.GameFolder)));
            RefreshState();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save the plugin options:\n{0}", e.Message));
            RefreshState();
        }
    }

    private void Restore()
    {
        if (!Ui.Confirm(FindForm(), L.T("Turn every Quieter option on? That is how the plugin ships. Options you turned off come back on, and the file in the game folder is rewritten.")))
            return;
        try
        {
            QuieterConfig.RestoreDefaults(context.GameFolder);
            RefreshState();
        }
        catch (UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("No permission to write to:\n{0}\n\nOpen the launcher as administrator and try again.", QuieterConfig.FilePath(context.GameFolder)));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save the plugin options:\n{0}", e.Message));
        }
    }

    private Control Group(string title, string note, string section)
    {
        TableLayoutPanel table = Ui.Table(2);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        foreach (QuieterConfig.Setting setting in QuieterConfig.All)
        {
            if (setting.Section != section) continue;
            var box = new ThemedCheckBox
            {
                Text = L.T(setting.Label),
                OffText = L.T(setting.Label),
                Switch = true,
                AutoSize = true,
                Margin = new Padding(3, 8, 16, 8)
            };
            box.CheckedChanged += (_, _) => OnToggled(setting, box);
            Label description = Ui.Wrapping(L.T(setting.Description), 520, gray: true);
            description.Margin = new Padding(3, 8, 3, 8);
            Ui.AddRow(table, box, description);
            rows.Add(new Row(setting, box));
        }

        TableLayoutPanel body = Ui.Table(1);
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Label intro = Ui.Wrapping(note, 760, gray: true);
        Ui.AddRow(body, intro);
        Ui.AddRow(body, table);
        Card card = Ui.Group(title, body);
        card.Margin = new Padding(0, 0, 0, 12);
        return card;
    }

    private static void Add(TableLayoutPanel stack, Control item)
    {
        item.Dock = DockStyle.Fill;
        int row = stack.RowCount;
        stack.RowCount = row + 1;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.Controls.Add(item, 0, row);
    }
}
