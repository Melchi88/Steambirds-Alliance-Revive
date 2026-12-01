using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// Settings > Units: where each unit of the game comes from (server\unit-origins.json, UnitOriginsFile). The unit pickers of the launcher
// (Enemy AI, Formation, the map editor, the enemies of a biome, the units table of a procedural dungeon) list under "Dungeons > <dungeon>",
// "World > <biome>" and "Generic" exactly the units assigned here. The server does not read the file.
//
// The table lists every unit of the game (and any name the file already has). A change is saved at once. Without the file the pickers list
// what the maps and the world lists use, so the first change builds the file from them (Fill from maps and world lists) before it
// applies the change: nothing disappears from a picker just because one unit was assigned.
internal sealed class UnitOriginsPage : UserControl
{
    private const int ShowAll = 0;
    private const int ShowNoOrigin = 1;
    private const int ShowGeneric = 2;
    private const int ShowFirstPlace = 3;

    private readonly DataGridView grid;
    private readonly ThemedTextBox filterBox;
    private readonly ThemedComboBox showBox;
    private readonly ThemedCheckBox armedOnly;
    private readonly ThemedCheckBox optionAll;
    private readonly ThemedCheckBox optionGeneric;
    private readonly ThemedCheckBox optionUnassigned;
    private readonly Label status;
    private readonly Label fileNote;
    private readonly ThemedButton addButton;
    private readonly ThemedButton removeButton;
    private readonly ThemedButton editButton;
    private readonly ThemedButton genericOn;
    private readonly ThemedButton genericOff;

    private UnitOriginsFile? file;
    private string fileError = "";
    private List<UnitPlace> dungeons = new List<UnitPlace>();
    private List<UnitPlace> biomes = new List<UnitPlace>();
    private bool loading;

    public UnitOriginsPage()
    {
        Dock = DockStyle.Fill;

        filterBox = new ThemedTextBox { Width = 200, Margin = new Padding(3, 4, 3, 3) };
        filterBox.TextChanged += (_, _) => Fill();
        showBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, Margin = new Padding(3, 4, 3, 3) };
        showBox.SelectedIndexChanged += (_, _) => Fill();
        armedOnly = new ThemedCheckBox { Text = L.T("Armed units only") };
        armedOnly.CheckedChanged += (_, _) => Fill();
        ThemedButton reload = Ui.Button(L.T("Reload"), (_, _) => Reload());
        FlowLayoutPanel filters = Ui.WrapFlow(Ui.Text(L.T("Find:")), filterBox, Ui.Text(L.T("Show:")), showBox, armedOnly, reload,
            Ui.Help(L.T("Every unit of the game, and where it comes from. The unit pickers of the launcher (Enemy AI, Formation, the map editor, the enemies of a biome, the units of a procedural dungeon) list under each dungeon, each biome and Generic exactly the units assigned here. The server does not read this file, and the maps and the lists of the open world keep the units they already use: it only decides what can be picked. A unit may belong to several places."),
                L.T("Units and where they come from")));

        grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "unit", HeaderText = L.T("Unit"), Width = 200 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "armed", HeaderText = L.T("Armed"), Width = 60 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "dungeons", HeaderText = L.T("Dungeons"), Width = 260 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "world", HeaderText = L.T("World"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "generic", HeaderText = L.T("Generic"), Width = 70 });
        grid.SelectionChanged += (_, _) => UpdateButtons();
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };

        addButton = Ui.Primary(L.T("Add to..."), (_, _) => Apply(UnitOriginsMode.Add));
        removeButton = Ui.Button(L.T("Take out of..."), (_, _) => Apply(UnitOriginsMode.Remove));
        editButton = Ui.Button(L.T("Edit..."), (_, _) => EditSelected());
        genericOn = Ui.Button(L.T("Mark generic"), (_, _) => SetGeneric(true));
        genericOff = Ui.Button(L.T("Unmark generic"), (_, _) => SetGeneric(false));
        ThemedButton fill = Ui.Button(L.T("Fill from maps and world lists"), (_, _) => FillFromProject());
        FlowLayoutPanel buttons = Ui.WrapFlow(addButton, removeButton, editButton, genericOn, genericOff, fill,
            Ui.Help(L.T("Fill from maps and world lists adds what the project already uses: the units of the types of every dungeon map (and of the tutorial), the types of enemies.json that are in no dungeon (Generic) and the enemies of each biome. It never takes anything away, and running it again changes nothing. Select several units (Ctrl or Shift) to add them to a dungeon or a biome in one go; double-click a unit to set exactly where it comes from."),
                L.T("Fill from maps and world lists")));

        optionAll = new ThemedCheckBox { Text = L.T("Show the \"All game units\" folder in the pickers") };
        optionGeneric = new ThemedCheckBox { Text = L.T("Show the \"Generic\" folder in the pickers") };
        optionUnassigned = new ThemedCheckBox { Text = L.T("Show an \"Unassigned\" folder with the units that have no origin") };
        optionAll.CheckedChanged += (_, _) => SaveOption(f => f.ShowAllGameUnits = optionAll.Checked);
        optionGeneric.CheckedChanged += (_, _) => SaveOption(f => f.ShowGeneric = optionGeneric.Checked);
        optionUnassigned.CheckedChanged += (_, _) => SaveOption(f => f.ShowUnassigned = optionUnassigned.Checked);
        FlowLayoutPanel options = Ui.WrapFlow(optionAll, optionGeneric, optionUnassigned);

        status = Ui.Note("");
        fileNote = Ui.Wrapping("", 900, gray: true);

        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        foreach (Control c in new Control[] { fileNote, filters, buttons, options })
        {
            c.Dock = DockStyle.Top;
            top.Controls.Add(c);
        }
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 28 };
        bottom.Controls.Add(status);

        Controls.Add(Ui.Framed(grid));
        Controls.Add(bottom);
        Controls.Add(top);

        VisibleChanged += (_, _) => { if (Visible) Reload(); };
        Reload();
    }

    // ------------------------------------------------------------------ load and show

    private void Reload()
    {
        loading = true;
        try
        {
            file = UnitOriginsFile.TryLoad(out fileError);
            dungeons = UnitOriginsFile.DungeonPlaces();
            biomes = UnitOriginsFile.BiomePlaces();

            int keep = showBox.SelectedIndex;
            showBox.Items.Clear();
            showBox.Items.Add(L.T("All units"));
            showBox.Items.Add(L.T("Units with no origin"));
            showBox.Items.Add(L.T("Generic units"));
            foreach (UnitPlace d in dungeons) showBox.Items.Add(L.T("Dungeon:") + " " + d.Label);
            foreach (UnitPlace b in biomes) showBox.Items.Add(L.T("World:") + " " + b.Label);
            showBox.SelectedIndex = keep >= 0 && keep < showBox.Items.Count ? keep : ShowAll;

            optionAll.Checked = file?.ShowAllGameUnits ?? true;
            optionGeneric.Checked = file?.ShowGeneric ?? true;
            optionUnassigned.Checked = file?.ShowUnassigned ?? true;
            fileNote.Text = fileError.Length > 0
                ? L.F("{0} cannot be read ({1}): the unit pickers list what the maps and the world lists use. Fix the file, or make a new one with Fill from maps and world lists.", UnitOriginsFile.FileName, fileError)
                : file == null
                    ? L.F("{0} does not exist yet: the unit pickers list what the maps and the world lists use. The first change here (or Fill from maps and world lists) makes it.", UnitOriginsFile.FileName)
                    : L.F("{0}: the unit pickers list the units assigned here.", UnitOriginsFile.FileName);
        }
        finally
        {
            loading = false;
        }
        Fill();
    }

    private List<string> AllUnitNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameUnit unit in EditorAssets.Current.ListedUnits) names.Add(unit.Name);
        if (file != null)
        {
            foreach (string name in file.Units.Keys) names.Add(name);
        }
        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void Fill()
    {
        if (loading) return;
        string keepUnit = (grid.CurrentRow?.Tag as string) ?? "";
        string find = filterBox.Text.Trim();
        int show = showBox.SelectedIndex < 0 ? ShowAll : showBox.SelectedIndex;
        List<string> names = AllUnitNames();

        grid.Rows.Clear();
        int shown = 0;
        foreach (string name in names)
        {
            UnitOrigin? o = null;
            file?.Units.TryGetValue(name, out o);
            EditorAssets.Current.Units.TryGetValue(name, out GameUnit? game);
            if (find.Length > 0 && name.IndexOf(find, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (armedOnly.Checked && (game == null || !game.Armed)) continue;
            if (!Matches(show, o)) continue;

            int index = grid.Rows.Add(name, game == null ? "" : game.Armed ? L.T("yes") : "",
                o == null ? "" : string.Join(", ", o.Dungeons.OrderBy(d => d, StringComparer.OrdinalIgnoreCase)),
                o == null ? "" : string.Join(", ", o.World.OrderBy(w => w, StringComparer.OrdinalIgnoreCase)),
                o != null && o.Generic ? L.T("yes") : "");
            grid.Rows[index].Tag = name;
            shown++;
        }
        foreach (DataGridViewRow row in grid.Rows)
        {
            if ((row.Tag as string)?.Equals(keepUnit, StringComparison.OrdinalIgnoreCase) == true)
            {
                grid.CurrentCell = row.Cells[0];
                break;
            }
        }
        int assigned = file == null ? 0 : names.Count(n => file.IsAssigned(n));
        status.Text = L.F("{0} of {1} units shown; {2} have an origin.", shown, names.Count, assigned);
        UpdateButtons();
    }

    private bool Matches(int show, UnitOrigin? origin)
    {
        if (show == ShowAll) return true;
        if (show == ShowNoOrigin) return origin == null || !origin.Any;
        if (show == ShowGeneric) return origin != null && origin.Generic;
        int place = show - ShowFirstPlace;
        if (place < dungeons.Count) return origin != null && origin.Dungeons.Contains(dungeons[place].Id);
        place -= dungeons.Count;
        return place < biomes.Count && origin != null && origin.World.Contains(biomes[place].Id);
    }

    private List<string> SelectedUnits()
    {
        var names = new List<string>();
        foreach (DataGridViewRow row in grid.SelectedRows)
        {
            if (row.Tag is string name) names.Add(name);
        }
        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void UpdateButtons()
    {
        int count = grid.SelectedRows.Count;
        addButton.Enabled = count > 0;
        removeButton.Enabled = count > 0 && file != null;
        editButton.Enabled = count == 1;
        genericOn.Enabled = count > 0;
        genericOff.Enabled = count > 0 && file != null;
    }

    // ------------------------------------------------------------------ changes

    // The file to change: the one on disk, or, when there is none, one that starts as what the pickers list today.
    private UnitOriginsFile EnsureFile()
    {
        if (file != null) return file;
        file = new UnitOriginsFile();
        file.FillFromProject();
        return file;
    }

    private bool Save(UnitOriginsFile f)
    {
        try
        {
            f.Save();
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("Could not save {0}: {1}", UnitOriginsFile.FileName, e.Message));
            return false;
        }
    }

    private void SaveOption(Action<UnitOriginsFile> change)
    {
        if (loading) return;
        UnitOriginsFile f = EnsureFile();
        change(f);
        Save(f);
        Reload();
    }

    private void Apply(UnitOriginsMode mode)
    {
        List<string> units = SelectedUnits();
        if (units.Count == 0) return;
        string text = units.Count == 1 ? units[0] : L.F("{0} units", units.Count);
        using var form = new UnitOriginsPickForm(mode, text, dungeons, biomes);
        if (form.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (form.Dungeons.Count == 0 && form.Biomes.Count == 0 && !form.Generic) return;

        UnitOriginsFile f = EnsureFile();
        foreach (string unit in units)
        {
            UnitOrigin origin = f.Origin(unit);
            if (mode == UnitOriginsMode.Add)
            {
                foreach (string d in form.Dungeons) origin.Dungeons.Add(d);
                foreach (string b in form.Biomes) origin.World.Add(b);
                if (form.Generic) origin.Generic = true;
            }
            else
            {
                foreach (string d in form.Dungeons) origin.Dungeons.Remove(d);
                foreach (string b in form.Biomes) origin.World.Remove(b);
                if (form.Generic) origin.Generic = false;
            }
        }
        Save(f);
        Reload();
    }

    private void EditSelected()
    {
        List<string> units = SelectedUnits();
        if (units.Count != 1) return;
        string unit = units[0];
        UnitOrigin? current = null;
        file?.Units.TryGetValue(unit, out current);
        using var form = new UnitOriginsPickForm(UnitOriginsMode.Set, unit, dungeons, biomes, current?.Dungeons, current?.World, current?.Generic ?? false);
        if (form.ShowDialog(FindForm()) != DialogResult.OK) return;

        UnitOriginsFile f = EnsureFile();
        UnitOrigin origin = f.Origin(unit);
        // Places the file has that the lists above do not (a dungeon without a map here) stay as they are.
        origin.Dungeons.RemoveWhere(d => dungeons.Any(p => p.Id.Equals(d, StringComparison.OrdinalIgnoreCase)));
        origin.World.RemoveWhere(w => biomes.Any(p => p.Id.Equals(w, StringComparison.OrdinalIgnoreCase)));
        foreach (string d in form.Dungeons) origin.Dungeons.Add(d);
        foreach (string b in form.Biomes) origin.World.Add(b);
        origin.Generic = form.Generic;
        Save(f);
        Reload();
    }

    private void SetGeneric(bool on)
    {
        List<string> units = SelectedUnits();
        if (units.Count == 0) return;
        UnitOriginsFile f = EnsureFile();
        foreach (string unit in units) f.Origin(unit).Generic = on;
        Save(f);
        Reload();
    }

    private void FillFromProject()
    {
        UnitOriginsFile f = file ?? new UnitOriginsFile();
        int added = f.FillFromProject();
        if (!Save(f)) return;
        file = f;
        Reload();
        Ui.ShowInfo(FindForm(), added == 0
            ? L.T("Nothing to add: every unit the maps and the world lists use already has its origin.")
            : L.F("{0} origins added from the maps and the world lists.", added));
    }
}
