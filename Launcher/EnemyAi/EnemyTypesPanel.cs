using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The "Enemy types" tab of the Enemy AI tab's left panel: adds and edits a type of enemies.json (the name /enemy uses), including
// which AI it runs and its death unit. The AI itself stays a file of the Enemy AI tab. Picking a type puts it in the simulator, as
// its entry of the Generic folder of Units does. Nothing here is a fight hardcoded into the game.
internal sealed class EnemyTypesPanel : Panel
{
    private readonly ListBox list = new ListBox { IntegralHeight = false, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
    private readonly ThemedTextBox idBox = new ThemedTextBox { Dock = DockStyle.Fill };
    private readonly ThemedTextBox nameBox = new ThemedTextBox { Dock = DockStyle.Fill };
    private readonly ThemedTextBox templateBox = new ThemedTextBox { Dock = DockStyle.Fill };
    private readonly ThemedComboBox aiBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Fill };
    private readonly ThemedTextBox deathBox = new ThemedTextBox { Dock = DockStyle.Fill };
    private readonly ThemedCheckBox bossBox = new ThemedCheckBox { AutoSize = true };
    private readonly Func<IEnumerable<string>> aiIds;
    private readonly List<EnemyTypeFile.Row> rows = new List<EnemyTypeFile.Row>();
    private bool filling;

    public EnemyTypesPanel(Func<IEnumerable<string>> aiIds)
    {
        this.aiIds = aiIds;
        Dock = DockStyle.Fill;
        Padding = new Padding(LogicalToDeviceUnits(4));

        ThemedButton newButton = Ui.Button(L.T("New"), (_, _) => NewRow());
        newButton.Glyph = "";
        newButton.Compact = true;
        newButton.Tip = L.T("A new enemy type: fill the fields and press Save.");
        ThemedButton deleteButton = Ui.Danger(L.T("Delete"), (_, _) => DeleteRow());
        deleteButton.Compact = true;
        deleteButton.Dock = DockStyle.Right;
        var toolbar = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(32) };
        FlowLayoutPanel start = Ui.Flow(newButton);
        start.Dock = DockStyle.Left;
        toolbar.Controls.Add(start);
        toolbar.Controls.Add(deleteButton);

        bossBox.Text = L.T("Boss");
        var form = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, LogicalToDeviceUnits(6), 0, 0) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(86)));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(form, L.T("Id"), idBox);
        AddRow(form, L.T("Name"), nameBox);
        AddRow(form, L.T("Template"), templateBox);
        AddRow(form, L.T("AI"), aiBox);
        AddRow(form, L.T("Death unit"), deathBox);
        form.Controls.Add(new Label { AutoSize = true }, 0, form.RowCount);
        form.Controls.Add(bossBox, 1, form.RowCount++);
        ThemedButton save = Ui.Primary(L.T("Save"), (_, _) => SaveRow());
        save.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        form.Controls.Add(save, 1, form.RowCount++);
        HelpButton help = Ui.Help(L.T("The id is what /enemy uses. AI is a file from the Enemy AI tab. Death unit is the game unit left behind when this one dies (ufoDEATH for the Ambassador). Empty AI means the unit keeps the AI its folder gives it.\n\nPicking a type puts it in the simulator, like its entry in the Generic folder of Units."), L.T("Enemy types"));
        help.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        form.Controls.Add(help, 0, form.RowCount - 1);

        Controls.Add(list);
        Controls.Add(form);
        Controls.Add(toolbar);

        list.SelectedIndexChanged += (_, _) =>
        {
            ShowSelected();
            if (!filling && Selected() is { } row) TypeChosen?.Invoke(row.Id);
        };
    }

    // A type was picked in the list (its id): the tab puts it in the simulator.
    public event Action<string>? TypeChosen;

    // enemies.json was written (a type saved or deleted): the unit list shows the change.
    public event Action? TypesChanged;

    private static void AddRow(TableLayoutPanel form, string label, Control field)
    {
        Label caption = Ui.Text(label);
        caption.Margin = new Padding(3, 7, 3, 3);
        field.Margin = new Padding(3, 3, 3, 3);
        form.Controls.Add(caption, 0, form.RowCount);
        form.Controls.Add(field, 1, form.RowCount++);
    }

    // Reads enemies.json again (when the tab is shown) and keeps the selected type.
    public void Reload()
    {
        string keep = Selected()?.Id ?? "";
        filling = true;
        try
        {
            aiBox.Items.Clear();
            aiBox.Items.Add("");
            foreach (string id in aiIds().OrderBy(id => id, StringComparer.OrdinalIgnoreCase)) aiBox.Items.Add(id);
            rows.Clear();
            rows.AddRange(EnemyTypeFile.Read());
            list.Items.Clear();
            foreach (EnemyTypeFile.Row row in rows) list.Items.Add(row.Id);
            int index = rows.FindIndex(r => r.Id.Equals(keep, StringComparison.OrdinalIgnoreCase));
            list.SelectedIndex = index >= 0 ? index : list.Items.Count > 0 ? 0 : -1;
        }
        finally
        {
            filling = false;
        }
        ShowSelected();
    }

    // Selects the type with this id (the unit in the simulator) without putting it in the simulator again; another id leaves the
    // selection as it is.
    public void ShowType(string id)
    {
        int index = id.Length == 0 ? -1 : rows.FindIndex(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index == list.SelectedIndex) return;
        filling = true;
        try
        {
            list.SelectedIndex = index;
        }
        finally
        {
            filling = false;
        }
        ShowSelected();
    }

    private void ShowSelected()
    {
        bool was = filling;
        filling = true;
        EnemyTypeFile.Row? row = Selected();
        idBox.Text = row?.Id ?? "";
        idBox.ReadOnly = row != null;
        nameBox.Text = row?.Name ?? "";
        templateBox.Text = row?.Template ?? "";
        aiBox.Text = row?.Ai ?? "";
        deathBox.Text = row?.DeathUnit ?? "";
        bossBox.Checked = row?.Boss ?? false;
        filling = was;
    }

    private EnemyTypeFile.Row? Selected() =>
        list.SelectedIndex >= 0 && list.SelectedIndex < rows.Count ? rows[list.SelectedIndex] : null;

    private void NewRow()
    {
        list.ClearSelected();
        idBox.ReadOnly = false;
        idBox.Text = "";
        nameBox.Text = "";
        templateBox.Text = "auto:weak";
        aiBox.Text = "";
        deathBox.Text = "";
        bossBox.Checked = false;
        idBox.Focus();
    }

    private void SaveRow()
    {
        string id = AiCatalog.CleanId(idBox.Text);
        if (id.Length == 0)
        {
            Ui.ShowError(this, L.T("The id needs a letter or a digit."));
            return;
        }
        var row = new EnemyTypeFile.Row
        {
            Id = id,
            Name = nameBox.Text.Trim(),
            Template = templateBox.Text.Trim(),
            Ai = aiBox.Text.Trim(),
            DeathUnit = deathBox.Text.Trim(),
            Boss = bossBox.Checked
        };
        try
        {
            EnemyTypeFile.Save(row);
            Reload();
            TypesChanged?.Invoke();
            int index = rows.FindIndex(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0 && list.SelectedIndex != index) list.SelectedIndex = index;
            else if (index >= 0) TypeChosen?.Invoke(id);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
        }
    }

    private void DeleteRow()
    {
        EnemyTypeFile.Row? row = Selected();
        if (row == null) return;
        if (!Ui.Confirm(this, L.F("Delete the enemy type \"{0}\"?", row.Id))) return;
        try
        {
            EnemyTypeFile.Delete(row.Id);
            Reload();
            TypesChanged?.Invoke();
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
        }
    }
}
