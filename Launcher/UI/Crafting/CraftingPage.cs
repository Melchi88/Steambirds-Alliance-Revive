using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// "Crafting" page of the Server tab: crafting.json in one place. Every recipe of the Workshop (Rebel City) with what it costs and what it
// makes, a tick to turn it on or off, and a way to set what it makes. The costs are the game's own (they cannot change here); what a
// recipe makes only existed on the original server, so the server takes it from the recipe's name and crafting.json (docs\crafting.md).
// The file keeps its comments; the server reads it again by itself, also while it runs.
internal sealed class CraftingPage : UserControl
{
    private const int ColOn = 0;
    private const int ColRecipe = 1;
    private const int ColCategory = 2;
    private const int ColCost = 3;
    private const int ColMakes = 4;
    private const int ColId = 5;

    private readonly LauncherContext context;
    private readonly ToolTip tip;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly Label statusLabel;
    private readonly Panel body;
    private readonly System.Windows.Forms.Timer watchTimer;

    private CraftingRules rules = new CraftingRules();
    private IReadOnlyDictionary<string, string> catalog = new Dictionary<string, string>();
    private DateTime loadedStamp = DateTime.MinValue;
    private bool dirty;
    private bool loading;
    private bool warnedExternal;

    private ThemedCheckBox enabledBox = null!;
    private DataGridView? grid;
    private ThemedTextBox search = null!;
    private ThemedComboBox category = null!;
    private ThemedCheckBox onlyChanged = null!;
    private Label count = null!;
    private ThemedButton changeButton = null!;
    private ThemedButton automaticButton = null!;

    public CraftingPage(LauncherContext context)
    {
        this.context = context;
        tip = context.ToolTip;

        saveButton = Ui.Button(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => Reload());
        statusLabel = Ui.Note("");
        ThemedButton resetButton = Ui.Button(ServerDefaultsPrompt.ButtonText, (_, _) => ResetToDefaults());
        tip.SetToolTip(resetButton, ServerDefaultsPrompt.ButtonTip(L.T("the Workshop recipes (what is turned off and what each one makes)")));
        var toolbar = Ui.WrapFlow(saveButton, undoButton, resetButton,
            Ui.Button(L.T("Open crafting.json"), (_, _) => Ui.OpenFile(FindForm(), CraftingRules.FilePath)),
            statusLabel);
        toolbar.Dock = DockStyle.Top;

        body = new Panel { Dock = DockStyle.Fill };
        Controls.Add(body);
        Controls.Add(toolbar);

        context.GameDataChanged += OnGameDataChanged;
        watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        watchTimer.Tick += (_, _) =>
        {
            if (Visible) CheckFile();
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) CheckFile();
        };
        watchTimer.Start();
        Reload();
    }

    // ------------------------------------------------------------------ loading

    private void Reload()
    {
        body.Controls.Clear();
        grid = null;
        dirty = false;
        warnedExternal = false;

        if (!File.Exists(CraftingRules.FilePath))
        {
            loadedStamp = DateTime.MinValue;
            UpdateButtons();
            Ui.SetStatus(statusLabel, "", TextRole.Muted);
            Label missing = Ui.Wrapping(L.T("crafting.json does not exist yet: the server creates it the first time it starts (with comments that explain each setting). Start the server once, or create it now."), 700, gray: false);
            missing.Dock = DockStyle.Top;
            ThemedButton create = Ui.Button(L.T("Create crafting.json"), (_, _) => CreateFile());
            var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            panel.Controls.Add(missing);
            panel.Controls.Add(create);
            body.Controls.Add(panel);
            return;
        }

        try
        {
            string text = TextFiles.ReadKeepingBom(CraftingRules.FilePath, out _);
            rules = CraftingRules.Parse(text);
            loadedStamp = File.GetLastWriteTimeUtc(CraftingRules.FilePath);
        }
        catch (Exception e)
        {
            UpdateButtons();
            Label error = Ui.Wrapping(L.F("Could not read crafting.json: {0}", e.Message), 700, gray: false);
            error.Dock = DockStyle.Top;
            Ui.SetRole(error, TextRole.Bad);
            body.Controls.Add(error);
            return;
        }

        catalog = ItemCatalogNames.Load();
        BuildBody();
        UpdateButtons();
    }

    private void BuildBody()
    {
        GameConfig data = context.GameData;
        loading = true;

        enabledBox = new ThemedCheckBox { Text = L.T("The Workshop crafts"), AutoSize = true, Checked = rules.Enabled, Margin = new Padding(3, 6, 3, 3) };
        enabledBox.CheckedChanged += (_, _) =>
        {
            if (loading) return;
            rules.Enabled = enabledBox.Checked;
            MarkDirty();
        };
        tip.SetToolTip(enabledBox, L.T("Off: the Workshop shows no recipe. Reforging and supercharging stay (Items and loot: reforgeEnabled)."));
        HelpButton columns = Ui.Help(L.T("Every recipe of the Workshop. The costs are the game's own and cannot change.\n% Check The **tick** turns a recipe on or off: off, it does not show in the Workshop.\n% Star **Makes** is what the player gets. The server finds it from the recipe's name; **Change what it makes...** sets another, **Back to automatic** takes it off.\n% Info A cost marked with * can be paid in parts (the nanites).\n## The color of Makes\n% Heart **Green**: set in crafting.json.\n% Eye **Gray**: found from the recipe's name.\n% Cross **Red**: no output, so the Workshop leaves the recipe out.\n[Crafting in the help](#crafting)"),
            L.T("The recipes"));
        columns.Margin = new Padding(8, 8, 3, 3);
        var top = HelpIds.Mark(Ui.WrapFlow(enabledBox, columns), "switch");
        top.Dock = DockStyle.Top;

        Label help = Ui.Wrapping(L.T("A tick turns a recipe on or off. The \"?\" beside the switch says what the columns and the colors mean."), 880, gray: true);
        help.Dock = DockStyle.Top;

        if (!data.HasCrafting)
        {
            loading = false;
            Label none = Ui.Wrapping(L.T("The recipes come from the game's configBinary, which the launcher could not read (set the game folder in the Settings tab, or run SteambirdsGameFiles.exe so the server has its own copy). The switch above still works."), 900, gray: false);
            none.Dock = DockStyle.Top;
            body.Controls.Add(none);
            body.Controls.Add(help);
            body.Controls.Add(top);
            return;
        }

        search = new ThemedTextBox { Width = 200, PlaceholderText = L.T("Search name, id or cost"), Margin = new Padding(3, 4, 3, 3) };
        search.TextChanged += (_, _) => ApplyFilter();
        category = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(3, 4, 3, 3) };
        category.Items.Add(L.T("All categories"));
        foreach (string name in data.CraftRecipes.Select(r => CategoryOf(r)).Distinct().OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase))
            category.Items.Add(name);
        category.SelectedIndex = 0;
        category.SelectedIndexChanged += (_, _) => ApplyFilter();
        onlyChanged = new ThemedCheckBox { Text = L.T("Only recipes with rules"), AutoSize = true, Margin = new Padding(8, 6, 3, 3) };
        onlyChanged.CheckedChanged += (_, _) => ApplyFilter();
        tip.SetToolTip(onlyChanged, L.T("Recipes turned off or with an output set in crafting.json."));
        count = Ui.Note("");
        var filterRow = HelpIds.Mark(Ui.WrapFlow(Ui.Text(L.T("Show:")), search, category, onlyChanged, count), "filters");
        filterRow.Dock = DockStyle.Top;

        changeButton = Ui.Button(L.T("Change what it makes..."), (_, _) => EditOutput());
        automaticButton = Ui.Button(L.T("Back to automatic"), (_, _) => BackToAutomatic());
        tip.SetToolTip(changeButton, L.T("Set what the selected recipe makes (select one recipe)."));
        tip.SetToolTip(automaticButton, L.T("Take the output set in crafting.json off the selected recipes: the server finds it from the name again."));
        var actionRow = Ui.WrapFlow(
            Ui.Text(L.T("For the recipes shown:")),
            Ui.Button(L.T("Turn all on"), (_, _) => TurnShown(true)),
            Ui.Button(L.T("Turn all off"), (_, _) => TurnShown(false)),
            Ui.Text(L.T("For the selected ones:")), changeButton, automaticButton);
        actionRow.Dock = DockStyle.Top;
        HelpIds.Mark(actionRow, "actions");

        grid = HelpIds.Mark(new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            EditMode = DataGridViewEditMode.EditOnEnter
        }, "recipes");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "on", HeaderText = L.T("On"), Width = 44 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "recipe", HeaderText = L.T("Recipe"), Width = 200, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "category", HeaderText = L.T("Category"), Width = 150, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cost", HeaderText = L.T("Costs"), Width = 300, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "makes", HeaderText = L.T("Makes"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 200, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", HeaderText = L.T("Id"), Width = 170, ReadOnly = true });
        grid.DataError += (_, e) => e.ThrowException = false;
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) => OnCellChanged(e.RowIndex, e.ColumnIndex);
        grid.SelectionChanged += (_, _) => UpdateActions();
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex != ColOn) EditOutput();
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) BackToAutomatic();
            else if (e.KeyCode == Keys.Enter && grid.CurrentCell is not DataGridViewCheckBoxCell) EditOutput();
            else return;
            e.Handled = true;
        };

        FillGrid(data);
        loading = false;

        // Fill first; the Top controls added later end up above it, the last one at the very top.
        body.Controls.Add(grid);
        body.Controls.Add(actionRow);
        body.Controls.Add(filterRow);
        body.Controls.Add(help);
        body.Controls.Add(top);
        ApplyFilter();
        UpdateActions();
    }

    private void FillGrid(GameConfig data)
    {
        grid!.SuspendLayout();
        foreach (GameConfig.CraftRecipe recipe in data.CraftRecipes)
        {
            int index = grid.Rows.Add();
            DataGridViewRow row = grid.Rows[index];
            row.Tag = recipe;
            row.Cells[ColRecipe].Value = recipe.Title;
            row.Cells[ColCategory].Value = CategoryOf(recipe);
            row.Cells[ColCost].Value = CostOf(data, recipe);
            row.Cells[ColId].Value = recipe.Id;
            Refresh(row);
        }
        grid.ResumeLayout();
    }

    // The Workshop groups a few recipes under no category at all.
    private static string CategoryOf(GameConfig.CraftRecipe recipe) => recipe.Category.Length > 0 ? recipe.Category : L.T("No category");

    // The cells that follow the rules of the recipe: the tick and what it makes.
    private void Refresh(DataGridViewRow row)
    {
        var recipe = (GameConfig.CraftRecipe)row.Tag!;
        row.Cells[ColOn].Value = !rules.IsDisabled(recipe.Id);
        (string text, TextRole role) = MakesOf(recipe);
        row.Cells[ColMakes].Value = text;
        row.Cells[ColMakes].Style.ForeColor = Theme.ColorOf(role);
    }

    // ------------------------------------------------------------------ what a recipe costs and makes

    private string ItemName(GameConfig data, string id) =>
        data.ItemDisplayNames.TryGetValue(id, out string? name) ? name : catalog.TryGetValue(id, out string? fromCatalog) && fromCatalog.Length > 0 ? fromCatalog : id;

    private string CostOf(GameConfig data, GameConfig.CraftRecipe recipe)
    {
        var parts = new List<string>();
        foreach (GameConfig.CraftGoal goal in recipe.Goals)
        {
            string text = goal.Type switch
            {
                "collect" => goal.Target + "x " + string.Join(" | ", goal.Items.Take(3).Select(i => ItemName(data, i))) + (goal.Items.Count > 3 ? " | ..." : ""),
                "ingredient" => goal.Target.ToString("N0") + "x " + (data.IngredientDisplayNames.TryGetValue(goal.Ingredient, out string? ingredient) ? ingredient : goal.Ingredient),
                "currency" => goal.Target.ToString("N0") + " " + goal.Currency,
                _ => goal.Target + "x ?"
            };
            parts.Add(text + (goal.Partial ? "*" : ""));
        }
        return string.Join(" + ", parts);
    }

    // What the player gets, found the way the server finds it (Server\Crafting\CraftingRecipes.FindOutput): crafting.json first, then
    // the name of the recipe, then an ingredient pickup. The role colors the text: set by the host, from the name, or nothing.
    private (string Text, TextRole Role) MakesOf(GameConfig.CraftRecipe recipe)
    {
        GameConfig data = context.GameData;
        if (rules.Outputs.TryGetValue(recipe.Id, out CraftingOutputRule? set) && set.Id.Length > 0)
            return (Describe(data, set), TextRole.Good);

        string name = recipe.Id;
        if (name.StartsWith("NEW_", StringComparison.Ordinal)) name = name.Substring(4);
        if (name.StartsWith("fusion_", StringComparison.Ordinal)) name = name.Substring(7);
        else if (name.StartsWith("craft_", StringComparison.Ordinal)) name = name.Substring(6);
        if (name != recipe.Id && (catalog.Count == 0 || catalog.ContainsKey(name)))
            return (Describe(data, new CraftingOutputRule { Type = CraftingOutputRule.TypeItem, Id = name, Amount = 1 }) + (catalog.Count == 0 ? " ?" : ""), TextRole.Muted);

        if (recipe.Goals.Count == 1 && recipe.Goals[0].Type == "collect" && recipe.Goals[0].Items.Count == 1 &&
            recipe.Goals[0].Items[0].EndsWith("_ingpickup", StringComparison.Ordinal))
            return (L.T("The ingredient the pickup holds"), TextRole.Muted);

        return (L.T("Nothing: the Workshop leaves it out"), TextRole.Bad);
    }

    private string Describe(GameConfig data, CraftingOutputRule output)
    {
        string name = output.Type switch
        {
            CraftingOutputRule.TypeItem => ItemName(data, output.Id),
            CraftingOutputRule.TypeIngredient => data.IngredientDisplayNames.TryGetValue(output.Id, out string? ingredient) ? ingredient : output.Id,
            _ => output.Id
        };
        string shown = name == output.Id ? output.Id : name + " (" + output.Id + ")";
        return (output.Amount != 1 ? output.Amount.ToString("N0") + "x " : "") + shown + (output.Type == CraftingOutputRule.TypeItem ? "" : " - " + L.T(output.Type == CraftingOutputRule.TypeIngredient ? "ingredient" : "currency"));
    }

    // ------------------------------------------------------------------ editing

    private void OnCellChanged(int rowIndex, int columnIndex)
    {
        if (loading || rowIndex < 0 || columnIndex != ColOn || grid == null) return;
        DataGridViewRow row = grid.Rows[rowIndex];
        var recipe = (GameConfig.CraftRecipe)row.Tag!;
        rules.SetDisabled(recipe.Id, row.Cells[ColOn].Value is not true);
        MarkDirty();
    }

    private IEnumerable<DataGridViewRow> Shown() => grid!.Rows.Cast<DataGridViewRow>().Where(r => r.Visible).ToList();

    private List<DataGridViewRow> Selected() => grid!.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).ToList();

    private void TurnShown(bool on)
    {
        if (grid == null) return;
        loading = true;
        foreach (DataGridViewRow row in Shown())
        {
            rules.SetDisabled(((GameConfig.CraftRecipe)row.Tag!).Id, !on);
            Refresh(row);
        }
        loading = false;
        ApplyFilter();
        MarkDirty();
    }

    private void EditOutput()
    {
        List<DataGridViewRow> selected = Selected();
        if (selected.Count != 1) return;
        var recipe = (GameConfig.CraftRecipe)selected[0].Tag!;
        CraftingOutputRule? current = rules.Outputs.TryGetValue(recipe.Id, out CraftingOutputRule? set) ? set.Copy() : null;
        using var form = new CraftingOutputForm(recipe.Title, current, context.GameData, catalog);
        if (form.ShowDialog(FindForm()) != DialogResult.OK) return;
        rules.SetOutput(recipe.Id, form.Result);
        loading = true;
        Refresh(selected[0]);
        loading = false;
        UpdateActions();
        ApplyFilter();
        MarkDirty();
    }

    private void BackToAutomatic()
    {
        if (grid == null) return;
        bool any = false;
        loading = true;
        foreach (DataGridViewRow row in Selected())
        {
            if (!rules.RemoveOutput(((GameConfig.CraftRecipe)row.Tag!).Id)) continue;
            any = true;
            Refresh(row);
        }
        loading = false;
        if (!any) return;
        UpdateActions();
        ApplyFilter();
        MarkDirty();
    }

    private void UpdateActions()
    {
        if (grid == null) return;
        List<DataGridViewRow> selected = Selected();
        changeButton.Enabled = selected.Count == 1;
        automaticButton.Enabled = selected.Any(r => rules.Outputs.ContainsKey(((GameConfig.CraftRecipe)r.Tag!).Id));
    }

    private void ApplyFilter()
    {
        if (grid == null) return;
        string text = search.Text.Trim();
        string chosen = category.SelectedIndex > 0 ? category.Text : "";
        grid.CurrentCell = null;
        int shown = 0;
        foreach (DataGridViewRow row in grid.Rows)
        {
            var recipe = (GameConfig.CraftRecipe)row.Tag!;
            bool visible = true;
            if (text.Length > 0)
            {
                visible = recipe.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
                          recipe.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                          (Convert.ToString(row.Cells[ColCost].Value) ?? "").Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
                          (Convert.ToString(row.Cells[ColMakes].Value) ?? "").Contains(text, StringComparison.CurrentCultureIgnoreCase);
            }
            if (visible && chosen.Length > 0) visible = CategoryOf(recipe) == chosen;
            if (visible && onlyChanged.Checked) visible = rules.HasRule(recipe.Id);
            row.Visible = visible;
            if (visible) shown++;
        }
        count.Text = L.F("{0} of {1} recipes", shown, grid.Rows.Count);
    }

    private void MarkDirty()
    {
        dirty = true;
        UpdateButtons();
        Ui.SetStatus(statusLabel, L.T("Not saved yet."), TextRole.Warn);
    }

    private void UpdateButtons()
    {
        saveButton.Enabled = dirty;
        undoButton.Enabled = dirty;
    }

    // ------------------------------------------------------------------ saving

    private void Save()
    {
        ValidateChildren();
        try
        {
            string path = CraftingRules.FilePath;
            string text = TextFiles.ReadKeepingBom(path, out bool hasBom);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string result = rules.Apply(text, newline);
            using (System.Text.Json.JsonDocument.Parse(result, JsoncFile.ParseOptions)) { }
            TextFiles.WriteAtomic(path, result, hasBom);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save crafting.json:\n{0}", e.Message));
            return;
        }
        dirty = false;
        loadedStamp = File.GetLastWriteTimeUtc(CraftingRules.FilePath);
        warnedExternal = false;
        UpdateButtons();
        Ui.SetStatus(statusLabel, L.F("Saved at {0}. The server reads the file again by itself.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
    }

    // Puts the default crafting.json back (the old one is kept in server\_backup) and loads it.
    private void ResetToDefaults()
    {
        string? status = ServerDefaultsPrompt.RunFile(FindForm(), CraftingRules.FileName,
            L.T("The recipes you turned off and the outputs you set go back to the ones that ship with the server."), dirty);
        if (status == null) return;
        Reload();
        Ui.SetStatus(statusLabel, status, TextRole.Good);
    }

    // The server creates the file the first time it runs; this writes the default one when the host wants to edit before that.
    private void CreateFile()
    {
        try
        {
            string text = ServerDefaults.TextOf(CraftingRules.FileName) ?? "{" + Environment.NewLine + "  \"craftingEnabled\": true," + Environment.NewLine +
                          "  \"disabledRecipes\": []," + Environment.NewLine + "  \"outputs\": {}" + Environment.NewLine + "}" + Environment.NewLine;
            TextFiles.WriteAtomic(CraftingRules.FilePath, text, false);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not create crafting.json:\n{0}", e.Message));
            return;
        }
        Reload();
    }

    // Another program (Notepad, the server creating the file) changed crafting.json.
    private void CheckFile()
    {
        bool exists = File.Exists(CraftingRules.FilePath);
        DateTime stamp = exists ? File.GetLastWriteTimeUtc(CraftingRules.FilePath) : DateTime.MinValue;
        if (stamp == loadedStamp) return;
        if (!dirty)
        {
            Reload();
            return;
        }
        if (!warnedExternal)
        {
            warnedExternal = true;
            Ui.SetStatus(statusLabel, L.T("crafting.json changed outside the launcher. Saving writes the values of this page over it (Undo changes loads the file again)."), TextRole.Warn);
        }
    }

    private void OnGameDataChanged()
    {
        // The recipes come from the game: show them again (unless there are edits not saved).
        if (!dirty) Reload();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            context.GameDataChanged -= OnGameDataChanged;
            watchTimer.Stop();
            watchTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
