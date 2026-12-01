using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// "Add enemy" of the Enemies tab of the open world: pick the units of the game and the group they go to.
// The group is one that exists in the biome, or a new one: leader and followers (a group of the game) or solo (a spawn site
// creates one enemy of the list alone).
// The units come from the same list as the Enemy AI tab, the map editor and the Formation tab (AiUnitList): every unit of the game,
// by dungeon, biome and type, and once more all together under "All game units". Double-click (or Enter) puts a unit in the
// list on the right; Add puts that list in the biome.
internal sealed class WorldEnemyPickerForm : Form
{
    public const int NewGroup = -1;
    public const int NewSoloGroup = -2;

    private readonly AiUnitList tree;
    private readonly ListBox picked;
    private readonly ThemedTextBox typedBox;
    private readonly ThemedComboBox groupBox;
    private readonly ThemedComboBox roleBox;
    private readonly List<int> groupChoices = new List<int>();
    private readonly List<WorldEnemyGroup> groups;
    private readonly bool hasUnits;

    // What was picked (empty when the window was closed without a choice).
    public List<string> ChosenUnits { get; } = new List<string>();
    public int ChosenGroup { get; private set; } = NewGroup;
    // The unit goes in "leaders" (otherwise "members": followers, or the units of a solo group).
    public bool AsLeader { get; private set; }

    public WorldEnemyPickerForm(string biome, List<WorldEnemyGroup> groups, int selectedGroup, string biomeKey = "")
    {
        this.groups = groups;
        hasUnits = EditorAssets.Current.ListedUnits.Any();

        Text = L.F("Add enemies to {0}", biome);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(1180, 720);
        MinimumSize = new Size(700, 460);
        Padding = new Padding(10);

        groupBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
        for (int i = 0; i < groups.Count; i++)
        {
            groupChoices.Add(i);
            groupBox.Items.Add(GroupLabel(groups[i], i));
        }
        groupChoices.Add(NewGroup);
        groupBox.Items.Add(L.T("New group: a leader and followers"));
        groupChoices.Add(NewSoloGroup);
        groupBox.Items.Add(L.T("New group: solo (one enemy of the list)"));
        groupBox.SelectedIndex = selectedGroup >= 0 && selectedGroup < groups.Count ? selectedGroup : groups.Count;
        groupBox.SelectedIndexChanged += (_, _) => UpdateRole();

        roleBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        roleBox.Items.Add(L.T("Follower"));
        roleBox.Items.Add(L.T("Leader"));
        roleBox.SelectedIndex = 0;

        FlowLayoutPanel choices = Ui.Flow(Ui.Text(L.T("Group:")), groupBox, Ui.Text(L.T("As:")), roleBox);
        choices.Dock = DockStyle.Top;
        choices.WrapContents = true;

        // The same unit list as everywhere else.
        tree = new AiUnitList(L.T("Click a unit (or press Enter) to put it in the list on the right. The same unit can be in several folders: it is the same unit."), false, "units-world")
        {
            Dock = DockStyle.Fill
        };
        // The units assigned to this biome in Settings > Units, and the "All game units" folder when that option is on.
        tree.Set(UnitLists.Groups(null, biomeKey.Length > 0 ? biomeKey : null), _ => true, "");
        tree.Chosen += choice => AddToPicked(UnitLists.Picked(choice, UnitPickKind.GameUnit));

        picked = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
        picked.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete) return;
            e.Handled = true;
            RemovePicked();
        };
        ThemedButton addOne = Ui.Button(L.T("Add the selected unit"), (_, _) => AddSelected());
        ThemedButton remove = Ui.Button(L.T("Remove"), (_, _) => RemovePicked());
        typedBox = new ThemedTextBox { Dock = DockStyle.Top, PlaceholderText = L.T("Type the name of the unit...") };
        typedBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            AddToPicked(typedBox.Text.Trim());
            typedBox.Clear();
        };
        FlowLayoutPanel pickedButtons = Ui.Flow(addOne, remove);
        pickedButtons.Dock = DockStyle.Bottom;
        pickedButtons.WrapContents = true;
        var right = new Panel { Dock = DockStyle.Right, Width = 230, Padding = new Padding(8, 0, 0, 0) };
        right.Controls.Add(picked);
        right.Controls.Add(pickedButtons);
        if (!hasUnits) right.Controls.Add(typedBox);
        right.Controls.Add(new Label { Text = L.T("Units to add"), Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 4) });

        Label hint = Ui.Wrapping(hasUnits
            ? L.T("A unit that does not fit the biome still works: the enemy is the game's unit with the default AI. Pick the units, then press Add.")
            : L.T("The unit list of the game is not available (run SteambirdsGameFiles.exe once). You can still type the exact name of a unit and press Enter."), 700, gray: true);
        hint.Dock = DockStyle.Bottom;

        ThemedButton add = Ui.Primary(L.T("Add"), (_, _) => Pick());
        ThemedButton close = Ui.Button(L.T("Cancel"), (_, _) => Close());
        FlowLayoutPanel buttons = Ui.Flow(add, close);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        CancelButton = close;

        var spacer = new Panel { Dock = DockStyle.Top, Height = 8 };
        var middle = new Panel { Dock = DockStyle.Fill };
        middle.Controls.Add(tree);
        middle.Controls.Add(right);
        Controls.Add(middle);
        Controls.Add(hint);
        Controls.Add(buttons);
        Controls.Add(spacer);
        Controls.Add(choices);
        Theme.AttachWindow(this);
        UpdateRole();
        Shown += (_, _) => tree.FocusFilter();
    }

    private static string GroupLabel(WorldEnemyGroup group, int index)
    {
        string name = group.Name.Length > 0 ? group.Name : L.F("group {0}", index + 1);
        return (index + 1) + ". " + name + (group.Solo ? " (" + L.T("solo") + ")" : "") + "  -  " + (group.Leaders.Count + group.Members.Count);
    }

    // A solo group has no leaders; a new solo group neither.
    private void UpdateRole()
    {
        int choice = groupChoices[Math.Max(0, groupBox.SelectedIndex)];
        bool solo = choice == NewSoloGroup || (choice >= 0 && groups[choice].Solo);
        roleBox.Enabled = !solo;
        if (solo) roleBox.SelectedIndex = 0;
    }

    private void AddToPicked(string unit)
    {
        if (unit.Length == 0 || picked.Items.Cast<string>().Contains(unit, StringComparer.OrdinalIgnoreCase)) return;
        picked.Items.Add(unit);
    }

    private void AddSelected()
    {
        AiUnitChoice? choice = tree.Current;
        if (choice == null)
        {
            Ui.ShowInfo(this, L.T("Pick a unit in the list first."));
            return;
        }
        AddToPicked(UnitLists.Picked(choice, UnitPickKind.GameUnit));
    }

    private void RemovePicked()
    {
        foreach (string unit in picked.SelectedItems.Cast<string>().ToList()) picked.Items.Remove(unit);
    }

    private void Pick()
    {
        ChosenUnits.Clear();
        ChosenUnits.AddRange(picked.Items.Cast<string>());
        if (ChosenUnits.Count == 0)
        {
            // Nothing in the list: the unit selected in the tree, or the name typed when the game has no list.
            AiUnitChoice? choice = tree.Current;
            string name = choice != null ? UnitLists.Picked(choice, UnitPickKind.GameUnit) : typedBox.Text.Trim();
            if (name.Length > 0) ChosenUnits.Add(name);
        }
        if (ChosenUnits.Count == 0)
        {
            Ui.ShowInfo(this, L.T("Pick at least one unit."));
            return;
        }
        ChosenGroup = groupChoices[Math.Max(0, groupBox.SelectedIndex)];
        AsLeader = roleBox.Enabled && roleBox.SelectedIndex == 1;
        DialogResult = DialogResult.OK;
        Close();
    }
}
