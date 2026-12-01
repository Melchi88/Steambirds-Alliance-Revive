using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The rooms of a procedural dungeon (procedural_dungeons\<dungeon>\<type>\*.json) in one list: type, name, size, doors, enemies and what the server's
// own check says about each (a room with an error is left out of the draw, so it shows here in red). The room selected is drawn at the right; New room,
// Edit (or a double-click), Duplicate and Delete work on the files. Edit opens the room editor.
internal sealed class RoomSheetForm : Form
{
    private sealed class Entry
    {
        public string Path = "";
        public RoomType Type;
        public RoomModel? Model;
        public string Problem = "";       // why the room is out of the draw ("" = it is in)
        public string Warning = "";
    }

    private readonly string dungeon;
    private readonly LauncherContext? context;      // opens the game for the Play test of a room (null: no Play test)
    private readonly DataGridView grid;
    private readonly RoomCanvas preview;
    private readonly Label detail;
    private readonly Label summary;
    private readonly ThemedButton editButton;
    private readonly ThemedButton duplicateButton;
    private readonly ThemedButton deleteButton;
    private readonly RoomSheetView sheet;
    private readonly Control gridCard;
    private readonly Control sheetCard;
    private readonly ThemedComboBox typeFilter;
    private bool syncing;
    private readonly List<Entry> entries = new List<Entry>();
    private RoomLimits limits = new RoomLimits();

    // True when something was saved, copied or deleted (the caller draws its layout again).
    public bool Changed { get; private set; }

    public RoomSheetForm(string dungeon, LauncherContext? context = null)
    {
        this.dungeon = dungeon;
        this.context = context;
        Text = L.F("Rooms of the procedural dungeon: {0}", dungeon);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(1000, 600);
        ClientSize = new Size(1240, 760);
        ShowInTaskbar = false;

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

        ThemedButton newButton = Ui.Primary(L.T("New room..."), (_, _) => NewRoom());
        editButton = Ui.Button(L.T("Edit..."), (_, _) => EditSelected());
        duplicateButton = Ui.Button(L.T("Duplicate"), (_, _) => DuplicateSelected());
        deleteButton = Ui.Danger(L.T("Delete"), (_, _) => DeleteSelected());
        ThemedButton reload = Ui.Button(L.T("Reload"), (_, _) => Reload());
        ThemedButton check = Ui.Button(L.T("Check dungeon..."), (_, _) => CheckDungeon());
        ThemedButton copyMap = Ui.Button(L.T("Copy from a map..."), (_, _) => CopyFromMap());
        new ToolTip { AutoPopDelay = 12000 }.SetToolTip(copyMap, L.T("Makes a room from an area of a fixed dungeon's map: its floor, its enemies and the unit types they use."));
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
        var toolbar = Ui.WrapFlow(newButton, copyMap, editButton, duplicateButton, deleteButton, reload, check, view, typeFilter, summary,
            Ui.Help(L.T("The rooms of the folder, by type. The generator draws from the rooms in the list that have no error (a room in red is left out until it is fixed). Edit opens the room editor: the shape in whole tiles, the doors and the enemies. A room is a file: copy a whole folder to make another dungeon."),
                L.T("Rooms of a procedural dungeon")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(4);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 680f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(sheetCard);
        left.Controls.Add(gridCard);
        content.Controls.Add(left, 0, 0);
        content.Controls.Add(right, 1, 0);
        Controls.Add(content);
        Controls.Add(toolbar);
        Theme.AttachWindow(this);
        Shown += (_, _) => Reload();
    }

    // ------------------------------------------------------------------ the list

    private void Reload()
    {
        entries.Clear();
        limits = ReadLimits();
        string root = Path.Combine(LauncherPaths.ProceduralFolder, dungeon);
        if (Directory.Exists(root))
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
        Ui.SetStatus(summary, L.F("{0} room(s), {1} in the draw ({2}){3}", entries.Count, entries.Count - bad, counts, bad > 0 ? L.F("; {0} with an error", bad) : ""), bad > 0 ? TextRole.Warn : TextRole.Muted);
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

    private void EditSelected()
    {
        if (grid.CurrentRow?.Tag is not Entry entry) return;
        if (entry.Model == null)
        {
            Ui.ShowError(this, L.F("The room cannot be opened: {0}", entry.Problem));
            return;
        }
        using var editor = new RoomEditorForm(dungeon, entry.Model, entry.Path, context);
        if (editor.ShowDialog(this) == DialogResult.OK) Changed = true;
        Reload();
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

    // A room made from an area of a map: the window copies it, the room editor opens on it (it is a file once it is saved there).
    private void CopyFromMap()
    {
        using var copy = new CopyRegionForm(dungeon, limits);
        if (copy.ShowDialog(this) != DialogResult.OK || copy.Result == null) return;
        using var editor = new RoomEditorForm(dungeon, copy.Result, null, context);
        if (editor.ShowDialog(this) == DialogResult.OK) Changed = true;
        Reload();
    }

    private void CheckDungeon()
    {
        using var form = new DungeonCheckForm(dungeon);
        form.ShowDialog(this);
    }

    private void NewRoom(RoomType? preset = null)
    {
        using var ask = new Form { Text = L.T("New room"), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(360, 150), MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false };
        var typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 14, Top = 30, Width = 330 };
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeBox.Items.Add(ProceduralRules.FolderName(type));
        typeBox.SelectedIndex = preset != null ? (int)preset.Value : 1;
        var nameBox = new ThemedTextBox { Left = 14, Top = 82, Width = 330, Text = "" };
        var ok = Ui.Primary(L.T("Create"), (_, _) => ask.DialogResult = DialogResult.OK);
        ok.Left = 164; ok.Top = 112;
        var cancel = Ui.Button(L.T("Cancel"), (_, _) => ask.DialogResult = DialogResult.Cancel);
        cancel.Left = 262; cancel.Top = 112;
        ask.Controls.AddRange(new Control[] { new Label { Text = L.T("Type of room:"), Left = 14, Top = 10, AutoSize = true }, typeBox, new Label { Text = L.T("Name:"), Left = 14, Top = 62, AutoSize = true }, nameBox, ok, cancel });
        ask.AcceptButton = null;
        Theme.AttachWindow(ask);
        if (ask.ShowDialog(this) != DialogResult.OK || !ProceduralRules.TryParseType(typeBox.SelectedItem as string, out RoomType chosen)) return;

        string name = nameBox.Text.Trim().Length > 0 ? nameBox.Text.Trim() : L.T("New room");
        string id = UniqueId(ProceduralRules.FolderName(chosen) + "_" + Slug(name), chosen);
        using var editor = new RoomEditorForm(dungeon, RoomModel.NewRoom(chosen, id, name), null, context);
        if (editor.ShowDialog(this) == DialogResult.OK) Changed = true;
        Reload();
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
            Changed = true;
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not copy the room: {0}", e.Message));
        }
        Reload();
    }

    private void DeleteSelected()
    {
        if (grid.CurrentRow?.Tag is not Entry entry) return;
        if (!Ui.Confirm(this, L.F("Delete the room file {0}? This cannot be undone.", System.IO.Path.GetFileName(entry.Path)))) return;
        try
        {
            File.Delete(entry.Path);
            Changed = true;
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not delete the room: {0}", e.Message));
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
