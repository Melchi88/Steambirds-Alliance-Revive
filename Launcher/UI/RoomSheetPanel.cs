using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// "Rooms" page of the Room editor tab: the rooms of a procedural dungeon (procedural_dungeons\<dungeon>\<type>\*.json) in one sheet or list: type, name,
// size, doors, enemies and what the server's own check says about each (a room with an error is left out of the draw, so it shows here in red). The room
// selected is drawn at the right; New room, Copy from a map (both open a panel inside this page, not a window), Edit (or a double-click), Duplicate and
// Delete work on the files. The details of a room (the floor, the walls, the doors, the enemies, the decoration) are edited in the Map editor tab, in room mode
// (Editor/RoomDocument.cs): Edit, a double-click, New room and Copy from a map open the room there.
// Check boxes add the game's things to the drawings (floor and wall art, enemy pictures, gates) and the Map editor's shadow and contrast (the same
// settings, changed from here too); with all of them off the rooms are plain plans.
internal sealed partial class RoomSheetPanel : UserControl
{
    private readonly LauncherContext context;
    private string dungeon = "";
    private readonly DataGridView grid;
    private readonly RoomPreview preview;
    private readonly Label detail;
    // The header of the selected room, over its drawing: name, numbers, whether the generator draws it, and its actions.
    private readonly Label roomName;
    private readonly Label roomFacts;
    private readonly Label roomState;
    private readonly Label summary;
    private readonly ThemedButton editButton;
    private readonly ThemedButton duplicateButton;
    private readonly ThemedButton deleteButton;
    private readonly ThemedButton newButton;
    private readonly ThemedButton copyButton;
    private readonly RoomSheetView sheet;
    private readonly Control gridCard;
    private readonly Control sheetCard;
    private readonly ThemedComboBox typeFilter;
    private readonly NewRoomPanel newRoomPanel;
    private readonly CopyRegionPanel copyPanel;
    private bool syncing;
    private readonly RoomPainter painter = new RoomPainter();
    private readonly ThemedCheckBox artBox;
    private readonly ThemedCheckBox enemiesBox;
    private readonly ThemedCheckBox gatesBox;
    private readonly ThemedCheckBox effectsBox;
    private readonly ThemedButton lookButton;
    private ToolStripDropDown? lookDrop;
    private List<RoomSummary> entries = new List<RoomSummary>();
    private RoomLimits limits = new RoomLimits();

    // Something was saved, copied or deleted (the preview and the check of the dungeon are out of date).
    public event Action? Changed;

    public RoomSheetPanel(LauncherContext context)
    {
        this.context = context;

        grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "type", HeaderText = L.T("Type"), Width = 80 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = L.T("Room"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 140 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "tiles", HeaderText = L.T("Tiles"), Width = 60 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "doors", HeaderText = L.T("Doors"), Width = 55 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "enemies", HeaderText = L.T("Enemies"), Width = 65 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "state", HeaderText = L.T("State"), Width = 90 });
        grid.SelectionChanged += (_, _) => ShowSelected();
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };

        sheet = new RoomSheetView { Dock = DockStyle.Fill };
        sheet.SelectionChanged += item => SelectEntry(item?.Tag as RoomSummary);
        sheet.EditRequested += item => { SelectEntry(item.Tag as RoomSummary); EditSelected(); };
        sheet.NewRequested += type => NewRoom(type);
        gridCard = Ui.Framed(grid);
        sheetCard = Ui.Framed(sheet);
        gridCard.Visible = false;

        preview = new RoomPreview { Dock = DockStyle.Fill };
        detail = Ui.Wrapping("", 480, gray: true);
        detail.Dock = DockStyle.Bottom;
        detail.Padding = new Padding(6, 4, 6, 6);

        newButton = Ui.Primary(L.T("New room..."), (_, _) => NewRoom());
        editButton = Ui.Button(L.T("Edit..."), (_, _) => EditSelected());
        duplicateButton = Ui.Button(L.T("Duplicate"), (_, _) => DuplicateSelected());
        deleteButton = Ui.Danger(L.T("Delete"), (_, _) => DeleteSelected());
        ThemedButton reload = Ui.Button(L.T("Reload"), (_, _) => Reload());
        copyButton = Ui.Button(L.T("Copy from a map..."), (_, _) => CopyFromMap());
        context.ToolTip.SetToolTip(copyButton, L.T("Makes a room from an area of a fixed dungeon's map: its floor, its enemies and the unit types they use."));
        ThemedButton view = Ui.Button(L.T("List"), null);
        view.Click += (_, _) =>
        {
            bool showList = !gridCard.Visible;
            gridCard.Visible = showList;
            sheetCard.Visible = !showList;
            view.Text = showList ? L.T("Sheet") : L.T("List");
        };
        typeFilter = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Margin = new Padding(3, 4, 3, 3) };
        typeFilter.Items.Add(L.T("All types"));
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeFilter.Items.Add(ProceduralRules.FolderName(type));
        typeFilter.SelectedIndex = 0;
        typeFilter.SelectedIndexChanged += (_, _) => sheet.Filter = typeFilter.SelectedIndex <= 0 ? null : (RoomType)(typeFilter.SelectedIndex - 1);
        summary = Ui.Note("");
        var toolbar = Ui.WrapFlow(newButton, copyButton, typeFilter, view, reload, summary,
            Ui.Help(L.T("The rooms of the folder, by type. The generator draws from the rooms in the list that have no error (a room in red is left out until it is fixed). New room asks for the type, the size and the doors; New room and Edit open the room in the Map editor tab (floor, walls, doors, enemies, decoration). A room is a file: copy a whole folder to make another dungeon."),
                L.T("Rooms of a procedural dungeon")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(4);

        roomName = Ui.Heading("");
        roomName.UseMnemonic = false;
        roomFacts = Ui.Note("");
        roomState = Ui.Note("");
        roomState.UseMnemonic = false;
        foreach (Label line in new[] { roomName, roomFacts, roomState })
        {
            line.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            line.Margin = new Padding(3, 1, 3, 1);
        }
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 3, Padding = new Padding(4, 0, 4, 6) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 3; i++) header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(roomName, 0, 0);
        header.Controls.Add(roomFacts, 0, 1);
        header.Controls.Add(roomState, 0, 2);
        var actions = Ui.Flow(editButton, duplicateButton, deleteButton);
        actions.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        header.Controls.Add(actions, 1, 0);
        header.SetRowSpan(actions, 3);
        header.SizeChanged += (_, _) =>
        {
            int width = Math.Max(120, header.ClientSize.Width - actions.Width - header.Padding.Horizontal - 8);
            roomName.MaximumSize = roomFacts.MaximumSize = roomState.MaximumSize = new Size(width, 0);
        };
        var right = new Panel { Dock = DockStyle.Fill };
        right.Controls.Add(Ui.Framed(preview));
        right.Controls.Add(detail);
        right.Controls.Add(header);

        artBox = LayerBox(L.T("Game floor and walls"), "rooms.art",
            L.T("Draws the floor and the walls of the rooms with the art of the game, as the Map editor does. Off: two plain colors."));
        enemiesBox = LayerBox(L.T("Enemy sprites"), "rooms.enemies",
            L.T("Draws each enemy of a room with its picture of the game, turned the way it faces, the waves included."));
        gatesBox = LayerBox(L.T("Gates and destroyable walls"), "rooms.gates",
            L.T("Draws the gates of a room: walls that can be destroyed (orange), shielded boxes (pink) and walls that open (red)."));
        effectsBox = LayerBox(L.T("Shadow and contrast"), "rooms.effects",
            L.T("Draws the walls and the gates with the contrast, shadow, outline and edge light of the Map editor (View > Floor and wall look), so a gate stands out from the floor and from the walls."));
        lookButton = Ui.Button(L.T("Floor and wall look"), (_, _) => ToggleLook());
        context.ToolTip.SetToolTip(lookButton, L.T("The sliders of the shadow and contrast, the same ones as View > Floor and wall look in the Map editor."));
        var shown = Ui.WrapFlow(Ui.Note(L.T("Show in the rooms:")), artBox, enemiesBox, gatesBox, effectsBox, lookButton);
        shown.Dock = DockStyle.Top;
        shown.Padding = new Padding(4, 0, 4, 4);
        sheet.Painter = painter;
        preview.Painter = painter;
        Disposed += (_, _) => painter.Dispose();

        newRoomPanel = new NewRoomPanel { Visible = false };
        newRoomPanel.RoomRequested += NewRoomCreated;
        newRoomPanel.Cancelled += HideActions;
        copyPanel = new CopyRegionPanel { Dock = DockStyle.Top, Visible = false };
        copyPanel.Copied += model => { HideActions(); OpenNewRoom(model); };
        copyPanel.Cancelled += HideActions;

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 680f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(sheetCard);
        left.Controls.Add(gridCard);
        content.Controls.Add(left, 0, 0);
        content.Controls.Add(right, 1, 0);
        // the panels of New room and Copy from a map open between the toolbar and the rooms
        Controls.Add(content);
        Controls.Add(newRoomPanel);
        Controls.Add(copyPanel);
        Controls.Add(shown);
        Controls.Add(toolbar);
        ApplyLayers();
        SetDungeon("");
    }

    public string Dungeon => dungeon;

    // A check box of what the drawings show; the choice is kept between sessions.
    private ThemedCheckBox LayerBox(string text, string key, string help)
    {
        var box = new ThemedCheckBox { Text = text, Checked = LayoutMemory.Flag(key, false), Margin = new Padding(3, 6, 12, 3) };
        context.ToolTip.SetToolTip(box, help);
        box.CheckedChanged += (_, _) =>
        {
            LayoutMemory.SetFlag(key, box.Checked);
            ApplyLayers();
        };
        return box;
    }

    private void ApplyLayers()
    {
        MapLayers layers = (artBox.Checked ? MapLayers.Art : MapLayers.None) | (enemiesBox.Checked ? MapLayers.Units : MapLayers.None) |
                           (gatesBox.Checked ? MapLayers.Gates : MapLayers.None) | (effectsBox.Checked ? MapLayers.Effects : MapLayers.None);
        lookButton.Enabled = effectsBox.Checked;
        // the pictures of the game, when the Map editor did not read them yet
        if (layers != MapLayers.None && EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);
        sheet.Layers = layers;
        preview.Layers = layers;
    }

    // The sliders of the look, in a drop-down under the button. The room at the right follows a slider while it moves; the rooms of the sheet
    // are drawn again when it is let go.
    private void ToggleLook()
    {
        if (lookDrop != null && !lookDrop.IsDisposed && lookDrop.Visible)
        {
            lookDrop.Close();
            return;
        }
        var panel = new MapLookPanel(MapLook.Shared, context.ToolTip);
        panel.Changed += () => preview.Invalidate();
        panel.Committed += () =>
        {
            MapLook.Shared.Save();
            sheet.RedrawPictures();
            preview.Invalidate();
        };
        var drop = new ToolStripDropDown { AutoClose = true, Padding = Padding.Empty, DropShadowEnabled = true, BackColor = Theme.P.Input };
        drop.Items.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size, Margin = Padding.Empty, Padding = Padding.Empty });
        drop.Closed += (_, _) => BeginInvoke(new Action(() => drop.Dispose()));
        lookDrop = drop;
        drop.Show(lookButton, new System.Drawing.Point(0, lookButton.Height + 4));
    }

    // The dungeon whose rooms are listed ("" = none).
    public void SetDungeon(string folder)
    {
        dungeon = folder;
        bool has = folder.Length > 0;
        newButton.Enabled = copyButton.Enabled = has;
        HideActions();
        Reload();
    }

    private void HideActions()
    {
        newRoomPanel.Visible = false;
        copyPanel.Visible = false;
    }

    // ------------------------------------------------------------------ the list

    public void Reload()
    {
        limits = ReadLimits();
        entries = ReadRooms();

        string keep = (grid.CurrentRow?.Tag as RoomSummary)?.Path ?? "";
        grid.SuspendLayout();
        grid.Rows.Clear();
        foreach (RoomSummary entry in entries)
        {
            int index = grid.Rows.Add(ProceduralRules.FolderName(entry.Type), entry.Title, entry.Size, entry.Room == null ? "" : entry.DoorCount.ToString(),
                entry.Room == null ? "" : entry.Enemies.Count.ToString(),
                entry.Problem.Length > 0 ? L.T("error") : entry.Warning.Length > 0 ? L.T("warning") : L.T("fine"));
            DataGridViewRow row = grid.Rows[index];
            row.Tag = entry;
            if (entry.Problem.Length > 0) row.DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Bad);
            else if (entry.Warning.Length > 0) row.DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Warn);
        }
        grid.ResumeLayout();
        foreach (DataGridViewRow row in grid.Rows)
        {
            if ((row.Tag as RoomSummary)?.Path != keep) continue;
            grid.CurrentCell = row.Cells["name"];
            break;
        }
        painter.Reset(dungeon);
        sheet.SetItems(entries.Select(entry => new RoomSheetItem
        {
            Tag = entry,
            Type = entry.Type,
            Summary = entry,
            Title = entry.Title,
            Subtitle = entry.Room == null ? "" : TilesAndDoors(entry),
            Extra = entry.Room == null ? "" : L.F("{0} enemy(ies)", entry.Enemies.Count),
            Problem = entry.Problem,
            Warning = entry.Warning
        }));
        RoomSummary? kept = entries.FirstOrDefault(e => e.Path == keep) ?? entries.FirstOrDefault();
        sheet.Select(kept, notify: false);
        SelectEntry(kept);
        int bad = entries.Count(e => e.Problem.Length > 0);
        var counts = string.Join(", ", Enum.GetValues(typeof(RoomType)).Cast<RoomType>().Select(t => entries.Count(e => e.Type == t && e.Problem.Length == 0) + " " + ProceduralRules.FolderName(t)));
        Ui.SetStatus(summary, dungeon.Length == 0 ? "" : L.F("{0} room(s), {1} in the draw ({2}){3}", entries.Count, entries.Count - bad, counts, bad > 0 ? L.F("; {0} with an error", bad) : ""), bad > 0 ? TextRole.Warn : TextRole.Muted);
        ShowSelected();
    }

    // Every room file of the dungeon, read and checked once (in parallel: a big dungeon has many), by type in the order of the generator (start, common, loot,
    // miniboss, boss, trophy), then by name.
    private List<RoomSummary> ReadRooms()
    {
        string root = Path.Combine(LauncherPaths.ProceduralFolder, dungeon);
        var files = new List<(string File, RoomType Type)>();
        if (dungeon.Length > 0 && Directory.Exists(root))
        {
            foreach (string typeFolder in Directory.GetDirectories(root))
            {
                if (!ProceduralRules.TryParseType(Path.GetFileName(typeFolder), out RoomType type)) continue;
                foreach (string file in Directory.GetFiles(typeFolder, "*.json")) files.Add((file, type));
            }
        }
        RoomLimits used = limits;
        return files.AsParallel().Select(f => RoomSummary.Load(f.File, f.Type, used))
            .OrderBy(r => r.Type).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void ShowSelected()
    {
        var entry = grid.CurrentRow?.Tag as RoomSummary;
        editButton.Enabled = duplicateButton.Enabled = deleteButton.Enabled = entry != null;
        preview.Room = entry;
        if (!syncing) sheet.Select(entry, notify: false);
        if (entry == null)
        {
            roomName.Text = dungeon.Length == 0 ? "" : L.T("No room yet");
            roomFacts.Text = "";
            Ui.SetStatus(roomState, "", TextRole.Muted);
            Ui.SetStatus(detail, "", TextRole.Muted);
            return;
        }
        roomName.Text = entry.Title;
        roomFacts.Text = Facts(entry);
        if (entry.Problem.Length > 0) Ui.SetStatus(roomState, "● " + L.T("Left out of the draw:") + " " + entry.Problem, TextRole.Bad);
        else if (entry.Warning.Length > 0) Ui.SetStatus(roomState, "● " + L.T("Warning:") + " " + entry.Warning, TextRole.Warn);
        else Ui.SetStatus(roomState, "● " + L.T("In the draw"), TextRole.Good);
        Ui.SetStatus(detail, entry.Path.Substring(LauncherPaths.ProceduralFolder.Length).TrimStart('\\'), TextRole.Muted);
    }

    // "common · 3 x 3 tiles, 4 doors · 5 enemies · weight 3".
    private static string Facts(RoomSummary entry)
    {
        var parts = new List<string> { ProceduralRules.FolderName(entry.Type) };
        if (entry.Room != null)
        {
            parts.Add(TilesAndDoors(entry));
            parts.Add(entry.Enemies.Count == 1 ? L.T("1 enemy") : L.F("{0} enemies", entry.Enemies.Count));
            parts.Add(L.F("weight {0}", entry.Room.Weight.ToString("0.##")));
            if (entry.Room.Unique) parts.Add(L.T("at most once per dungeon"));
        }
        return string.Join("  ·  ", parts);
    }

    private static string TilesAndDoors(RoomSummary entry) =>
        entry.DoorCount == 1 ? L.F("{0} tiles, 1 door", entry.Size) : L.F("{0} tiles, {1} doors", entry.Size, entry.DoorCount);

    private RoomLimits ReadLimits()
    {
        if (dungeon.Length == 0) return new RoomLimits();
        try
        {
            JsonObject root = DungeonSettingsFile.Read(dungeon, out _);
            DungeonSettings? settings = DungeonSettings.Parse(root.ToJsonString(), new List<string>());
            if (settings != null) return settings.ToRoomLimits();
        }
        catch (Exception)
        {
            // the default limits
        }
        return new RoomLimits();
    }

    // ------------------------------------------------------------------ the buttons

    // The room opens in the Map editor tab, in room mode (Editor\RoomDocument.cs): the room is a file once it is saved there. `path` is null for a room that
    // does not exist yet. The list is read again when this tab is shown again.
    private void OpenRoom(RoomType type, string id, string text, string? path)
    {
        if (context.OpenRoomInMapEditor == null)
        {
            Ui.ShowError(FindForm(), L.T("The Map editor tab is not available."));
            return;
        }
        try
        {
            context.OpenRoomInMapEditor(RoomDocument.Open(dungeon, type, id, text, path));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("The room cannot be opened: {0}", e.Message));
        }
    }

    private void OpenNewRoom(RoomModel model) => OpenRoom(model.Type, model.Id, model.ToJson(), null);

    private void EditSelected()
    {
        if (grid.CurrentRow?.Tag is not RoomSummary entry) return;
        string text;
        try
        {
            text = TextFiles.ReadKeepingBom(entry.Path, out _);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("The room cannot be opened: {0}", e.Message));
            return;
        }
        OpenRoom(entry.Type, entry.Id, text, entry.Path);
    }

    // The row of the list (and the card of the sheet) of a room.
    private void SelectEntry(RoomSummary? entry)
    {
        if (entry == null || syncing) return;
        syncing = true;
        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!ReferenceEquals(row.Tag, entry)) continue;
                grid.CurrentCell = row.Cells["name"];
                break;
            }
        }
        finally
        {
            syncing = false;
        }
        ShowSelected();
    }

    // A room made from an area of a map: the panel copies it, the room editor opens on it (it is a file once it is saved there).
    private void CopyFromMap()
    {
        if (dungeon.Length == 0) return;
        HideActions();
        copyPanel.Begin(dungeon, limits);
        copyPanel.Visible = true;
    }

    private void NewRoom(RoomType? preset = null)
    {
        if (dungeon.Length == 0) return;
        HideActions();
        newRoomPanel.Begin(preset, limits);
        newRoomPanel.Visible = true;
    }

    private void NewRoomCreated(RoomType type, string name, int width, int height, List<Side> doorSides)
    {
        string roomName = name.Length > 0 ? name : L.T("New room");
        string id = UniqueId(ProceduralRules.FolderName(type) + "_" + Slug(roomName), type);
        HideActions();
        OpenNewRoom(NewRoomPanel.Build(type, id, roomName, width, height, doorSides));
    }

    // A copy of the file with another id and name (the rest of the text is the room's own and is not read back into anything).
    private void DuplicateSelected()
    {
        if (grid.CurrentRow?.Tag is not RoomSummary entry || entry.Room == null) return;
        string id = UniqueId(entry.Id + "_copy", entry.Type);
        try
        {
            if (JsonNode.Parse(TextFiles.ReadKeepingBom(entry.Path, out _), null, JsoncFile.ParseOptions) is not JsonObject copy) throw new FormatException(L.T("The file is not a JSON object."));
            copy["id"] = id;
            copy["name"] = entry.Title + " " + L.T("(copy)");
            TextFiles.WriteAtomic(Path.Combine(Path.GetDirectoryName(entry.Path)!, id + ".json"), CompactJson.Write(copy), false);
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not copy the room: {0}", e.Message));
        }
        Reload();
    }

    private void DeleteSelected()
    {
        if (grid.CurrentRow?.Tag is not RoomSummary entry) return;
        if (!Ui.Confirm(FindForm(), L.F("Delete the room file {0}? This cannot be undone.", Path.GetFileName(entry.Path)))) return;
        try
        {
            File.Delete(entry.Path);
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not delete the room: {0}", e.Message));
        }
        Reload();
    }

    private string UniqueId(string wanted, RoomType type)
    {
        string directory = Path.Combine(LauncherPaths.ProceduralFolder, dungeon, ProceduralRules.FolderName(type));
        string id = wanted;
        for (int n = 2; File.Exists(Path.Combine(directory, id + ".json")); n++) id = wanted + n;
        return id;
    }

    private static string Slug(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in name.ToLowerInvariant()) text.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');
        string slug = text.ToString().Trim('_');
        return slug.Length > 0 ? slug : "room";
    }
}
