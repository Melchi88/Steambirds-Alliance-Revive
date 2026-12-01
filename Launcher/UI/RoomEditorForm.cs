using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The room editor: one room of a procedural dungeon (procedural_dungeons\<dungeon>\<type>\<id>.json). The canvas edits the shape (whole tiles: the wall
// ring closes it by itself), the doors and the enemies; the side panel the name, the type, the weight and the wall thickness. After every change the room is
// checked by the same parser the server uses (RoomFile.Parse), with the limits of the dungeon's settings, and the result is under the canvas; a room with
// an error is not saved. What the editor does not show (waves, gates, decoration, script, notes) stays in the file as it was (RoomModel).
internal sealed class RoomEditorForm : Form
{
    private readonly string dungeon;
    private readonly LauncherContext? context;
    private readonly RoomModel model;
    private readonly string? originalPath;
    private readonly RoomLimits limits;
    private readonly RoomCanvas canvas;
    private readonly Label status;
    private readonly Label hint;
    private readonly ListBox enemyTypes;
    private readonly ThemedButton[] toolButtons;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton playButton;
    private bool testing;
    private bool dirty;
    private readonly ThemedCheckBox ghostBox;
    private readonly ThemedComboBox ghostDoor;
    private readonly ThemedComboBox ghostShape;
    private readonly ThemedButton ghostPrev;
    private readonly ThemedButton ghostNext;
    private readonly Label ghostText;
    private List<RoomGhost> ghosts = new List<RoomGhost>();
    private int ghostIndex;
    private ProceduralFolder? folderOfRooms;          // the rooms of the dungeon on disk, the neighbors a door can get
    private Action refreshProperties = () => { };     // puts the model's name, type, weight... back in their boxes (after the text editor changed them)

    public RoomEditorForm(string dungeon, RoomModel model, string? originalPath, LauncherContext? context = null)
    {
        this.dungeon = dungeon;
        this.context = context;
        this.model = model;
        this.originalPath = originalPath;
        limits = ReadLimits(dungeon);

        Text = L.F("Room editor: {0}", model.Name.Length > 0 ? model.Name : model.Id);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(1000, 640);
        ClientSize = new Size(1180, 820);
        ShowInTaskbar = false;

        // ---------------------------------------------------------------- the canvas
        canvas = new RoomCanvas { Dock = DockStyle.Fill, Model = model };
        canvas.Edited += () => { dirty = true; Validate_(); };
        canvas.Hint += text => Ui.SetStatus(hint!, text, TextRole.Warn);

        // ---------------------------------------------------------------- tools
        toolButtons = new[]
        {
            Ui.Button(L.T("Shape"), (_, _) => UseTool(RoomTool.Shape)),
            Ui.Button(L.T("Doors"), (_, _) => UseTool(RoomTool.Doors)),
            Ui.Button(L.T("Enemies"), (_, _) => UseTool(RoomTool.Enemies))
        };
        var tools = Ui.WrapFlow(toolButtons.Cast<Control>().ToArray());

        enemyTypes = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Height = 220 };
        foreach ((string id, string name) in ReadTypes(dungeon)) enemyTypes.Items.Add(name.Length > 0 && name != id ? id + "  (" + name + ")" : id);
        enemyTypes.SelectedIndexChanged += (_, _) =>
        {
            string text = enemyTypes.SelectedItem as string ?? "";
            canvas.EnemyType = text.Split(' ')[0];
        };

        // ---------------------------------------------------------------- properties
        var nameBox = new ThemedTextBox { Text = model.Name, Width = 250 };
        nameBox.TextChanged += (_, _) => { model.Name = nameBox.Text; MarkChanged(); };
        var typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeBox.Items.Add(ProceduralRules.FolderName(type));
        typeBox.SelectedItem = ProceduralRules.FolderName(model.Type);
        typeBox.SelectedIndexChanged += (_, _) =>
        {
            if (!ProceduralRules.TryParseType(typeBox.SelectedItem as string, out RoomType chosen)) return;
            model.Type = chosen;
            MarkChanged();
        };
        var weightBox = new NumberBox { Minimum = 0, Maximum = 100, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Math.Clamp(model.Weight, 0, 100), Width = 90, TextAlign = HorizontalAlignment.Right };
        weightBox.ValueChanged += (_, _) => { model.Weight = (double)weightBox.Value; MarkChanged(); };
        var uniqueBox = new ThemedCheckBox { Text = L.T("At most once in a dungeon"), OffText = L.T("At most once in a dungeon"), Switch = true, Checked = model.Unique };
        uniqueBox.CheckedChanged += (_, _) => { model.Unique = uniqueBox.Checked; MarkChanged(); };
        var thicknessBox = new NumberBox { Minimum = 1, Maximum = 3, Value = Math.Clamp(model.Thickness, 1, 3), Width = 70, TextAlign = HorizontalAlignment.Right, Enabled = model.ShapeEditable };
        thicknessBox.ValueChanged += (_, _) =>
        {
            model.Thickness = (int)thicknessBox.Value;
            foreach (RoomDoorMark door in model.Doors) door.Thickness = model.Thickness;     // a door goes through the whole wall
            MarkChanged();
        };

        refreshProperties = () =>
        {
            nameBox.Text = model.Name;
            typeBox.SelectedItem = ProceduralRules.FolderName(model.Type);
            weightBox.Value = (decimal)Math.Clamp(model.Weight, 0, 100);
            uniqueBox.Checked = model.Unique;
            thicknessBox.Value = Math.Clamp(model.Thickness, 1, 3);
            thicknessBox.Enabled = model.ShapeEditable;
        };

        ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
        tip.SetToolTip(weightBox, L.T("How likely the generator is to pick this room among the rooms of its type (0 = never)."));
        tip.SetToolTip(thicknessBox, L.T("Cells of wall around the room (a cell is 3 units, a tile is 4 cells). The doors go through the whole wall. Rooms 2 tiles wide need 1."));
        tip.SetToolTip(typeBox, L.T("The folder the room is in: the generator picks the start, common, loot, miniboss, boss and trophy rooms of a dungeon from the folders of those names."));

        Control Block(string caption, Control field)
        {
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 0, 8) };
            Label label = Ui.Note(caption);
            label.Margin = new Padding(3, 0, 3, 2);
            box.Controls.Add(label);
            box.Controls.Add(field);
            return box;
        }

        // ---------------------------------------------------------------- the neighbors a door can get
        ghostBox = new ThemedCheckBox { Text = L.T("Show a neighbor on a door"), OffText = L.T("Show a neighbor on a door"), Switch = true };
        ghostDoor = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
        ghostShape = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
        foreach (string shape in new[] { L.T("Any way"), L.T("Touching"), L.T("Straight corridor"), L.T("L corridor"), L.T("Z corridor") }) ghostShape.Items.Add(shape);
        ghostShape.SelectedIndex = 0;
        ghostPrev = Ui.Button("<", (_, _) => StepGhost(-1));
        ghostNext = Ui.Button(">", (_, _) => StepGhost(1));
        ghostText = Ui.Wrapping("", 270, gray: true);
        ghostBox.CheckedChanged += (_, _) =>
        {
            if (ghostBox.Checked) folderOfRooms = null;     // the rooms may have changed on disk since the last time
            ghostIndex = 0;
            RefreshGhosts();
        };
        ghostDoor.SelectedIndexChanged += (_, _) => { ghostIndex = 0; RefreshGhosts(); };
        ghostShape.SelectedIndexChanged += (_, _) => { ghostIndex = 0; RefreshGhosts(); };
        var ghostArrows = Ui.Flow(ghostPrev, ghostNext);

        Label toolHelp = Ui.Wrapping(L.T("Shape: click or drag over tiles to add or take them away. Doors: click the outer wall to put a door there or take it away. Enemies: pick a type, click the floor to place it, drag to move, Q and E turn it, Delete removes it. Wheel zooms, drag with the right button moves the view."), 270, gray: true);
        var side = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 300, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(4, 4, 4, 4), AutoScroll = true };
        side.Controls.Add(Block(L.T("Tool"), tools));
        foreach (ThemedButton button in toolButtons) tip.SetToolTip(button, toolHelp.Text);
        side.Controls.Add(Block(L.T("Enemy type (Enemies tool)"), new Panel { Width = 270, Height = 120, Controls = { enemyTypes } }));
        side.Controls.Add(Block(L.T("Name"), nameBox));
        side.Controls.Add(Block(L.T("Type of room"), typeBox));
        side.Controls.Add(Block(L.T("Weight"), weightBox));
        side.Controls.Add(uniqueBox);
        side.Controls.Add(Block(L.T("Wall thickness (cells)"), thicknessBox));
        side.Controls.Add(ghostBox);
        side.Controls.Add(Block(L.T("Neighbor on the door"), ghostDoor));
        side.Controls.Add(Block(L.T("Joined by"), ghostShape));
        side.Controls.Add(Block(L.T("Other neighbor"), ghostArrows));
        side.Controls.Add(ghostText);
        ThemedButton textButton = Ui.Button(L.T("Edit as text..."), (_, _) => EditAsText());
        tip.SetToolTip(textButton, L.T("The whole room file as text: the waves, gates, script and everything else the mouse tools do not draw."));
        side.Controls.Add(textButton);

        // ---------------------------------------------------------------- bottom: what the check says, Save and Close
        status = Ui.Wrapping("", 760, gray: true);
        hint = Ui.Wrapping("", 760, gray: true);
        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        ThemedButton close = Ui.Button(L.T("Close"), (_, _) => Close());
        playButton = Ui.Button(L.T("Play test this room"), (_, _) => PlayTest());
        playButton.Enabled = context != null;
        new ToolTip { AutoPopDelay = 12000 }.SetToolTip(playButton, L.T("Opens the game on a map made of this room alone: its doors closed, you start in the middle, a boss room has its exit. The room is the one in this window (save it first to keep it)."));
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 96, ColumnCount = 4, RowCount = 2, Padding = new Padding(6) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(hint, 0, 1);
        bottom.Controls.Add(playButton, 1, 0);
        bottom.Controls.Add(saveButton, 2, 0);
        bottom.Controls.Add(close, 3, 0);

        Controls.Add(Ui.Framed(canvas));
        Controls.Add(side);
        Controls.Add(bottom);
        FormClosing += (_, e) =>
        {
            if (dirty && DialogResult != DialogResult.OK && !Ui.Confirm(this, L.T("Close without saving the changes?"))) e.Cancel = true;
        };
        Theme.AttachWindow(this);
        UseTool(RoomTool.Shape);
        Validate_();
    }

    private void UseTool(RoomTool tool)
    {
        canvas.Tool = tool;
        for (int i = 0; i < toolButtons.Length; i++) toolButtons[i].Kind = (int)tool == i ? ButtonKind.Primary : ButtonKind.Normal;
        Ui.SetStatus(hint, tool switch
        {
            RoomTool.Shape => L.T("Shape: click or drag over tiles."),
            RoomTool.Doors => L.T("Doors: click the outer wall."),
            _ => L.T("Enemies: pick a type in the list, then click the floor.")
        }, TextRole.Muted);
    }

    // The text editor of the whole file: what comes back replaces the room in this window (the check and Save work on it as before).
    private void EditAsText()
    {
        using var form = new RoomTextForm(model.Id, model.Type, model.ToJson(), limits);
        if (form.ShowDialog(this) != DialogResult.OK || form.Result == null) return;
        model.ReplaceWith(form.Result);
        refreshProperties();
        canvas.Model = model;
        MarkChanged();
    }

    private void MarkChanged()
    {
        dirty = true;
        canvas.Invalidate();
        Validate_();
    }

    // What the server would say about the room now.
    private RoomParse Validate_()
    {
        RoomParse result = model.Validate(limits);
        if (result.Errors.Count > 0)
            Ui.SetStatus(status, L.T("This room cannot be saved yet:") + " " + string.Join("; ", result.Errors.Take(3)) + (result.Errors.Count > 3 ? "; ..." : ""), TextRole.Bad);
        else if (result.Warnings.Count > 0)
            Ui.SetStatus(status, L.F("{0} x {1} tiles, {2} door(s), {3} enemy(ies). Warning: {4}", result.Room!.TilesA, result.Room.TilesB, model.Doors.Count, model.Enemies.Count, result.Warnings[0]), TextRole.Warn);
        else
            Ui.SetStatus(status, L.F("{0} x {1} tiles, {2} door(s), {3} enemy(ies). The room is fine.", result.Room!.TilesA, result.Room.TilesB, model.Doors.Count, model.Enemies.Count), TextRole.Good);
        saveButton.Enabled = result.Errors.Count == 0;
        RefreshGhosts(result);
        return result;
    }

    // The room alone, in the game: the room of the window as it is now (not the file), through the assembler and the map test server.
    private async void PlayTest()
    {
        if (testing || context == null) return;
        RoomParse parsed = model.Validate(limits);
        if (parsed.Room == null || parsed.Errors.Count > 0)
        {
            Ui.ShowError(this, L.T("The room has errors: fix them first (the message under the canvas says which)."));
            return;
        }
        testing = true;
        try
        {
            string path = RoomPlayTest.FileOf(dungeon, model.Id);
            File.WriteAllText(path, RoomPlayTest.MapText(dungeon, parsed.Room), new System.Text.UTF8Encoding(false));
            Ui.SetStatus(hint, L.T("Starting the test server and the game..."), TextRole.Muted);
            bool opened = await MapTestRunner.RunAsync(context, this, path);
            Ui.SetStatus(hint, opened ? L.T("The game is on this room. Type /restart in the game's chat to play it again.") : L.T("The test did not start."), opened ? TextRole.Good : TextRole.Warn);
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

    // ------------------------------------------------------------------ the neighbors

    private void StepGhost(int by)
    {
        if (ghosts.Count == 0) return;
        ghostIndex = (ghostIndex + by + ghosts.Count) % ghosts.Count;
        ShowGhost();
    }

    private void RefreshGhosts(RoomParse? parsed = null)
    {
        if (ghostBox == null) return;                     // while the window is being built
        // the doors of the room, by id
        string keep = ghostDoor.SelectedItem as string ?? "";
        var names = model.Doors.Select(d => d.Id + " (" + Sides.Name(d.Side) + ")").ToList();
        if (!ghostDoor.Items.Cast<object>().Select(o => o.ToString()).SequenceEqual(names))
        {
            ghostDoor.Items.Clear();
            foreach (string name in names) ghostDoor.Items.Add(name);
            ghostDoor.SelectedItem = names.Contains(keep) ? keep : (names.Count > 0 ? names[0] : null);
        }
        ghosts = new List<RoomGhost>();
        canvas.Ghost = null;
        bool on = ghostBox.Checked;
        ghostDoor.Enabled = ghostShape.Enabled = on;
        ghostPrev.Enabled = ghostNext.Enabled = false;
        if (!on)
        {
            ghostText.Text = "";
            return;
        }
        parsed ??= model.Validate(limits);
        if (parsed.Room == null || parsed.Errors.Count > 0)
        {
            Ui.SetStatus(ghostText, L.T("The neighbors show once the room has no errors."), TextRole.Warn);
            return;
        }
        int doorIndex = ghostDoor.SelectedIndex;
        if (doorIndex < 0 || doorIndex >= model.Doors.Count)
        {
            Ui.SetStatus(ghostText, L.T("This room has no door yet: put one with the Doors tool."), TextRole.Muted);
            return;
        }
        try
        {
            folderOfRooms ??= ProceduralFolder.Load(Path.Combine(LauncherPaths.ProceduralFolder, dungeon));
            ConnectorShape? only = ghostShape.SelectedIndex switch { 1 => ConnectorShape.Touching, 2 => ConnectorShape.Straight, 3 => ConnectorShape.L, 4 => ConnectorShape.Z, _ => null };
            ghosts = RoomGhosts.Find(parsed.Room, model.Doors[doorIndex].Id, folderOfRooms, only);
        }
        catch (Exception e)
        {
            Ui.SetStatus(ghostText, e.Message, TextRole.Bad);
            return;
        }
        ghostIndex = ghosts.Count == 0 ? 0 : Math.Clamp(ghostIndex, 0, ghosts.Count - 1);
        ShowGhost();
    }

    private void ShowGhost()
    {
        if (ghosts.Count == 0)
        {
            canvas.Ghost = null;
            Ui.SetStatus(ghostText, L.T("No room of the folder fits this door (with this way of joining): the generator could never hang one here, so the door would never open."), TextRole.Warn);
            ghostPrev.Enabled = ghostNext.Enabled = false;
            return;
        }
        RoomGhost ghost = ghosts[ghostIndex];
        canvas.Ghost = ghost;
        ghostPrev.Enabled = ghostNext.Enabled = ghosts.Count > 1;
        Ui.SetStatus(ghostText, L.F("{0} of {1}: {2}", ghostIndex + 1, ghosts.Count, ghost.Describe()), TextRole.Muted);
    }

    private void Save()
    {
        if (Validate_().Errors.Count > 0) return;
        string directory = Path.Combine(LauncherPaths.ProceduralFolder, dungeon, ProceduralRules.FolderName(model.Type));
        string path = Path.Combine(directory, model.Id + ".json");
        try
        {
            Directory.CreateDirectory(directory);
            model.Save(path);
            // a room moved to another type: the old file goes
            if (originalPath != null && !string.Equals(Path.GetFullPath(originalPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) && File.Exists(originalPath))
                File.Delete(originalPath);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not save the room:\n{0}", e.Message));
            return;
        }
        dirty = false;
        DialogResult = DialogResult.OK;
        Close();
    }

    // ------------------------------------------------------------------ the dungeon's own settings

    private static RoomLimits ReadLimits(string dungeon)
    {
        try
        {
            JsonObject root = DungeonSettingsFile.Read(dungeon, out _);
            DungeonSettings? settings = DungeonSettings.Parse(root.ToJsonString(), new List<string>());
            if (settings != null) return settings.ToRoomLimits();
        }
        catch (Exception)
        {
            // a folder without a good _dungeonassets.json: the default limits
        }
        return new RoomLimits();
    }

    // The unit types of the dungeon (what a room may name): id and name.
    private static List<(string Id, string Name)> ReadTypes(string dungeon)
    {
        var list = new List<(string, string)>();
        try
        {
            JsonObject root = DungeonSettingsFile.Read(dungeon, out _);
            if (root["types"] is JsonObject types)
            {
                foreach ((string id, JsonNode? node) in types)
                    list.Add((id, node is JsonObject o && o["name"] is JsonValue v && v.TryGetValue(out string? name) ? name ?? "" : ""));
            }
        }
        catch (Exception)
        {
            // no types: the Enemies tool has nothing to place
        }
        return list;
    }
}
