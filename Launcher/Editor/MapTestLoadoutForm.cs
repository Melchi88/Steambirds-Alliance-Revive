using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Test loadout" of the map editor: the plane the Play test flies and the four pieces of equipment it wears (main gun, secondary
// attack, engine, armor). Not the whole catalog: for the plane picked, each slot offers the strongest item of the class, one item
// of each element and one item per tier (the lists come from the server: Core\MapTestLoadoutFile.cs). The choice is saved in
// server\maptest\loadout.json, which the test server reads when the game logs in.
internal sealed class MapTestLoadoutForm : Form
{
    // One line of a drop-down: an item id ("" = the default of the test pilot).
    private sealed class Option
    {
        public string Id { get; }
        private readonly string text;

        public Option(string id, string text)
        {
            Id = id;
            this.text = text;
        }

        public override string ToString() => text;
    }

    private readonly List<MapTestLoadoutFile.PlaneClass> classes;
    private readonly MapTestLoadoutFile.Loadout loadout;
    private readonly ThemedComboBox planeBox;
    private readonly ThemedCheckBox godModeBox;
    private readonly NumberBox speedBox;
    private readonly Dictionary<string, ThemedComboBox> slotBoxes = new Dictionary<string, ThemedComboBox>(StringComparer.OrdinalIgnoreCase);
    private bool filling;

    public MapTestLoadoutForm(List<MapTestLoadoutFile.PlaneClass> classes, MapTestLoadoutFile.Loadout current)
    {
        this.classes = classes;
        loadout = current;

        Text = L.T("Test loadout");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(640, 350);
        Padding = new Padding(12);

        Label note = Ui.Wrapping(L.T("The plane and the equipment the Play test uses. Each list has the strongest item of the plane, one item of each element and one item per tier. \"Default\" is the equipment the test pilot always had (tier 10). God mode prevents health loss; plane speed can be raised up to 5x. These settings apply the next time the game is opened with Play test."), 610, gray: true);
        note.Dock = DockStyle.Top;

        planeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
        foreach (MapTestLoadoutFile.PlaneClass planeClass in classes)
            planeBox.Items.Add(new Option(planeClass.Id, planeClass.Id == DefaultPlane ? L.F("{0} (default)", planeClass.Name) : planeClass.Name));
        planeBox.SelectedIndexChanged += (_, _) => { if (!filling) FillSlots(keepChoices: false); };

        godModeBox = new ThemedCheckBox { Text = L.T("On"), OffText = L.T("Off"), Switch = true, Checked = loadout.GodMode };
        speedBox = new NumberBox
        {
            Minimum = (decimal)MapTestLoadoutFile.MinimumSpeedMultiplier,
            Maximum = (decimal)MapTestLoadoutFile.MaximumSpeedMultiplier,
            Increment = 0.5m,
            DecimalPlaces = 1,
            Value = (decimal)Math.Clamp(loadout.SpeedMultiplier, MapTestLoadoutFile.MinimumSpeedMultiplier, MapTestLoadoutFile.MaximumSpeedMultiplier),
            Width = 110,
            Anchor = AnchorStyles.Left
        };

        TableLayoutPanel table = Ui.Table(2);
        table.Dock = DockStyle.Top;
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(table, Ui.Bold(L.T("Plane")), planeBox);
        foreach (string slot in MapTestLoadoutFile.Slots)
        {
            var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
            slotBoxes[slot] = box;
            Ui.AddRow(table, Ui.Text(SlotTitle(slot)), box);
        }
        Ui.AddRow(table, Ui.Bold(L.T("God mode")), godModeBox);
        Ui.AddRow(table, Ui.Bold(L.T("Plane speed multiplier")), speedBox);

        ThemedButton save = Ui.Primary(L.T("Save"), (_, _) => Accept());
        ThemedButton reset = Ui.Button(L.T("Back to default"), (_, _) => ResetToDefault());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        FlowLayoutPanel buttons = Ui.Flow(save, cancel, reset);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;

        Controls.Add(table);
        Controls.Add(note);
        Controls.Add(buttons);
        table.BringToFront();
        AcceptButton = save;
        CancelButton = cancel;
        Theme.AttachWindow(this);

        filling = true;
        planeBox.SelectedIndex = IndexOfPlane(loadout.Plane.Length > 0 ? loadout.Plane : DefaultPlane);
        filling = false;
        FillSlots(keepChoices: true);
    }

    // The plane of the test pilot when nothing was chosen (Server\Dungeons\MapTest.cs makes a walker).
    private const string DefaultPlane = "walker";

    private int IndexOfPlane(string id)
    {
        for (int i = 0; i < planeBox.Items.Count; i++)
        {
            if (string.Equals(((Option)planeBox.Items[i]!).Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return planeBox.Items.Count > 0 ? 0 : -1;
    }

    private static string SlotTitle(string slot) => slot switch
    {
        "MainGun" => L.T("Main gun"),
        "SecondaryAttack" => L.T("Secondary attack"),
        "Engine" => L.T("Engine"),
        _ => L.T("Armor")
    };

    private static string ElementTitle(string element) => element switch
    {
        "fire" => L.T("Fire"),
        "ice" => L.T("Ice"),
        "lightning" => L.T("Lightning"),
        "poison" => L.T("Poison"),
        "water" => L.T("Water"),
        _ => element
    };

    private MapTestLoadoutFile.PlaneClass? SelectedClass()
    {
        string id = (planeBox.SelectedItem as Option)?.Id ?? "";
        return classes.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private static string LineOf(MapTestLoadoutFile.Item item)
    {
        string name = item.Name.Length > 0 ? item.Name : item.Id;
        string head = item.Kind switch
        {
            "strongest" => L.F("Strongest: {0}", name),
            "element" => L.F("{0}: {1}", ElementTitle(item.Element), name),
            _ => L.F("Tier {0}: {1}", item.Tier, name)
        };
        return item.Dps > 0 ? L.F("{0}  (DPS {1})", head, Math.Round(item.Dps)) : head;
    }

    // Fills the four lists for the plane picked. keepChoices: keep what the loadout had in each slot (when the item is still in the list).
    private void FillSlots(bool keepChoices)
    {
        MapTestLoadoutFile.PlaneClass? planeClass = SelectedClass();
        filling = true;
        foreach (string slot in MapTestLoadoutFile.Slots)
        {
            ThemedComboBox box = slotBoxes[slot];
            box.Items.Clear();
            box.Items.Add(new Option("", L.T("Default")));
            int at = 0;
            if (planeClass != null && planeClass.Slots.TryGetValue(slot, out List<MapTestLoadoutFile.Item>? items))
            {
                loadout.Items.TryGetValue(slot, out string? wanted);
                foreach (MapTestLoadoutFile.Item item in items)
                {
                    box.Items.Add(new Option(item.Id, LineOf(item)));
                    if (keepChoices && wanted != null && string.Equals(wanted, item.Id, StringComparison.OrdinalIgnoreCase) && at == 0)
                        at = box.Items.Count - 1;
                }
            }
            box.SelectedIndex = at;
        }
        filling = false;
    }

    private void ResetToDefault()
    {
        filling = true;
        planeBox.SelectedIndex = IndexOfPlane(DefaultPlane);
        filling = false;
        godModeBox.Checked = false;
        speedBox.Value = (decimal)MapTestLoadoutFile.MinimumSpeedMultiplier;
        loadout.Items.Clear();
        FillSlots(keepChoices: false);
    }

    private void Accept()
    {
        loadout.Plane = (planeBox.SelectedItem as Option)?.Id ?? "";
        loadout.GodMode = godModeBox.Checked;
        loadout.SpeedMultiplier = (float)speedBox.Value;
        loadout.Items.Clear();
        foreach (string slot in MapTestLoadoutFile.Slots)
        {
            string id = (slotBoxes[slot].SelectedItem as Option)?.Id ?? "";
            if (id.Length > 0) loadout.Items[slot] = id;
        }
        // The default plane with the default equipment is no choice at all: the file goes away.
        if (loadout.Items.Count == 0 && !loadout.GodMode && loadout.SpeedMultiplier <= MapTestLoadoutFile.MinimumSpeedMultiplier &&
            string.Equals(loadout.Plane, DefaultPlane, StringComparison.OrdinalIgnoreCase)) loadout.Plane = "";
        DialogResult = DialogResult.OK;
    }

    // The loadout as the window left it (after OK).
    public MapTestLoadoutFile.Loadout Result => loadout;
}
