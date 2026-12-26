using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.UI;

// "What does it make?": the output of one Workshop recipe, set by the host (the "outputs" of crafting.json): an item, an ingredient or a
// currency and how many. The ids come from the game (the item catalog the server writes when it starts, the ingredients of the config);
// what is typed is checked against them, so a typo shows at once instead of the Workshop leaving the recipe out.
internal sealed class CraftingOutputForm : Form
{
    private static readonly string[] Types = { CraftingOutputRule.TypeItem, CraftingOutputRule.TypeIngredient, CraftingOutputRule.TypeCurrency };

    private readonly GameConfig data;
    private readonly IReadOnlyDictionary<string, string> itemNames;
    private readonly ThemedComboBox typeBox;
    private readonly ThemedComboBox idBox;
    private readonly NumberBox amountBox;
    private readonly Label nameLabel;
    private readonly Label problem;
    private readonly ThemedButton ok;
    private bool filling;

    public CraftingOutputRule Result { get; private set; } = new CraftingOutputRule();

    // title: the recipe. current: what it makes now (null = nothing set yet). itemNames: item id to name from the server's catalog (may be empty).
    public CraftingOutputForm(string title, CraftingOutputRule? current, GameConfig data, IReadOnlyDictionary<string, string> itemNames)
    {
        this.data = data;
        this.itemNames = itemNames;
        Text = L.T("What does it make?");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(560, 330);
        Padding = new Padding(14);

        Label heading = Ui.Heading(title);
        heading.Dock = DockStyle.Top;
        Label help = Ui.Wrapping(L.T("The game's data does not say what a recipe makes (that lived on the original server): the server takes it from the recipe's name. Set it here to change it, or to make a recipe the name cannot explain. The result is always a pristine item."), 520, gray: true);
        help.Dock = DockStyle.Top;

        typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        typeBox.Items.Add(L.T("An item"));
        typeBox.Items.Add(L.T("An ingredient"));
        typeBox.Items.Add(L.T("A currency"));

        idBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 320, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems };
        amountBox = new NumberBox { Minimum = 1, Maximum = 1_000_000, Value = 1, Width = 100, TextAlign = HorizontalAlignment.Right };
        nameLabel = Ui.Note("");
        problem = Ui.Wrapping("", 520, gray: false);
        Ui.SetRole(problem, TextRole.Bad);

        var table = Ui.Table(2);
        table.Dock = DockStyle.Top;
        Ui.AddRow(table, Ui.Text(L.T("Makes:")), typeBox);
        Ui.AddRow(table, Ui.Text(L.T("Which one (id):")), idBox);
        Ui.AddRow(table, Ui.Text(""), nameLabel);
        Ui.AddRow(table, Ui.Text(L.T("How many:")), amountBox);
        problem.Dock = DockStyle.Top;

        ok = Ui.Primary(L.T("Save"), (_, _) => Accept());
        ThemedButton cancel = Ui.Button(L.T("Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        footer.Controls.Add(cancel);
        footer.Controls.Add(ok);

        Controls.Add(footer);
        Controls.Add(problem);
        Controls.Add(table);
        Controls.Add(help);
        Controls.Add(heading);
        CancelButton = cancel;

        filling = true;
        typeBox.SelectedIndex = Math.Max(0, Array.IndexOf(Types, CraftingOutputRule.NormalizeType(current?.Type)));
        FillIds();
        idBox.Text = current?.Id ?? "";
        amountBox.Value = Math.Clamp(current?.Amount ?? 1, 1, 1_000_000);
        filling = false;

        typeBox.SelectedIndexChanged += (_, _) =>
        {
            if (filling) return;
            FillIds();
            idBox.Text = "";
            Check();
        };
        idBox.TextChanged += (_, _) => Check();
        idBox.SelectedIndexChanged += (_, _) => Check();
        Check();
        Theme.AttachWindow(this);
    }

    private string CurrentType => Types[Math.Clamp(typeBox.SelectedIndex, 0, Types.Length - 1)];

    private void FillIds()
    {
        idBox.BeginUpdate();
        idBox.Items.Clear();
        switch (CurrentType)
        {
            case CraftingOutputRule.TypeItem:
                foreach (string id in itemNames.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) idBox.Items.Add(id);
                break;
            case CraftingOutputRule.TypeIngredient:
                foreach (string id in data.Ingredients.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) idBox.Items.Add(id);
                break;
        }
        idBox.EndUpdate();
    }

    // The name of what is typed and whether the server would know it.
    private void Check()
    {
        if (filling) return;
        string id = idBox.Text.Trim();
        string name = "";
        string warning = "";
        switch (CurrentType)
        {
            case CraftingOutputRule.TypeItem:
                if (id.Length > 0 && itemNames.TryGetValue(id, out string? itemName)) name = itemName;
                else if (id.Length > 0 && itemNames.Count > 0) warning = L.T("That is not an item of the game: the Workshop would leave the recipe out.");
                break;
            case CraftingOutputRule.TypeIngredient:
                if (id.Length > 0 && data.IngredientDisplayNames.TryGetValue(id, out string? ingredientName)) name = ingredientName;
                if (id.Length > 0 && !data.Ingredients.Contains(id)) warning = L.T("That is not an ingredient of the game: the Workshop would leave the recipe out.");
                break;
        }
        nameLabel.Text = name.Length > 0 ? "= " + name : itemNames.Count == 0 && CurrentType == CraftingOutputRule.TypeItem
            ? L.T("The list of items appears after the server has run once; an id can still be typed.") : "";
        problem.Text = warning;
        ok.Enabled = id.Length > 0;
    }

    private void Accept()
    {
        string id = idBox.Text.Trim();
        if (id.Length == 0) return;
        Result = new CraftingOutputRule { Type = CurrentType, Id = id, Amount = (int)Math.Max(1, amountBox.Value) };
        DialogResult = DialogResult.OK;
        Close();
    }
}
