using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The window that picks a map's terrain: a table of every territory of the game (colors, number, name, floor, walls, where it is used)
// with filters, so "the terrains that use these walls" or "that have this floor" is a pick in a list. Choosing a row closes the window;
// the map editor then gives the map that terrain at once (and Ctrl+Z takes it back).
internal sealed class TerrainPickerForm : Form
{
    private const string Anywhere = "any";

    private readonly TerrainTable table;
    private readonly ThemedTextBox search;
    private readonly ThemedComboBox floorFilter;
    private readonly ThemedComboBox wallFilter;
    private readonly ThemedComboBox placeFilter;
    private readonly Label count;
    private readonly ThemedButton choose;
    private readonly List<string> floorTags = new List<string>();
    private readonly List<string> wallTags = new List<string>();
    private readonly int currentNumber;

    public TerrainPickerForm(int currentNumber)
    {
        this.currentNumber = currentNumber;
        Text = L.T("Pick a terrain");
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = true;
        ClientSize = new Size(1180, 700);
        MinimumSize = new Size(900, 480);
        KeyPreview = true;

        search = new ThemedTextBox { Width = 260, Margin = new Padding(3, 0, 12, 3) };
        search.TextChanged += (_, _) => ApplyFilters();

        floorFilter = Combo(190);
        wallFilter = Combo(190);
        placeFilter = Combo(210);
        floorFilter.Items.Add(L.T("Any floor"));
        foreach ((string tag, int n) in TerrainCatalog.FloorTags())
        {
            floorFilter.Items.Add(L.F("{0}  ({1})", tag, n));
            floorTags.Add(tag);
        }
        wallFilter.Items.Add(L.T("Any walls"));
        foreach ((string tag, int n) in TerrainCatalog.WallTags())
        {
            wallFilter.Items.Add(L.F("{0}  ({1})", tag, n));
            wallTags.Add(tag);
        }
        foreach (string place in new[]
                 {
                     "Used anywhere", "Open world", "Open world, boss regions", "Dungeons", "Rebel City (Nexus)", "Combat Sim", "Tutorial", "Not used by any terrain"
                 })
            placeFilter.Items.Add(L.T(place));
        floorFilter.SelectedIndex = 0;
        wallFilter.SelectedIndex = 0;
        placeFilter.SelectedIndex = 0;
        floorFilter.SelectedIndexChanged += (_, _) => ApplyFilters();
        wallFilter.SelectedIndexChanged += (_, _) => ApplyFilters();
        placeFilter.SelectedIndexChanged += (_, _) => ApplyFilters();

        ThemedButton clear = Ui.Quiet(L.T("Clear filters"), (_, _) => ClearFilters());
        count = Ui.Text("");
        Ui.SetRole(count, TextRole.Muted);

        // Each filter is a caption over its box; the clear button and the count sit at the end, on the line of the boxes.
        clear.Margin = new Padding(3, 0, 3, 3);
        FlowLayoutPanel filters = Ui.Flow(Group(L.T("Search"), search), Group(L.T("Floor"), floorFilter), Group(L.T("Walls"), wallFilter),
            Group(L.T("Used by"), placeFilter), Group("", clear), count);
        filters.Dock = DockStyle.Top;
        filters.AutoSize = true;
        filters.Padding = new Padding(8, 8, 8, 4);
        filters.WrapContents = true;
        count.Margin = new Padding(8, 22, 3, 3);

        table = new TerrainTable { Dock = DockStyle.Fill, CurrentNumber = currentNumber };
        table.RowChosen += row => Choose(row);
        table.SelectionChanged += () => choose!.Enabled = table.Selected != null;

        choose = Ui.Primary(L.T("Use this terrain"), (_, _) =>
        {
            if (table.Selected != null) Choose(table.Selected);
        });
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => Close());
        Label hint = Ui.Text(L.T("Double-click a row to use it. The map takes its colors, walls and floor at once; Ctrl+Z in the editor takes it back."));
        Ui.SetRole(hint, TextRole.Muted);
        hint.Margin = new Padding(8, 10, 3, 3);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 6, 8, 8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        FlowLayoutPanel buttons = Ui.Flow(choose, cancel);
        buttons.FlowDirection = FlowDirection.LeftToRight;
        bottom.Controls.Add(hint, 0, 0);
        bottom.Controls.Add(buttons, 1, 0);
        CancelButton = cancel;

        // Fill first, then the bars that dock around it.
        Controls.Add(table);
        Controls.Add(bottom);
        Controls.Add(filters);
        Theme.AttachWindow(this);

        ApplyFilters();
        Shown += (_, _) =>
        {
            table.ScrollToSelected();
            table.Focus();
        };
    }

    // The territory the user picked; null when the window closed without one.
    public TerrainRow? Chosen { get; private set; }

    private void Choose(TerrainRow row)
    {
        Chosen = row;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static ThemedComboBox Combo(int width) => new ThemedComboBox
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = width,
        Margin = new Padding(3, 3, 12, 3),
        DropDownWidth = width + 40
    };

    // A caption over a control, as one item of the filter bar.
    private static Control Group(string caption, Control field)
    {
        var group = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        Label label = Ui.Text(caption.Length > 0 ? caption : " ");
        label.Margin = new Padding(3, 0, 3, 2);
        group.Controls.Add(label);
        group.Controls.Add(field);
        return group;
    }

    private void ClearFilters()
    {
        search.Text = "";
        floorFilter.SelectedIndex = 0;
        wallFilter.SelectedIndex = 0;
        placeFilter.SelectedIndex = 0;
    }

    private void ApplyFilters()
    {
        if (table == null) return;
        string[] words = search.Text.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string floor = floorFilter.SelectedIndex > 0 ? floorTags[floorFilter.SelectedIndex - 1] : "";
        string wall = wallFilter.SelectedIndex > 0 ? wallTags[wallFilter.SelectedIndex - 1] : "";
        int place = placeFilter.SelectedIndex;

        IEnumerable<TerrainRow> rows = TerrainCatalog.Rows.Where(r =>
            words.All(w => r.Search.Contains(w, StringComparison.Ordinal)) &&
            (floor.Length == 0 || r.FloorTag.Equals(floor, StringComparison.OrdinalIgnoreCase)) &&
            (wall.Length == 0 || r.WallTag.Equals(wall, StringComparison.OrdinalIgnoreCase)) &&
            place switch
            {
                1 => r.InWorld,
                2 => r.InWorldBoss,
                3 => r.InDungeon,
                4 => r.InNexus,
                5 => r.InCombatSim,
                6 => r.InTutorial,
                7 => r.Unused,
                _ => true
            });

        List<TerrainRow> list = rows.ToList();
        int keep = table.Selected?.Number ?? currentNumber;
        table.SetRows(list, keep);
        count.Text = L.F("{0} of {1} terrains", list.Count, TerrainCatalog.Rows.Count);
        choose.Enabled = table.Selected != null;
    }
}
