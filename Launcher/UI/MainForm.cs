using System.Text.Json;
using SteambirdsLauncher.Controller;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// Main window: a header with two big buttons, PLAY and CREATE, the Settings tab at the right end and the state of the server and of
// the game. Nothing but the welcome page is built when the launcher opens:
//   PLAY   builds the Client and Server tabs (and the button gives its place to them);
//   CREATE builds the editors (Map editor, Room editor, Enemy AI, Formation) and the Units page of Settings, in the same way.
// A group that was built never goes back to a button until the launcher is opened again. Tabs are found by key ("client", "server", "map", "room", "ai",
// "formation", "settings"), never by position, because which of them exist depends on what was clicked.
// Dropping a .json anywhere on the window opens the editor that file belongs to (map, room, formation or AI).
// Changing the launcher language builds the loaded tabs again; the server, the game and the consoles keep running
// (they live in LauncherContext).
internal sealed partial class MainForm : Form
{
    private readonly LauncherContext context;
    private readonly System.Windows.Forms.Timer refreshTimer;
    private readonly string? settingsWarning;
    private string? languageWarning;
    private MainNav? nav;
    private bool playLoaded;
    private bool createLoaded;
    private bool offerUpdateWhenReady;
    private ClientTab? clientTab;
    private WelcomePage? welcomePage;

    // The map editor keeps its map (and the undo history) when the launcher builds the tabs again (new language).
    private MapEditorTab? editorTab;
    private MapSession? editorSession;

    // The Room editor tab, kept only to select a dungeon in it (the files are the state).
    private RoomEditorTab? roomEditorTab;

    // The Enemy AI tab keeps its files (and what is not saved yet) in the same way.
    private readonly AiStore aiStore = new AiStore(LauncherPaths.AiFolder);
    private AiTab? aiTab;
    private FormationTab? formationTab;
    private bool aiStoreLoaded;

    // And the formations: building the Formation tab again (another language) keeps the ones that are not saved.
    private readonly FormationStore formationStore = new FormationStore(LauncherPaths.AiFolder);

    // Every control accepts a file drop. A drop only reaches the control under the cursor, so each new control is added here.
    private readonly HashSet<Control> dropWatched = new HashSet<Control>();

    public MainForm()
    {
        LauncherSettings settings = LauncherSettings.Load(out settingsWarning);
        if (string.IsNullOrWhiteSpace(settings.GameFolder)) settings.GameFolder = GameInstall.DetectFolder();
        L.Load(settings.Language, out languageWarning);
        Theme.Set(settings.DarkTheme);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = LauncherInfo.Title + "  " + LauncherInfo.Version;
        MinimumSize = new Size(1000, 660);
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        }
        catch
        {
            // Default icon.
        }

        PerfLog.Mark("MainForm: settings read");
        context = PerfLog.Time("LauncherContext", () => new LauncherContext(this, settings));
        context.UpdateCheckChanged += OnUpdateCheckChanged;
        LayoutMemory.Attach(settings, context.SaveSettings);
        EditorPrefs.Attach(settings, context.SaveSettings);

        // No game, or its files were never set up: the setup window runs before the main window opens.
        if (SetupForm.IsNeeded(settings.GameFolder))
        {
            using var setup = new SetupForm(context, firstRun: true);
            setup.ShowDialog();
            // The language can be picked there.
            L.Load(settings.Language, out languageWarning);
        }
        context.StartGameData();
        context.OpenSettingsTab = () => nav?.Select("settings");
        HelpHosts.Opener = OpenForHelp;
        context.AiCreditsChanged = ApplyAiCredits;

        PerfLog.Time("BuildTabs (welcome and Settings)", () => BuildTabs(null));
        if (settings.PlayOnStart) LoadPlay();
        ResumeLayout(false);
        PerformLayout();

        RestoreWindow();
        if (PerfLog.Enabled) HideSelfTestWindow();
        Theme.AttachWindow(this);
        SetUpController();

        refreshTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        refreshTimer.Tick += (_, _) => RefreshStatus();
        refreshTimer.Start();
        RefreshStatus();

        context.ClientNotice(L.F("launcher {0} in {1}", LauncherInfo.Version, LauncherPaths.BaseFolder));
        context.ClientNotice(L.T("this console shows the new lines of the BepInEx LogOutput.log and of the Unity Player.log while the game runs"));
        context.ServerNotice(L.F("server: {0}", LauncherPaths.ServerExe) + (File.Exists(LauncherPaths.ServerExe) ? "" : " " + L.T("(NOT FOUND: run Build launcher.ps1)")));
        context.ServerNotice(L.F("server data (maps, settings, accounts): {0}", LauncherPaths.ServerFolder));
        if (LauncherPaths.HasDataFolder)
        {
            context.ClientNotice(L.F("Data folder: {0}", LauncherPaths.DataFolder));
            // Nothing is copied from an older install by itself: say where the old files are, so a missing account is not a mystery.
            string oldAccounts = Path.Combine(LauncherPaths.ServerProgramFolder, "accounts");
            if (Directory.Exists(oldAccounts) && !Directory.Exists(AccountStore.AccountsFolder))
                context.ServerNotice(L.F("Player files from an older install are still in {0} and are not used with a data folder: copy them into {1} (accounts, maps and the settings), or restore a RecompLauncher backup.", LauncherPaths.ServerProgramFolder, LauncherPaths.ServerFolder));
        }

        Shown += async (_, _) =>
        {
            PerfLog.Mark("window shown");
            context.WhenGameDataRead(() =>
            {
                if (!context.GameData.Loaded) context.ClientNotice(L.F("game data not read ({0}): the lists of classes, currencies and game languages use the built-in values", context.GameData.Error));
            });
            if (PerfLog.Enabled)
            {
                BeginInvoke(new Action(RunStartupSelfTest));
                return;
            }
            if (settingsWarning != null) Ui.ShowError(this, settingsWarning);
            if (languageWarning != null) Ui.ShowError(this, languageWarning);
            if (SteambirdsShared.ReleaseContent.TakeNotice(LauncherPaths.ServerFolder) is { } update)
                Ui.ShowInfo(this, L.F("The new version brought its maps, rooms, enemy AI and loot tables up to date.\n\nA copy of each file it replaced or removed that differed from the release ({0}) is in:\n{1}", update.Files, update.Folder));
            if (!File.Exists(LauncherPaths.ServerExe))
                Ui.ShowError(this, L.F("The server folder was not found next to the launcher:\n{0}\n\nRun \"Build launcher.ps1\" in the project folder to build the full launcher.", LauncherPaths.ServerExe));
            if (!SelfUpdate.RunsUnderRecompLauncher)
            {
                offerUpdateWhenReady = settings.CheckForUpdates;
                await context.CheckForUpdates();
            }
        };
        FormClosing += HandleClosing;
        WatchFileDrops(this);
    }

    // ------------------------------------------------------------------ game controller

    private ControllerHost? pad;
    private ControllerHintBar? padHints;

    // What the buttons do is written at the top of Controller\ControllerHost.cs.
    private void SetUpController()
    {
        padHints = new ControllerHintBar();
        Controls.Add(padHints);     // after the tabs, so it is behind them in z-order: docked first, and the tabs take what is left
        pad = new ControllerHost(this, new XInputSource(), new PostedKeys())
        {
            Enabled = () => context.Settings.ControllerNavigation,
            ChangeTab = step => nav?.SelectRelative(step),
            Primary = PadPrimary
        };
        pad.StateChanged += RefreshPadHints;
        pad.Start();
        FormClosed += (_, _) => pad.Dispose();
        RefreshPadHints();
    }

    // The strip of button hints: after a controller was used, or always when RecompLauncher started the launcher in Big Picture mode.
    private void RefreshPadHints()
    {
        if (padHints == null || pad == null) return;
        bool show = context.Settings.ControllerNavigation && (ControllerHost.BigPicture || (pad.Connected && pad.Used));
        if (padHints.Visible != show) padHints.Visible = show;
        else if (show) padHints.Invalidate();       // the theme may have changed
    }

    // Start: open PLAY, then the Client tab, then press Play.
    private void PadPrimary()
    {
        if (nav == null) return;
        if (!playLoaded)
        {
            LoadPlay();
            return;
        }
        if (nav.SelectedKey != "client")
        {
            nav.Select("client");
            return;
        }
        clientTab?.PressPlay();
    }

    // Builds (or builds again) the header in the current language: the welcome page, then for each group its tabs when it was loaded and its button when
    // it was not. `selectedKey` is the tab to open again (null: the welcome page).
    private void BuildTabs(string? selectedKey)
    {
        MainNav? old = nav;
        SuspendLayout();
        try
        {
            var newNav = new MainNav { Dock = DockStyle.Fill, Version = LauncherInfo.Version };
            welcomePage = new WelcomePage(LoadPlay, LoadCreate, () => context.CheckForUpdates()) { Dock = DockStyle.Fill };
            newNav.AddWelcome(welcomePage);

            if (playLoaded) newNav.AddPages(PlayPages());
            else newNav.AddGroupButton("play", L.T("PLAY"), primary: true, LoadPlay);
            if (createLoaded) newNav.AddPages(CreatePages(), dividerBefore: true);
            else newNav.AddGroupButton("create", L.T("CREATE"), primary: false, LoadCreate, dividerBefore: true);

            newNav.AddPage("settings", L.T("Settings"), new LazyPage(() => settingsTab = new SettingsTab(context, OnLanguageChanged)), MainNav.Side.Right, icon: Icons.Settings);
            newNav.Select(selectedKey != null && newNav.Has(selectedKey) ? selectedKey : "welcome");
            newNav.SetStatus(0, "", "", TextRole.Muted);
            newNav.ShowPills = playLoaded;

            Controls.Add(newNav);
            newNav.BringToFront();
            nav = newNav;
            if (old != null)
            {
                Controls.Remove(old);
                old.Dispose();
            }
        }
        finally
        {
            ResumeLayout(true);
        }
        Text = LauncherInfo.Title + "  " + LauncherInfo.Version;
        RefreshUpdateOffer();
        RefreshStatus();
    }

    // A newer release, on the welcome page, and one question the first time the startup check finds one.
    private void OnUpdateCheckChanged()
    {
        RefreshUpdateOffer();
        if (context.UpdateCheckRunning || !offerUpdateWhenReady) return;
        offerUpdateWhenReady = false;
        if (!context.Settings.CheckForUpdates) return;
        if (SelfUpdate.WhyBlocked() != SelfUpdate.BlockReason.None) return;
        if (context.UpdateCheck is not { UpdateAvailable: true, Release: { } release }) return;
        BeginInvoke(new Action(async () => await UpdateSession.Run(this, context, release)));
    }

    private void RefreshUpdateOffer()
    {
        if (welcomePage == null) return;
        SelfUpdate.Release? release = context.UpdateCheck?.Release;
        bool updateWaiting = context.UpdateCheck is { UpdateAvailable: true };
        string block = updateWaiting || SelfUpdate.RunsUnderRecompLauncher
            ? SelfUpdate.BlockText(SelfUpdate.WhyBlocked())
            : "";
        bool canInstall = UpdateText.CanInstall(context.UpdateCheckRunning, context.UpdateCheck);
        welcomePage.ApplyUpdate(new UpdateOffer
        {
            Headline = UpdateText.Headline(context.UpdateCheckRunning, context.UpdateCheck),
            Block = block,
            Checking = context.UpdateCheckRunning,
            CanCheck = !context.UpdateCheckRunning && !SelfUpdate.RunsUnderRecompLauncher,
            CanInstall = canInstall,
            Install = canInstall && release != null ? () => UpdateSession.Run(this, context, release) : null,
            PageUrl = release?.PageUrl ?? LauncherInfo.ReleasesUrl,
            RemoteVersion = release?.Version ?? "",
            RemoteNotes = release?.Body ?? ""
        });
    }

    // The update already asked about maps, AI and formations that are not saved. Closing then must not ask again.
    public bool ConfirmSavedForUpdate()
    {
        if (editorTab != null && !editorTab.ConfirmDiscard()) return false;
        return UnsavedFilesForm.ConfirmClose(this, aiTab, formationTab);
    }

    public void CloseForUpdate()
    {
        closingForUpdate = true;
        Close();
    }

    // ------------------------------------------------------------------ the two groups

    // PLAY: the Client and Server tabs. The Client tab is the one shown first, so it is made now; the Server tab (the console and fifteen
    // pages) is made when it is first opened.
    private List<MainNav.NavPage> PlayPages()
    {
        clientTab = PerfLog.Time("Client tab", () => new ClientTab(context) { Dock = DockStyle.Fill });
        return new List<MainNav.NavPage>
        {
            new MainNav.NavPage("client", L.T("Client"), clientTab, Icons.Play),
            new MainNav.NavPage("server", L.T("Server"), new LazyPage(() => new ServerTab(context)), Icons.Server)
        };
    }

    // CREATE: the editors. Each tab is made when it is first opened (the map editor first, it is the one CREATE opens on), and what the tabs
    // use from each other is set here: the AI files (PrepareAi) and the calls that open a file in another editor, which make that editor first.
    private List<MainNav.NavPage> CreatePages()
    {
        // A tab of an earlier build is gone (the language changed): its place stays empty until the new one is made.
        editorTab = null;
        roomEditorTab = null;
        aiTab = null;
        formationTab = null;
        context.OpenAiTab = OpenAi;
        context.OpenAiState = OpenAiState;
        context.OpenFormationTab = OpenFormation;
        context.OpenMapInEditor = OpenMapInEditor;
        context.OpenRoomInMapEditor = OpenRoomInMapEditor;
        context.OpenRoomEditor = OpenRoomEditor;
        return new List<MainNav.NavPage>
        {
            new MainNav.NavPage("map", L.T("Map editor"), new LazyPage(() => PerfLog.Time("Map editor tab", BuildEditor)), Icons.MapEditor),
            new MainNav.NavPage("room", L.T("Room editor"), new LazyPage(() => PerfLog.Time("Room editor tab", BuildRoomEditor)), Icons.RoomEditor),
            new MainNav.NavPage("ai", L.T("Enemy AI"), new LazyPage(() => PerfLog.Time("Enemy AI tab", BuildAiTab)), Icons.EnemyAi),
            new MainNav.NavPage("formation", L.T("Formation"), new LazyPage(() => PerfLog.Time("Formation tab", BuildFormationTab)), Icons.Formation)
        };
    }

    // The AI files and what the editors ask them: read once, before the first editor that needs them (the map editor asks the AI store for
    // the list of AIs). A failure shows in the tab that needed it.
    private void PrepareAi()
    {
        if (aiStoreLoaded) return;
        PerfLog.Time("AI files", aiStore.Reload);
        aiStoreLoaded = true;
        EnemyAiEditors.Current = new AiEditorBridge(aiStore, OpenAiForType);
    }

    private void LoadPlay()
    {
        if (nav == null || playLoaded) return;
        playLoaded = true;
        // Build first, then swap once: a "LOADING..." paint here only flashed and made the header jump.
        nav.ReplaceButton("play", PerfLog.Time("PLAY", PlayPages));
        nav.ShowPills = true;
        RefreshStatus();
    }

    private void LoadCreate()
    {
        if (nav == null || createLoaded) return;
        createLoaded = true;
        Cursor = Cursors.WaitCursor;
        nav.SetButtonBusy("create", true);
        try
        {
            nav.ReplaceButton("create", PerfLog.Time("CREATE", CreatePages));
        }
        finally
        {
            Cursor = Cursors.Default;
        }
        context.SetCreateLoaded();
    }

    // The Enemy AI tab. Like the map editor, a failure here only shows in its own tab.
    private Control BuildAiTab()
    {
        try
        {
            PrepareAi();
            aiTab = new AiTab(context, aiStore) { Dock = DockStyle.Fill };
            return aiTab;
        }
        catch (Exception error)
        {
            aiTab = null;
            CrashLog.Report(error, showDialog: false);
            return new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                Tag = TextRole.Bad,
                Text = L.F("The Enemy AI tab could not open:\n\n{0}\n\nThe details were saved in {1}.", error.Message, LauncherPaths.ErrorLogFile)
            };
        }
    }

    // A file of server\ai was marked in Settings > Units (the file is already written).
    private void ApplyAiCredits(AiFileType type, string id, string? madeBy, bool? ready)
    {
        if (!aiStoreLoaded) return;
        if (type == AiFileType.Formation)
        {
            SteambirdsAi.FormationFile? formation = formationStore.Files.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (formation == null) return;
            if (madeBy != null) formation.MadeBy = madeBy;
            if (ready != null) formation.Ready = ready;
            return;
        }
        AiDoc? doc = aiStore.Find(type == AiFileType.Behavior ? AiKind.Behavior : AiKind.Brain, id);
        if (doc == null || doc.LoadError != null) return;
        if (madeBy != null) doc.Root["madeBy"] = madeBy;
        if (ready != null) doc.Root["ready"] = ready.Value;
        aiStore.RaiseChanged();
    }

    // Selects the Enemy AI tab (on one AI when its id is given).
    private void OpenAi(string? id)
    {
        if (nav == null || !nav.Has("ai")) return;
        nav.Select("ai");
        if (!string.IsNullOrWhiteSpace(id)) aiTab?.OpenBrain(id);
    }

    // Selects the Enemy AI tab on one state of an AI, with one of its sections open.
    private void OpenAiState(string id, string state, string section)
    {
        if (nav == null || !nav.Has("ai")) return;
        nav.Select("ai");
        aiTab?.OpenState(id, state, section);
    }

    // Selects the Formation tab (on one formation when its id is given).
    private void OpenFormation(string? id)
    {
        if (nav == null || !nav.Has("formation")) return;
        nav.Select("formation");
        if (!string.IsNullOrWhiteSpace(id)) formationTab?.ShowId(id);
    }

    // "Load unit in the AI editor" of the map editor: the Enemy AI tab with this unit type of the map already in the simulator
    // (an empty name just goes to the tab).
    private void OpenAiForType(string typeName, System.Text.Json.Nodes.JsonObject type, Action beforeChange, Action afterChange)
    {
        if (nav == null || !nav.Has("ai")) return;
        nav.Select("ai");
        if (typeName.Length > 0) aiTab?.OpenType(typeName, type, beforeChange, afterChange);
    }

    private Control BuildFormationTab()
    {
        try
        {
            PrepareAi();
            formationTab = new FormationTab(context, aiStore, formationStore) { Dock = DockStyle.Fill };
            return formationTab;
        }
        catch (Exception error)
        {
            formationTab = null;
            CrashLog.Report(error, showDialog: false);
            return new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                Tag = TextRole.Bad,
                Text = L.F("The Formation tab could not open:\n\n{0}\n\nThe details were saved in {1}.", error.Message, LauncherPaths.ErrorLogFile)
            };
        }
    }

    // The map editor is the newest part of the launcher. If it fails to open, the error goes to
    // logs\launcher-errors.txt and is shown inside its tab, but the Client, Server and Settings tabs still open.
    private Control BuildEditor()
    {
        try
        {
            PrepareAi();
            editorTab = new MapEditorTab(context, editorSession) { Dock = DockStyle.Fill };
            editorSession = editorTab.Session;
            return editorTab;
        }
        catch (Exception error)
        {
            editorTab = null;
            CrashLog.Report(error, showDialog: false);
            return new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                Tag = TextRole.Bad,
                Text = L.F("The map editor could not open:\n\n{0}\n\nThe details were saved in {1}.", error.Message, LauncherPaths.ErrorLogFile)
            };
        }
    }

    // The Room editor tab (the assets of the procedural dungeons). Like the other editors, a failure here only shows in its own tab.
    private Control BuildRoomEditor()
    {
        try
        {
            roomEditorTab = new RoomEditorTab(context) { Dock = DockStyle.Fill };
            return roomEditorTab;
        }
        catch (Exception error)
        {
            roomEditorTab = null;
            CrashLog.Report(error, showDialog: false);
            return new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                Tag = TextRole.Bad,
                Text = L.F("The Room editor tab could not open:\n\n{0}\n\nThe details were saved in {1}.", error.Message, LauncherPaths.ErrorLogFile)
            };
        }
    }

    // "Open in the Room editor" of the Server tab and of the previews: the Room editor tab on this dungeon.
    private void OpenRoomEditor(string dungeonFolder)
    {
        if (nav == null || !nav.Has("room")) return;
        nav.EnsureBuilt("room");
        if (roomEditorTab == null) return;
        roomEditorTab.OpenDungeon(dungeonFolder);
        nav.Select("room");
    }

    // "Edit..." and "New room" of the Room editor: the room opens in the Map editor tab, in room mode (it first asks about the changes the editor has not saved).
    private bool OpenRoomInMapEditor(Editor.MapDocument room)
    {
        if (nav == null || !nav.Has("map")) return false;
        nav.EnsureBuilt("map");
        if (editorTab == null) return false;
        if (!editorTab.OpenRoom(room)) return false;
        nav.Select("map");
        return true;
    }

    // "Open in the editor" of the Maps and dungeons page: the map editor tab with this map of the server loaded
    // (it first asks about the changes the editor has not saved).
    private void OpenMapInEditor(string mapId)
    {
        if (nav == null || !nav.Has("map")) return;
        nav.EnsureBuilt("map");
        if (editorTab == null) return;
        string path = Path.Combine(LauncherPaths.MapsFolder, mapId + ".json");
        if (!File.Exists(path))
        {
            Ui.ShowError(this, L.F("The map file was not found:\n{0}", path));
            return;
        }
        if (!editorTab.OpenServerMap(path)) return;
        nav.Select("map");
    }

    // The language changes after the Settings tab handled its event: the tabs are built again right after.
    private void OnLanguageChanged()
    {
        BeginInvoke(new Action(() =>
        {
            L.SaveMissing();
            L.Load(context.Settings.Language, out string? error);
            if (error != null) Ui.ShowError(this, error);
            // What the fields of the open formation still hold goes into it before its tab is built again.
            formationTab?.TakeFields();
            // A tab that was made keeps what is not saved in it, so it is made again at once (the others stay unmade until they are opened).
            string[] madeTabs = new[] { editorTab != null ? "map" : "", roomEditorTab != null ? "room" : "", aiTab != null ? "ai" : "", formationTab != null ? "formation" : "" }
                .Where(key => key.Length > 0).ToArray();
            BuildTabs(nav?.SelectedKey ?? "settings");
            foreach (string key in madeTabs) nav?.EnsureBuilt(key);
            padHints?.Rebuild();
            context.ClientNotice(L.F("launcher language: {0}", L.Code));
        }));
    }

    private void RefreshStatus()
    {
        RefreshPadHints();
        clientTab?.RefreshStatus();
        if (nav == null) return;

        // The two pills of the header: the full text, and a short one for a narrow window.
        (string text, TextRole role) = context.Server.State switch
        {
            ServerState.Running => (L.F("Server: running ({0} connection(s))", context.Server.ConnectionCount), TextRole.Good),
            ServerState.Starting => (L.T("Server: starting"), TextRole.Warn),
            ServerState.Stopping => (L.T("Server: stopping"), TextRole.Warn),
            _ => NetworkCheck.AnyServerListening()
                ? (L.T("Server: running outside the launcher"), TextRole.Warn)
                : (L.T("Server: stopped"), TextRole.Muted)
        };
        nav.SetStatus(0, text, L.T("Server"), role);

        bool gameOpen = context.Game.IsRunning(context.GameFolder);
        nav.SetStatus(1, gameOpen ? L.T("Game: open") : L.T("Game: closed"), L.T("Game"), gameOpen ? TextRole.Good : TextRole.Muted);
    }

    private void RestoreWindow()
    {
        LauncherSettings s = context.Settings;
        var bounds = new Rectangle(s.WindowX, s.WindowY, Math.Max(MinimumSize.Width, s.WindowWidth), Math.Max(MinimumSize.Height, s.WindowHeight));
        bool visible = s.WindowX >= 0 && s.WindowY >= 0 && Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds));
        if (visible)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
        }
        else
        {
            // First run (or the saved place is on a screen that is gone): centered, no bigger than the screen.
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, bounds.Width, bounds.Height);
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(Math.Min(bounds.Width, area.Width), Math.Min(bounds.Height, area.Height));
        }
        // RecompLauncher's Big Picture mode is a full-screen view for a controller: the launcher fills the screen too.
        if (s.WindowMaximized || ControllerHost.BigPicture) WindowState = FormWindowState.Maximized;
    }

    // ------------------------------------------------------------------ dropped json

    // Copy, never Move: Move would make Explorer delete the file that was dropped.
    private void WatchFileDrops(Control control)
    {
        if (!dropWatched.Add(control)) return;
        control.AllowDrop = true;
        control.DragEnter += OnFileDragEnter;
        control.DragOver += OnFileDragOver;
        control.DragDrop += OnFileDragDrop;
        control.ControlAdded += OnDropControlAdded;
        control.Disposed += OnDropControlDisposed;
        var children = new Control[control.Controls.Count];
        control.Controls.CopyTo(children, 0);
        foreach (Control child in children) WatchFileDrops(child);
    }

    private void OnDropControlAdded(object? sender, ControlEventArgs e)
    {
        if (e.Control != null) WatchFileDrops(e.Control);
    }

    private void OnDropControlDisposed(object? sender, EventArgs e)
    {
        if (sender is not Control control) return;
        dropWatched.Remove(control);
        control.DragEnter -= OnFileDragEnter;
        control.DragOver -= OnFileDragOver;
        control.DragDrop -= OnFileDragDrop;
        control.ControlAdded -= OnDropControlAdded;
        control.Disposed -= OnDropControlDisposed;
    }

    private static void AcceptFileDrop(DragEventArgs e)
    {
        bool files = e.Data?.GetDataPresent(DataFormats.FileDrop) == true;
        e.Effect = files && (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnFileDragEnter(object? sender, DragEventArgs e) => AcceptFileDrop(e);

    private void OnFileDragOver(object? sender, DragEventArgs e) => AcceptFileDrop(e);

    private void OnFileDragDrop(object? sender, DragEventArgs e)
    {
        AcceptFileDrop(e);
        if (e.Effect != DragDropEffects.Copy) return;
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        string[] copy = paths.ToArray();
        // After the drop has finished: a question about unsaved work, or an error, must not run inside the drag.
        BeginInvoke(new Action(() => OpenDroppedFiles(copy)));
    }

    // Opens each file in the editor it belongs to. One bad file does not stop the others. CREATE is built the first time
    // a file is one of ours.
    private void OpenDroppedFiles(string[] paths)
    {
        if (IsDisposed) return;
        var errors = new List<string>();
        var notes = new List<string>();
        var files = new List<DroppedJson>();
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (name.Length == 0) name = path;
            if (!File.Exists(path) || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(L.F("Could not open {0}:\n{1}", name, L.T("Drop a .json file of a map, a room, a formation or an AI.")));
                continue;
            }
            try
            {
                files.Add(JsonFileDrop.Read(path));
            }
            catch (Exception e) when (e is FormatException || e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                errors.Add(L.F("Could not open {0}:\n{1}", name, e.Message));
            }
        }

        if (files.Count > 0)
        {
            LoadCreate();
            foreach (DroppedJson file in files)
            {
                try
                {
                    string? note = OpenDropped(file);
                    if (note != null) notes.Add(note);
                }
                catch (Exception e) when (e is FormatException || e is JsonException || e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
                {
                    errors.Add(L.F("Could not open {0}:\n{1}", Path.GetFileName(file.Path), e.Message));
                }
            }
        }

        if (errors.Count > 0)
        {
            if (notes.Count > 0) errors.AddRange(notes);
            Ui.ShowError(this, string.Join("\n\n", errors));
        }
        else if (notes.Count > 0)
        {
            Ui.ShowInfo(this, string.Join("\n\n", notes));
        }
    }

    // Null = opened, or the user kept what the editor already had. A string is a note (an id that had to change).
    private string? OpenDropped(DroppedJson file)
    {
        switch (file.Kind)
        {
            case DroppedJsonKind.Map:
                nav?.EnsureBuilt("map");
                if (editorTab == null) throw new InvalidOperationException(L.T("The map editor is not available."));
                if (!editorTab.OpenDroppedMap(file.Path, file.Text)) return null;
                nav?.Select("map");
                return null;
            case DroppedJsonKind.Room:
                nav?.EnsureBuilt("map");
                if (editorTab == null) throw new InvalidOperationException(L.T("The map editor is not available."));
                if (!editorTab.OpenDroppedRoom(file.Path, file.Text)) return null;
                nav?.Select("map");
                return null;
            case DroppedJsonKind.Ai:
                nav?.EnsureBuilt("ai");
                if (aiTab == null) throw new InvalidOperationException(L.T("The Enemy AI tab is not available."));
                string? aiNote = aiTab.OpenDropped(file.Path, file.Text);
                nav?.Select("ai");
                return aiNote;
            case DroppedJsonKind.Formation:
                nav?.EnsureBuilt("formation");
                if (formationTab == null) throw new InvalidOperationException(L.T("The Formation tab is not available."));
                string? formationNote = formationTab.OpenDropped(file.Path, file.Text);
                nav?.Select("formation");
                return formationNote;
            default:
                throw new FormatException(L.T("This is not a map, a room, a formation or an AI file."));
        }
    }

    private bool closingForUpdate;

    private void HandleClosing(object? sender, FormClosingEventArgs e)
    {
        if (closingForUpdate)
        {
            context.ShuttingDown = true;
        }
        else
        {
            // Maps of the editor that were not saved.
            if (editorTab != null && !editorTab.ConfirmDiscard())
            {
                e.Cancel = true;
                return;
            }

            // AI files and formations that were not saved, in one window.
            if (!UnsavedFilesForm.ConfirmClose(this, aiTab, formationTab))
            {
                e.Cancel = true;
                return;
            }

            if (context.Server.IsActive)
            {
                bool gameOpen = context.Game.IsRunningNow(context.GameFolder);
                string text = L.T("The server of this PC is running.") +
                              (gameOpen ? " " + L.T("The game is open and will lose the connection.") : "") +
                              "\n\n" + L.T("Stop the server and close the launcher?");
                if (!Ui.Confirm(this, text))
                {
                    e.Cancel = true;
                    return;
                }

                context.ShuttingDown = true;
                string? logPath = context.Server.SessionLogPath;
                Cursor = Cursors.WaitCursor;
                context.Server.StopAndWait(5000);
                if (context.Settings.ReportOnServerStop)
                {
                    try
                    {
                        ReportWriter.Write(logPath, context.GameFolder);
                    }
                    catch (Exception error)
                    {
                        CrashLog.Report(error, showDialog: false);
                    }
                }
            }
            context.ShuttingDown = true;
        }

        LauncherSettings s = context.Settings;
        s.WindowMaximized = WindowState == FormWindowState.Maximized;
        Rectangle normal = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        s.WindowX = normal.X;
        s.WindowY = normal.Y;
        s.WindowWidth = normal.Width;
        s.WindowHeight = normal.Height;
        context.SaveSettings();
        refreshTimer.Stop();
        L.SaveMissing();
        context.Dispose();
    }
}
