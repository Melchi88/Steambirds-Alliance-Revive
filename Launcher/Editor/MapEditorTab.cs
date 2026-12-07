using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// The "Map editor" tab of the launcher: menu, tool palette, the map canvas and the property pages.
// Maps are the .json files of the server (server\maps). The editor can start from a dungeon of the game or from an
// empty dungeon, open and save map files, and checks the map when it is saved.
internal sealed class MapEditorTab : UserControl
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
    private readonly TabPage gatesTab;
    private readonly TabPage pointsTab;
    private readonly TabPage scriptTab;
    private readonly PointsPage pointsPage;
    private readonly ScriptPage scriptPage;
    private readonly UnitTypesPage typesPage;
    private readonly RoomSettingsPage roomPage;
    private ToolStripMenuItem? saveAsItem;
    private ToolStripMenuItem? centerItem;
    private ToolStripMenuItem? backToRoomsItem;
    private ToolStripMenuItem? checkItem;
    private bool roomMode;
    private bool modeApplied;
    private readonly AssetPickerBox unitTypeBox;
    private readonly ComboBox roomBox;
    private readonly AssetPickerBox gateTypeBox;
    private readonly TextBox groupBox;
    private readonly ComboBox snapBox;
    private readonly Dictionary<string, Control[]> optionControls = new Dictionary<string, Control[]>();
    private Label? optionsHeading;

    private readonly ThemedTabControl pages;
    private readonly List<EditorPage> pageList = new List<EditorPage>();
    private readonly List<TabPage> allTabs = new List<TabPage>();
    private readonly HashSet<EditorPage> stalePages = new HashSet<EditorPage>();
    // The pages and the palette follow a change of the map once the edit is finished (SettledRefresh).
    private readonly SettledRefresh settled;
    private bool canvasEditedForms;
    private readonly HashSet<string> backedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly SplitContainer split;
    private bool splitPlaced;
    private bool fitted;
    private bool settingChoices;

    public MapEditorTab(LauncherContext context, MapSession? existing = null)
    {
        this.context = context;
        Dock = DockStyle.Fill;

        EditorAssets.Load(context.GameFolder);
        session = existing ?? new MapSession(MapFactory.Blank("new_dungeon", L.T("New dungeon"), "DungeonBomb", 41));
        canvas = new MapCanvas(session) { Dock = DockStyle.Fill, AltTooltip = true, Look = MapLook.Load() };
        editor = new EditorContext(session, canvas, context.ToolTip) { OpenFormation = id => context.OpenFormationTab?.Invoke(id) };

        var mapPage = new MapSettingsPage(editor);
        roomPage = new RoomSettingsPage(editor);
        var roomsPage = new RoomsPage(editor);
        typesPage = new UnitTypesPage(editor);
        var gatesPage = new GatesPage(editor);
        pointsPage = new PointsPage(editor);
        scriptPage = new ScriptPage(editor);
        pageList.AddRange(new EditorPage[] { pointsPage, gatesPage, roomsPage, typesPage, mapPage, roomPage, scriptPage });

        // The tabs of a map and the tabs of a room (room mode) differ only in the first, "Map" or "Room", and in the title of the second: ApplyMode puts them in.
        pages = new ThemedTabControl { Dock = DockStyle.Fill, Padding = new Point(8, 4) };
        mapTab = MakeTab(L.T("Map"), mapPage, "Name, terrain, territory, entrance, exit and floor of the map, and the settings of a dungeon.");
        roomTab = MakeTab(L.T("Room"), roomPage, "The room: its name, type and weight, the wall, the doors and the neighbors the generator could hang on a door.");
        roomsTab = MakeTab(L.T("Rooms"), roomsPage, "The rooms of the dungeon: each one has an area, wakes up by a rule and holds groups of enemies and waves.");
        unitsTab = MakeTab(L.T("Units"), typesPage, "The unit types of this map: a game unit plus what the map changes (health, AI, what it leaves when it dies).");
        gatesTab = MakeTab(L.T("Gates"), gatesPage, "Gates that close the way until a condition is true.");
        pointsTab = MakeTab(L.T("Points"), pointsPage, "Points, groups, areas, lines, values, routes, checkpoints, signs, decoration, buildings and single floor pieces.");
        scriptTab = MakeTab(L.T("Script"), scriptPage, "What happens in the map: rules (a condition and the actions that run when it is true) and the units that appear. Check script looks for what the server would refuse.");
        pages.SelectedIndexChanged += (_, _) => ReloadStalePage();

        // ---- left palette
        FlowLayoutPanel palette = BuildPalette(out unitTypeBox, out roomBox, out gateTypeBox, out groupBox, out snapBox);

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
        positionLabel.Width = TextRenderer.MeasureText(string.Join("   ", MapCanvas.PositionLines(-999.9, -999.9)), statusFont).Width + 12;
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
        roomsTab!.Text = room ? L.T("Encounters") : L.T("Rooms");
        roomsTab.ToolTipText = room
            ? L.T("The encounters of the room: the place its enemies stay in (the area), when they wake up, and the groups of enemies and waves of each.")
            : tabTips[roomsTab];
        pointsPage.SetRoomMode(room);
        typesPage.SetRoomMode(room);
        scriptPage.SetRoomMode(room);

        if (saveAsItem != null) saveAsItem.Enabled = !room;
        if (centerItem != null) centerItem.Enabled = !room;
        if (backToRoomsItem != null) backToRoomsItem.Visible = room;
        if (checkItem != null) checkItem.Text = room ? L.T("Check room...") : L.T("Check map...");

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

    // ------------------------------------------------------------------ palette

    private FlowLayoutPanel BuildPalette(out AssetPickerBox types, out ComboBox rooms, out AssetPickerBox gateTypes, out TextBox group, out ComboBox snap)
    {
        var panel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Width = 142,
            Padding = new Padding(2)
        };

        void Heading(string text)
        {
            Label label = Ui.Bold(L.T(text));
            label.Margin = new Padding(3, 8, 3, 1);
            panel.Controls.Add(label);
        }

        void Tool(EditorTool tool, string text, string help)
        {
            var button = new ToolButton(L.T(text));
            context.ToolTip.SetToolTip(button, L.T(help));
            button.Click += (_, _) =>
            {
                canvas.Tool = tool;
                canvas.Focus();
            };
            toolButtons[tool] = button;
            toolHelp[tool] = L.T(help);
            panel.Controls.Add(button);
        }

        Heading("Terrain");
        Tool(EditorTool.Select, "Select / move", "Click selects, drag moves. Move the view with the middle button, the right button or Space+drag.");
        Tool(EditorTool.Floor, "Floor", "Left button paints floor tiles, right button erases. With \"Rectangle\" on, drag a rectangle.");
        Tool(EditorTool.Walls, "Walls", "Left button closes a wall cell, right button opens it. Walls only exist on tiles with floor.");
        Tool(EditorTool.Collision, "Invisible walls", "Drag over the map to add a solid invisible rectangle aligned to 3 u sub-cells. Select one to move or resize it; edit its name and bounds in Points > Invisible walls.");

        Heading("Dungeon");
        Tool(EditorTool.Entrance, "Entrance", "Click to set where the planes appear (nascimento).");
        Tool(EditorTool.Exit, "Exit", "Click to place the point where the exit carrier appears.");
        Tool(EditorTool.Checkpoint, "Checkpoint", "Click to place a respawn point.");
        Tool(EditorTool.Gate, "Gate", "Drag along a row (or a column) of cells to place a gate. The type is chosen below.");
        Tool(EditorTool.ShieldBoxes, "Shielded boxes", "Drag along a row (or a column) to place boxes with a shield: invulnerable boxes that close the way. A click makes one tile. No unit type has to be made first (the map gets one by itself). They stay closed until you say when they open, in the Gates tab (Opens when).");
        Tool(EditorTool.StorageCarrier, "Storage carrier", "Click to place the storage carrier: a small carrier where the players dock to open their storage, like the one in the room before the boss in the original game. It appears when the dungeon starts. Points tab, Buildings, says when it leaves.");
        Tool(EditorTool.Unit, "Enemy", "Click to place an enemy of the chosen type in the chosen room. Right button removes one.");
        Tool(EditorTool.Door, "Door", "Room mode. Click the outer wall of the room to put a door there, or to take the door that is there away. The generator joins a door to another room or to a corridor.");

        Heading("Markers");
        Tool(EditorTool.Point, "Point", "A named place the script or the server looks up.");
        Tool(EditorTool.GroupPoint, "Group point", "A place that belongs to a group of points (the group name is chosen below).");
        Tool(EditorTool.Area, "Area", "Drag a rectangle: the zone where the enemy AI of a room stays.");
        Tool(EditorTool.Line, "Line", "Click to place a line at that v (wakes up the room when the player crosses it).");
        Tool(EditorTool.Route, "Route", "Click to add points to a route; Esc ends it.");
        Tool(EditorTool.Sign, "Sign", "A text on the floor, shown when a plane comes near.");

        Heading("Options");
        optionsHeading = (Label)panel.Controls[panel.Controls.Count - 1];

        // Every option (label + box) lives in its own holder, so the palette only lays out whole options and a label
        // can never end up apart from its box.
        types = TypeOption(panel, "Enemy type", "Unit type the Enemy tool places (the types of this map, Units tab). Click to pick it from pictures.", "type");
        rooms = OptionBox(panel, "Room", "Room that receives the enemies placed with the Enemy tool (Rooms tab).", "room");
        gateTypes = TypeOption(panel, "Gate type", "Unit type the gate is made of: the blocks that close the way until the gate opens. Click to pick it from pictures.", "gate");

        Label groupLabel = Ui.Text(L.T("Group name"));
        group = new ThemedTextBox { Width = 126, Margin = new Padding(3, 0, 3, 3) };
        optionControls["group"] = new Control[] { OptionHolder(panel, groupLabel, group) };
        string groupHelp = L.T("Group of points the Group point tool adds to. A new name creates a new group.");
        context.ToolTip.SetToolTip(groupLabel, groupHelp);
        context.ToolTip.SetToolTip(group, groupHelp);

        Label snapLabel = Ui.Text(L.T("Snap (u)"));
        snap = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 126, Margin = new Padding(3, 0, 3, 3) };
        snap.Items.AddRange(new object[] { L.T("Off"), "0.25", "0.5", "1", "3" });
        snap.SelectedIndex = 2;
        string snapHelp = L.T("Placing and moving objects rounds their position to this step, in map units (u). Off = free position. A tile is 12 u.");
        context.ToolTip.SetToolTip(snapLabel, snapHelp);
        context.ToolTip.SetToolTip(snap, snapHelp);
        optionControls["snap"] = new Control[] { OptionHolder(panel, snapLabel, snap) };

        var rectangle = new ThemedCheckBox { Text = L.T("Rectangle"), AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
        var wallTile = new ThemedCheckBox { Text = L.T("Walls by tile"), AutoSize = true, Margin = new Padding(3, 0, 3, 0) };
        context.ToolTip.SetToolTip(rectangle, L.T("Floor and Walls tools: drag a rectangle instead of painting cell by cell."));
        context.ToolTip.SetToolTip(wallTile, L.T("Walls tool: one click closes the whole tile edge (4 cells)."));
        rectangle.CheckedChanged += (_, _) => canvas.RectangleMode = rectangle.Checked;
        wallTile.CheckedChanged += (_, _) => canvas.WallTileSized = wallTile.Checked;
        panel.Controls.Add(rectangle);
        panel.Controls.Add(wallTile);
        optionControls["rectangle"] = new Control[] { rectangle };
        optionControls["wallTile"] = new Control[] { wallTile };

        // The boxes write into the canvas options.
        AssetPickerBox typeBox = types;
        ComboBox roomBoxLocal = rooms;
        AssetPickerBox gateBoxLocal = gateTypes;
        TextBox groupLocal = group;
        ComboBox snapLocal = snap;
        typeBox.TextChanged += (_, _) => { if (!settingChoices) canvas.PlaceType = typeBox.Value; };
        roomBoxLocal.SelectedIndexChanged += (_, _) => { if (!settingChoices) canvas.PlaceRoom = roomBoxLocal.Text; };
        gateBoxLocal.TextChanged += (_, _) => { if (!settingChoices) canvas.GateType = gateBoxLocal.Value; };
        groupLocal.TextChanged += (_, _) => canvas.PlaceGroup = groupLocal.Text;
        snapLocal.SelectedIndexChanged += (_, _) =>
        {
            canvas.SnapStep = snapLocal.SelectedIndex <= 0
                ? 0
                : double.Parse(snapLocal.Text, System.Globalization.CultureInfo.InvariantCulture);
        };
        canvas.SnapStep = 0.5;
        return panel;
    }

    // The same, for a unit type of the map: a field with the picture of the type that opens the picker.
    private AssetPickerBox TypeOption(FlowLayoutPanel panel, string caption, string help, string key)
    {
        Label label = Ui.Text(L.T(caption));
        var box = new AssetPickerBox(editor.MapTypeCatalogOnly) { Width = 126, Margin = new Padding(3, 0, 3, 3), AllowEmpty = false, EmptyText = L.T("(no unit type)") };
        context.ToolTip.SetToolTip(label, L.T(help));
        context.ToolTip.SetToolTip(box, L.T(help));
        optionControls[key] = new Control[] { OptionHolder(panel, label, box) };
        return box;
    }

    private ComboBox OptionBox(FlowLayoutPanel panel, string caption, string help, string key)
    {
        Label label = Ui.Text(L.T(caption));
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 126, Margin = new Padding(3, 0, 3, 3), DropDownWidth = 260 };
        context.ToolTip.SetToolTip(label, L.T(help));
        context.ToolTip.SetToolTip(box, L.T(help));
        optionControls[key] = new Control[] { OptionHolder(panel, label, box) };
        return box;
    }

    // A label above its box, in one holder that grows with them; the holder is what the palette shows or hides.
    private static Control OptionHolder(FlowLayoutPanel panel, Control label, Control box)
    {
        var holder = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0)
        };
        holder.Controls.Add(label);
        holder.Controls.Add(box);
        panel.Controls.Add(holder);
        return holder;
    }

    // A tool that needs something the map does not have yet is greyed out, and its tip says what is missing.
    private void UpdateToolAvailability()
    {
        bool floor = session.Document.Floor.TileCount > 0;
        bool types = editor.TypeNames().Any();
        bool rooms = editor.RoomNames().Any();
        string? Missing(EditorTool tool) => tool switch
        {
            EditorTool.Walls when !floor => L.T("Needs floor: draw some with the Floor tool first."),
            EditorTool.Gate when !types => L.T("Needs a unit type: make one in the Units tab first."),
            EditorTool.Unit when !types => L.T("Needs a unit type: make one in the Units tab first."),
            EditorTool.Unit when !rooms => L.T("Needs a room: make one in the Rooms tab first (that tab needs an area)."),
            _ => null
        };
        // A room has no entrance (the middle of the start room is it), no checkpoint, line or sign (the dungeon decides them), and it brings its own unit types:
        // the gate of shielded boxes would need a type it has not. Only the boss room has the exit. Only a room has doors.
        bool room = InRoomMode;
        RoomType roomType = RoomTypeNow;
        bool Wanted(EditorTool tool) => tool switch
        {
            EditorTool.Door => room,
            EditorTool.Entrance or EditorTool.Checkpoint or EditorTool.Line or EditorTool.Sign or EditorTool.ShieldBoxes or EditorTool.Collision => !room,
            EditorTool.Exit => !room || roomType == RoomType.Boss,
            _ => true
        };
        foreach (KeyValuePair<EditorTool, ToolButton> pair in toolButtons)
        {
            string? reason = Missing(pair.Key);
            pair.Value.Available = reason == null;
            pair.Value.Visible = Wanted(pair.Key);
            context.ToolTip.SetToolTip(pair.Value, reason == null ? toolHelp[pair.Key] : toolHelp[pair.Key] + "\n" + reason);
        }
        if (toolButtons.TryGetValue(canvas.Tool, out ToolButton? current) && (!current.Available || !current.Visible)) canvas.Tool = EditorTool.Select;

        // The Rooms tab needs an area: a room is a place on the map.
        if (roomsTab != null)
        {
            string? roomsReason = editor.AreaNames().Any() ? null : L.T("Needs an area: draw one with the Area tool first.");
            ThemedTabControl.SetLocked(roomsTab, roomsReason, tabTips[roomsTab]);
            if (roomsReason != null && ReferenceEquals(pages.SelectedTab, roomsTab) && allTabs.Count > 0) pages.SelectedTab = allTabs[0];
            pages.Invalidate();
        }
    }

    private void UpdateToolButtons()
    {
        foreach (KeyValuePair<EditorTool, ToolButton> pair in toolButtons) pair.Value.Checked = pair.Key == canvas.Tool;
        UpdateOptions();
    }

    // The left side shows only the options the chosen tool uses.
    private void UpdateOptions()
    {
        EditorTool tool = canvas.Tool;
        bool places = tool is EditorTool.Select or EditorTool.Entrance or EditorTool.Exit or EditorTool.Checkpoint or EditorTool.Point or
            EditorTool.GroupPoint or EditorTool.Sign or EditorTool.Line or EditorTool.Unit or EditorTool.Route or EditorTool.StorageCarrier;
        var visible = new Dictionary<string, bool>
        {
            ["type"] = tool == EditorTool.Unit,
            ["room"] = tool == EditorTool.Unit,
            ["gate"] = tool == EditorTool.Gate,
            ["group"] = tool == EditorTool.GroupPoint,
            ["snap"] = places,
            ["rectangle"] = tool is EditorTool.Floor or EditorTool.Walls,
            ["wallTile"] = tool == EditorTool.Walls
        };
        foreach (KeyValuePair<string, Control[]> pair in optionControls)
        {
            foreach (Control control in pair.Value) control.Visible = visible[pair.Key];
        }
        if (optionsHeading != null) optionsHeading.Visible = visible.Values.Any(v => v);
        if (optionControls.Values.FirstOrDefault()?[0].Parent is Control palette) palette.PerformLayout();
    }

    // The lists of the palette follow the map: unit types, rooms and gate types.
    private void RefreshChoices()
    {
        settingChoices = true;
        try
        {
            FillTypeBox(unitTypeBox, editor.TypeNames().ToList(), canvas.PlaceType);
            FillBox(roomBox, editor.RoomNames().ToList(), canvas.PlaceRoom);
            FillTypeBox(gateTypeBox, editor.TypeNames().ToList(), canvas.GateType);
        }
        finally
        {
            settingChoices = false;
        }
        canvas.PlaceType = unitTypeBox.Value;
        canvas.PlaceRoom = roomBox.Text;
        canvas.GateType = gateTypeBox.Value;
        UpdateToolAvailability();
    }

    // The palette's unit type: the one that was chosen while the map still has it, else the first type of the map.
    private static void FillTypeBox(AssetPickerBox box, List<string> values, string keep)
    {
        string next = values.Contains(keep) ? keep : values.FirstOrDefault() ?? "";
        if (box.Value != next) box.Value = next;
    }

    private static void FillBox(ComboBox box, List<string> values, string keep)
    {
        bool same = box.Items.Count == values.Count;
        for (int i = 0; same && i < values.Count; i++) same = box.Items[i] as string == values[i];
        if (!same)
        {
            box.BeginUpdate();
            box.Items.Clear();
            foreach (string value in values) box.Items.Add(value);
            box.EndUpdate();
        }
        int index = values.IndexOf(keep);
        if (index < 0 && values.Count > 0) index = 0;
        box.SelectedIndex = index;
    }

    // ------------------------------------------------------------------ menu

    private ToolStripMenuItem Item(string text, Action action, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    private ToolStripMenuItem Toggle(string text, bool initial, Action<bool> apply)
    {
        var item = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = initial };
        item.CheckedChanged += (_, _) =>
        {
            apply(item.Checked);
            canvas.Invalidate();
        };
        return item;
    }

    // View > Floor and wall look: the sliders of the look (a fog tint on the floor, wall contrast, shadow, outline and light edge) sit in
    // the drop-down itself, so the map behind it changes while a slider moves.
    private ToolStripMenuItem BuildLookMenu()
    {
        var item = new ToolStripMenuItem(L.T("Floor and wall look"));
        var panel = new MapLookPanel(canvas.Look, context.ToolTip);
        panel.Changed += () => canvas.Invalidate();
        panel.Committed += () => canvas.Look.Save();
        if (item.DropDown is ToolStripDropDownMenu dropDown)
        {
            dropDown.ShowImageMargin = false;
            dropDown.ShowCheckMargin = false;
        }
        item.DropDownItems.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size, Margin = Padding.Empty, Padding = Padding.Empty });
        item.DropDownOpening += (_, _) => panel.Reload();
        return item;
    }

    private void BuildMenu()
    {
        var file = new ToolStripMenuItem(L.T("File"));
        file.DropDownItems.Add(Item(L.T("New map..."), () => NewMap(false), "Ctrl+N"));
        file.DropDownItems.Add(Item(L.T("New empty dungeon..."), () => NewMap(true)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Open..."), OpenMap, "Ctrl+O"));
        openServerMenu.DropDownOpening += (_, _) => FillServerMaps();
        openServerMenu.DropDownItems.Add(new ToolStripMenuItem("...") { Enabled = false });
        file.DropDownItems.Add(openServerMenu);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Save"), () => Save(false), "Ctrl+S"));
        saveAsItem = Item(L.T("Save as..."), () => Save(true));
        file.DropDownItems.Add(saveAsItem);
        backToRoomsItem = Item(L.T("Back to the Room editor"), () => context.OpenRoomEditor?.Invoke(session.Document.Room?.Dungeon ?? ""));
        backToRoomsItem.Visible = false;
        file.DropDownItems.Add(backToRoomsItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Show the maps folder"), () => Ui.OpenFolder(this, LauncherPaths.MapsFolder)));

        var edit = new ToolStripMenuItem(L.T("Edit"));
        edit.DropDownOpening += (_, _) =>
        {
            undoItem.Enabled = session.CanUndo;
            redoItem.Enabled = session.CanRedo;
        };
        edit.DropDownItems.Add(undoItem);
        edit.DropDownItems.Add(redoItem);
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(Item(L.T("Duplicate"), () => canvas.DuplicateSelected(), "Ctrl+D"));
        edit.DropDownItems.Add(Item(L.T("Delete"), () => canvas.DeleteSelected(), "Del"));

        var view = new ToolStripMenuItem(L.T("View"));
        view.DropDownItems.Add(Toggle(L.T("Floor"), canvas.ShowFloor, on => canvas.ShowFloor = on));
        view.DropDownItems.Add(Toggle(L.T("Walls"), canvas.ShowWalls, on => canvas.ShowWalls = on));
        view.DropDownItems.Add(Toggle(L.T("Grid"), canvas.ShowGrid, on => canvas.ShowGrid = on));
        view.DropDownItems.Add(Toggle(L.T("Areas and lines"), canvas.ShowAreas, on => canvas.ShowAreas = on));
        view.DropDownItems.Add(Toggle(L.T("Invisible walls"), canvas.ShowCollisions, on => canvas.ShowCollisions = on));
        view.DropDownItems.Add(Toggle(L.T("Gates"), canvas.ShowGates, on => canvas.ShowGates = on));
        view.DropDownItems.Add(Toggle(L.T("Points"), canvas.ShowPoints, on => canvas.ShowPoints = on));
        view.DropDownItems.Add(Toggle(L.T("Enemies"), canvas.ShowUnits, on => canvas.ShowUnits = on));
        view.DropDownItems.Add(Toggle(L.T("Decoration"), canvas.ShowDecor, on => canvas.ShowDecor = on));
        view.DropDownItems.Add(Toggle(L.T("Names"), canvas.ShowLabels, on => canvas.ShowLabels = on));
        ToolStripMenuItem pictures = Toggle(L.T("Game pictures"), canvas.UsePictures && EditorAssets.Current.HasPictures, on => canvas.UsePictures = on);
        pictures.Enabled = EditorAssets.Current.HasPictures;
        if (!pictures.Enabled) pictures.ToolTipText = L.T("The editor-assets folder was not found next to the launcher: shapes and colors are drawn instead of pictures of the game.");
        view.DropDownItems.Add(pictures);
        view.DropDownItems.Add(BuildLookMenu());
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add(Item(L.T("Fit the map in the window"), () => canvas.FitToMap(), "F"));
        view.DropDownItems.Add(Item(L.T("Zoom in"), () => canvas.ZoomBy(1.25)));
        view.DropDownItems.Add(Item(L.T("Zoom out"), () => canvas.ZoomBy(0.8)));

        var tools = new ToolStripMenuItem(L.T("Tools"));
        checkItem = Item(L.T("Check map..."), CheckMap);
        tools.DropDownItems.Add(checkItem);
        centerItem = Item(L.T("Center the map on the grid"), CenterMap);
        tools.DropDownItems.Add(centerItem);
        tools.DropDownItems.Add(Item(L.T("Edit the file text..."), EditText));
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.Add(Item(L.T("Test loadout..."), EditTestLoadout));
        tools.DropDownItems.Add(Item(L.T("Play test"), PlayTest, "F5"));
        tools.DropDownItems.Add(Item(L.T("Stop the test server"), () => MapTestRunner.Stop(context)));
        tools.DropDownItems.Add(new ToolStripSeparator());
        var ai = new ToolStripMenuItem(L.T("Enemy AI editor...")) { Enabled = EnemyAiEditors.Available };
        if (!ai.Enabled) ai.ToolTipText = L.T("The Enemy AI tab of the launcher is not available.");
        ai.Click += (_, _) => EnemyAiEditors.Current?.Edit(this, "", new System.Text.Json.Nodes.JsonObject(), () => { }, () => { });
        tools.DropDownItems.Add(ai);

        var help = new ToolStripMenuItem(L.T("Help"));
        help.DropDownItems.Add(Item(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = MapEditorHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(Item(L.T(topics[i].Title), () => ShowHelp(index)));
        }

        // The button of the test: saves the map, starts a server that has only this map and opens the game on it.
        var play = new ToolStripMenuItem(L.T("Play test") + " (F5)")
        {
            Alignment = ToolStripItemAlignment.Right,
            ShortcutKeys = Keys.F5,
            ShowShortcutKeys = false,
            ToolTipText = L.T("Saves the map, starts a server that has only this map (this PC only, no accounts to make) and opens the game straight on it. After changing the map, save it and type /restart in the game's chat.")
        };
        play.Font = new Font(play.Font, FontStyle.Bold);
        play.Click += (_, _) => PlayTest();
        menu.ShowItemToolTips = true;

        menu.Items.AddRange(new ToolStripItem[] { file, edit, view, tools, help, play });
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "map", L.T("Help: Map editor"), MapEditorHelp.Topics, topic);
    }

    private void FillServerMaps()
    {
        openServerMenu.DropDownItems.Clear();
        List<string> maps = DungeonCatalogFile.AvailableMaps();
        if (maps.Count == 0)
        {
            openServerMenu.DropDownItems.Add(new ToolStripMenuItem(L.T("(no maps found)")) { Enabled = false });
            return;
        }
        foreach (string map in maps)
        {
            string path = Path.Combine(LauncherPaths.MapsFolder, map + ".json");
            openServerMenu.DropDownItems.Add(Item(map, () => OpenPath(path)));
        }
    }

    // ------------------------------------------------------------------ files

    private string DisplayName =>
        session.Document.Room is RoomInfo room
            ? room.Dungeon + "\\" + ProceduralRules.FolderName(RoomDocument.TypeOf(session.Document)) + "\\" + room.Id + ".json"
            : session.Document.FilePath != null ? Path.GetFileName(session.Document.FilePath) : session.Document.Id + ".json";

    private void UpdateFileLabel()
    {
        bool saved = session.Document.Room is RoomInfo room ? room.Path != null : session.Document.FilePath != null;
        fileLabel.Text = DisplayName + (session.Dirty ? " *" : "") + (!saved ? "  (" + L.T("not saved yet") + ")" : "");
    }

    // Asks what to do with the changes that were not saved. False = the user cancelled.
    public bool ConfirmDiscard()
    {
        if (!session.Dirty) return true;
        DialogResult answer = MessageBox.Show(this, L.F("Save the changes to \"{0}\"?", DisplayName), LauncherInfo.Title,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel) return false;
        return answer != DialogResult.Yes || Save(false);
    }

    private void NewMap(bool blank)
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new NewMapDialog(blank);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
        session.SetDocument(dialog.Result, dirty: true);
        canvas.FitToMap();
        issuesLabel.Text = "";
        statusLabel.Text = dialog.Copied
            ? L.T("New map made from a copy of the dungeon. Save it to keep it.")
            : L.T("New empty map. Paint the floor with the Floor tool.");
    }

    private void OpenMap()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog
        {
            Title = L.T("Open map"),
            Filter = L.T("Map files (*.json)") + "|*.json",
            InitialDirectory = Directory.Exists(LauncherPaths.MapsFolder) ? LauncherPaths.MapsFolder : LauncherPaths.BaseFolder
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) LoadFile(dialog.FileName);
    }

    // Loads a map file of the server (used by the Maps and dungeons page). False = the user kept the current map.
    public bool OpenServerMap(string path)
    {
        if (!ConfirmDiscard()) return false;
        LoadFile(path);
        return true;
    }

    private void OpenPath(string path)
    {
        if (!ConfirmDiscard()) return;
        LoadFile(path);
    }

    private void LoadFile(string path)
    {
        try
        {
            MapDocument document = MapDocument.Load(path);
            session.SetDocument(document, dirty: false);
            canvas.FitToMap();
            issuesLabel.Text = "";
            statusLabel.Text = L.F("Opened {0}.", Path.GetFileName(path));
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not open the map:\n{0}", e.Message));
        }
    }

    private string? AskSavePath(MapDocument document)
    {
        string folder = document.FilePath != null ? Path.GetDirectoryName(document.FilePath) ?? LauncherPaths.MapsFolder : LauncherPaths.MapsFolder;
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            folder = LauncherPaths.BaseFolder;
        }
        using var dialog = new SaveFileDialog
        {
            Title = L.T("Save map"),
            Filter = L.T("Map files (*.json)") + "|*.json",
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = folder,
            FileName = (document.Id.Length > 0 ? document.Id : "new_map") + ".json"
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    // Saves the map. A map with errors is only saved as a draft ("draft": true), when the user agrees.
    public bool Save(bool saveAs)
    {
        if (InRoomMode) return SaveRoom();
        MapDocument document = session.Document;
        string? path = document.FilePath;
        if (saveAs || path == null)
        {
            path = AskSavePath(document);
            if (path == null) return false;
        }

        string id = Path.GetFileNameWithoutExtension(path);
        if (!MapFactory.IsValidId(id))
        {
            Ui.ShowError(this, L.T("The file name is the id of the map: use only lowercase letters, digits and _ (up to 60 characters)."));
            return false;
        }
        if (document.Id != id) document.Id = id;

        List<MapIssue> issues = MapValidator.Validate(document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        int warnings = issues.Count - errors;
        bool draft = false;
        if (errors > 0)
        {
            using var dialog = new ValidationDialog(issues, CheckMode.BlockedSave);
            if (dialog.ShowDialog(this) != DialogResult.Yes) return false;
            draft = true;
        }

        if (draft) document.Root["draft"] = true;
        else document.Root.Remove("draft");

        try
        {
            BackupOnce(path);
            document.Save(path);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not save the map:\n{0}", e.Message));
            return false;
        }

        session.MarkSaved();
        UpdateFileLabel();
        if (draft) issuesLabel.Text = L.F("Draft: {0} error(s)", errors);
        else issuesLabel.Text = warnings > 0 ? L.F("{0} warning(s): Tools > Check map", warnings) : "";
        statusLabel.Text = L.F("Saved {0}.", path) + (draft ? " " + L.T("It is a draft: it may not work on the server until the errors are fixed.") : "");
        return true;
    }

    // Saves the room in its file of the dungeon (procedural_dungeons\<dungeon>\<type>\<id>.json). A room with errors is left out of the draw by the server,
    // so the user is asked first; the file is written anyway when they agree, so the work is not lost.
    private bool SaveRoom()
    {
        MapDocument document = session.Document;
        RoomInfo info = document.Room!;
        RoomType type = RoomDocument.TypeOf(document);
        List<MapIssue> issues = RoomDocument.Issues(document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        int warnings = issues.Count - errors;
        if (errors > 0)
        {
            using var dialog = new ValidationDialog(issues, CheckMode.BlockedRoomSave);
            if (dialog.ShowDialog(this) != DialogResult.Yes) return false;
        }

        string directory = Path.Combine(LauncherPaths.ProceduralFolder, info.Dungeon, ProceduralRules.FolderName(type));
        string path = Path.Combine(directory, info.Id + ".json");
        bool sameFile = info.Path != null && string.Equals(Path.GetFullPath(info.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(path))
        {
            Ui.ShowError(this, L.F("There is already a room {0} in the folder {1}. Pick another type for this room, or another name for it.", info.Id, ProceduralRules.FolderName(type)));
            return false;
        }
        try
        {
            Directory.CreateDirectory(directory);
            BackupOnce(path, "rooms");
            TextFiles.WriteAtomic(path, RoomDocument.ToText(document), withBom: false);
            // a room moved to another type: the old file goes
            if (info.Path != null && !sameFile && File.Exists(info.Path)) File.Delete(info.Path);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not save the room:\n{0}", e.Message));
            return false;
        }
        info.Path = path;
        info.OriginalType = ProceduralRules.FolderName(type);
        session.MarkSaved();
        UpdateFileLabel();
        issuesLabel.Text = errors > 0 ? L.F("{0} error(s): Tools > Check room", errors) : warnings > 0 ? L.F("{0} warning(s): Tools > Check room", warnings) : "";
        statusLabel.Text = L.F("Saved {0}.", path) + (errors > 0 ? " " + L.T("The server leaves it out of the draw until the errors are fixed.") : "");
        return true;
    }

    // The first time a file of the maps folder is overwritten in this session, the old one is copied to server\_backup.
    private void BackupOnce(string path, string kind = "maps")
    {
        if (!File.Exists(path) || !backedUp.Add(path)) return;
        try
        {
            string folder = LauncherPaths.NewBackupFolder(kind);
            File.Copy(path, Path.Combine(folder, Path.GetFileName(path)), true);
        }
        catch
        {
            // The backup is a courtesy: saving goes on.
        }
    }

    // ------------------------------------------------------------------ tools

    private bool testing;

    // The plane and the equipment of the Play test (MapTestLoadoutForm). The test server reads the choice when the game logs in.
    private async void EditTestLoadout()
    {
        if (testing) return;
        testing = true;
        try
        {
            statusLabel.Text = L.T("Listing the items of the game...");
            string problem = await MapTestLoadoutFile.EnsureOptionsAsync(context.GameFolder);
            if (problem.Length > 0)
            {
                statusLabel.Text = L.T("The test loadout could not be opened.");
                Ui.ShowError(this, problem);
                return;
            }
            List<MapTestLoadoutFile.PlaneClass> classes = MapTestLoadoutFile.LoadOptions();
            if (classes.Count == 0)
            {
                statusLabel.Text = L.T("The test loadout could not be opened.");
                Ui.ShowError(this, L.T("The server listed no planes. Check the game folder in the Client tab."));
                return;
            }
            using var form = new MapTestLoadoutForm(classes, MapTestLoadoutFile.Load());
            if (form.ShowDialog(this) != DialogResult.OK)
            {
                statusLabel.Text = "";
                return;
            }
            MapTestLoadoutFile.Save(form.Result);
            statusLabel.Text = L.T("Test loadout saved. It applies the next time the game is opened with Play test.");
        }
        catch (Exception e)
        {
            statusLabel.Text = L.T("The test loadout could not be opened.");
            Ui.ShowError(this, L.F("Could not save the test loadout: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    // Saves the map and opens the game on it (MapTestRunner): the server of the test has nothing but this map.
    private async void PlayTest()
    {
        if (testing) return;
        if (InRoomMode)
        {
            await PlayTestRoom();
            return;
        }
        testing = true;
        try
        {
            MapDocument document = session.Document;
            if ((document.FilePath == null || session.Dirty) && !Save(false)) return;
            if (document.FilePath == null) return;
            if (document.Root.ContainsKey("draft"))
            {
                Ui.ShowInfo(this, L.T("The map has errors (it was saved as a draft), so the server would not take it. Fix them first: Tools > Check map."));
                return;
            }

            statusLabel.Text = L.T("Starting the test server and the game...");
            bool opened = await MapTestRunner.RunAsync(context, this, document.FilePath);
            statusLabel.Text = opened
                ? L.T("The game is on this map. After changing it, save and type /restart in the game's chat.")
                : L.T("The test did not start.");
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    // "Play test" in room mode: the room as it is now (not the file), alone in a map made by the same assembler the server uses, in the game through the map test server.
    private async Task PlayTestRoom()
    {
        RoomInfo info = session.Document.Room!;
        RoomParse parsed;
        try
        {
            parsed = RoomDocument.Parse(session.Document);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
            return;
        }
        if (parsed.Room == null || parsed.Errors.Count > 0)
        {
            Ui.ShowError(this, L.T("The room has errors: fix them first (Tools > Check room says which)."));
            return;
        }
        testing = true;
        try
        {
            string path = RoomPlayTest.FileOf(info.Dungeon, info.Id);
            File.WriteAllText(path, RoomPlayTest.MapText(info.Dungeon, parsed.Room), new System.Text.UTF8Encoding(false));
            statusLabel.Text = L.T("Starting the test server and the game...");
            bool opened = await MapTestRunner.RunAsync(context, this, path);
            statusLabel.Text = opened
                ? L.T("The game is on this room. After changing it, press Play test again, or type /restart in the game's chat.")
                : L.T("The test did not start.");
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }

    private void CheckMap()
    {
        bool room = InRoomMode;
        List<MapIssue> issues = room ? RoomDocument.Issues(session.Document) : MapValidator.Validate(session.Document);
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        issuesLabel.Text = issues.Count == 0 ? "" : L.F("{0} error(s), {1} warning(s)", errors, issues.Count - errors);
        using var dialog = new ValidationDialog(issues, room ? CheckMode.ReportRoom : CheckMode.Report);
        dialog.ShowDialog(this);
    }

    private void CenterMap()
    {
        session.Checkpoint();
        if (!MapTransforms.CenterOnGrid(session.Document))
        {
            Ui.ShowInfo(this, L.T("The map has no floor yet, or it is already centered."));
            return;
        }
        session.Touch();
        ReloadVisiblePage();
        canvas.FitToMap();
    }

    private void EditText()
    {
        // In room mode the text is the room file as it would be saved (the unit types are the dungeon's, with `typeOverrides` for what this room changes).
        bool room = InRoomMode;
        string before;
        try
        {
            before = room ? RoomDocument.ToText(session.Document) : session.Document.Serialize();
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
            return;
        }
        using var dialog = new RawJsonDialog(before);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string text = dialog.EditedText.Replace("\r\n", "\n");
        if (text == before.Replace("\r\n", "\n")) return;
        try
        {
            if (room)
            {
                // the text is a room file: it becomes the document again (the room keeps its place in the dungeon; the id and the type follow the text)
                RoomInfo info = session.Document.Room!;
                RoomType type = ProceduralRules.TryParseType(Json.Str(session.Document.Root, "type"), out RoomType now) ? now : RoomType.Common;
                MapDocument edited = RoomDocument.Open(info.Dungeon, type, info.Id, text, info.Path);
                session.ReplaceText(edited.Serialize());
                // the floor art and the flags of the new document stay as the dungeon gives them
                session.Document.Room!.HallFollowsFloor = edited.Room!.HallFollowsFloor;
                session.Document.Room.SynthesizedHall = edited.Room.SynthesizedHall;
            }
            else session.ReplaceText(text);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("The text is not a valid map:\n{0}", e.Message));
        }
    }

    // ------------------------------------------------------------------ canvas and session events

    private void OnCommand(string command)
    {
        switch (command)
        {
            case "undo":
                session.Undo();
                break;
            case "redo":
                session.Redo();
                break;
            case "save":
                Save(false);
                break;
        }
    }

    // The object picked on the canvas is shown in the tabs that have its fields and the first of them is selected.
    // Every tab always stays visible.
    private void OnCanvasSelection()
    {
        MapObject? item = canvas.Selected;
        if (item == null)
        {
            ShowTabs(allTabs, null);
            return;
        }

        TabPage? first = null;
        var related = new HashSet<TabPage>();
        foreach (EditorPage page in pageList)
        {
            // A page that was not on screen yet has no lists: load it before asking it to show the object.
            if (stalePages.Remove(page)) page.Reload();
            if (!page.ShowObject(item)) continue;
            TabPage? tab = TabOf(page);
            if (tab == null) continue;
            related.Add(tab);
            first ??= tab;
        }
        if (related.Count == 0)
        {
            ShowTabs(allTabs, null);
            return;
        }
        ShowTabs(allTabs, first);
    }

    private TabPage? TabOf(EditorPage? page)
    {
        if (page == null) return null;
        return allTabs.FirstOrDefault(tab => tab.Controls.Contains(page));
    }

    // Puts exactly these tabs in the tab control (in their usual order) and selects one.
    private void ShowTabs(IReadOnlyList<TabPage> wanted, TabPage? select)
    {
        bool same = pages.TabPages.Count == wanted.Count && wanted.Select((tab, i) => ReferenceEquals(pages.TabPages[i], tab)).All(x => x);
        if (!same)
        {
            TabPage? keep = pages.SelectedTab;
            pages.SuspendLayout();
            try
            {
                pages.TabPages.Clear();
                pages.TabPages.AddRange(wanted.ToArray());
                if (select == null && keep != null && wanted.Contains(keep)) select = keep;
            }
            finally
            {
                pages.ResumeLayout(true);
            }
        }
        if (select != null && !ReferenceEquals(pages.SelectedTab, select)) pages.SelectedTab = select;
        ReloadVisiblePage();
    }

    // The canvas added, removed or moved objects (the end of a drag or of a paint stroke): the lists of the visible page are
    // read again, and the refresh that was waiting for the edit to finish is not needed any more.
    private void OnStructureChanged()
    {
        settled.Cancel();
        canvasEditedForms = false;
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ReloadVisiblePage();
        RefreshChoices();
    }

    // A drag, a paint stroke or a held spin button changes the map on every step: here only the cheap part runs (the file name
    // gets its *). The forms of the pages and the lists of the palette wait until the edit is finished (OnEditSettled):
    // rereading the forms of the pages took ~60 ms, which held the map back while an object was dragged.
    private void OnSessionChanged()
    {
        UpdateFileLabel();
        // A change made on the canvas changes numbers the pages show (a change made in a form already shows in that form).
        if (canvas.Focused || canvas.Capture) canvasEditedForms = true;
        settled.Request();
    }

    // The edit is finished: types, rooms and areas made in the pages feed the palette, and the page on screen shows the numbers
    // the canvas changed. The other pages are read again when they are shown.
    private void OnEditSettled()
    {
        RefreshChoices();
        if (!canvasEditedForms) return;
        canvasEditedForms = false;
        EditorPage? visible = PageOf(pages.SelectedTab);
        foreach (EditorPage page in pageList)
        {
            if (!ReferenceEquals(page, visible)) stalePages.Add(page);
        }
        if (visible == null) return;
        if (stalePages.Remove(visible)) visible.Reload();
        else RefreshForms(visible);
    }

    private void OnSessionReplaced()
    {
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ApplyMode();
        ReloadVisiblePage();
        RefreshChoices();
        UpdateFileLabel();
    }

    // The references to an AI or a formation inside the open map (see AiReferences). apply false only counts them.
    private int ReplaceReferencesInMap(JsonRefReplacer replacer, bool apply)
    {
        if (!apply) return JsonStringRefs.Replace(session.Document.Root.DeepClone(), replacer);
        session.Checkpoint();
        int count = JsonStringRefs.Replace(session.Document.Root, replacer);
        if (count == 0) return 0;
        session.Touch();
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ReloadVisiblePage();
        return count;
    }

    // The game data was read again (in the background, after the game folder changed).
    private void OnGameDataChanged() => canvas.Invalidate();

    private void OnGameFolderChanged()
    {
        EditorAssets.Load(context.GameFolder);
        canvas.Invalidate();
    }

    private void ReloadVisiblePage()
    {
        EditorPage? page = PageOf(pages.SelectedTab);
        if (page == null) return;
        if (stalePages.Remove(page)) page.Reload();
    }

    private void ReloadStalePage() => ReloadVisiblePage();

    private EditorPage? PageOf(TabPage? tab)
    {
        if (tab == null) return null;
        foreach (Control control in tab.Controls)
        {
            if (control is EditorPage page) return page;
        }
        return null;
    }

    private static void RefreshForms(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is JsonForm form) form.RefreshValues();
            else RefreshForms(child);
        }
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
