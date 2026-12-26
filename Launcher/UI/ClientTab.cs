using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// "Client" tab. Four sub-tabs and a bar that stays in view:
//  - Play: everything needed to start a game on one page. The server list on the left (this PC, the featured community
//    server, the servers found on the local network and on VPNs like Radmin and Hamachi, and the ones typed in "Connect by
//    IP"; ClientTab.Servers.cs) and a column on the right with the pilot name, the game install (and its download with
//    Steam, only when it is missing) and the Quieter plugin.
//  - GIFs: the clips this PC's game saved.
//  - Quieter: the plugin's own options (fixes, logs, diagnostic exports), saved in its BepInEx config.
//  - Console: the game logs (BepInEx\LogOutput.log and the Unity Player.log).
//  - Play bar (always visible): where Play joins, the "start the server with the game" option, and the Play button.
//    PLAY installs or updates the Quieter plugin by itself when the launcher has a newer one (PluginInfo.PlayInstalls).
// The game folder and the game language are chosen in the Settings tab.
internal sealed partial class ClientTab : UserControl
{
    // Width of the right column of the Play page (pilot, game, plugin), in pixels at 96 dpi.
    private const int SideWidth = 390;
    private const int MaxSideWidth = 520;

    private readonly LauncherContext context;
    private EllipsisLabel folderLabel = null!;
    private StatusPill gamePill = null!;
    private Label gameNote = null!;
    private Label languageLabel = null!;
    private StatusPill steamPill = null!;
    private Label steamNote = null!;
    private ThemedButton openSteamButton = null!;
    private StatusPill pluginPill = null!;
    private Label pluginNote = null!;
    private ThemedButton installPluginButton = null!;
    private ThemedButton configurePluginButton = null!;
    private ThemedButton downloadButton = null!;
    private Control downloadRow = null!;
    private ThemedTextBox playerName = null!;
    private EllipsisLabel steamAccountLabel = null!;
    private readonly ThemedTabControl subTabs;
    private readonly QuieterSettingsPage quieterSettings;
    private readonly Label targetLabel;
    private readonly Label hintLabel;
    private readonly ThemedCheckBox startServerWithGame;
    private readonly ThemedButton playButton;

    // The controller's Start button: the same as clicking PLAY, when PLAY can be pressed.
    public void PressPlay()
    {
        if (playButton.Enabled) playButton.PerformClick();
    }
    private DateTime nextPluginCheck = DateTime.MinValue;
    private bool launching;
    private bool updatingCheckbox;

    public ClientTab(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;
        Padding = new Padding(12, 6, 12, 12);

        // ------------------------------------------------------------ play page: servers | pilot, game, plugin
        Card serversCard = BuildServersCard(tip);
        serversCard.Margin = new Padding(0, 0, 12, 0);
        Control side = BuildSideColumn(tip);
        var playLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
        playLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        playLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SideWidth));
        playLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        playLayout.Controls.Add(serversCard, 0, 0);
        playLayout.Controls.Add(side, 1, 0);
        // Before the table places its cells (the Layout event comes first): set after, the list grew and then shrank,
        // and the native list kept a horizontal scroll bar.
        playLayout.Layout += (_, _) => FitSideColumn(playLayout);
        var playPage = HelpIds.Mark(new TabPage(L.T("Servers and game")) { Padding = new Padding(2, 14, 2, 4) }, "servers");
        playPage.Controls.Add(playLayout);

        // ------------------------------------------------------------ console page
        var console = new ConsoleView(context.ClientConsole) { Dock = DockStyle.Fill };
        var hideNoise = new ThemedCheckBox
        {
            Text = L.T("Hide noise (HarmonyX IL, missing scripts)"),
            Checked = context.Settings.HideClientLogNoise,
            Margin = new Padding(12, 6, 3, 3)
        };
        hideNoise.CheckedChanged += (_, _) =>
        {
            context.Settings.HideClientLogNoise = hideNoise.Checked;
            context.SaveSettings();
        };
        console.Toolbar.Controls.Add(hideNoise);
        HelpButton consoleHelp = Ui.Help(L.T("% Info What the game writes while it runs: the logs of the plugin (BepInEx\\LogOutput.log) and of the game (Player.log), shown live.\n% Eye **Hide noise** leaves out lines that are known to be harmless.\n% Folder **Copy all** copies the lines, to send them with a problem report.\n[The logs in the help](#console)"),
            L.T("Game logs"));
        consoleHelp.Margin = new Padding(8, 8, 3, 3);
        console.Toolbar.Controls.Add(consoleHelp);
        var consolePage = HelpIds.Mark(new TabPage(L.T("Console")) { Padding = new Padding(2, 14, 2, 4) }, "console");
        consolePage.Controls.Add(Ui.Framed(console));

        quieterSettings = new QuieterSettingsPage(context);
        var quieterTab = HelpIds.Mark(new TabPage(L.T("Quieter")) { Padding = new Padding(2, 14, 2, 4), AutoScroll = true }, "quieter");
        quieterTab.Controls.Add(quieterSettings);

        subTabs = new ThemedTabControl { Dock = DockStyle.Fill };
        configurePluginButton.Click += (_, _) => subTabs.SelectedTab = quieterTab;
        // GIFs: the clips this PC's game saved (on a death, or with the Capture GIF key), on any server (GifsPage.cs).
        var gifsTab = HelpIds.Mark(new TabPage(L.T("GIFs")) { Padding = new Padding(2, 14, 2, 4) }, "gifs");
        gifsTab.Controls.Add(new GifsPage(context) { Dock = DockStyle.Fill });
        subTabs.TabPages.AddRange(new[] { playPage, gifsTab, quieterTab, consolePage });
        subTabs.SetIcon(playPage, Icons.Servers);
        subTabs.SetIcon(gifsTab, Icons.Clips);
        subTabs.SetIcon(quieterTab, Icons.Settings);
        subTabs.SetIcon(consolePage, Icons.Console);
        // Building the Quieter page touches its switches, and a TabControl selects the page whose handle
        // was created last. Play stays the page the Client tab opens on. The posted call runs after
        // that handle creation, which happens when the window is shown.
        subTabs.SelectedIndex = 0;
        subTabs.HandleCreated += (_, _) => BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && subTabs.TabCount > 0) subTabs.SelectedIndex = 0;
        }));

        // ------------------------------------------------------------ play bar
        targetLabel = new Label { AutoSize = true, Font = Theme.Heading(12.5f), Margin = new Padding(3, 0, 3, 0) };
        hintLabel = Ui.Note("");
        hintLabel.Margin = new Padding(3, 2, 3, 0);
        startServerWithGame = new ThemedCheckBox
        {
            Text = L.T("Start the server of this PC with the game"),
            Checked = context.Settings.StartServerWithGame,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(3, 3, 22, 3)
        };
        startServerWithGame.CheckedChanged += (_, _) =>
        {
            if (updatingCheckbox) return;
            context.Settings.StartServerWithGame = startServerWithGame.Checked;
            context.SaveSettings();
        };
        tip.SetToolTip(startServerWithGame, L.T("Only for the server of this PC: it turns off by itself while another PC is chosen in the list."));
        playButton = Ui.Primary(L.T("PLAY"));
        playButton.AutoSize = false;
        playButton.TextPoints = 14f;
        playButton.Size = new Size(210, 52);
        playButton.Margin = new Padding(3);
        playButton.Anchor = AnchorStyles.Right;
        playButton.Click += async (_, _) => await PlayAsync();
        tip.SetToolTip(playButton, L.T("Opens the game on the chosen server. It installs or updates the Quieter plugin first when the launcher has a newer one."));

        var textBlock = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        HelpButton playHelp = Ui.Help(L.T("+ Installs or updates the Quieter plugin when the launcher has a newer one.\n+ On **this PC**, starts your server first (when **Start the server of this PC with the game** is ticked) and waits for it. On another PC, checks that it answers.\n+ Opens the game on the server marked in bold in the list.\n[Play on a server, step by step](#tutorial)"),
            L.T("What PLAY does"));
        playHelp.Margin = new Padding(6, 3, 3, 0);
        textBlock.Controls.Add(Ui.Flow(targetLabel, playHelp));
        textBlock.Controls.Add(hintLabel);
        // The Discord invite is on the welcome page and in Settings: here the bar is only about starting the game.
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        bar.Controls.Add(textBlock, 0, 0);
        bar.Controls.Add(startServerWithGame, 1, 0);
        bar.Controls.Add(playButton, 2, 0);
        var playCard = HelpIds.Mark(new Card { Dock = DockStyle.Fill, Margin = Padding.Empty, ContentPadding = new Padding(16, 10, 12, 10) }, "playbar");
        playCard.Controls.Add(bar);
        var playHost = new Panel { Dock = DockStyle.Bottom, Height = 94, Padding = new Padding(0, 12, 0, 0) };
        playHost.Controls.Add(playCard);

        Controls.Add(subTabs);
        Controls.Add(playHost);
        HelpBanner.Add(this, null, "client", () => ShowHelp("tutorial"));
        VisibleChanged += (_, _) =>
        {
            if (Visible) RefreshStatus();
        };

        context.GameFolderChanged += OnGameFolderChanged;
        context.GameDataChanged += RefreshStatus;
        context.ServersChanged += OnServersChanged;
        FillServers();
        RefreshStatus();
        HelpHosts.Register(HelpKey, this);
    }

    // Right column of the Play page: who plays (Pilot), whether the game is ready (Game) and the plugin (Quieter plugin),
    // stacked so the things PLAY needs sit right above it.
    private Control BuildSideColumn(ToolTip tip)
    {
        // ---- Pilot: the name the other players see.
        playerName = new ThemedTextBox
        {
            Text = context.Settings.PlayerName,
            MaxLength = 24,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(3, 4, 3, 3)
        };
        playerName.TextChanged += (_, _) =>
        {
            context.Settings.PlayerName = playerName.Text.Trim();
            context.SaveSettings();
        };
        tip.SetToolTip(playerName, L.T("The name the other players see. Empty = the name of your Steam account."));
        steamAccountLabel = new EllipsisLabel { Dock = DockStyle.Fill };
        Ui.SetRole(steamAccountLabel, TextRole.Muted);
        HelpButton nameHelp = Ui.Help(L.T("% Info The name the other players see. Empty = the name of your Steam account.\n% Lock Your account on each server is your **Steam account** (without Steam, the username you log in with): changing this name keeps your pilot and your planes.\n[Your pilot in the help](#pilot)"),
            L.T("Player name"));
        nameHelp.Margin = new Padding(6, 6, 3, 3);
        TableLayoutPanel pilotTable = Ui.Table(3);
        pilotTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pilotTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pilotTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Ui.AddRow(pilotTable, Ui.Note(L.T("Name:")), playerName, nameHelp);
        Ui.AddRow(pilotTable, null, steamAccountLabel);
        pilotTable.SetColumnSpan(steamAccountLabel, 2);
        Card pilotCard = HelpIds.Mark(Ui.Group(L.T("Pilot"), pilotTable), "pilot");

        // ---- Game: is it there, the right build, Steam, folder and language.
        gamePill = new StatusPill();
        gameNote = SideNote();
        steamPill = new StatusPill();
        steamNote = SideNote();
        openSteamButton = Ui.Button(L.T("Open Steam"), (_, _) => OpenSteam());
        openSteamButton.Anchor = AnchorStyles.Right;
        folderLabel = new EllipsisLabel { Dock = DockStyle.Fill };
        Ui.SetRole(folderLabel, TextRole.Muted);
        languageLabel = Ui.Text("");
        ThemedButton changeFolder = Ui.Quiet(L.T("Change..."), (_, _) => context.OpenSettingsTab?.Invoke());
        ThemedButton changeLanguage = Ui.Quiet(L.T("Change..."), (_, _) => context.OpenSettingsTab?.Invoke());
        changeFolder.Anchor = changeLanguage.Anchor = AnchorStyles.Right;
        tip.SetToolTip(changeFolder, L.T("The game folder is chosen in Settings."));
        tip.SetToolTip(changeLanguage, L.T("The game language is chosen in Settings."));

        downloadButton = Ui.Primary(L.T("Download the game with Steam"), (_, _) => OpenDownload());
        tip.SetToolTip(downloadButton, L.T("Opens the guided download of the game."));
        downloadRow = Ui.Flow(downloadButton);
        downloadRow.Margin = new Padding(0, 8, 0, 0);

        TableLayoutPanel gameTable = Ui.Table(3);
        gameTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        gameTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        gameTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        HelpButton gameHelp = Ui.Help(L.F("% Folder **Folder**: where the game is. The launcher finds Steam's own download; **Change...** picks another one.\n% Check **Game**: it has to be the build {0}. **Download the game with Steam** opens a guided download.\n% Play **Steam** has to be running to sign in with your Steam account. Without it, the game asks for a username and password (the Quieter plugin does that).\n% Globe **Language**: the language of the game, chosen in Settings.\n[The game in the help](#game)", LauncherInfo.ExpectedGameBuild),
            L.T("The game"));
        gameHelp.Anchor = AnchorStyles.Right;
        Ui.AddRow(gameTable, Ui.Note(L.T("Game:")), gamePill, gameHelp);
        Ui.AddRow(gameTable, null, gameNote);
        gameTable.SetColumnSpan(gameNote, 2);
        Ui.AddRow(gameTable, Ui.Note(L.T("Steam:")), steamPill, openSteamButton);
        Ui.AddRow(gameTable, null, steamNote);
        gameTable.SetColumnSpan(steamNote, 2);
        Ui.AddRow(gameTable, Ui.Note(L.T("Folder:")), folderLabel, changeFolder);
        Ui.AddRow(gameTable, Ui.Note(L.T("Language:")), languageLabel, changeLanguage);
        Ui.AddRow(gameTable, downloadRow);
        gameTable.SetColumnSpan(downloadRow, 3);
        Card gameCard = HelpIds.Mark(Ui.Group(L.T("Game"), gameTable), "game");

        // ---- Quieter plugin: what it is goes behind the "?".
        pluginPill = new StatusPill();
        pluginNote = SideNote();
        installPluginButton = Ui.Button(L.T("Install plugin"), (_, _) => InstallPlugin());
        configurePluginButton = Ui.Button(L.T("Configure"));
        tip.SetToolTip(configurePluginButton, L.T("Opens the Quieter options: each fix and the logs."));
        HelpButton pluginHelp = Ui.Help(L.T("A small mod (BepInEx) that runs inside your own game. **PLAY** installs it, or updates it, by itself; **Configure** opens every option.\n## What it gives you\n% Shield **Game bug fixes**: the numbers of the death window, class abilities (damage clouds, shields, poison, bash) and dropping cargo items into the world.\n% Lock **Login without Steam**, with the game's username and password screen.\n% Play **The music of each place**: title, Rebel City, open world, dungeons and boss fights.\n% People **Squad markers** at any distance, squad power levels and your **sale stall** (F6).\n% Folder **Storage shortcuts**: right-click moves an item, the scrap key recycles the storage's junk.\n% Eye **What the server asks for**: enemy size, tint and engine plumes, shots and skills in the Nexus when the host allows them, and the pre-release planes **Big Bird** and **Angler**.\n% Star **The island mission** (Meowza) and **GIFs**: a clip of your death, or with the Capture GIF key.\n% Info Quieter logs, the chat word filter, and abuse reports that go to the host.\n> **Without it** the game still opens and plays through Steam, with those bugs. A server does not need it.\n[The plugin in the help](#plugin)"),
            L.T("Quieter plugin"));
        pluginHelp.Anchor = AnchorStyles.Right;
        TableLayoutPanel pluginTable = Ui.Table(2);
        pluginTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pluginTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Ui.AddRow(pluginTable, pluginPill, pluginHelp);
        Ui.AddRow(pluginTable, pluginNote);
        pluginTable.SetColumnSpan(pluginNote, 2);
        Control pluginButtons = Ui.Flow(installPluginButton, configurePluginButton);
        pluginButtons.Margin = new Padding(0, 4, 0, 0);
        Ui.AddRow(pluginTable, pluginButtons);
        pluginTable.SetColumnSpan(pluginButtons, 2);
        Card pluginCard = HelpIds.Mark(Ui.Group(L.T("Quieter plugin"), pluginTable), "plugin");

        var stack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(stack, pilotCard);
        Ui.AddRow(stack, gameCard);
        Ui.AddRow(stack, pluginCard);
        var column = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, Padding = Padding.Empty };
        column.Controls.Add(stack);
        return column;
    }

    // The right column takes about a third of a wide window (SideWidth to MaxSideWidth), so the list does not get it all.
    private void FitSideColumn(TableLayoutPanel layout)
    {
        float scale = DeviceDpi / 96f;
        float width = Math.Clamp(layout.ClientSize.Width * 0.3f, SideWidth * scale, MaxSideWidth * scale);
        ColumnStyle style = layout.ColumnStyles[1];
        if (Math.Abs(style.Width - width) <= 1f) return;
        style.Width = width;
        var noteSize = new Size((int)(width - 60 * scale), 0);
        foreach (Label note in new[] { gameNote, steamNote, pluginNote }) note.MaximumSize = noteSize;
    }

    // Gray line under a row of the right column; it wraps inside the column and takes no room while it is empty.
    private static Label SideNote()
    {
        Label label = Ui.Note("");
        label.MaximumSize = new Size(SideWidth - 60, 0);
        label.Margin = new Padding(3, 0, 3, 4);
        label.Visible = false;
        return label;
    }

    private static void SetSideNote(Label label, string text, TextRole role)
    {
        Ui.SetStatus(label, text, role);
        bool shown = text.Length > 0;
        if (label.Visible != shown) label.Visible = shown;
    }

    private void OnGameFolderChanged()
    {
        nextPluginCheck = DateTime.MinValue;
        RefreshStatus();
    }

    // Called once per second by the main window.
    public void RefreshStatus()
    {
        if (!Visible) return;
        string folder = context.GameFolder;
        bool hasGame = GameInstall.HasGame(folder);
        int? gameId = hasGame ? context.Game.FindRunningId(folder) : null;

        string folderText = folder.Length > 0 ? folder : L.T("(not chosen)");
        if (folderLabel.Text != folderText)
        {
            folderLabel.Text = folderText;
            context.ToolTip.SetToolTip(folderLabel, folderText);
        }

        bool wrongBuild = false;
        if (!hasGame)
        {
            gamePill.Set(L.T("Not found"), TextRole.Bad);
            SetSideNote(gameNote, L.T("Steambirds.exe was not found in this folder. Use \"Download the game with Steam\" below."), TextRole.Muted);
        }
        else
        {
            string build = GameInstall.ReadBuildId(folder);
            wrongBuild = build.Length > 0 && build != LauncherInfo.ExpectedGameBuild;
            gamePill.Set(L.F("Build {0}", build.Length > 0 ? build : L.T("unknown")), wrongBuild ? TextRole.Warn : TextRole.Good);
            string note = wrongBuild ? L.F("(the server was made for {0})", LauncherInfo.ExpectedGameBuild) : "";
            if (gameId.HasValue) note += (note.Length > 0 ? " " : "") + L.F("game open (process {0})", gameId.Value);
            SetSideNote(gameNote, note, TextRole.Muted);
        }
        // The download is only offered while the game is missing or is not the build the server was made for.
        bool offerDownload = !hasGame || wrongBuild;
        if (downloadRow.Visible != offerDownload) downloadRow.Visible = offerDownload;

        string locale = context.Settings.GameLocale;
        GameConfig.Locale? chosen = context.GameData.Locales.FirstOrDefault(l => l.Id == locale);
        string languageText = locale.Length == 0 ? L.T("chosen in the game") : (chosen?.ToString() ?? locale);
        if (languageLabel.Text != languageText) languageLabel.Text = languageText;

        bool steam = GameProcess.IsSteamRunning();
        steamPill.Set(steam ? L.T("open") : L.T("closed"), steam ? TextRole.Good : TextRole.Warn);
        SetSideNote(steamNote, steam ? "" : L.T("The game will ask for a username and password."), TextRole.Muted);
        if (openSteamButton.Visible == steam) openSteamButton.Visible = !steam;

        SteamAccount? account = SteamAccount.Current();
        string steamText = account == null
            ? L.T("Steam account: not found on this PC")
            : L.F("Steam account: {0} (ID {1}){2}", account.PersonaName.Length > 0 ? account.PersonaName : account.AccountName, account.SteamIdText,
                account.LoggedIn ? "" : " — " + L.T("last used, Steam is closed"));
        if (steamAccountLabel.Text != steamText)
        {
            steamAccountLabel.Text = steamText;
            context.ToolTip.SetToolTip(steamAccountLabel, steamText);
        }
        string placeholder = account != null && account.PersonaName.Length > 0 ? account.PersonaName : L.T("Steam name");
        if (playerName.PlaceholderText != placeholder) playerName.PlaceholderText = placeholder;

        if (DateTime.UtcNow >= nextPluginCheck)
        {
            nextPluginCheck = DateTime.UtcNow.AddSeconds(5);
            RefreshPlugin(folder, gameId.HasValue);
        }
        quieterSettings.RefreshState();

        UpdateThisPcRow();
        UpdateTarget();

        // What stops Play, in one line next to it.
        string hint = "";
        TextRole hintRole = TextRole.Muted;
        if (!hasGame)
        {
            hint = L.T("Game not found: see the Game card on the right.");
            hintRole = TextRole.Bad;
        }
        else
        {
            // Who the others will see: the name of the Pilot card, else the Steam name (the game uses it by itself).
            string pilot = context.Settings.PlayerName.Length > 0 ? context.Settings.PlayerName : account?.PersonaName ?? "";
            if (pilot.Length > 0) hint = L.F("Playing as {0}.", pilot);
        }
        Ui.SetStatus(hintLabel, hint, hintRole);

        // Search by itself every minute while this tab is on screen.
        if (context.Settings.AutoSearch && Visible && !context.Searching && DateTime.UtcNow - context.LastSearch > TimeSpan.FromSeconds(60))
            _ = context.SearchServersAsync();

        playButton.Enabled = !launching && hasGame && !gameId.HasValue;
        string playText = gameId.HasValue ? L.T("GAME OPEN") : launching ? L.T("OPENING...") : L.T("PLAY");
        if (playButton.Text != playText) playButton.Text = playText;
        RefreshServerButtons();
    }

    private void RefreshPlugin(string folder, bool gameRunning)
    {
        PluginInfo.Report report = PluginInfo.Check(folder);
        configurePluginButton.Visible = report.State != PluginInfo.Status.NoGame;
        string bundled = report.BundledVersion.Length > 0 ? report.BundledVersion : "?";
        switch (report.State)
        {
            case PluginInfo.Status.NoGame:
                pluginPill.Set("—", TextRole.Muted);
                SetSideNote(pluginNote, "", TextRole.Muted);
                installPluginButton.Visible = false;
                break;
            case PluginInfo.Status.NoBepInEx:
                pluginPill.Set(L.T("BepInEx missing"), TextRole.Warn);
                SetSideNote(pluginNote, L.T("BepInEx is not installed in the game: it runs without the plugin, but without its fixes."), TextRole.Muted);
                installPluginButton.Visible = false;
                break;
            case PluginInfo.Status.NotInstalled:
                pluginPill.Set(L.T("Not installed"), TextRole.Warn);
                SetSideNote(pluginNote, report.HasBundled ? L.F("The launcher has version {0}: PLAY installs it by itself.", bundled) : L.T("The launcher's plugin folder is empty."), TextRole.Muted);
                installPluginButton.Text = L.T("Install plugin");
                installPluginButton.Visible = report.HasBundled;
                break;
            case PluginInfo.Status.SameAsBundled:
                pluginPill.Set(L.F("Installed · {0}", VersionOrUnknown(report.InstalledVersion)), TextRole.Good);
                SetSideNote(pluginNote, L.T("Up to date: the same as the launcher's."), TextRole.Muted);
                installPluginButton.Visible = false;
                break;
            case PluginInfo.Status.DifferentFromBundled when PluginInfo.BundledIsNewer(report):
                pluginPill.Set(L.T("Update available"), TextRole.Warn);
                SetSideNote(pluginNote, L.F("Version {0} installed; the launcher has {1}. PLAY updates it by itself.", VersionOrUnknown(report.InstalledVersion), bundled), TextRole.Muted);
                installPluginButton.Text = L.T("Update plugin");
                installPluginButton.Visible = true;
                break;
            case PluginInfo.Status.DifferentFromBundled:
                // The same version or a newer one (a build copied by Build plugin.ps1): PLAY keeps it.
                pluginPill.Set(L.F("Installed · {0}", VersionOrUnknown(report.InstalledVersion)), TextRole.Good);
                SetSideNote(pluginNote, L.F("Not the launcher's build ({0}): PLAY keeps it.", bundled), TextRole.Muted);
                installPluginButton.Text = L.T("Use the launcher's");
                installPluginButton.Visible = true;
                break;
            case PluginInfo.Status.InstalledNoBundle:
                pluginPill.Set(L.F("Installed · {0}", VersionOrUnknown(report.InstalledVersion)), TextRole.Good);
                SetSideNote(pluginNote, "", TextRole.Muted);
                installPluginButton.Visible = false;
                break;
        }
        installPluginButton.Enabled = !gameRunning;
    }

    private static string VersionOrUnknown(string version) => version.Length > 0 ? version : L.T("unknown");

    // ------------------------------------------------------------------ actions

    private void OpenDownload()
    {
        using var form = new SetupForm(context, firstRun: false, startAtDownload: true);
        form.ShowDialog(FindForm());
        nextPluginCheck = DateTime.MinValue;
        RefreshStatus();
    }

    private async Task PlayAsync()
    {
        if (launching) return;
        string folder = context.GameFolder;
        if (!GameInstall.HasGame(folder))
        {
            if (Ui.Confirm(FindForm(), L.F("Steambirds.exe was not found in:\n{0}\n\nDownload the game with Steam now?", folder))) OpenDownload();
            return;
        }
        if (context.Game.IsRunningNow(folder))
        {
            Ui.ShowInfo(FindForm(), L.T("The game is already open."));
            return;
        }
        bool steam = GameProcess.IsSteamRunning();
        if (!steam)
            context.ClientNotice(L.T("Steam is closed: the game will ask for a username and password."));

        // The plugin of the launcher goes into the game first when the game has none or an older one.
        PluginInfo.Report plugin = PluginInfo.Check(folder);
        if (PluginInfo.PlayInstalls(plugin))
        {
            string? failure = TryInstallPlugin(folder);
            if (failure == null)
            {
                context.ClientNotice(plugin.State == PluginInfo.Status.NotInstalled
                    ? L.F("Quieter plugin {0} installed in the game", plugin.BundledVersion)
                    : L.F("Quieter plugin updated: {0} -> {1}", VersionOrUnknown(plugin.InstalledVersion), plugin.BundledVersion));
                plugin = PluginInfo.Check(folder);
                RefreshStatus();
            }
            else
            {
                context.ClientNotice(L.F("could not update the Quieter plugin: {0}", failure));
                if (plugin.State == PluginInfo.Status.DifferentFromBundled &&
                    !Ui.Confirm(FindForm(), L.F("Could not update the Quieter plugin:\n{0}\n\nOpen the game with version {1}?", failure, VersionOrUnknown(plugin.InstalledVersion))))
                    return;
            }
        }

        // Without the plugin the client is missing things the server counts on (the radar that marks every player and the island
        // mission, for example): a player without it does not know why they are not there.
        if (plugin.State is PluginInfo.Status.NotInstalled or PluginInfo.Status.NoBepInEx)
        {
            string how = plugin.State == PluginInfo.Status.NotInstalled
                ? L.T("Click \"Install plugin\" on this tab first.")
                : L.T("Run SteambirdsGameFiles.exe once to install BepInEx and the plugin.");
            string ask = steam
                ? L.F("The Steambirds Quieter plugin is not installed in the game. Without it some client bugs stay (the death window, the cargo drop, the music) and the radar and the island mission stay as this build ships them.\n\n{0}\n\nOpen the game anyway?", how)
                : L.F("Steam is closed, so the game logs in with a username and password. That needs the Steambirds Quieter plugin, which is not installed.\n\n{0}\n\nOpen the game anyway?", how);
            if (!Ui.Confirm(FindForm(), ask))
                return;
        }

        launching = true;
        RefreshStatus();
        try
        {
            FoundServer? chosen = context.SelectedServer;
            GameTarget? target = chosen == null ? await PrepareThisPcAsync() : await PrepareOtherPcAsync(chosen);
            if (target == null) return;

            string locale = context.Settings.GameLocale;
            int processId = context.Game.Launch(folder, locale, target);
            context.PlayingTarget = target;
            context.Presence.Refresh();
            context.ClientNotice(L.F("game open (process {0}): OZY_URL={1} Steambirds.exe {2}", processId, target.OzyUrl, GameProcess.Arguments(locale, target)));
            string who = target.PlayerName ?? L.T("(name of the account)");
            context.ClientNotice(target.IsThisPc
                ? L.F("joining the server of this PC as {0}", who)
                : L.F("joining {0} ({1}:{2}) as {3}", target.ServerName, target.Host, target.HttpPort, who));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not open the game: {0}", e.Message));
        }
        finally
        {
            launching = false;
            RefreshStatus();
        }
    }

    // This PC: the server must be up before the game opens (the launcher's, or one started outside it).
    private async Task<GameTarget?> PrepareThisPcAsync()
    {
        if (!await EnsureServerAsync()) return null;

        ServerNetworkFile local = ServerNetworkFile.Read();
        ServerBrowser.ProbeResult probe = await ServerBrowser.ProbeAsync("localhost", local.HttpPort, 2500, CancellationToken.None);
        string name = context.EffectivePlayerName();
        bool sendsName = probe.Server != null && probe.Server.AcceptsPlayerName && name.Length > 0;
        if (probe.Server != null && !probe.Server.AcceptsPlayerName)
            context.ClientNotice(L.T("the server of this PC is an older version: it does not take the player name (the name comes from the account)"));
        return new GameTarget
        {
            IsThisPc = true,
            Host = "localhost",
            HttpPort = local.HttpPort,
            NexusPort = probe.Server != null && probe.Server.NexusPort > 0 ? probe.Server.NexusPort : local.NexusPort,
            PlayerName = sendsName ? name : null,
            ServerName = local.ServerName
        };
    }

    // Another PC: checks that it answers (and if it takes the player name) right before opening the game.
    private async Task<GameTarget?> PrepareOtherPcAsync(FoundServer chosen)
    {
        context.ClientNotice(L.F("checking {0} ({1})...", chosen.Name, chosen.Address));
        ServerBrowser.ProbeResult probe = await ServerBrowser.ProbeAsync(chosen.Host, chosen.HttpPort, 5000, CancellationToken.None);
        FoundServer server = chosen;
        if (probe.Server == null)
        {
            context.ClientNotice(probe.Error);
            if (!Ui.Confirm(FindForm(), probe.Error + "\n\n" + L.T("Open the game anyway?") + "\n\n" + ConnectionHints())) return null;
        }
        else
        {
            server = probe.Server;
            if (chosen.Network.Length > 0) server.Network = chosen.Network;
            context.UpdateServer(server);
            if (server.MaxPlayers > 0 && server.Players >= server.MaxPlayers &&
                !Ui.Confirm(FindForm(), L.F("{0} is full ({1}/{2} players). Open the game anyway?", server.Name, server.Players, server.MaxPlayers)))
                return null;
        }

        string name = context.EffectivePlayerName();
        return new GameTarget
        {
            IsThisPc = false,
            Host = server.Host,
            HttpPort = server.HttpPort,
            PlayerName = server.AcceptsPlayerName && name.Length > 0 ? name : null,
            ServerName = server.Name
        };
    }

    // The game logs in on the server of this PC: it must be up before the game opens.
    private async Task<bool> EnsureServerAsync()
    {
        if (context.Server.State == ServerState.Running) return true;
        if (!context.Server.IsActive && NetworkCheck.AnyServerListening())
        {
            context.ClientNotice(L.T("using the server already running on this PC (outside the launcher)"));
            return true;
        }

        if (!context.Server.IsActive)
        {
            if (!context.Settings.StartServerWithGame)
                return Ui.Confirm(FindForm(), L.T("The server of this PC is not running, and the game will not be able to log in.\n\nOpen the game anyway?"));
            context.ClientNotice(L.T("starting the server of this PC before the game..."));
            if (!context.StartServer()) return false;
        }

        context.ClientNotice(L.T("waiting for the server to be ready..."));
        if (await context.WaitForServerReady(30000)) return true;
        if (!context.Server.IsActive)
        {
            Ui.ShowError(FindForm(), L.T("The server closed while starting. See the console of the Server tab."));
            return false;
        }
        return Ui.Confirm(FindForm(), L.T("The server has not said it is ready yet. Open the game anyway?"));
    }

    private void OpenSteam()
    {
        try
        {
            GameProcess.OpenSteam();
            context.ClientNotice(L.T("opening Steam..."));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not open Steam: {0}", e.Message));
        }
    }

    // The Install / Update button.
    private void InstallPlugin()
    {
        string folder = context.GameFolder;
        if (context.Game.IsRunningNow(folder))
        {
            Ui.ShowError(FindForm(), L.T("Close the game before installing the plugin (the file is in use while the game runs)."));
            return;
        }
        string? failure = TryInstallPlugin(folder);
        if (failure != null) Ui.ShowError(FindForm(), failure);
        else context.ClientNotice(L.F("plugin copied to {0}", GameInstall.InstalledPluginPath(folder)));
        RefreshStatus();
    }

    // Copies the launcher's plugin into the game. Null when it worked, else why it did not.
    private string? TryInstallPlugin(string folder)
    {
        nextPluginCheck = DateTime.MinValue;
        try
        {
            PluginInfo.Install(folder);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return L.F("No permission to write to:\n{0}\n\nOpen the launcher as administrator and try again.", GameInstall.InstalledPluginPath(folder));
        }
        catch (Exception e)
        {
            return L.F("Could not install the plugin: {0}", e.Message);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            context.GameFolderChanged -= OnGameFolderChanged;
            context.GameDataChanged -= RefreshStatus;
            context.ServersChanged -= OnServersChanged;
            DisposeServerList();
        }
        base.Dispose(disposing);
    }
}
