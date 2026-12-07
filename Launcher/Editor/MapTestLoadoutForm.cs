using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Test loadout" of the map editor: the plane the Play test flies and what it wears. The window has the five places of the equipment
// as cards on the left (main gun, alternate main gun, secondary attack, engine, armor), each showing what is picked, and the list of
// the selected place on the right: EVERY item the plane can wear there, with search, filters and sorting (Editor\LoadoutItemPicker.cs).
// The alternate main gun is the second gun of a plane, the one the swap key changes to. The lists come from the server
// (Core\MapTestLoadoutFile.cs). The choice is saved in server\maptest\loadout.json, which the test server reads when the game logs in.
internal sealed class MapTestLoadoutForm : Form
{
    // One line of the plane drop-down.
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

    // One place of the equipment: its key in loadout.json, the slot whose items it lists, its card and its picker.
    private sealed class Place
    {
        public Place(string slot, bool alternate, string title, string defaultText, string defaultDetail, LoadoutItemPicker picker)
        {
            Slot = slot;
            Alternate = alternate;
            Key = alternate ? MapTestLoadoutFile.AlternateKey(slot) : slot;
            Title = title;
            DefaultText = defaultText;
            DefaultDetail = defaultDetail;
            Picker = picker;
        }

        public string Key { get; }
        public string Slot { get; }
        public bool Alternate { get; }
        public string Title { get; }
        public string DefaultText { get; }
        public string DefaultDetail { get; }
        public LoadoutItemPicker Picker { get; }
        // The plane cannot have this place (the card says so and the list is empty).
        public bool Unavailable { get; set; }
    }

    private readonly List<MapTestLoadoutFile.PlaneClass> classes;
    private readonly MapTestLoadoutFile.Loadout loadout;
    private readonly ThemedComboBox planeBox;
    private readonly ThemedCheckBox godModeBox;
    private readonly NumberBox speedBox;
    private readonly LoadoutSlotList slotList;
    private readonly List<Place> places = new List<Place>();
    private readonly Label statusLabel;
    private bool filling;

    public MapTestLoadoutForm(List<MapTestLoadoutFile.PlaneClass> classes, MapTestLoadoutFile.Loadout current)
    {
        this.classes = classes;
        loadout = current;

        Text = L.T("Test loadout");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = true;
        FormBorderStyle = FormBorderStyle.Sizable;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(1120, 720);
        MinimumSize = new Size(900, 600);
        Padding = new Padding(12);

        Label note = Ui.Wrapping(L.T("The plane and the equipment the Play test uses. Click a slot on the left, then search its list: it has every item the plane can wear there. \"Default\" is the equipment the test pilot always had (tier 10), and no alternate gun. God mode prevents health loss; plane speed can be raised up to 5x. These settings apply the next time the game is opened with Play test."), 1080, gray: true);
        note.Dock = DockStyle.Top;

        // ---- plane, God mode and speed
        planeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        foreach (MapTestLoadoutFile.PlaneClass planeClass in classes)
            planeBox.Items.Add(new Option(planeClass.Id, planeClass.Id == DefaultPlane ? L.F("{0} (default)", planeClass.Name) : planeClass.Name));
        planeBox.SelectedIndexChanged += (_, _) => { if (!filling) ApplyPlane(); };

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
        FlowLayoutPanel topBar = Ui.WrapFlow(Ui.Bold(L.T("Plane")), planeBox, Ui.Bold(L.T("God mode")), godModeBox,
            Ui.Bold(L.T("Plane speed multiplier")), speedBox);
        topBar.Dock = DockStyle.Top;
        topBar.Padding = new Padding(0, 0, 0, 8);

        // ---- the five places of the equipment
        slotList = new LoadoutSlotList { Dock = DockStyle.Fill };
        AddPlace("MainGun", false, L.T("Main gun"), L.T("Default"),
            L.T("The test pilot's tier 10 gun"), L.T("Use default"),
            L.T("The default: the equipment the test pilot always had, tier 10 (the Quad's main gun is the Apache). Pick an item of the list to replace it."));
        AddPlace("MainGun", true, L.T("Alternate main gun"), L.T("Empty"),
            L.T("No second gun"), L.T("Leave empty"),
            L.T("Empty: the plane has no alternate gun. The alternate main gun is the second gun of the plane, the one the swap key changes to; the test pilot always has that slot open. Pick an item of the list to give the plane a second gun."));
        AddPlace("SecondaryAttack", false, L.T("Secondary attack"), L.T("Default"),
            L.T("The test pilot's tier 10 attack"), L.T("Use default"),
            L.T("The default: the secondary attack the test pilot always had, tier 10. Pick an item of the list to replace it."));
        AddPlace("Engine", false, L.T("Engine"), L.T("Default"),
            L.T("The test pilot's tier 10 engine"), L.T("Use default"),
            L.T("The default: the engine the test pilot always had, tier 10. Pick an item of the list to replace it."));
        AddPlace("Armor", false, L.T("Armor"), L.T("Default"),
            L.T("The test pilot's tier 10 armor"), L.T("Use default"),
            L.T("The default: the armor the test pilot always had, tier 10. Pick an item of the list to replace it."));
        slotList.SelectedKeyChanged += ShowPlace;
        slotList.Activated += _ => PickerOf(slotList.SelectedKey)?.FocusSearch();

        var heading = new Label { Text = L.T("Equipment"), Dock = DockStyle.Top, Height = 30, Font = Theme.Heading(11f), AutoSize = false };
        var left = new Panel { Dock = DockStyle.Left, Width = 270, Padding = new Padding(0, 0, 14, 0) };
        left.Controls.Add(slotList);
        left.Controls.Add(heading);
        slotList.TabIndex = 0;

        var pickers = new Panel { Dock = DockStyle.Fill };
        foreach (Place place in places)
        {
            place.Picker.Dock = DockStyle.Fill;
            place.Picker.Visible = false;
            pickers.Controls.Add(place.Picker);
        }
        pickers.TabIndex = 1;

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(pickers);
        body.Controls.Add(left);

        // ---- buttons and the line that says what changed
        ThemedButton save = Ui.Primary(L.T("Save"), (_, _) => Accept());
        ThemedButton reset = Ui.Button(L.T("Back to default"), (_, _) => ResetToDefault());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        FlowLayoutPanel buttons = Ui.Flow(save, cancel, reset);
        buttons.Dock = DockStyle.Right;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        statusLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        Theme.SetRole(statusLabel, TextRole.Muted);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 10, 0, 0) };
        bottom.Controls.Add(statusLabel);
        bottom.Controls.Add(buttons);

        Controls.Add(body);
        Controls.Add(bottom);
        Controls.Add(topBar);
        Controls.Add(note);
        AcceptButton = save;
        CancelButton = cancel;
        Theme.AttachWindow(this);

        filling = true;
        planeBox.SelectedIndex = IndexOfPlane(loadout.Plane.Length > 0 ? loadout.Plane : DefaultPlane);
        filling = false;
        foreach (Place place in places)
        {
            loadout.Items.TryGetValue(place.Key, out string? wanted);
            place.Picker.ChoiceChanged += () => RefreshCard(place);
            place.Picker.SetItems(OptionsFor(place), wanted ?? "");
            RefreshCard(place);
        }
        slotList.Select(places[0].Key);
        ShowPlace(places[0].Key);
        Shown += (_, _) => PickerOf(slotList.SelectedKey)?.FocusSearch();
    }

    // The plane of the test pilot when nothing was chosen (Server\Dungeons\MapTest.cs makes a walker).
    private const string DefaultPlane = "walker";

    private void AddPlace(string slot, bool alternate, string title, string defaultText, string defaultDetail, string defaultButton, string defaultHelp)
    {
        var picker = new LoadoutItemPicker(title, defaultButton, defaultText, defaultHelp);
        var place = new Place(slot, alternate, title, defaultText, defaultDetail, picker);
        places.Add(place);
        slotList.Add(new LoadoutSlotList.Card(place.Key, title));
    }

    private int IndexOfPlane(string id)
    {
        for (int i = 0; i < planeBox.Items.Count; i++)
        {
            if (string.Equals(((Option)planeBox.Items[i]!).Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return planeBox.Items.Count > 0 ? 0 : -1;
    }

    private MapTestLoadoutFile.PlaneClass? SelectedClass()
    {
        string id = (planeBox.SelectedItem as Option)?.Id ?? "";
        return classes.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private LoadoutItemPicker? PickerOf(string key) => places.FirstOrDefault(p => p.Key == key)?.Picker;

    // What the place offers for the plane picked (null when the plane has no such place).
    private MapTestLoadoutFile.SlotOptions? OptionsFor(Place place)
    {
        MapTestLoadoutFile.PlaneClass? planeClass = SelectedClass();
        place.Unavailable = planeClass == null || (place.Alternate && !planeClass.AlternateSlots.Contains(place.Slot));
        if (planeClass == null || place.Unavailable) return null;
        return planeClass.Slots.TryGetValue(place.Slot, out MapTestLoadoutFile.SlotOptions? options) ? options : null;
    }

    private void ShowPlace(string key)
    {
        foreach (Place place in places) place.Picker.Visible = place.Key == key;
    }

    // The card of a place says what is picked there.
    private void RefreshCard(Place place)
    {
        LoadoutSlotList.Card? card = slotList.Find(place.Key);
        if (card == null) return;
        MapTestLoadoutFile.Item? item = place.Picker.ChosenItem;
        card.Title = place.Unavailable ? place.Title : place.Title + WeaponTypesOf(place);
        if (place.Unavailable)
        {
            card.ItemText = L.T("Not available");
            card.DetailText = L.T("This plane has no such slot");
            card.Changed = false;
        }
        else if (item == null)
        {
            card.ItemText = place.DefaultText;
            card.DetailText = place.DefaultDetail;
            card.Changed = false;
        }
        else
        {
            card.ItemText = item.Name;
            var parts = new List<string> { item.IsSpecialTier ? L.F("Special {0}", item.Tier) : L.F("Tier {0}", item.Tier) };
            if (item.Type.Length > 0) parts.Add(MapTestLoadoutFile.TypeName(item.Type));
            if (item.Dps > 0) parts.Add(L.F("DPS {0}", Math.Round(item.Dps)));
            card.DetailText = string.Join("  ·  ", parts);
            card.Changed = true;
        }
        slotList.Invalidate();
    }

    // The kinds of weapon the plane carries in a gun place, for the title of its card: "  ·  Blaster / Wasp". A plane with one kind of gun
    // says it too ("Machine gun"); the places that are not guns have no types.
    private string WeaponTypesOf(Place place)
    {
        MapTestLoadoutFile.SlotOptions? options = OptionsFor(place);
        if (options == null) return "";
        List<string> names = options.Items.Select(i => MapTestLoadoutFile.TypeName(i.Type)).Where(n => n.Length > 0)
            .Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        return place.Slot == "MainGun" && names.Count > 0 ? "  ·  " + string.Join(" / ", names) : "";
    }

    // The plane changed: every place gets the items of the new plane. What the new plane cannot wear goes back to the default, and
    // the line at the bottom says which.
    private void ApplyPlane()
    {
        var dropped = new List<string>();
        foreach (Place place in places)
        {
            string wanted = place.Picker.Choice;
            if (!place.Picker.SetItems(OptionsFor(place), wanted)) dropped.Add(place.Title);
            RefreshCard(place);
        }
        statusLabel.Text = dropped.Count == 0
            ? ""
            : L.F("{0}: not usable by {1}, back to the default.", string.Join(", ", dropped), SelectedClass()?.Name ?? "");
    }

    private void ResetToDefault()
    {
        filling = true;
        planeBox.SelectedIndex = IndexOfPlane(DefaultPlane);
        filling = false;
        godModeBox.Checked = false;
        speedBox.Value = (decimal)MapTestLoadoutFile.MinimumSpeedMultiplier;
        loadout.Items.Clear();
        foreach (Place place in places)
        {
            place.Picker.SetItems(OptionsFor(place), "");
            RefreshCard(place);
        }
        statusLabel.Text = L.T("Everything is back to the default. Save to keep it.");
    }

    private void Accept()
    {
        loadout.Plane = (planeBox.SelectedItem as Option)?.Id ?? "";
        loadout.GodMode = godModeBox.Checked;
        loadout.SpeedMultiplier = (float)speedBox.Value;
        loadout.Items.Clear();
        foreach (Place place in places)
        {
            if (place.Picker.Choice.Length > 0) loadout.Items[place.Key] = place.Picker.Choice;
        }
        // The default plane with the default equipment is no choice at all: the file goes away.
        if (loadout.Items.Count == 0 && !loadout.GodMode && loadout.SpeedMultiplier <= MapTestLoadoutFile.MinimumSpeedMultiplier &&
            string.Equals(loadout.Plane, DefaultPlane, StringComparison.OrdinalIgnoreCase)) loadout.Plane = "";
        DialogResult = DialogResult.OK;
    }

    // The loadout as the window left it (after OK).
    public MapTestLoadoutFile.Loadout Result => loadout;
}
