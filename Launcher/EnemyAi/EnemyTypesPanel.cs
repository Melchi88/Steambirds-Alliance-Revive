using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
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

    // The other fields of a type (the "More settings" section): the same fields the map editor's Unit types page offers.
    private readonly JsonForm rules;
    private readonly CollapsibleSection more;
    // The form and the section under the list: as tall as they need, up to what the list leaves them, and scrolling beyond that. The
    // Save row stays under them, always in view.
    private readonly Panel bottom;
    private readonly StackPanel stack;
    private readonly Panel toolbar;
    private readonly TableLayoutPanel footer;
    private static readonly string[] RuleKeys = RuleFields().Select(f => f.Key).Where(k => k.Length > 0).ToArray();

    // Everything the section edits except the death unit, which has a box of its own among the first fields.
    private static IEnumerable<FieldSpec> RuleFields()
    {
        yield return FieldSpec.Header("Behavior");
        foreach (FieldSpec flag in UnitTypeFields.RoleFlags()) yield return flag;
        yield return UnitTypeFields.AimLead();
        foreach (FieldSpec range in UnitTypeFields.BuiltinRanges()) yield return range;
        yield return FieldSpec.Header("Look");
        yield return UnitTypeFields.StatusPaint();
        foreach (FieldSpec rule in UnitTypeFields.GameRules()) yield return rule;
        foreach (FieldSpec wreck in UnitTypeFields.DeathWreck())
            if (wreck.Key != "deathUnit") yield return wreck;
    }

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
        toolbar = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(32) };
        FlowLayoutPanel start = Ui.Flow(newButton);
        start.Dock = DockStyle.Left;
        toolbar.Controls.Add(start);
        toolbar.Controls.Add(deleteButton);

        bossBox.Text = L.T("Boss");
        var form = new TableLayoutPanel { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, LogicalToDeviceUnits(6), 0, 0) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(86)));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(form, L.T("Id"), idBox);
        AddRow(form, L.T("Name"), nameBox);
        AddRow(form, L.T("Template"), templateBox);
        aiBox.Placeholder = L.T("(type or pick)");
        AddRow(form, L.T("AI"), aiBox);
        AddRow(form, L.T("Death unit"), deathBox);
        form.Controls.Add(new Label { AutoSize = true }, 0, form.RowCount);
        form.Controls.Add(bossBox, 1, form.RowCount++);

        // The other fields of the type stay in a section that is closed until it is wanted.
        rules = new JsonForm(RuleFields(), () => { }, _ => ShowRuleCount(), stacked: true);
        rules.FitToContent();
        more = new CollapsibleSection(L.T("More settings")) { Expanded = false, MemoryKey = "ai.enemytypes.more" };
        more.Add(rules);
        more.ExpandedChanged += FitBottom;

        footer = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, LogicalToDeviceUnits(4), 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(86)));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ThemedButton save = Ui.Primary(L.T("Save"), (_, _) => SaveRow());
        save.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        footer.Controls.Add(save, 1, 0);
        HelpButton help = Ui.Help(L.T("The id is what /enemy uses. AI is a file from the Enemy AI tab. Death unit is the game unit left behind when this one dies (ufoDEATH for the Ambassador). Empty AI means the unit keeps the AI its folder gives it.\n\nMore settings has the other fields of the type (the same as the map editor's Unit types page). Picking a type puts it in the simulator, like its entry in the Generic folder of Units."), L.T("Enemy types"));
        help.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        footer.Controls.Add(help, 0, 0);

        stack = new StackPanel { Dock = DockStyle.Top };
        stack.Controls.Add(form);
        stack.Controls.Add(more);
        bottom = new Panel { Dock = DockStyle.Bottom, AutoScroll = true };
        bottom.Controls.Add(stack);

        // The z-order docks the toolbar first, then the Save row, then the form, and the list takes what is left.
        Controls.Add(list);
        Controls.Add(bottom);
        Controls.Add(footer);
        Controls.Add(toolbar);
        Resize += (_, _) => FitBottom();
        templateBox.TextChanged += (_, _) => TemplateTyped();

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
            rows.AddRange(EnemyTypeFile.Read(RuleKeys));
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
        // The form works on a copy, so what is typed and not saved does not stay in the row.
        rules.Bind(row == null ? null : (JsonObject)row.Extra.DeepClone());
        filling = was;
        ShowRuleCount();
        FitBottom();
    }

    // The template was typed: the notes beside the boxes of the section show the game's values for that unit.
    private void TemplateTyped()
    {
        if (filling || rules.Data == null) return;
        rules.Data["template"] = templateBox.Text.Trim();
        rules.RefreshNotes();
    }

    // The title of the section says how many of its fields this type sets.
    private void ShowRuleCount()
    {
        JsonObject? data = rules.Data;
        int set = data == null ? 0 : RuleKeys.Count(key => data[key] != null);
        more.Summary = set > 0 ? L.F("{0} set", set) : "";
    }

    // The form and the section take what they need under the list; the list keeps at least 130 px (six or seven rows), and what does not
    // fit scrolls inside the form. The Save row is outside the scrolling part.
    private void FitBottom()
    {
        if (stack == null || bottom == null || !IsHandleCreated) return;
        int width = Math.Max(1, bottom.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
        int want = stack.GetPreferredSize(new Size(width, 0)).Height + LogicalToDeviceUnits(4);
        int room = ClientSize.Height - Padding.Vertical - toolbar.Height - footer.Height - LogicalToDeviceUnits(130);
        int height = Math.Min(want, Math.Max(LogicalToDeviceUnits(150), room));
        if (bottom.Height != height) bottom.Height = height;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitBottom();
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
        rules.Bind(new JsonObject { ["template"] = "auto:weak" });
        ShowRuleCount();
        FitBottom();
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
            Boss = bossBox.Checked,
            Extra = rules.Data is JsonObject extra ? (JsonObject)extra.DeepClone() : new JsonObject()
        };
        try
        {
            EnemyTypeFile.Save(row, RuleKeys);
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
