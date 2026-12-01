using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The unit types of a procedural dungeon (`types` of the merged settings): the ones the rooms of the folder may name. One panel, two sides, because the two
// files of the dungeon split a type between two people (Shared\Procedural\DungeonFiles.cs):
//   host side     Server > Procedural    the AI or the formation of each type (a formation wins over an AI) and, in the text below the table, what the
//                                        unit leaves when it dies and what it summons. Types are not added or removed here.
//   creator side  Room editor > Dungeon  the base types: id, name, game unit, add and remove, and every other field in the text below the table.
// The panel edits the tree it is bound to; the form it sits in saves its own file. The number of rooms says how many rooms name each type.
internal sealed class DungeonUnitsPanel : UserControl
{
    private readonly bool hostSide;
    private readonly Action markDirty;
    private readonly DataGridView grid;
    private readonly UnitJsonPanel json;
    private readonly ThemedButton addButton;
    private readonly ThemedButton removeButton;
    private JsonObject root = new JsonObject();
    private string folder = "";
    private bool filling;
    private Dictionary<string, int> roomsUsing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    // The creator side added or removed a type (the list of gate units follows it).
    public event Action? TypesChanged;

    public DungeonUnitsPanel(bool hostSide, Action markDirty)
    {
        this.hostSide = hostSide;
        this.markDirty = markDirty;

        grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", HeaderText = L.T("Type"), Width = 150, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = L.T("Name"), Width = 200, ReadOnly = hostSide });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "template", HeaderText = L.T("Game unit"), Width = 170, ReadOnly = hostSide });
        if (hostSide)
        {
            grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "formation", HeaderText = L.T("Formation"), Width = 190, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton });
            grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "ai", HeaderText = L.T("AI"), Width = 210, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton });
        }
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "rooms", HeaderText = L.T("Rooms"), Width = 70, ReadOnly = true });
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewComboBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) => { if (e.RowIndex >= 0) CellChanged(grid.Rows[e.RowIndex], grid.Columns[e.ColumnIndex].Name); };
        grid.CurrentCellChanged += (_, _) => ShowSelectedText();
        grid.DataError += (_, e) => e.ThrowException = false;

        json = new UnitJsonPanel(hostSide) { Dock = DockStyle.Fill };

        addButton = Ui.Button(L.T("Add unit..."), (_, _) => AddUnit());
        removeButton = Ui.Button(L.T("Remove the selected unit"), (_, _) => RemoveUnit());
        Label help = Ui.Wrapping(hostSide
            ? L.T("What each unit type of the dungeon does, the same in every room: a formation (the unit is born with every piece of it; it wins over an AI) or an AI; empty = the default AI (generic_chase). What a unit leaves when it dies and what it summons are in the text below. The base types (id, name, game unit, health, guns...) are the creator's, in the Room editor.")
            : L.T("The base unit types the rooms of this dungeon may name; a room may change any field of a type except the host's (the AI, the formation, what it leaves when it dies, what it summons: the host chooses them in Server > Procedural). The number of rooms says how many rooms name each type."), 900, gray: true);
        help.Dock = DockStyle.Top;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
        layout.Controls.Add(Ui.Framed(grid), 0, 0);
        layout.Controls.Add(json, 0, 1);

        Controls.Add(layout);
        if (!hostSide)
        {
            var top = Ui.WrapFlow(addButton, removeButton);
            top.Dock = DockStyle.Top;
            Controls.Add(top);
        }
        Controls.Add(help);
        Padding = new Padding(2, 8, 2, 4);
    }

    // Ends the edit of the cell being typed in (before the form saves).
    public void EndEdit() => grid.EndEdit();

    // Shows the types of this tree. `settings` is edited in place.
    public void Bind(JsonObject settings, string folderName)
    {
        root = settings;
        folder = folderName;
        CountRooms();
        Fill();
    }

    // The same tree after another part of the form changed `types` (a Restore defaults replaces the whole tree).
    public void Rebind(JsonObject settings)
    {
        root = settings;
        Fill();
    }

    private JsonObject Types()
    {
        if (root["types"] is not JsonObject types) root["types"] = types = new JsonObject();
        return types;
    }

    private static string StringOf(JsonObject type, string key) => type[key] is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    private void CountRooms()
    {
        roomsUsing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (folder.Length == 0) return;
        try
        {
            ProceduralFolder loaded = ProceduralFolder.Load(Path.Combine(LauncherPaths.ProceduralFolder, folder));
            foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
            {
                foreach (RoomFile room in loaded.Rooms(type))
                {
                    foreach (string used in room.TypesUsed) roomsUsing[used] = roomsUsing.GetValueOrDefault(used) + 1;
                }
            }
        }
        catch (Exception)
        {
            // the table still works without the counts
        }
    }

    private void Fill()
    {
        string keep = (grid.CurrentRow?.Tag as string) ?? "";
        filling = true;
        try
        {
            grid.Rows.Clear();
            foreach (KeyValuePair<string, JsonNode?> pair in Types())
            {
                if (pair.Value is not JsonObject type) continue;
                int index = grid.Rows.Add();
                DataGridViewRow row = grid.Rows[index];
                row.Tag = pair.Key;
                row.Cells["id"].Value = pair.Key;
                row.Cells["name"].Value = StringOf(type, "name");
                row.Cells["template"].Value = StringOf(type, "template");
                row.Cells["rooms"].Value = roomsUsing.GetValueOrDefault(pair.Key);
                if (hostSide) FillChoices(row, StringOf(type, "formation"), StringOf(type, "ai"));
            }
        }
        finally
        {
            filling = false;
        }
        foreach (DataGridViewRow row in grid.Rows)
        {
            if ((row.Tag as string) != keep) continue;
            grid.CurrentCell = row.Cells["name"];
            break;
        }
        if (grid.CurrentCell == null && grid.Rows.Count > 0) grid.CurrentCell = grid.Rows[0].Cells["id"];
        ShowSelectedText();
        removeButton.Enabled = !hostSide;
    }

    private void ShowSelectedText()
    {
        if (filling) return;
        if (grid.CurrentRow?.Tag is string id && Types()[id] is JsonObject type) json.Show(type, id, markDirty);
        else json.Show(null, "", null);
    }

    // The choices of the formation and AI cells of a row follow the game unit of the type: the formations led by that unit, and the AIs made for it plus
    // the generic ones.
    private void FillChoices(DataGridViewRow row, string formation, string ai)
    {
        string unit = (Convert.ToString(row.Cells["template"].Value) ?? "").Split('|')[0].Trim();
        if (unit.Length == 0) unit = Convert.ToString(row.Cells["id"].Value) ?? "";

        var formationCell = new DataGridViewComboBoxCell { FlatStyle = FlatStyle.Flat };
        formationCell.Items.Add("");
        var formationIds = FormationsLedBy(unit);
        foreach (string id in formationIds) formationCell.Items.Add(id);
        if (formation.Length > 0 && !formationIds.Contains(formation, StringComparer.OrdinalIgnoreCase)) formationCell.Items.Add(formation);
        row.Cells["formation"] = formationCell;
        formationCell.Value = formation;

        var aiCell = new DataGridViewComboBoxCell { FlatStyle = FlatStyle.Flat };
        aiCell.Items.Add("");
        var ais = UnitLists.Applicable(unit).Select(a => a.Id).ToList();
        foreach (string id in ais) aiCell.Items.Add(id);
        if (ai.Length > 0 && !ais.Contains(ai, StringComparer.OrdinalIgnoreCase)) aiCell.Items.Add(ai);
        row.Cells["ai"] = aiCell;
        aiCell.Value = ai;

        SetAiAvailable(row, formation.Length == 0);
    }

    private static List<string> FormationsLedBy(string unit)
    {
        try
        {
            return FormationLibrary.Load(LauncherPaths.AiFolder).ById.Values
                .Where(f => f.Leader != null && f.Leader.Unit.Equals(unit, StringComparison.OrdinalIgnoreCase))
                .Select(f => f.Id).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception)
        {
            return new List<string>();
        }
    }

    // With a formation the AI cell is off: the leader runs the AI of the formation.
    private static void SetAiAvailable(DataGridViewRow row, bool available)
    {
        row.Cells["ai"].ReadOnly = !available;
        row.Cells["ai"].Style.ForeColor = available ? Color.Empty : Theme.ColorOf(TextRole.Muted);
    }

    private void CellChanged(DataGridViewRow row, string column)
    {
        if (filling || row.Tag is not string id || Types()[id] is not JsonObject type) return;
        string Cell(string name) => (Convert.ToString(row.Cells[name].Value) ?? "").Trim();
        void Set(string key, string value)
        {
            if (value.Length == 0) type.Remove(key);
            else type[key] = value;
        }

        switch (column)
        {
            case "name": Set("name", Cell("name")); break;
            case "template": Set("template", Cell("template")); break;
            case "formation":
                Set("formation", Cell("formation"));
                if (Cell("formation").Length > 0)
                {
                    type.Remove("ai");
                    filling = true;
                    row.Cells["ai"].Value = "";
                    filling = false;
                }
                SetAiAvailable(row, Cell("formation").Length == 0);
                break;
            case "ai": Set("ai", Cell("ai")); break;
            default: return;
        }
        ShowSelectedText();
        markDirty();
    }

    // "Add unit..." makes a type from a game unit with the unit picker (pictures of the units of the dungeon; a small picker, not a window of work).
    private void AddUnit()
    {
        // The units assigned to this dungeon (Settings > Units), and the "All game units" folder when that option is on.
        string dungeonId = UnitOriginsFile.DungeonIdOfMap(folder);
        var units = new UnitCatalog(UnitLists.Groups(dungeonId), _ => true, null, "units", 96);
        using var picker = new AssetPickerForm(units.Catalog, "", false, "");
        picker.PlaceUnder(addButton);
        if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
        AiUnitChoice? chosen = units.ChoiceOf(picker.Chosen ?? "");
        if (chosen == null) return;
        string unit = chosen.UnitName;
        if (unit.Length == 0) return;
        UnitOriginsFile.Assign(new[] { unit }, dungeonId, null);

        // The type id is the unit name, made unique; the rooms write it. The AI is the host's: a new type runs the default one until the host picks.
        string baseId = new string(unit.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        string id = baseId;
        for (int n = 2; Types().ContainsKey(id); n++) id = baseId + n;
        Types()[id] = new JsonObject
        {
            ["name"] = chosen.Label.Length > 0 ? chosen.Label : unit,
            ["template"] = unit
        };
        Fill();
        markDirty();
        TypesChanged?.Invoke();
        SelectType(id);
    }

    private void SelectType(string id)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if ((row.Tag as string) != id) continue;
            grid.CurrentCell = row.Cells["name"];
            break;
        }
    }

    private void RemoveUnit()
    {
        if (grid.CurrentRow?.Tag is not string id) return;
        if (roomsUsing.GetValueOrDefault(id) > 0)
        {
            Ui.ShowError(FindForm(), L.F("{0} is named by {1} room(s) of the folder. Take it out of those rooms first.", id, roomsUsing[id]));
            return;
        }
        if (root["doors"] is JsonObject doors && string.Equals(StringOf(doors, "gateType"), id, StringComparison.OrdinalIgnoreCase))
        {
            Ui.ShowError(FindForm(), L.F("{0} is the gate unit of this dungeon (Gate unit). Pick another gate unit first.", id));
            return;
        }
        if (!Ui.Confirm(FindForm(), L.F("Remove the unit type {0} from the dungeon?", id))) return;
        Types().Remove(id);
        Fill();
        markDirty();
        TypesChanged?.Invoke();
    }
}
