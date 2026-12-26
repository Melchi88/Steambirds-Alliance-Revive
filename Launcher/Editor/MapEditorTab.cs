using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// The "Map editor" tab of the launcher: menu, tool palette, the map canvas and the property pages (the palette and the bar over
// the map are in MapEditorTab.Tools.cs).
// Maps are the .json files of the server (server\maps). The editor can start from a dungeon of the game or from an
// empty dungeon, open and save map files, and checks the map when it is saved.
internal sealed partial class MapEditorTab : UserControl
{
    private readonly LauncherContext context;
    private readonly MapSession session;
    private readonly MapCanvas canvas;
    private readonly EditorContext editor;

    private readonly MenuStrip menu;
    private readonly ToolStripMenuItem undoItem;
    private readonly ToolStripMenuItem redoItem;
    private readonly ToolStripMenuItem openServerMenu;
    private readonly StatusStrip statusStrip;
    private readonly Font statusFont;
    private readonly ToolStripStatusLabel positionLabel;
    private readonly ToolStripStatusLabel statusLabel;
    private readonly ToolStripStatusLabel fileLabel;
    private readonly ToolStripStatusLabel issuesLabel;

    private readonly Dictionary<EditorTool, ToolButton> toolButtons = new Dictionary<EditorTool, ToolButton>();
    private readonly Dictionary<EditorTool, string> toolHelp = new Dictionary<EditorTool, string>();
    private readonly Dictionary<TabPage, string> tabTips = new Dictionary<TabPage, string>();
    private TabPage? roomsTab;
    private readonly TabPage mapTab;
    private readonly TabPage roomTab;
    private readonly TabPage unitsTab;
    // The tab of the selected enemies, there only while some are (SyncSelectionTab), and the tab to go back to.
    private readonly TabPage selectionTab;
    private readonly SelectionPage selectionPage;
    private TabPage? tabBeforeSelection;
    private readonly TabPage gatesTab;
    private readonly TabPage pointsTab;
    private readonly TabPage scriptTab;
    private readonly TabPage hintsTab;
    private readonly ClientInfoPage hintsPage;
    private readonly PointsPage pointsPage;
    private readonly ScriptPage scriptPage;
    private readonly UnitTypesPage typesPage;
    private readonly RoomSettingsPage roomPage;
    private ToolStripMenuItem? saveAsItem;
    private ToolStripMenuItem? centerItem;
    private ToolStripMenuItem? autoRoomsItem;
    private ToolStripMenuItem? backToRoomsItem;
    private ToolStripMenuItem? checkItem;
    private ToolStripMenuItem? exportFieldsItem;
    private ToolStripMenuItem? importFieldsItem;
    private bool roomMode;
    private bool modeApplied;
    private readonly AssetPickerBox unitTypeBox;
    private readonly ComboBox roomBox;
    private readonly AssetPickerBox gateTypeBox;
    private ComboBox wallBox = null!;
    private Label wallNote = null!;
    private readonly TextBox groupBox;
    private readonly ComboBox snapBox;
    private readonly Dictionary<string, Control[]> optionControls = new Dictionary<string, Control[]>();

    private readonly ThemedTabControl pages;
    private readonly List<EditorPage> pageList = new List<EditorPage>();
    private readonly List<TabPage> allTabs = new List<TabPage>();
    private readonly HashSet<EditorPage> stalePages = new HashSet<EditorPage>();
    // The pages and the palette follow a change of the map once the edit is finished (SettledRefresh).
    private readonly SettledRefresh settled;
    private bool canvasEditedForms;
    private readonly HashSet<string> backedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly SplitContainer split;
    private readonly FlowLayoutPanel palette;
    private bool splitPlaced;
    private bool fitted;
    private bool settingChoices;

    public MapEditorTab(LauncherContext context, MapSession? existing = null)
    {
        this.context = context;
        Dock = DockStyle.Fill;

        EditorAssets.Load(context.GameFolder);
        session = existing ?? new MapSession(MapFactory.Blank("new_dungeon", L.T("New dungeon"), "DungeonBomb", 41));
        canvas = new MapCanvas(session) { Dock = DockStyle.Fill, AltTooltip = true, Look = MapLook.Shared, Aids = ViewAids.Shared };
        editor = new EditorContext(session, canvas, context.ToolTip) { OpenFormation = id => context.OpenFormationTab?.Invoke(id) };

        var mapPage = new MapSettingsPage(editor);
        roomPage = new RoomSettingsPage(editor);
        var roomsPage = new RoomsPage(editor);
        typesPage = new UnitTypesPage(editor);
        var gatesPage = new GatesPage(editor);
        pointsPage = new PointsPage(editor);
        scriptPage = new ScriptPage(editor);
        hintsPage = new ClientInfoPage(editor);
        selectionPage = new SelectionPage(editor) { EditType = ShowUnitType };
        // The first page that shows the clicked object gets the screen: a placed unit opens on the Selection page.
        pageList.AddRange(new EditorPage[] { selectionPage, pointsPage, gatesPage, roomsPage, typesPage, mapPage, roomPage, scriptPage, hintsPage });

        // The tabs of a map and the tabs of a room (room mode) differ only in the first, "Map" or "Room", and in the title of the second: ApplyMode puts them in.
        pages = new ThemedTabControl { Dock = DockStyle.Fill, Padding = new Point(4, 4) };
        pages.SizeChanged += (_, _) => UpdateTabTitles();
        mapTab = MakeTab(L.T("Map"), mapPage, "Name, terrain, territory, entrance, exit and floor of the map, and the settings of a dungeon.");
        roomTab = MakeTab(L.T("Room"), roomPage, "The room: its name, type and weight, the wall, the doors and the neighbors the generator could hang on a door.");
        roomsTab = MakeTab(L.T("Rooms"), roomsPage, "The rooms of the dungeon: each one has an area, wakes up by a rule and holds groups of enemies and waves.");
        unitsTab = MakeTab(L.T("Units"), typesPage, "The unit types of this map: a game unit plus what the map changes (health, AI, what it leaves when it dies).");
        selectionTab = MakeTab(L.T("Selection"), selectionPage, "The enemies selected on the map, one by one: which unit, room, position, delay, how long it takes to fly in, bullet limit and a second unit on the same spot. The tab is here only while enemies are selected.");
        ThemedTabControl.SetTone(selectionTab, () => ToolIcons.Tone(ToolGroup.Content));
        gatesTab = MakeTab(L.T("Gates"), gatesPage, "Gates that close the way until a condition is true.");
        pointsTab = MakeTab(L.T("Objects"), pointsPage, "Everything else placed on the map: points, areas, lines, routes, signs, checkpoints, invisible walls, decoration, floor pieces and buildings.");
        scriptTab = MakeTab(L.T("Script"), scriptPage, "How the map plays: rules (a condition and the actions that run when it is true), the units that appear and the variables. Check script looks for what the server would refuse.");
        hintsTab = MakeTab(L.T("Hints"), hintsPage, "Hints and events for the game's client: a tip on the ground, a speech bubble, a conversation or fireworks when the pilot reaches a spot or does something, and the teleport locks of the map.");
        pages.SelectedIndexChanged += (_, _) =>
        {
            if (pages.SelectedTab != null && !ReferenceEquals(pages.SelectedTab, selectionTab)) tabBeforeSelection = pages.SelectedTab;
            ReloadStalePage();
        };

        // ---- left palette and the bar over the map
        palette = BuildPalette();
        FlowLayoutPanel bar = BuildToolBar(out unitTypeBox, out roomBox, out gateTypeBox, out groupBox, out snapBox);

        // ---- menu and status
        menu = new MenuStrip { Renderer = new EditorRenderer(), Dock = DockStyle.Top };
        undoItem = Item(L.T("Undo"), () => session.Undo(), "Ctrl+Z");
        redoItem = Item(L.T("Redo"), () => session.Redo(), "Ctrl+Y");
        openServerMenu = new ToolStripMenuItem(L.T("Open a map of the server"));
        BuildMenu();

        // The bar is a little bigger than the rest of the editor: it is what the cursor position and the name of what is under it are read from.
        statusFont = new Font(Font.FontFamily, Font.SizeInPoints + 1.5f);
        statusStrip = new StatusStrip { Font = statusFont };
        // The position has a fixed width (sized for the widest numbers), so the text beside it does not shake while the cursor moves.
        positionLabel = new ToolStripStatusLabel { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
        positionLabel.Width = TextMeasure.Measure(string.Join("   ", MapCanvas.PositionLines(-999.9, -999.9)), statusFont).Width + 12;
        statusLabel = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        issuesLabel = new ToolStripStatusLabel { Tag = TextRole.Muted };
        fileLabel = new ToolStripStatusLabel();
        statusStrip.Items.AddRange(new ToolStripItem[] { positionLabel, new ToolStripSeparator(), statusLabel, issuesLabel, new ToolStripSeparator(), fileLabel });

        // ---- layout: [palette | canvas] | pages
        // The minimum sizes are set in PlaceSplitter, once the editor has its real width: a new SplitContainer is
        // 150 px wide, and Panel2MinSize = 360 there throws InvalidOperationException (the launcher closed at start).
        split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel2,
            SplitterWidth = 5
        };
        split.Panel1.Controls.Add(canvas);
        split.Panel1.Controls.Add(bar);
        palette.Dock = DockStyle.Left;
        split.Panel1.Controls.Add(palette);
        split.Panel2.Controls.Add(pages);
        split.Panel2.Padding = new Padding(2);

        Controls.Add(split);
        Controls.Add(statusStrip);
        Controls.Add(menu);

        // ---- events
        canvas.StatusChanged += OnCanvasStatus;
        canvas.ToolChanged += UpdateToolButtons;
        canvas.SelectionChanged += OnCanvasSelection;
        canvas.StructureChanged += OnStructureChanged;
        canvas.CommandRequested += OnCommand;
        BuildAidsBar();
        settled = new SettledRefresh(OnEditSettled);
        session.Changed += OnSessionChanged;
        session.Replaced += OnSessionReplaced;
        context.GameFolderChanged += OnGameFolderChanged;
        context.GameDataChanged += OnGameDataChanged;
        // Renaming an AI or a formation (in their tabs) also changes the map that is open here, in memory, with undo.
        EnemyAiEditors.OpenMapFile = () => session.Document.FilePath ?? "";
        EnemyAiEditors.OpenMapReplace = ReplaceReferencesInMap;
        // The unit pickers list the folder of the dungeon open here first.
        EnemyAi.UnitLists.OpenDungeon = () =>
        {
            if (session.Document.Room != null) return Core.UnitOriginsFile.DungeonIdOfMap(session.Document.Room.Dungeon);
            string name = session.Document.FilePath != null ? Path.GetFileNameWithoutExtension(session.Document.FilePath) : "";
            return name.StartsWith("dungeon_", StringComparison.OrdinalIgnoreCase) ? Core.UnitOriginsFile.DungeonIdOfMap(name) : null;
        };
        split.SizeChanged += (_, _) => PlaceSplitter();
        canvas.SizeChanged += (_, _) =>
        {
            // The first time the canvas has a real size, the whole map is shown.
            if (fitted || canvas.Width < 200 || canvas.Height < 200) return;
            fitted = true;
            canvas.FitToMap();
        };

        ApplyMode();
        RefreshChoices();
        UpdateToolButtons();
        UpdateFileLabel();
        SetUpHelp();
        canvas.FitToMap();
        statusLabel.Text = L.T("Pick a tool on the left. Middle button or Space+drag moves the view; the wheel zooms.");
    }

    // The session survives a rebuild of the launcher tabs (language change).
    public MapSession Session => session;

    // The cursor position and what is under it. The bar is painted at once instead of waiting for the idle time after the
    // canvas is painted, so the text follows the cursor.
    private void OnCanvasStatus(string position, string text)
    {
        positionLabel.Text = position;
        statusLabel.Text = text;
        statusStrip.Update();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            session.Changed -= OnSessionChanged;
            session.Replaced -= OnSessionReplaced;
            settled.Dispose();
            DisposeAidsBar();
            context.GameFolderChanged -= OnGameFolderChanged;
            context.GameDataChanged -= OnGameDataChanged;
            // A newer editor tab may already have taken the hooks (the tabs are rebuilt when the language changes).
            if (ReferenceEquals(EnemyAiEditors.OpenMapReplace?.Target, this))
            {
                EnemyAiEditors.OpenMapFile = null;
                EnemyAiEditors.OpenMapReplace = null;
            }
        }
        base.Dispose(disposing);
        if (disposing) statusFont.Dispose();
    }

    // Minimum widths of the two sides: palette + canvas on the left, pages on the right.
    private const int LeftMinWidth = 300;
    private const int RightMinWidth = 360;

    private void PlaceSplitter()
    {
        if (splitPlaced || split.Width < 700) return;
        splitPlaced = true;
        try
        {
            // Splitter first, then the minimum sizes: each setter checks the others against the current width.
            split.SplitterDistance = Math.Max(LeftMinWidth, split.Width - 500);
            split.Panel1MinSize = LeftMinWidth;
            split.Panel2MinSize = RightMinWidth;
        }
        catch (InvalidOperationException)
        {
            // Too small to place now: the defaults are used.
        }
    }

    private TabPage MakeTab(string title, EditorPage page, string tip)
    {
        var tab = new TabPage(title) { Padding = new Padding(4), ToolTipText = L.T(tip) };
        tab.Controls.Add(page);
        tabTips[tab] = tab.ToolTipText;
        return tab;
    }

    // ------------------------------------------------------------------ room mode

    // Room mode: the document is a room of a procedural dungeon (RoomDocument.cs), not a map file. The tabs, the tools and the menu follow it.
    private bool InRoomMode => session.Document.Room != null;

    private RoomType RoomTypeNow => InRoomMode ? RoomDocument.TypeOf(session.Document) : RoomType.Common;

    // Puts the tabs, the tools and the menu of the mode of the document that is open now. Runs again whenever the document is replaced.
    private void ApplyMode()
    {
        bool room = InRoomMode;
        if (modeApplied && room == roomMode) return;
        modeApplied = true;
        roomMode = room;

        TabPage? keep = pages.SelectedTab;
        allTabs.Clear();
        allTabs.AddRange(new[] { room ? roomTab : mapTab, roomsTab!, unitsTab, gatesTab, pointsTab, scriptTab });
        // A room of a procedural dungeon has no hints of its own (the dungeon's map does).
        if (!room) allTabs.Add(hintsTab);
        UpdateTabTitles();
        roomsTab!.ToolTipText = room
            ? L.T("The encounters of the room: the place its enemies stay in (the area), when they wake up, and the groups of enemies and waves of each.")
            : tabTips[roomsTab];
        pointsPage.SetRoomMode(room);
        typesPage.SetRoomMode(room);
        scriptPage.SetRoomMode(room);

        if (saveAsItem != null) saveAsItem.Enabled = !room;
        if (centerItem != null) centerItem.Enabled = !room;
        if (autoRoomsItem != null) autoRoomsItem.Enabled = IsDungeonDocument();
        if (backToRoomsItem != null) backToRoomsItem.Visible = room;
        if (checkItem != null) checkItem.Text = room ? L.T("Check room...") : L.T("Check map...");
        // The fields of a room are the dungeon's (its unit types, its script): they are copied with the dungeon's map, not from a room.
        if (exportFieldsItem != null) exportFieldsItem.Enabled = !room;
        if (importFieldsItem != null) importFieldsItem.Enabled = !room;

        TabPage? select = keep != null && allTabs.Contains(keep) ? keep : allTabs[0];
        ShowTabs(allTabs, room ? roomTab : select);
        UpdateToolAvailability();
        UpdateFileLabel();
    }

    // Opens a room (RoomDocument.Open) in the editor. False = the user kept the document that was open.
    public bool OpenRoom(MapDocument document)
    {
        if (document.Room == null || !ConfirmDiscard()) return false;
        session.SetDocument(document, dirty: document.Room.Path == null);
        canvas.FitToMap();
        issuesLabel.Text = "";
        statusLabel.Text = document.Room.Path == null
            ? L.T("New room. Draw its floor and walls, put its doors with the Door tool and its enemies with the Enemy tool, then save it.")
            : L.F("Opened the room {0}.", document.Room.Id);
        return true;
    }

    // ------------------------------------------------------------------ keys

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S:
                Save(false);
                return true;
            case Keys.Control | Keys.O:
                OpenMap();
                return true;
            case Keys.Control | Keys.N:
                NewMap(false);
                return true;
            case Keys.F1:
                ShowHelp(0);
                return true;
            // Undo and redo work from the side panels too (after picking a terrain the focus is on the panel, not on the map),
            // except while a text box is being edited: there Ctrl+Z is the text box's own undo.
            case Keys.Control | Keys.Z:
                if (EditingText()) break;
                session.Undo();
                return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                if (EditingText()) break;
                session.Redo();
                return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // True when the focus is in a control the user types text into.
    private bool EditingText()
    {
        Control? focus = FindForm();
        while (focus is ContainerControl container && container.ActiveControl != null) focus = container.ActiveControl;
        return focus is TextBoxBase or NumberBox or NumericUpDown or ComboBox { DropDownStyle: not ComboBoxStyle.DropDownList };
    }
}
