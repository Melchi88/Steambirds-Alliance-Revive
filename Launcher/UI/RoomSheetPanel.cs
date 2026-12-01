using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// "Rooms" page of the Room editor tab: the rooms of a procedural dungeon (procedural_dungeons\<dungeon>\<type>\*.json) in one sheet or list: type, name,
// size, doors, enemies and what the server's own check says about each (a room with an error is left out of the draw, so it shows here in red). The room
// selected is drawn at the right; New room, Copy from a map (both open a panel inside this page, not a window), Edit (or a double-click), Duplicate and
// Delete work on the files. The details of a room (the shape, the doors, the enemies) are edited in the room editor, which still opens in a window of its own
// for now (it moves into the Map editor tab in a later step of 0.10.0).
internal sealed class RoomSheetPanel : UserControl
{
    private sealed class Entry
    {
        public string Path = "";
        public RoomType Type;
        public RoomModel? Model;
        public string Problem = "";       // why the room is out of the draw ("" = it is in)
        public string Warning = "";
    }

    private readonly LauncherContext context;
    private string dungeon = "";
    private readonly DataGridView grid;
    private readonly RoomCanvas preview;
    private readonly Label detail;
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
    private readonly List<Entry> entries = new List<Entry>();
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
        sheet.SelectionChanged += item => SelectEntry(item?.Tag as Entry);
        sheet.EditRequested += item => { SelectEntry(item.Tag as Entry); EditSelected(); };
        sheet.NewRequested += type => NewRoom(type);
        gridCard = Ui.Framed(grid);
        sheetCard = Ui.Framed(sheet);
        gridCard.Visible = false;

        preview = new RoomCanvas { Dock = DockStyle.Fill, ReadOnly = true };
        detail = Ui.Wrapping("", 480, gray: true);
        detail.Dock = DockStyle.Bottom;
        detail.Padding = new Padding(6, 4, 6, 6);
        var right = new Panel { Dock = DockStyle.Fill };
        right.Controls.Add(Ui.Framed(preview));
        right.Controls.Add(detail);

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
        var toolbar = Ui.WrapFlow(newButton, copyButton, editButton, duplicateButton, deleteButton, reload, view, typeFilter, summary,
            Ui.Help(L.T("The rooms of the folder, by type. The generator draws from the rooms in the list that have no error (a room in red is left out until it is fixed). New room asks for the type, the size and the doors; Edit opens the room: the shape in whole tiles, the doors and the enemies. A room is a file: copy a whole folder to make another dungeon."),
                L.T("Rooms of a procedural dungeon")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(4);

        newRoomPanel = new NewRoomPanel { Visible = false };
        newRoomPanel.RoomRequested += NewRoomCreated;
        newRoomPanel.Cancelled += HideActions;
        copyPanel = new CopyRegionPanel { Dock = DockStyle.Top, Visible = false };
        copyPanel.Copied += model => { HideActions(); OpenRoom(model, null); };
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
        Controls.Add(toolbar);
        SetDungeon("");
    }

    public string Dungeon => dungeon;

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
        entries.Clear();
        limits = ReadLimits();
        string root = Path.Combine(LauncherPaths.ProceduralFolder, dungeon);
        if (dungeon.Length > 0 && Directory.Exists(root))
        {
            foreach (string typeFolder in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                if (!ProceduralRules.TryParseType(Path.GetFileName(typeFolder), out RoomType type)) continue;
                foreach (string file in Directory.GetFiles(typeFolder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var entry = new Entry { Path = file, Type = type };
                    try
                    {
                        entry.Model = RoomModel.Load(file, type);
                        RoomParse result = entry.Model.Validate(limits);
                        entry.Problem = string.Join("; ", result.Errors);
                        entry.Warning = string.Join("; ", result.Warnings);
                    }
                    catch (Exception e)
                    {
                        entry.Problem = e.Message;
                    }
                    entries.Add(entry);
                }
            }
        }
        // by type in the order of the generator (start, common, loot, miniboss, boss, trophy), then by name
        entries.Sort((x, y) => x.Type != y.Type ? x.Type.CompareTo(y.Type) : string.Compare(x.Model?.Name ?? x.Path, y.Model?.Name ?? y.Path, StringComparison.OrdinalIgnoreCase));

        string keep = (grid.CurrentRow?.Tag as Entry)?.Path ?? "";
        grid.Rows.Clear();
        foreach (Entry entry in entries)
        {
            RoomModel? m = entry.Model;
            int index = grid.Rows.Add(ProceduralRules.FolderName(entry.Type), m != null && m.Name.Length > 0 ? m.Name : System.IO.Path.GetFileNameWithoutExtension(entry.Path),
                m != null && m.Tiles.Count > 0 ? (m.Tiles.Max(t => t.A) - m.Tiles.Min(t => t.A) + 1) + " x " + (m.Tiles.Max(t => t.B) - m.Tiles.Min(t => t.B) + 1) : "",
                m?.Doors.Count.ToString() ?? "", m?.Enemies.Count.ToString() ?? "",
                entry.Problem.Length > 0 ? L.T("error") : entry.Warning.Length > 0 ? L.T("warning") : L.T("fine"));
            DataGridViewRow row = grid.Rows[index];
            row.Tag = entry;
            if (entry.Problem.Length > 0) row.DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Bad);
            else if (entry.Warning.Length > 0) row.DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Warn);
        }
        foreach (DataGridViewRow row in grid.Rows)
        {
            if ((row.Tag as Entry)?.Path != keep) continue;
            grid.CurrentCell = row.Cells["name"];
            break;
        }
        sheet.SetItems(entries.Select(entry =>
        {
            RoomModel? m = entry.Model;
            string size = m != null && m.Tiles.Count > 0 ? (m.Tiles.Max(t => t.A) - m.Tiles.Min(t => t.A) + 1) + " x " + (m.Tiles.Max(t => t.B) - m.Tiles.Min(t => t.B) + 1) : "";
            return new RoomSheetItem
            {
                Tag = entry,
                Type = entry.Type,
                Model = m,
                Title = m != null && m.Name.Length > 0 ? m.Name : System.IO.Path.GetFileNameWithoutExtension(entry.Path),
                Subtitle = m == null ? "" : L.F("{0} tiles, {1} doors", size, m.Doors.Count),
                Extra = m == null ? "" : L.F("{0} enemy(ies)", m.Enemies.Count),
                Problem = entry.Problem,
                Warning = entry.Warning
            };
        }));
        Entry? kept = entries.FirstOrDefault(e => e.Path == keep) ?? entries.FirstOrDefault();
        sheet.Select(kept, notify: false);
        SelectEntry(kept);
        int bad = entries.Count(e => e.Problem.Length > 0);
        var counts = string.Join(", ", Enum.GetValues(typeof(RoomType)).Cast<RoomType>().Select(t => entries.Count(e => e.Type == t && e.Problem.Length == 0) + " " + ProceduralRules.FolderName(t)));
        Ui.SetStatus(summary, dungeon.Length == 0 ? "" : L.F("{0} room(s), {1} in the draw ({2}){3}", entries.Count, entries.Count - bad, counts, bad > 0 ? L.F("; {0} with an error", bad) : ""), bad > 0 ? TextRole.Warn : TextRole.Muted);
        ShowSelected();
    }

    private void ShowSelected()
    {
        var entry = grid.CurrentRow?.Tag as Entry;
        editButton.Enabled = duplicateButton.Enabled = deleteButton.Enabled = entry != null;
        preview.Model = entry?.Model;
        if (!syncing) sheet.Select(entry, notify: false);
        if (entry == null)
        {
            Ui.SetStatus(detail, "", TextRole.Muted);
            return;
        }
        string text = entry.Path.Substring(LauncherPaths.ProceduralFolder.Length).TrimStart('\\');
        if (entry.Problem.Length > 0) Ui.SetStatus(detail, text + "\n" + L.T("Left out of the draw:") + " " + entry.Problem, TextRole.Bad);
        else if (entry.Warning.Length > 0) Ui.SetStatus(detail, text + "\n" + L.T("Warning:") + " " + entry.Warning, TextRole.Warn);
        else Ui.SetStatus(detail, text, TextRole.Muted);
    }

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

    // The room editor (still a window): the room is a file once it is saved there. `path` is null for a room that does not exist yet.
    private void OpenRoom(RoomModel model, string? path)
    {
        using var editor = new RoomEditorForm(dungeon, model, path, context);
        if (editor.ShowDialog(FindForm()) == DialogResult.OK) Changed?.Invoke();
        Reload();
    }

    private void EditSelected()
    {
        if (grid.CurrentRow?.Tag is not Entry entry) return;
        if (entry.Model == null)
        {
            Ui.ShowError(FindForm(), L.F("The room cannot be opened: {0}", entry.Problem));
            return;
        }
        OpenRoom(entry.Model, entry.Path);
    }

    // The row of the list (and the card of the sheet) of a room.
    private void SelectEntry(Entry? entry)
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
        OpenRoom(NewRoomPanel.Build(type, id, roomName, width, height, doorSides), null);
    }

    private void DuplicateSelected()
    {
        if (grid.CurrentRow?.Tag is not Entry entry || entry.Model == null) return;
        string id = UniqueId(System.IO.Path.GetFileNameWithoutExtension(entry.Path) + "_copy", entry.Type);
        try
        {
            RoomModel copy = RoomModel.Load(entry.Path, entry.Type);
            copy.Id = id;
            copy.Name = (copy.Name.Length > 0 ? copy.Name : id) + " " + L.T("(copy)");
            copy.Save(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(entry.Path)!, id + ".json"));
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
        if (grid.CurrentRow?.Tag is not Entry entry) return;
        if (!Ui.Confirm(FindForm(), L.F("Delete the room file {0}? This cannot be undone.", System.IO.Path.GetFileName(entry.Path)))) return;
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
        string directory = System.IO.Path.Combine(LauncherPaths.ProceduralFolder, dungeon, ProceduralRules.FolderName(type));
        string id = wanted;
        for (int n = 2; File.Exists(System.IO.Path.Combine(directory, id + ".json")); n++) id = wanted + n;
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
