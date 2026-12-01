using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The "Units" tab of DungeonSettingsForm: the unit types of the dungeon (`types` of _dungeon.json), the ones the rooms of the folder
// may name. A row is a type: its id (what the rooms write), its name, the game unit it is made of and what it runs, a formation (the
// unit is born with every piece of it; it wins over an AI, so the AI cell turns off) or an AI. Everything else of a type (health,
// guns, summons, barks...) stays in the file as it is. "Add unit..." makes a type from a game unit with the unit picker of the AI tab.
internal sealed partial class DungeonSettingsForm
{
    private readonly DataGridView unitGrid = new DataGridView
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.CellSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
        EditMode = DataGridViewEditMode.EditOnEnter
    };

    private bool fillingUnits;
    private Dictionary<string, int> roomsUsing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    private TabPage UnitsPage()
    {
        unitGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", HeaderText = L.T("Type"), Width = 150, ReadOnly = true });
        unitGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = L.T("Name"), Width = 200 });
        unitGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "template", HeaderText = L.T("Game unit"), Width = 170 });
        unitGrid.Columns.Add(new DataGridViewComboBoxColumn { Name = "formation", HeaderText = L.T("Formation"), Width = 190, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton });
        unitGrid.Columns.Add(new DataGridViewComboBoxColumn { Name = "ai", HeaderText = L.T("AI"), Width = 210, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton });
        unitGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "rooms", HeaderText = L.T("Rooms"), Width = 70, ReadOnly = true });
        unitGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (unitGrid.IsCurrentCellDirty && unitGrid.CurrentCell is DataGridViewComboBoxCell) unitGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        unitGrid.CellValueChanged += (_, e) => { if (e.RowIndex >= 0) UnitCellChanged(unitGrid.Rows[e.RowIndex], unitGrid.Columns[e.ColumnIndex].Name); };
        unitGrid.DataError += (_, e) => e.ThrowException = false;

        CountRooms();
        FillUnits();

        ThemedButton add = Ui.Button(L.T("Add unit..."), (_, _) => AddUnit());
        ThemedButton remove = Ui.Button(L.T("Remove the selected unit"), (_, _) => RemoveUnit());
        Label help = Ui.Wrapping(L.T("The unit types the rooms of this dungeon may name. A formation wins over an AI. The rest of a type (health, guns, summons...) is kept as it is in the file; the number of rooms says how many rooms of the folder use the type."), 900, gray: true);
        ThemedButton all = Ui.Button(L.T("Edit all fields..."), (_, _) => EditAllFields());
        new ToolTip { AutoPopDelay = 12000 }.SetToolTip(all, L.T("Every field of the selected unit type (health, guns, summons, barks...) as text, for what the table does not show."));
        var top = Ui.WrapFlow(add, all, remove);
        top.Dock = DockStyle.Top;
        help.Dock = DockStyle.Top;

        var page = new TabPage(L.T("Units")) { Padding = new Padding(2, 12, 2, 4) };
        page.Controls.Add(Ui.Framed(unitGrid));
        page.Controls.Add(top);
        page.Controls.Add(help);
        return page;
    }

    // How many rooms of the folder name each type (a type that a room uses cannot be removed).
    private void CountRooms()
    {
        roomsUsing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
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

    private JsonObject Types()
    {
        if (root["types"] is not JsonObject types) root["types"] = types = new JsonObject();
        return types;
    }

    private static string StringOf(JsonObject type, string key) => type[key] is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";

    private void FillUnits()
    {
        fillingUnits = true;
        try
        {
            unitGrid.Rows.Clear();
            foreach (KeyValuePair<string, JsonNode?> pair in Types())
            {
                if (pair.Value is not JsonObject type) continue;
                int index = unitGrid.Rows.Add(pair.Key, StringOf(type, "name"), StringOf(type, "template"), null, null, roomsUsing.GetValueOrDefault(pair.Key));
                DataGridViewRow row = unitGrid.Rows[index];
                row.Tag = pair.Key;
                FillChoices(row, StringOf(type, "formation"), StringOf(type, "ai"));
            }
        }
        finally
        {
            fillingUnits = false;
        }
    }

    // The choices of the formation and AI cells of a row follow the game unit of the type: the formations led by that unit, and the AIs
    // made for it plus the generic ones.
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

    private void UnitCellChanged(DataGridViewRow row, string column)
    {
        if (fillingUnits || row.Tag is not string id || Types()[id] is not JsonObject type) return;
        string Cell(string name) => (Convert.ToString(row.Cells[name].Value) ?? "").Trim();
        void Set(string key, string value)
        {
            if (value.Length == 0) type.Remove(key);
            else type[key] = value;
        }

        switch (column)
        {
            case "name": Set("name", Cell("name")); break;
            case "template":
                Set("template", Cell("template"));
                fillingUnits = true;
                FillChoices(row, Cell("formation"), Cell("ai"));
                fillingUnits = false;
                break;
            case "formation":
                Set("formation", Cell("formation"));
                if (Cell("formation").Length > 0)
                {
                    type.Remove("ai");
                    fillingUnits = true;
                    row.Cells["ai"].Value = "";
                    fillingUnits = false;
                }
                SetAiAvailable(row, Cell("formation").Length == 0);
                break;
            case "ai": Set("ai", Cell("ai")); break;
            default: return;
        }
        MarkDirty();
    }

    private void AddUnit()
    {
        // The units assigned to this dungeon (Settings > Units), and the "All game units" folder when that option is on.
        string dungeonId = UnitOriginsFile.DungeonIdOfMap(folder);
        using var picker = new AiUnitPicker(UnitLists.Groups(dungeonId), _ => true, "")
        {
            Location = PointToScreen(new Point(Width / 3, Height / 4))
        };
        if (picker.ShowDialog(this) != DialogResult.OK || picker.Chosen == null) return;
        string unit = picker.Chosen.UnitName;
        if (unit.Length == 0) return;
        UnitOriginsFile.Assign(new[] { unit }, dungeonId, null);

        // The type id is the unit name, made unique; the rooms write it.
        string baseId = new string(unit.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        string id = baseId;
        for (int n = 2; Types().ContainsKey(id); n++) id = baseId + n;
        Types()[id] = new JsonObject
        {
            ["name"] = picker.Chosen.Label.Length > 0 ? picker.Chosen.Label : unit,
            ["template"] = unit,
            ["ai"] = "generic_chase"
        };
        FillUnits();
        MarkDirty();
        foreach (DataGridViewRow row in unitGrid.Rows)
        {
            if (row.Tag as string != id) continue;
            unitGrid.CurrentCell = row.Cells["name"];
            break;
        }
    }

    // All the fields of the selected type as text. The id stays; the rest is whatever the text says.
    private void EditAllFields()
    {
        if (unitGrid.CurrentRow?.Tag is not string id || Types()[id] is not JsonObject type) return;
        unitGrid.EndEdit();
        using var form = new JsonTextForm(L.F("Unit type: {0}", id), type,
            L.T("The same fields the server reads in the \"types\" of a map: template, name, ai, formation, health, guns, summons, barks... Apply puts the text back in the settings; Save writes the file."));
        if (form.ShowDialog(this) != DialogResult.OK || form.Result == null) return;
        Types()[id] = form.Result;
        FillUnits();
        MarkDirty();
        foreach (DataGridViewRow row in unitGrid.Rows)
        {
            if (row.Tag as string != id) continue;
            unitGrid.CurrentCell = row.Cells["name"];
            break;
        }
    }

    private void RemoveUnit()
    {
        if (unitGrid.CurrentRow?.Tag is not string id) return;
        if (roomsUsing.GetValueOrDefault(id) > 0)
        {
            Ui.ShowError(this, L.F("{0} is named by {1} room(s) of the folder. Take it out of those rooms first.", id, roomsUsing[id]));
            return;
        }
        if (root["doors"] is JsonObject doors && string.Equals(StringOf(doors, "gateType"), id, StringComparison.OrdinalIgnoreCase))
        {
            Ui.ShowError(this, L.F("{0} is the gate unit of this dungeon (Gates tab). Pick another gate unit first.", id));
            return;
        }
        if (!Ui.Confirm(this, L.F("Remove the unit type {0} from the dungeon?", id))) return;
        Types().Remove(id);
        FillUnits();
        MarkDirty();
    }
}
