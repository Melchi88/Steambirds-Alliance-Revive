using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// The tools of the map editor: the palette on the left (tools in groups, each with its color and icon), and the bar over the map
// with the chosen tool's name, its options and a line on how to use it.
internal sealed partial class MapEditorTab
{
    private readonly List<(ToolGroupHeading Heading, List<EditorTool> Tools)> paletteGroups = new List<(ToolGroupHeading, List<EditorTool>)>();
    private readonly Dictionary<EditorTool, (string Name, string Hint)> toolTexts = new Dictionary<EditorTool, (string, string)>();
    private FlowLayoutPanel toolBar = null!;
    private ToolBadge toolBadge = null!;
    private Label toolHint = null!;
    private ThemedButton roomBack = null!;

    // ------------------------------------------------------------------ palette

    private FlowLayoutPanel BuildPalette()
    {
        var panel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            // Room for the vertical scroll bar of a short window: without it the names are cut and a horizontal bar shows.
            Width = LogicalToDeviceUnits(162) + SystemInformation.VerticalScrollBarWidth,
            Padding = new Padding(3, 4, 3, 4)
        };
        List<EditorTool>? group = null;

        void Group(ToolGroup kind, string name)
        {
            var heading = new ToolGroupHeading(kind, L.T(name));
            group = new List<EditorTool>();
            paletteGroups.Add((heading, group));
            panel.Controls.Add(heading);
        }

        void Tool(EditorTool tool, string text, string help, string hint)
        {
            var button = new ToolButton(tool, L.T(text));
            context.ToolTip.SetToolTip(button, L.T(help));
            button.Click += (_, _) =>
            {
                canvas.Tool = tool;
                canvas.Focus();
            };
            toolButtons[tool] = button;
            toolHelp[tool] = L.T(help);
            toolTexts[tool] = (L.T(text), L.T(hint));
            group?.Add(tool);
            panel.Controls.Add(button);
        }

        Tool(EditorTool.Select, "Select / move", "Click selects, drag moves. Move the view with the middle button, the right button or Space+drag.",
            "Click selects, drag moves; Shift or Ctrl+click selects more.");
        Tool(EditorTool.Measure, "Measure", "Drag from one point to another to read the distance in map units (u) and in tiles. It catches on objects and follows the snapping. Changes nothing in the map. Key: M.",
            "Drag to read a distance; Shift keeps it straight, Esc ends.");

        Group(ToolGroup.Terrain, "Terrain");
        Tool(EditorTool.Floor, "Floor", "Left button paints floor tiles, right button erases. With \"Rectangle\" on, drag a rectangle.",
            "Left button paints, right button erases.");
        Tool(EditorTool.Walls, "Walls", "Left button closes a wall cell, right button opens it. Walls only exist on tiles with floor.",
            "Left button closes a wall cell, right button opens it.");
        Tool(EditorTool.Collision, "Invisible walls", "Drag over the map to add a solid invisible rectangle aligned to 3 u sub-cells. Select one to move or resize it; edit its name and bounds in Objects > Invisible walls.",
            "Drag to add a solid rectangle that is not drawn.");
        Tool(EditorTool.Door, "Door", "Room mode. Click the outer wall of the room to put a door there, or to take the door that is there away. The generator joins a door to another room or to a corridor.",
            "Click the outer wall to add or take a door.");

        Group(ToolGroup.Access, "Start and end");
        Tool(EditorTool.Entrance, "Entrance", "Click to set where the planes appear.", "Click where the planes appear.");
        Tool(EditorTool.Exit, "Exit", "Click to place the point where the exit carrier appears.", "Click where the exit carrier appears.");
        Tool(EditorTool.Checkpoint, "Checkpoint", "Click to place a respawn point.", "Click to place a respawn point.");

        // First the two tools that put one box per click, then the two that draw a whole gate by dragging; each pair without and with the shield.
        Group(ToolGroup.Gates, "Gates");
        Tool(EditorTool.DestroyableBox, "Destroyable box", "Click to put one box of a destroyable wall of this dungeon: the players shoot it down. The wall is chosen above the map. Right button takes it away.",
            "Left button places a box, right button takes it away.");
        Tool(EditorTool.ShieldedBox, "Shielded box", "Click to put one box of a wall of this dungeon wearing the enemy shield: it takes no damage. The wall is chosen above the map. Right button takes it away. It stays until its \"Opens when\" is true (Gates tab).",
            "Left button places a shielded box, right button takes it away.");
        Tool(EditorTool.Gate, "Gate", "Drag along a row (or a column) of cells to place a gate. The type is chosen above the map.",
            "Drag along a row or a column of cells.");
        Tool(EditorTool.ShieldedGate, "Shielded gate", "Drag along a row (or a column) to place a gate with a shield: invulnerable boxes that close the way. A click makes one tile. No unit type has to be made first (the map gets one by itself). It stays closed until you say when it opens, in the Gates tab (Opens when).",
            "Drag along a row or a column; a click makes one tile.");

        Group(ToolGroup.Content, "Enemies and objects");
        Tool(EditorTool.Unit, "Enemy", "Click to place an enemy of the chosen type in the chosen room. Right button removes one.",
            "Left button places the enemy, right button removes one.");
        Tool(EditorTool.StorageCarrier, "Storage carrier", "Click to place the storage carrier: a small carrier where the players dock to open their storage, like the one in the room before the boss in the original game. It appears when the dungeon starts. Objects tab, Buildings, says when it leaves.",
            "Click to place the storage carrier.");
        autoRoomsButton = new ThemedButton { Text = L.T("Auto rooms"), Glyph = "", Compact = true, AutoSize = false, Margin = new Padding(2, 3, 2, 1) };
        autoRoomsButton.Size = new Size(LogicalToDeviceUnits(148), LogicalToDeviceUnits(28));
        autoRoomsButton.Click += (_, _) => AutoSetRooms();
        context.ToolTip.SetToolTip(autoRoomsButton, L.T("Gives each enemy the room whose area it stands in. The ones outside every room are listed first: make them free, or move them yourself."));
        panel.Controls.Add(autoRoomsButton);

        Group(ToolGroup.Markers, "Markers");
        Tool(EditorTool.Point, "Point", "A named place the script or the server looks up.", "Click to place a named point.");
        Tool(EditorTool.GroupPoint, "Group point", "A place that belongs to a group of points (the group name is chosen above the map).",
            "Click to add a point to the group.");
        Tool(EditorTool.Area, "Area", "Drag a rectangle: the zone where the enemy AI of a room stays.", "Drag a rectangle: where the enemies of a room stay.");
        Tool(EditorTool.Line, "Line", "Click to place a line at that v (wakes up the room when the player crosses it).", "Click to place a line at that v.");
        Tool(EditorTool.Route, "Route", "Click to add points to a route; Esc ends it.", "Click to add points; Esc ends the route.");
        Tool(EditorTool.Sign, "Sign", "A text on the floor, shown when a plane comes near.", "Click to place a text on the floor.");

        // The same width with or without the vertical scroll bar: a button wider than the room left makes a horizontal
        // bar, and that one stays after the buttons shrink.
        int width = panel.Width - SystemInformation.VerticalScrollBarWidth - panel.Padding.Horizontal - 4;
        foreach (Control control in panel.Controls) control.Width = width;
        return panel;
    }

    // ------------------------------------------------------------------ the bar over the map

    private FlowLayoutPanel BuildToolBar(out AssetPickerBox types, out ComboBox rooms, out AssetPickerBox gateTypes, out TextBox group, out ComboBox snap)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(6, 4, 6, 4),
            MinimumSize = new Size(0, LogicalToDeviceUnits(40))
        };
        toolBar = bar;
        bar.Paint += (_, e) =>
        {
            using var line = new Pen(Theme.P.Border);
            e.Graphics.DrawLine(line, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        roomBack = new ThemedButton { Text = L.T("Back to the Room editor"), Glyph = "", Compact = true, Margin = new Padding(0, 2, 10, 2), Visible = false };
        roomBack.Click += (_, _) => context.OpenRoomEditor?.Invoke(session.Document.Room?.Dungeon ?? "");
        bar.Controls.Add(roomBack);
        toolBadge = new ToolBadge { Margin = new Padding(0, 2, 10, 2) };
        bar.Controls.Add(toolBadge);

        // Every option (label + box) lives in its own holder, so the bar only lays out whole options and a label can never
        // end up apart from its box.
        types = TypeOption(bar, "Enemy type", "Unit type the Enemy tool places (the types of this map, Units tab). Click to pick it from pictures.", "type");
        rooms = OptionBox(bar, "Room", "Room that receives the enemies placed with the Enemy tool (Rooms tab).", "room");
        gateTypes = TypeOption(bar, "Gate type", "Unit type the gate is made of: the blocks that close the way until the gate opens. Click to pick it from pictures.", "gate");
        wallBox = OptionBox(bar, "Wall", "The destroyable wall of this dungeon that the Destroyable box and Shielded box tools place.", "wall");
        wallBox.DropDownWidth = 340;
        wallNote = Ui.Note("");
        wallNote.Anchor = AnchorStyles.Left;
        wallNote.Margin = new Padding(3, 0, 3, 0);
        wallBox.Parent!.Controls.Add(wallNote);

        Label groupLabel = Ui.Text(L.T("Group name"));
        group = new ThemedTextBox { Width = LogicalToDeviceUnits(130) };
        optionControls["group"] = new Control[] { OptionHolder(bar, groupLabel, group) };
        string groupHelp = L.T("Group of points the Group point tool adds to. A new name creates a new group.");
        context.ToolTip.SetToolTip(groupLabel, groupHelp);
        context.ToolTip.SetToolTip(group, groupHelp);

        Label snapLabel = Ui.Text(L.T("Snap (u)"));
        snap = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(70) };
        snap.Items.AddRange(ViewAids.SnapSteps.Select(s => (object)(s == 0 ? L.T("Off") : s.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))).ToArray());
        snap.SelectedIndex = Array.IndexOf(ViewAids.SnapSteps, ViewAids.Shared.SnapStep);
        string snapHelp = L.T("Placing and moving objects rounds their position to this step, in map units (u). Off = free position. A tile is 12 u.");
        context.ToolTip.SetToolTip(snapLabel, snapHelp);
        context.ToolTip.SetToolTip(snap, snapHelp);
        optionControls["snap"] = new Control[] { OptionHolder(bar, snapLabel, snap) };

        var rectangle = new ThemedCheckBox { Text = L.T("Rectangle"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 10, 3) };
        var wallTile = new ThemedCheckBox { Text = L.T("Walls by tile"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 10, 3) };
        context.ToolTip.SetToolTip(rectangle, L.T("Floor and Walls tools: drag a rectangle instead of painting cell by cell."));
        context.ToolTip.SetToolTip(wallTile, L.T("Walls tool: one click closes the whole tile edge (4 cells)."));
        rectangle.CheckedChanged += (_, _) => canvas.RectangleMode = rectangle.Checked;
        wallTile.CheckedChanged += (_, _) => canvas.WallTileSized = wallTile.Checked;
        bar.Controls.Add(rectangle);
        bar.Controls.Add(wallTile);
        optionControls["rectangle"] = new Control[] { rectangle };
        optionControls["wallTile"] = new Control[] { wallTile };

        toolHint = Ui.Note("");
        toolHint.Anchor = AnchorStyles.Left;
        toolHint.Margin = new Padding(3, 3, 3, 3);
        toolHint.UseMnemonic = false;
        bar.Controls.Add(toolHint);
        bar.SizeChanged += (_, _) =>
        {
            int width = Math.Max(120, bar.Width - bar.Padding.Horizontal - 6);
            if (toolHint.MaximumSize.Width != width) toolHint.MaximumSize = new Size(width, 0);
        };

        // The boxes write into the canvas options.
        AssetPickerBox typeBox = types;
        ComboBox roomBoxLocal = rooms;
        AssetPickerBox gateBoxLocal = gateTypes;
        TextBox groupLocal = group;
        ComboBox snapLocal = snap;
        typeBox.TextChanged += (_, _) => { if (!settingChoices) canvas.PlaceType = typeBox.Value; };
        roomBoxLocal.SelectedIndexChanged += (_, _) => { if (!settingChoices) canvas.PlaceRoom = roomBoxLocal.Text; };
        gateBoxLocal.TextChanged += (_, _) => { if (!settingChoices) canvas.GateType = gateBoxLocal.Value; };
        wallBox.SelectedIndexChanged += (_, _) =>
        {
            if (!settingChoices) canvas.WallType = ChosenWall();
            UpdateWallNote();
        };
        groupLocal.TextChanged += (_, _) => canvas.PlaceGroup = groupLocal.Text;
        snapLocal.SelectedIndexChanged += (_, _) =>
        {
            if (settingChoices || snapLocal.SelectedIndex < 0) return;
            ViewAids.Shared.SnapStep = ViewAids.SnapSteps[snapLocal.SelectedIndex];
            // Choosing a step here also means wanting to snap.
            ViewAids.Shared.SnapOn = true;
            ViewAids.Shared.Commit();
        };
        return bar;
    }

    // The same, for a unit type of the map: a field with the picture of the type that opens the picker.
    private AssetPickerBox TypeOption(FlowLayoutPanel bar, string caption, string help, string key)
    {
        Label label = Ui.Text(L.T(caption));
        var box = new AssetPickerBox(editor.MapTypeCatalogOnly) { Width = LogicalToDeviceUnits(150), AllowEmpty = false, EmptyText = L.T("(no unit type)") };
        context.ToolTip.SetToolTip(label, L.T(help));
        context.ToolTip.SetToolTip(box, L.T(help));
        optionControls[key] = new Control[] { OptionHolder(bar, label, box) };
        return box;
    }

    private ComboBox OptionBox(FlowLayoutPanel bar, string caption, string help, string key)
    {
        Label label = Ui.Text(L.T(caption));
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(140), DropDownWidth = 260 };
        context.ToolTip.SetToolTip(label, L.T(help));
        context.ToolTip.SetToolTip(box, L.T(help));
        optionControls[key] = new Control[] { OptionHolder(bar, label, box) };
        return box;
    }

    // A label beside its box, in one holder that grows with them; the holder is what the bar shows or hides.
    private static Control OptionHolder(FlowLayoutPanel bar, Control label, Control box)
    {
        var holder = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 1, 10, 1)
        };
        label.Anchor = AnchorStyles.Left;
        label.Margin = new Padding(3, 0, 3, 0);
        box.Anchor = AnchorStyles.Left;
        box.Margin = new Padding(0, 1, 0, 1);
        holder.Controls.Add(label);
        holder.Controls.Add(box);
        bar.Controls.Add(holder);
        return holder;
    }

    // ------------------------------------------------------------------ following the map and the tool

    // A tool that needs something the map does not have yet is greyed out, and its tip says what is missing.
    private void UpdateToolAvailability()
    {
        bool floor = session.Document.Floor.TileCount > 0;
        bool types = editor.TypeNames().Any();
        bool rooms = editor.RoomNames().Any();
        string? Missing(EditorTool tool) => tool switch
        {
            EditorTool.Walls or EditorTool.DestroyableBox or EditorTool.ShieldedBox when !floor => L.T("Needs floor: draw some with the Floor tool first."),
            EditorTool.Gate when !types => L.T("Needs a unit type: make one in the Units tab first."),
            EditorTool.Unit when !types => L.T("Needs a unit type: make one in the Units tab first."),
            EditorTool.Unit when !rooms => L.T("Needs a room: make one in the Rooms tab first (that tab needs an area)."),
            _ => null
        };
        // A room has no entrance (the middle of the start room is it), no checkpoint, line or sign (the dungeon decides them), and it brings its own unit types:
        // the shielded gate would need a type it has not. Only the boss room has the exit. Only a room has doors.
        bool room = InRoomMode;
        bool dungeon = IsDungeonDocument();
        RoomType roomType = RoomTypeNow;
        bool Wanted(EditorTool tool) => tool switch
        {
            EditorTool.Door => room,
            EditorTool.Entrance or EditorTool.Checkpoint or EditorTool.Line or EditorTool.Sign or EditorTool.ShieldedGate or EditorTool.Collision => !room,
            EditorTool.Exit => !room || roomType == RoomType.Boss,
            EditorTool.DestroyableBox or EditorTool.ShieldedBox => dungeon,
            _ => true
        };
        foreach (KeyValuePair<EditorTool, ToolButton> pair in toolButtons)
        {
            string? reason = Missing(pair.Key);
            pair.Value.Available = reason == null;
            pair.Value.Visible = Wanted(pair.Key);
            context.ToolTip.SetToolTip(pair.Value, reason == null ? toolHelp[pair.Key] : toolHelp[pair.Key] + "\n" + reason);
        }
        foreach ((ToolGroupHeading heading, List<EditorTool> tools) in paletteGroups) heading.Visible = tools.Any(Wanted);
        if (toolButtons.TryGetValue(canvas.Tool, out ToolButton? current) && (!current.Available || !current.Visible)) canvas.Tool = EditorTool.Select;

        autoRoomsButton.Visible = dungeon;
        roomBack.Visible = room;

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

    // The bar shows the chosen tool, only the options it uses, and how to use it.
    private void UpdateOptions()
    {
        EditorTool tool = canvas.Tool;
        bool places = tool is EditorTool.Select or EditorTool.Entrance or EditorTool.Exit or EditorTool.Checkpoint or EditorTool.Point or
            EditorTool.GroupPoint or EditorTool.Sign or EditorTool.Line or EditorTool.Unit or EditorTool.Route or EditorTool.StorageCarrier or EditorTool.Measure;
        var visible = new Dictionary<string, bool>
        {
            ["type"] = tool == EditorTool.Unit,
            ["room"] = tool == EditorTool.Unit,
            ["gate"] = tool == EditorTool.Gate,
            ["wall"] = tool is EditorTool.DestroyableBox or EditorTool.ShieldedBox,
            ["group"] = tool == EditorTool.GroupPoint,
            ["snap"] = places,
            ["rectangle"] = tool is EditorTool.Floor or EditorTool.Walls,
            ["wallTile"] = tool == EditorTool.Walls
        };
        toolBar.SuspendLayout();
        foreach (KeyValuePair<string, Control[]> pair in optionControls)
        {
            foreach (Control control in pair.Value) control.Visible = visible[pair.Key];
        }
        if (toolTexts.TryGetValue(tool, out (string Name, string Hint) text))
        {
            toolBadge.Show(tool, text.Name);
            toolHint.Text = text.Hint;
        }
        UpdateWallNote();
        toolBar.ResumeLayout(true);
    }

    // The lists of the bar follow the map: unit types, rooms and gate types.
    private void RefreshChoices()
    {
        settingChoices = true;
        try
        {
            FillTypeBox(unitTypeBox, editor.TypeNames().ToList(), canvas.PlaceType);
            FillBox(roomBox, editor.RoomNames().ToList(), canvas.PlaceRoom);
            FillTypeBox(gateTypeBox, editor.TypeNames().ToList(), canvas.GateType);
            FillWalls();
        }
        finally
        {
            settingChoices = false;
        }
        canvas.PlaceType = unitTypeBox.Value;
        canvas.PlaceRoom = roomBox.Text;
        canvas.GateType = gateTypeBox.Value;
        canvas.WallType = ChosenWall();
        UpdateToolAvailability();
        UpdateOptions();
        UpdateTabTitles();
        SyncSelectionTab();
    }

    // The tabs say how many of each the map has, and how many enemies are selected, as long as all of them fit: in a narrow
    // panel the counts go, so no tab ends up behind scroll arrows.
    private void UpdateTabTitles() => UpdateTabTitles(canvas.SelectedUnits().Count);

    private void UpdateTabTitles(int selected)
    {
        if (roomsTab == null || allTabs.Count == 0) return;
        JsonObject root = session.Document.Root;
        int Count(string key) => Json.ArrOrNull(root, key)?.Count ?? 0;
        var titles = new List<(TabPage Tab, string Name, int Count)>
        {
            (InRoomMode ? roomTab : mapTab, InRoomMode ? L.T("Room") : L.T("Map"), 0),
            (roomsTab, InRoomMode ? L.T("Encounters") : L.T("Rooms"), Count("encounters")),
            (unitsTab, L.T("Units"), Json.ObjOrNull(root, "types")?.Count ?? 0),
            (gatesTab, L.T("Gates"), Count("gates") + Count("sideGates")),
            (pointsTab, L.T("Objects"), 0),
            (scriptTab, L.T("Script"), Json.ArrOrNull(Json.ObjOrNull(root, "script"), "rules")?.Count ?? 0)
        };
        if (!InRoomMode) titles.Add((hintsTab, L.T("Hints"), Json.ArrOrNull(Json.ObjOrNull(root, "clientInfo"), "events")?.Count ?? 0));
        if (selected > 0) titles.Add((selectionTab, L.T("Selection"), selected > 1 ? selected : 0));

        static string With(string name, int count) => count > 0 ? name + " (" + count + ")" : name;
        bool counts = true;
        if (pages.IsHandleCreated && pages.TabCount > 0)
        {
            int Measure(string text) => TextMeasure.Measure(text, pages.Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
            // What a tab takes besides its text, as the control lays it out now.
            int extra = pages.GetTabRect(0).Width - Measure(pages.TabPages[0].Text);
            counts = titles.Sum(t => Measure(With(t.Name, t.Count)) + extra) <= pages.Width - 4;
        }

        bool changed = false;
        foreach ((TabPage tab, string name, int count) in titles)
        {
            string text = counts ? With(name, count) : name;
            if (tab.Text == text) continue;
            tab.Text = text;
            changed = true;
        }
        if (changed) pages.Invalidate();
    }

    // The bar's unit type: the one that was chosen while the map still has it, else the first type of the map.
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
}

// The chosen tool in the bar over the map: its icon and name on a plate of its group's color.
internal sealed class ToolBadge : Control, IThemeDrawn
{
    private EditorTool tool;

    public ToolBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(LogicalToDeviceUnits(130), LogicalToDeviceUnits(28));
        Anchor = AnchorStyles.Left;
    }

    public void Show(EditorTool next, string name)
    {
        tool = next;
        Text = name;
        int width = TextMeasure.Measure(name, Ui.BoldFont).Width + Dpi.Px(this, 40);
        if (Width != width) Width = width;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Color tone = ToolIcons.Tone(ToolIcons.GroupOf(tool));
        Dpi.Smooth(g);
        using (var path = Dpi.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Dpi.Px(this, 6)))
        {
            using var back = new SolidBrush(Theme.Blend(backdrop, tone, 0.18f));
            using var pen = new Pen(Theme.Blend(backdrop, tone, 0.55f));
            g.FillPath(back, path);
            g.DrawPath(pen, path);
        }
        int icon = Dpi.Px(this, 16);
        ToolIcons.Draw(g, tool, new Rectangle(Dpi.Px(this, 9), (Height - icon) / 2, icon, icon), tone);
        TextRenderer.DrawText(g, Text, Ui.BoldFont, new Rectangle(Dpi.Px(this, 31), 0, Width - Dpi.Px(this, 32), Height), p.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
