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
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        status.Dock = DockStyle.Fill;
        status.Margin = new Padding(3, 6, 12, 3);
        restore.Anchor = AnchorStyles.Right;
        header.Controls.Add(status, 0, 0);
        header.Controls.Add(restore, 1, 0);
        HelpButton help = Ui.Help(L.T("% Plugin These are the switches of the **Quieter plugin**, the small mod that runs inside your own game. Everything is on by default.\n% Restart A change applies the next time the game opens. Close the game to change them: the plugin writes its file again when it closes.\n% People They change only **your** game: the host and the other players are not affected.\n[The plugin in the help](#plugin)"),
            L.T("Quieter options"));
        help.Anchor = AnchorStyles.Right;
        header.Controls.Add(help, 2, 0);

        // The BepInEx file keeps two sections (Fixes, Logs); the page splits them by what the player gets from each switch.
        // A key a newer plugin adds to a section still shows: "More fixes" and "Logs" take what the other groups did not.
        string[] world = { "PlayLocationMusic", "IslandMission" };
        string[] radar = { "PlayerRadarAnyDistance" };
        string[] play = { "FixDeathScreen", "FixClassAbilities", "FixInventoryDrop" };
        string[] account = { "PasswordLoginWithoutSteam", "AbuseReportsToHost" };
        string[] capture = { "GifRecorder" };
        string[] chat = { "FilterChat" };
        string[] storage = { "StorageRightClickMove", "StorageScrapKey" };
        string[] claimed = world.Concat(radar).Concat(play).Concat(account).Concat(capture).Concat(storage).Concat(chat).ToArray();
        var groups = new List<Control?>
        {
            Group(L.T("Sound and look of the world"), L.T("Music and missions the game ships turned off. Off, that part stays as this client build ships it."),
                s => world.Contains(s.Key)),
            Group(L.T("Radar"), L.T("Which players show as markers around your plane. Off, the game's own distance cutoff and cap."),
                s => radar.Contains(s.Key)),
            Group(L.T("Gameplay fixes"), L.T("Bugs of this client build the plugin repairs. Off, that part stays as the game ships it."),
                s => play.Contains(s.Key)),
            Group(L.T("Login and reports"), L.T("How the game logs in and where abuse reports go."),
                s => account.Contains(s.Key)),
            Group(L.T("Capture"), L.T("Short clips of your own play. Off, the game's recorder stays switched off as this client build ships it."),
                s => capture.Contains(s.Key)),
            Group(L.T("Storage window"), L.T("Moving and recycling items while the storage window is open. Off, that part stays as the game ships it."),
                s => storage.Contains(s.Key)),
            Group(L.T("Chat"), L.T("Words the game replaces in chat and in the bubbles over other planes. Off, they stay as they were typed."),
                s => chat.Contains(s.Key)),
            Group(L.T("More fixes"), L.T("What the plugin changes in the game. Off, that part stays as this client build ships it."),
                s => s.Section == "Fixes" && !claimed.Contains(s.Key)),
            Group(L.T("Logs"), L.T("What the plugin hides in the game logs."),
                s => s.Section == "Logs")
        };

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
        foreach (Control? group in groups)
            if (group != null) Add(stack, group);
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
            note = L.T("Choose the game folder first. It is set in the Settings tab: the Game card of Servers and game links there.");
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

    // One card of switches: the settings the filter takes, in the order the plugin binds them. Null when it takes none.
    private Control? Group(string title, string note, Func<QuieterConfig.Setting, bool> include)
    {
        TableLayoutPanel table = Ui.Table(2);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        int shown = 0;
        foreach (QuieterConfig.Setting setting in QuieterConfig.All)
        {
            if (!include(setting)) continue;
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
            shown++;
        }
        if (shown == 0)
        {
            table.Dispose();
            return null;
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
