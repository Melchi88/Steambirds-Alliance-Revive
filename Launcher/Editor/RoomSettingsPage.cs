using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// "Room" page of the Map editor in room mode (the document is a room of a procedural dungeon, RoomDocument.cs); it takes the place of the "Map" page, because a
// room has no terrain, entrance or exit to set (the dungeon decides them): the name, the type of the room (its folder), how likely it is among the rooms of its type,
// the wall, the door markers (the Door tool puts and takes them away; here the wall each one opens through and how its gate works) and the neighbors the generator
// could hang on a door, drawn next to the room. What the server's own check says about the room is at the top.
internal sealed class RoomSettingsPage : EditorPage
{
    private readonly JsonForm form;
    private readonly Label check;
    private readonly NumberBox thickness;
    private readonly DataGridView doorGrid;
    private readonly ThemedCheckBox ghostBox;
    private readonly ThemedComboBox ghostDoor;
    private readonly ThemedComboBox ghostShape;
    private readonly ThemedButton ghostPrev;
    private readonly ThemedButton ghostNext;
    private readonly Label ghostText;
    private readonly SettledRefresh settle;
    private List<RoomGhost> ghosts = new List<RoomGhost>();
    private int ghostIndex;
    private ProceduralFolder? rooms;          // the rooms of the dungeon on disk: the neighbors a door can get
    private bool filling;

    public RoomSettingsPage(EditorContext context) : base(context)
    {
        check = Ui.Wrapping("", 420, true);
        form = new JsonForm(Fields(), Session.Checkpoint, _ => Session.Touch());
        form.AutoScroll = false;
        form.Dock = DockStyle.Fill;

        thickness = new NumberBox { Minimum = 1, Maximum = ProceduralRules.MaxDoorThickness, Value = 1, Width = 60, TextAlign = HorizontalAlignment.Right };
        ThemedButton setWalls = Ui.Button(L.T("Make the walls this thick"), (_, _) => ApplyThickness((int)thickness.Value));
        Context.Tip.SetToolTip(setWalls, L.T("Redraws the wall ring of the room this many cells thick (1 to 3) and opens every door through that much wall. Walls you drew inside the ring are kept."));

        doorGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        doorGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", HeaderText = L.T("Door"), ReadOnly = true, FillWeight = 40 });
        doorGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "side", HeaderText = L.T("Side"), ReadOnly = true, FillWeight = 30 });
        doorGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "tile", HeaderText = L.T("Tile"), ReadOnly = true, FillWeight = 30 });
        var wall = new DataGridViewComboBoxColumn { Name = "thickness", HeaderText = L.T("Wall"), FlatStyle = FlatStyle.Flat, FillWeight = 35 };
        for (int t = 1; t <= ProceduralRules.MaxDoorThickness; t++) wall.Items.Add(t.ToString());
        doorGrid.Columns.Add(wall);
        var gate = new DataGridViewComboBoxColumn { Name = "gate", HeaderText = L.T("Gate"), FlatStyle = FlatStyle.Flat, FillWeight = 45 };
        foreach (string mode in new[] { "auto", "none", "lock" }) gate.Items.Add(mode);
        doorGrid.Columns.Add(gate);
        doorGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (doorGrid.IsCurrentCellDirty) doorGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        doorGrid.CellValueChanged += (_, e) => { if (e.RowIndex >= 0 && !filling) DoorEdited(doorGrid.Rows[e.RowIndex], doorGrid.Columns[e.ColumnIndex].Name); };
        doorGrid.DataError += (_, e) => e.ThrowException = false;
        Context.Tip.SetToolTip(doorGrid, L.T("The door markers. Put or take one away with the Door tool, on the outer wall. Wall: how many cells of wall the opening goes through. Gate: auto = the generator decides (the settings of the host), none = never a gate, lock = always one."));
        ThemedButton remove = Ui.Button(L.T("Remove the selected door"), (_, _) => RemoveSelectedDoor());

        ghostBox = new ThemedCheckBox { Text = L.T("Show a neighbor on a door"), OffText = L.T("Show a neighbor on a door"), Switch = true };
        ghostDoor = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        ghostShape = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        foreach (string shape in new[] { L.T("Any way"), L.T("Touching"), L.T("Straight corridor"), L.T("L corridor"), L.T("Z corridor") }) ghostShape.Items.Add(shape);
        ghostShape.SelectedIndex = 0;
        ghostPrev = Ui.Button("<", (_, _) => StepGhost(-1));
        ghostNext = Ui.Button(">", (_, _) => StepGhost(1));
        ghostText = Ui.Wrapping("", 420, true);
        ghostBox.CheckedChanged += (_, _) =>
        {
            if (ghostBox.Checked) rooms = null;     // the rooms may have changed on disk since the last time
            ghostIndex = 0;
            RefreshGhosts();
        };
        ghostDoor.SelectedIndexChanged += (_, _) => { ghostIndex = 0; RefreshGhosts(); };
        ghostShape.SelectedIndexChanged += (_, _) => { ghostIndex = 0; RefreshGhosts(); };
        Context.Tip.SetToolTip(ghostBox, L.T("Draws, next to the room, a room of the dungeon that the generator could hang on the chosen door, with the corridor that joins them. A door with no neighbor could never open."));

        var panel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 0, 6, 0) };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        void Row(Control control, int height = 0)
        {
            int row = panel.RowCount;
            panel.RowCount = row + 1;
            panel.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
            control.Dock = height > 0 ? DockStyle.Fill : DockStyle.Top;
            panel.Controls.Add(control, 0, row);
        }
        Label Heading(string text)
        {
            Label label = Ui.Bold(L.T(text));
            label.Margin = new Padding(3, 10, 3, 2);
            return label;
        }
        Row(check);
        Row(form, 300);
        Row(Heading("Wall and doors"));
        Row(Ui.WrapFlow(Ui.Text(L.T("Wall thickness (cells):")), thickness, setWalls));
        Row(doorGrid, 130);
        Row(Ui.Flow(remove));
        Row(Heading("Neighbors of a door"));
        Row(ghostBox);
        Row(Ui.WrapFlow(Ui.Text(L.T("Door:")), ghostDoor, Ui.Text(L.T("Joined by:")), ghostShape, ghostPrev, ghostNext));
        Row(ghostText);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(panel);
        Controls.Add(scroller);

        // The check and the neighbors read the whole room: they wait until the edit is finished (no change for a moment and the
        // mouse released, so a pause in the middle of a drag or a paint stroke does not run them).
        settle = new SettledRefresh(() =>
        {
            UpdateCheck();
            RefreshGhosts();
        }, 350);
        Session.Changed += OnSessionChanged;
        Disposed += (_, _) =>
        {
            Session.Changed -= OnSessionChanged;
            settle.Dispose();
        };
        Reload();
    }

    private void OnSessionChanged()
    {
        if (Document.Room == null) return;
        settle.Request();
    }

    private IEnumerable<FieldSpec> Fields()
    {
        yield return FieldSpec.Header("Room");
        yield return new FieldSpec("name", "Name", FieldKind.Text) { Help = "The name of the room, as the list of rooms shows it." };
        yield return new FieldSpec("type", "Type of room", FieldKind.Choice)
        {
            Choices = () => Enum.GetValues(typeof(RoomType)).Cast<RoomType>().Select(ProceduralRules.FolderName),
            AllowEmpty = false,
            Help = "start, common, loot, miniboss, boss or trophy. It is the folder of the file: changing it moves the room there when it is saved."
        };
        yield return new FieldSpec("weight", "Weight", FieldKind.Number)
        {
            Min = 0, Max = 1000, Default = 1, Increment = 0.5,
            Help = "How likely this room is among the rooms of its type: a room of weight 2 is drawn twice as often as one of weight 1."
        };
        yield return new FieldSpec("unique", "At most once per dungeon", FieldKind.Bool) { Help = "A layout never has this room twice." };
        yield return new FieldSpec("author", "Author", FieldKind.Text) { Help = "Who made the room. The server ignores it." };
        yield return new FieldSpec("note", "Note", FieldKind.MultiText) { Help = "Free text for whoever edits the room. The server ignores it." };
        yield return FieldSpec.Header("Exit (boss room)");
        yield return new FieldSpec("exit.when", "Exit opens when", FieldKind.Condition)
        {
            Condition = Context.EndConditions,
            EnabledWhen = room => Json.Str(room, "type") == "boss",
            Help = "What opens the exit of the dungeon: a room is cleared, a unit type dies or a quest is done. Only the boss room has the exit. Empty = as soon as the room is cleared."
        };
    }

    public override void Reload()
    {
        filling = true;
        try
        {
            form.Bind(Document.Root);
            FillDoors();
            UpdateThickness();
        }
        finally
        {
            filling = false;
        }
        RefreshDoorChoices();
        UpdateCheck();
        RefreshGhosts();
    }

    // ------------------------------------------------------------------ the server's check

    private void UpdateCheck()
    {
        if (Document.Room == null)
        {
            Ui.SetStatus(check, "", TextRole.Muted);
            return;
        }
        List<MapIssue> issues = RoomDocument.Issues(Document);
        List<MapIssue> errors = issues.Where(i => i.Level == IssueLevel.Error).ToList();
        int doors = Json.Objects(Json.ArrOrNull(Document.Root, "doors")).Count();
        string size = Document.Floor.GetBounds(out int minA, out int maxA, out int minB, out int maxB) ? (maxA - minA + 1) + " x " + (maxB - minB + 1) : "0 x 0";
        if (errors.Count > 0)
            Ui.SetStatus(check, L.T("This room is left out of the draw until it is fixed:") + " " + string.Join("; ", errors.Take(3).Select(e => e.Message)) + (errors.Count > 3 ? "; ..." : ""), TextRole.Bad);
        else if (issues.Count > 0)
            Ui.SetStatus(check, L.F("{0} tiles, {1} door(s). Warning: {2}", size, doors, issues[0].Message), TextRole.Warn);
        else
            Ui.SetStatus(check, L.F("{0} tiles, {1} door(s). The room is fine.", size, doors), TextRole.Good);
    }

    // ------------------------------------------------------------------ wall and doors

    private void UpdateThickness()
    {
        // the wall of the first door, else 1: what the ring is now
        JsonObject? first = Json.Objects(Json.ArrOrNull(Document.Root, "doors")).FirstOrDefault();
        thickness.Value = Math.Clamp(first == null ? 1 : Json.Int(first, "thickness", 1), 1, ProceduralRules.MaxDoorThickness);
    }

    private void FillDoors()
    {
        doorGrid.Rows.Clear();
        foreach (JsonObject door in Json.Objects(Json.ArrOrNull(Document.Root, "doors")))
        {
            int index = doorGrid.Rows.Add(Json.Str(door, "id"), Json.Str(door, "side"), Json.Int(door, "tile").ToString(),
                Math.Clamp(Json.Int(door, "thickness", 1), 1, ProceduralRules.MaxDoorThickness).ToString(), Json.Str(door, "gate", "auto"));
            doorGrid.Rows[index].Tag = door;
        }
    }

    private void DoorEdited(DataGridViewRow row, string column)
    {
        if (row.Tag is not JsonObject door) return;
        Session.Checkpoint();
        if (column == "thickness") door["thickness"] = int.TryParse(Convert.ToString(row.Cells["thickness"].Value), out int t) ? t : 1;
        else if (column == "gate")
        {
            string mode = Convert.ToString(row.Cells["gate"].Value) ?? "auto";
            if (mode == "auto") door.Remove("gate");
            else door["gate"] = mode;
        }
        else return;
        Session.Touch();
        Canvas.Invalidate();
    }

    private void RemoveSelectedDoor()
    {
        if (doorGrid.CurrentRow?.Tag is not JsonObject door || Json.ArrOrNull(Document.Root, "doors") is not JsonArray doors) return;
        Session.Checkpoint();
        doors.Remove(door);
        Session.Touch();
        Reload();
        Canvas.Invalidate();
    }

    // The wall ring of the room this many cells thick: every cell near an outer edge (or a corner with no tile behind it) is redrawn; the walls inside stay.
    private void ApplyThickness(int t)
    {
        FloorGrid floor = Document.Floor;
        if (floor.TileCount == 0) return;
        Session.Checkpoint();
        const int per = MapCoords.SubsPerTile;
        foreach ((int a, int b) in floor.Tiles.ToList())
        {
            for (int i = 0; i < per; i++)
            {
                for (int j = 0; j < per; j++)
                {
                    int depth = int.MaxValue;
                    if (!floor.HasTile(a - 1, b)) depth = Math.Min(depth, i);
                    if (!floor.HasTile(a + 1, b)) depth = Math.Min(depth, per - 1 - i);
                    if (!floor.HasTile(a, b - 1)) depth = Math.Min(depth, j);
                    if (!floor.HasTile(a, b + 1)) depth = Math.Min(depth, per - 1 - j);
                    if (!floor.HasTile(a - 1, b - 1)) depth = Math.Min(depth, Math.Max(i, j));
                    if (!floor.HasTile(a + 1, b - 1)) depth = Math.Min(depth, Math.Max(per - 1 - i, j));
                    if (!floor.HasTile(a - 1, b + 1)) depth = Math.Min(depth, Math.Max(i, per - 1 - j));
                    if (!floor.HasTile(a + 1, b + 1)) depth = Math.Min(depth, Math.Max(per - 1 - i, per - 1 - j));
                    if (depth == int.MaxValue || depth >= per) continue;
                    int si = a * per + i, sj = b * per + j;
                    floor.SetWall(si, sj, false);
                    // depth 0 is the automatic border; the cells under it are own walls
                    if (depth >= 1 && depth < t) floor.SetWall(si, sj, true);
                }
            }
        }
        foreach (JsonObject door in Json.Objects(Json.ArrOrNull(Document.Root, "doors"))) door["thickness"] = t;
        Session.Touch();
        Reload();
        Canvas.Invalidate();
    }

    // ------------------------------------------------------------------ the neighbors a door can get

    private void RefreshDoorChoices()
    {
        string keep = ghostDoor.SelectedItem as string ?? "";
        List<string> names = Json.Objects(Json.ArrOrNull(Document.Root, "doors")).Select(d => Json.Str(d, "id")).ToList();
        if (ghostDoor.Items.Cast<object>().Select(o => o.ToString()).SequenceEqual(names)) return;
        ghostDoor.Items.Clear();
        foreach (string name in names) ghostDoor.Items.Add(name);
        ghostDoor.SelectedItem = names.Contains(keep) ? keep : (names.Count > 0 ? names[0] : null);
    }

    private void StepGhost(int by)
    {
        if (ghosts.Count == 0) return;
        ghostIndex = (ghostIndex + by + ghosts.Count) % ghosts.Count;
        ShowGhost();
    }

    private void RefreshGhosts()
    {
        if (ghostBox == null || filling) return;      // while the page is being built
        RefreshDoorChoices();
        ghosts = new List<RoomGhost>();
        Canvas.Ghost = null;
        bool on = ghostBox.Checked && Document.Room != null;
        ghostDoor.Enabled = ghostShape.Enabled = on;
        ghostPrev.Enabled = ghostNext.Enabled = false;
        if (!on)
        {
            ghostText.Text = "";
            return;
        }
        RoomParse parsed;
        try
        {
            parsed = RoomDocument.Parse(Document);
        }
        catch (Exception e)
        {
            Ui.SetStatus(ghostText, e.Message, TextRole.Bad);
            return;
        }
        if (parsed.Room == null || parsed.Errors.Count > 0)
        {
            Ui.SetStatus(ghostText, L.T("The neighbors show once the room has no errors."), TextRole.Warn);
            return;
        }
        string? door = ghostDoor.SelectedItem as string;
        if (door == null)
        {
            Ui.SetStatus(ghostText, L.T("This room has no door yet: put one with the Door tool."), TextRole.Muted);
            return;
        }
        try
        {
            rooms ??= ProceduralFolder.Load(Path.Combine(LauncherPaths.ProceduralFolder, Document.Room!.Dungeon));
            ConnectorShape? only = ghostShape.SelectedIndex switch { 1 => ConnectorShape.Touching, 2 => ConnectorShape.Straight, 3 => ConnectorShape.L, 4 => ConnectorShape.Z, _ => null };
            ghosts = RoomGhosts.Find(parsed.Room, door, rooms, only);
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
            Canvas.Ghost = null;
            Ui.SetStatus(ghostText, L.T("No room of the folder fits this door (with this way of joining): the generator could never hang one here, so the door would never open."), TextRole.Warn);
            ghostPrev.Enabled = ghostNext.Enabled = false;
            return;
        }
        RoomGhost ghost = ghosts[ghostIndex];
        Canvas.Ghost = ghost;
        ghostPrev.Enabled = ghostNext.Enabled = ghosts.Count > 1;
        Ui.SetStatus(ghostText, L.F("{0} of {1}: {2}", ghostIndex + 1, ghosts.Count, ghost.Describe()), TextRole.Muted);
    }
}
