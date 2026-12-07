using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The list of ONE place of the test loadout (main gun, secondary attack, engine, armor...): every item the plane can wear there, with
// everything needed to find one quickly and nothing hidden:
//   - the whole list is shown first (strongest first), nothing is cut down;
//   - the search box narrows it as you type: every word has to appear in the name, the id, the type, the element or the tier
//     ("fire t10", "laser", "apache"); Enter takes the first match, Down goes to the list, Esc clears the text, Ctrl+F comes back;
//   - weapon type, tier and element filters (pills) narrow it too: a plane that carries two kinds of gun (the Medic's Blasters and Wasps)
//     has one pill for each, with how many items it holds; pills that mean nothing for the place (an engine has no types) are not shown;
//   - a click on a column title sorts the list (twice reverses it, three times goes back to strongest first);
//   - clicking an item (or moving with the arrow keys) is the choice: the card on the left changes at once;
//   - the strongest item has a star and a button of its own; "Use default" gives the place back to the test pilot's default;
//   - the panel under the list tells everything about the item under the cursor: lore text, damage, range, stat mods, id.
// The picker keeps its own search, filters and sort, so coming back to a place finds it as it was left.
internal sealed class LoadoutItemPicker : UserControl
{
    // One filter line: its caption on the left and the pills (or the drop-down) on the right; the line is as tall as its content.
    private sealed class FilterRow : Panel
    {
        private readonly Control content;

        public FilterRow(string caption, Control content, int captionTop)
        {
            this.content = content;
            Dock = DockStyle.Top;
            Height = 32;
            Margin = Padding.Empty;
            var label = new Label { Text = caption, Dock = DockStyle.Left, Width = 70, AutoSize = false, Padding = new Padding(0, captionTop, 0, 0) };
            Theme.SetRole(label, TextRole.Muted);
            content.Dock = DockStyle.Top;
            Controls.Add(content);
            Controls.Add(label);
            content.SizeChanged += (_, _) => FitHeight();
            FitHeight();
        }

        public void FitHeight()
        {
            int height = content.Height + Dpi.Px(this, 6);
            if (Height != height) Height = height;
        }
    }

    private const int ColumnName = 0, ColumnType = 1, ColumnTier = 2, ColumnElement = 3, ColumnDps = 4, ColumnId = 5, ColumnDetails = 6;

    private readonly string title;
    private readonly string defaultButtonText;
    private readonly string defaultTitle;
    private readonly string defaultHelp;

    private readonly Label titleLabel;
    private readonly Label countLabel;
    private readonly ThemedTextBox searchBox;
    private readonly ThemedButton strongestButton;
    private readonly ThemedButton resetButton;
    private readonly Panel filterHost;
    private readonly ThemedListView list;
    private readonly Label emptyLabel;
    private readonly Label nameLabel;
    private readonly Label metaLabel;
    private readonly ThemedTextBox bodyBox;
    private readonly string[] columnTitles;

    private ChipList? tierChips;
    private ChipList? elementChips;
    private ChipList? typeChips;
    private FilterRow? tierRow;
    private FilterRow? elementRow;
    private FilterRow? typeRow;

    private List<MapTestLoadoutFile.Item> all = new List<MapTestLoadoutFile.Item>();
    private readonly Dictionary<string, string> haystacks = new Dictionary<string, string>(StringComparer.Ordinal);
    private string strongestId = "";
    private string choice = "";
    private int sortColumn = -1;
    private bool sortDescending;
    private bool refilling;

    // The item id picked in this place changed ("" = the default).
    public event Action? ChoiceChanged;

    public LoadoutItemPicker(string title, string defaultButtonText, string defaultTitle, string defaultHelp)
    {
        this.title = title;
        this.defaultButtonText = defaultButtonText;
        this.defaultTitle = defaultTitle;
        this.defaultHelp = defaultHelp;
        columnTitles = new[] { L.T("Name"), L.T("Type"), L.T("Tier"), L.T("Element"), L.T("DPS"), L.T("Id"), L.T("Details") };

        // ---- header: the place, how many items are shown and the way back to the full list
        titleLabel = new Label { Text = title, AutoSize = true, Font = Theme.Heading(11f), Dock = DockStyle.Left };
        countLabel = new Label { AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Margin = new Padding(0, 8, 6, 0) };
        Theme.SetRole(countLabel, TextRole.Muted);
        resetButton = Ui.Quiet(L.T("Reset search and filters"), (_, _) => ResetView());
        FlowLayoutPanel headerRight = Ui.Flow(countLabel, resetButton);
        headerRight.Dock = DockStyle.Right;
        var header = new Panel { Dock = DockStyle.Top, Height = 34, TabIndex = 0 };
        header.Controls.Add(headerRight);
        header.Controls.Add(titleLabel);

        // ---- search, with the two shortcuts beside it: the strongest item and the default
        searchBox = new ThemedTextBox { Dock = DockStyle.Top, PlaceholderText = L.T("Search by name, type, element or tier (for example: fire t10)") };
        searchBox.TextChanged += (_, _) => Rebuild();
        ThemedButton clearSearch = Ui.Quiet(L.T("Clear"), (_, _) =>
        {
            searchBox.Clear();
            searchBox.Focus();
        });
        strongestButton = Ui.Button("★ " + L.T("Strongest"), (_, _) => ChooseStrongest());
        ThemedButton defaultButton = Ui.Button(defaultButtonText, (_, _) => Choose(""));
        FlowLayoutPanel searchButtons = Ui.Flow(clearSearch, strongestButton, defaultButton);
        searchButtons.Dock = DockStyle.Right;
        searchButtons.TabIndex = 1;
        var searchHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 5, 6, 0), TabIndex = 0 };
        searchHost.Controls.Add(searchBox);
        var searchCaption = new Label { Text = L.T("Search"), Dock = DockStyle.Left, Width = 70, AutoSize = false, Padding = new Padding(0, 7, 0, 0) };
        Theme.SetRole(searchCaption, TextRole.Muted);
        var searchRow = new Panel { Dock = DockStyle.Top, Height = 42, TabIndex = 1 };
        searchRow.Controls.Add(searchHost);
        searchRow.Controls.Add(searchButtons);
        searchRow.Controls.Add(searchCaption);

        // ---- filters (the rows are made when the items are known)
        filterHost = new Panel { Dock = DockStyle.Top, Height = 0, TabIndex = 2 };

        // ---- the list
        list = Ui.Grid((columnTitles[ColumnName], 230), (columnTitles[ColumnType], 100), (columnTitles[ColumnTier], 56),
            (columnTitles[ColumnElement], 84), (columnTitles[ColumnDps], 64), (columnTitles[ColumnId], 170), (columnTitles[ColumnDetails], 150));
        list.HeaderStyle = ColumnHeaderStyle.Clickable;
        list.ColumnClick += (_, e) => SortBy(e.Column);
        list.SelectedIndexChanged += (_, _) => OnSelectionChanged();
        list.KeyPress += OnListKeyPress;
        emptyLabel = new Label
        {
            Text = L.T("No item matches the search and the filters. Use \"Reset search and filters\" to see everything again."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Visible = false
        };
        Theme.SetRole(emptyLabel, TextRole.Muted);
        var listHost = new Panel { Dock = DockStyle.Fill };
        listHost.Controls.Add(emptyLabel);
        listHost.Controls.Add(list);
        Card framed = Ui.Framed(listHost);
        framed.TabIndex = 3;

        // ---- what the item is
        nameLabel = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 24, Font = Theme.Heading(10.5f), AutoEllipsis = true };
        metaLabel = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 22, AutoEllipsis = true };
        Theme.SetRole(metaLabel, TextRole.Muted);
        bodyBox = new ThemedTextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, TabStop = false };
        var details = new Panel { Dock = DockStyle.Bottom, Height = 132, Padding = new Padding(0, 8, 0, 0), TabIndex = 4 };
        details.Controls.Add(bodyBox);
        details.Controls.Add(metaLabel);
        details.Controls.Add(nameLabel);

        Controls.Add(framed);
        Controls.Add(details);
        Controls.Add(filterHost);
        Controls.Add(searchRow);
        Controls.Add(header);
        UpdateDetails();
        UpdateState();
    }

    // ------------------------------------------------------------------ what the window asks

    public string Choice => choice;

    public MapTestLoadoutFile.Item? ChosenItem => FindItem(choice);

    public void FocusSearch()
    {
        searchBox.Focus();
        searchBox.SelectAll();
    }

    // Gives the picker the items of its place for the plane picked. wanted is the item to keep chosen (""= the default). Returns false
    // when it was not kept because the new plane cannot wear it (the choice goes back to the default).
    public bool SetItems(MapTestLoadoutFile.SlotOptions? options, string wanted)
    {
        all = options?.Items.ToList() ?? new List<MapTestLoadoutFile.Item>();
        strongestId = options?.StrongestId ?? "";
        haystacks.Clear();
        foreach (MapTestLoadoutFile.Item item in all) haystacks[item.Id] = HaystackOf(item);
        bool kept = wanted.Length == 0 || FindItem(wanted) != null;
        choice = kept ? wanted : "";
        sortColumn = -1;
        BuildFilters();
        strongestButton.Enabled = strongestId.Length > 0;
        Rebuild();
        return kept;
    }

    // Sets the choice without raising ChoiceChanged (the window resets the loadout).
    public void SetChoice(string id)
    {
        choice = id.Length > 0 && FindItem(id) != null ? id : "";
        Rebuild();
    }

    // ------------------------------------------------------------------ the choice

    private MapTestLoadoutFile.Item? FindItem(string id) =>
        id.Length == 0 ? null : all.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));

    // Picks an item (or "" for the default). An item the filters hide makes the filters go away first, so it can be seen.
    private void Choose(string id)
    {
        if (id.Length > 0 && FindItem(id) == null) return;
        bool changed = !string.Equals(choice, id, StringComparison.OrdinalIgnoreCase);
        choice = id;
        if (id.Length > 0 && !IsShown(id)) ResetFilters();
        Rebuild();
        if (changed) ChoiceChanged?.Invoke();
    }

    private void ChooseStrongest()
    {
        if (strongestId.Length > 0) Choose(strongestId);
    }

    private bool IsShown(string id) => list.Items.Cast<ListViewItem>().Any(i => string.Equals(((MapTestLoadoutFile.Item)i.Tag!).Id, id, StringComparison.OrdinalIgnoreCase));

    private void OnSelectionChanged()
    {
        if (refilling) return;
        if (list.SelectedItems.Count == 0)
        {
            // A click on an empty part of the list: the picked item stays picked, so its row is selected again.
            BeginInvoke(new Action(() =>
            {
                if (list.SelectedItems.Count == 0) SelectRowOf(choice);
                UpdateDetails();
            }));
            return;
        }
        var item = (MapTestLoadoutFile.Item)list.SelectedItems[0].Tag!;
        if (!string.Equals(item.Id, choice, StringComparison.OrdinalIgnoreCase))
        {
            choice = item.Id;
            ChoiceChanged?.Invoke();
        }
        UpdateDetails();
    }

    private void SelectRowOf(string id)
    {
        if (id.Length == 0) return;
        refilling = true;
        try
        {
            foreach (ListViewItem row in list.Items)
            {
                if (!string.Equals(((MapTestLoadoutFile.Item)row.Tag!).Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                row.Selected = true;
                row.Focused = true;
                row.EnsureVisible();
                break;
            }
        }
        finally
        {
            refilling = false;
        }
    }

    // ------------------------------------------------------------------ filters

    // The weapon type as the game names it ("triple" is a Blaster).
    private static string TypeTitle(string type) => MapTestLoadoutFile.TypeName(type);

    private static string ElementTitle(string element) => element switch
    {
        "fire" => L.T("Fire"),
        "ice" => L.T("Ice"),
        "lightning" => L.T("Lightning"),
        "poison" => L.T("Poison"),
        "water" => L.T("Water"),
        "" => "",
        _ => TypeTitle(element)
    };

    private static Color ElementColor(string element) => element switch
    {
        "fire" => Color.FromArgb(226, 112, 52),
        "ice" => Color.FromArgb(70, 170, 225),
        "lightning" => Color.FromArgb(214, 170, 20),
        "poison" => Color.FromArgb(120, 178, 60),
        "water" => Color.FromArgb(70, 130, 220),
        _ => Theme.P.Text
    };

    private static string HaystackOf(MapTestLoadoutFile.Item item)
    {
        string tier = item.IsSpecialTier ? "special" : "";
        return string.Join(" ", item.Name, item.Id, TypeTitle(item.Type), item.Type, ElementTitle(item.Element), item.Element, "t" + item.Tier, "tier " + item.Tier, tier)
            .ToLowerInvariant();
    }

    // Pills for the weapon types (when there is more than one), the tiers and the elements the place really has.
    private void BuildFilters()
    {
        foreach (Control old in filterHost.Controls.Cast<Control>().ToList())
        {
            filterHost.Controls.Remove(old);
            old.Dispose();
        }
        tierChips = elementChips = typeChips = null;
        tierRow = elementRow = typeRow = null;

        // Tiers, the highest first like the list; everything outside 0 to 10 is "Special".
        var tiers = all.Where(i => !i.IsSpecialTier).Select(i => i.Tier).Distinct().OrderByDescending(t => t).ToList();
        if (tiers.Count > 1 || all.Any(i => i.IsSpecialTier))
        {
            tierChips = new ChipList { Margin = Padding.Empty };
            foreach (int tier in tiers) tierChips.Add(new ChipList.Chip("t" + tier, tier.ToString(), L.F("Tier {0}", tier)));
            if (all.Any(i => i.IsSpecialTier))
                tierChips.Add(new ChipList.Chip("special", L.T("Special"), L.T("Special items: tiers outside 0 to 10 (the rare guns, the trails and the odd pieces)")));
            tierChips.Changed += Rebuild;
            tierRow = new FilterRow(L.T("Tier"), tierChips, 6);
        }

        // Elements the place has, plus "None" so the plain items can be picked too.
        var elements = all.Select(i => i.Element).Where(e => e.Length > 0).Distinct().OrderBy(e => ElementTitle(e), StringComparer.OrdinalIgnoreCase).ToList();
        if (elements.Count > 0)
        {
            elementChips = new ChipList { Margin = Padding.Empty };
            foreach (string element in elements) elementChips.Add(new ChipList.Chip(element, ElementTitle(element)));
            if (all.Any(i => i.Element.Length == 0)) elementChips.Add(new ChipList.Chip("none", L.T("No element")));
            elementChips.Changed += Rebuild;
            elementRow = new FilterRow(L.T("Element"), elementChips, 6);
        }

        // The kinds of weapon of the place: a plane that carries two (Blasters and Wasps) shows both, each with its number of items.
        var types = all.Select(i => i.Type).Distinct().OrderBy(t => TypeTitle(t), StringComparer.OrdinalIgnoreCase).ToList();
        if (types.Count > 1)
        {
            typeChips = new ChipList { Margin = Padding.Empty };
            foreach (string type in types)
            {
                int count = all.Count(i => i.Type == type);
                string text = (type.Length > 0 ? TypeTitle(type) : L.T("No type")) + "  " + count;
                typeChips.Add(new ChipList.Chip(type.Length > 0 ? type : "-", text, L.F("{0} items", count)));
            }
            typeChips.Changed += Rebuild;
            typeRow = new FilterRow(L.T("Weapon"), typeChips, 6);
        }

        // Added last-first: the first row of the window (the weapon type) ends up on top, then the tier and the element.
        if (typeRow != null) typeRow.TabIndex = 0;
        if (tierRow != null) tierRow.TabIndex = 1;
        if (elementRow != null) elementRow.TabIndex = 2;
        int height = 0;
        foreach (FilterRow? row in new[] { elementRow, tierRow, typeRow })
        {
            if (row == null) continue;
            filterHost.Controls.Add(row);
        }
        foreach (FilterRow? row in new[] { typeRow, tierRow, elementRow })
        {
            if (row == null) continue;
            row.FitHeight();
            height += row.Height;
            row.SizeChanged += (_, _) => FitFilterHost();
        }
        filterHost.Height = height;
    }

    private void FitFilterHost()
    {
        int height = filterHost.Controls.Cast<Control>().Sum(c => c.Height);
        if (filterHost.Height != height) filterHost.Height = height;
    }

    private HashSet<string> Checked(ChipList? chips) =>
        chips == null ? new HashSet<string>() : chips.Chips.Where(c => c.Checked).Select(c => c.Id).ToHashSet();

    private bool FiltersActive => searchBox.TextLength > 0 || (tierChips?.CheckedCount ?? 0) > 0 || (elementChips?.CheckedCount ?? 0) > 0 ||
                                  (typeChips?.CheckedCount ?? 0) > 0;

    private void ResetFilters()
    {
        searchBox.Clear();
        tierChips?.SetAll(false);
        elementChips?.SetAll(false);
        typeChips?.SetAll(false);
    }

    private void ResetView()
    {
        sortColumn = -1;
        ResetFilters();
        Rebuild();
    }

    // ------------------------------------------------------------------ the list

    private bool Matches(MapTestLoadoutFile.Item item, string[] words, HashSet<string> tiers, HashSet<string> elements, HashSet<string> types)
    {
        if (tiers.Count > 0 && !tiers.Contains(item.IsSpecialTier ? "special" : "t" + item.Tier)) return false;
        if (elements.Count > 0 && !elements.Contains(item.Element.Length > 0 ? item.Element : "none")) return false;
        if (types.Count > 0 && !types.Contains(item.Type.Length > 0 ? item.Type : "-")) return false;
        if (words.Length == 0) return true;
        string text = haystacks.TryGetValue(item.Id, out string? known) ? known : HaystackOf(item);
        foreach (string word in words)
        {
            if (!text.Contains(word, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private IEnumerable<MapTestLoadoutFile.Item> Sorted(IEnumerable<MapTestLoadoutFile.Item> items)
    {
        // LINQ ordering is stable: equal rows stay in the strongest-first order of the server.
        return sortColumn switch
        {
            ColumnName => sortDescending ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase) : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            ColumnType => sortDescending ? items.OrderByDescending(i => TypeTitle(i.Type), StringComparer.OrdinalIgnoreCase) : items.OrderBy(i => TypeTitle(i.Type), StringComparer.OrdinalIgnoreCase),
            ColumnTier => sortDescending ? items.OrderByDescending(i => i.Tier) : items.OrderBy(i => i.Tier),
            ColumnElement => sortDescending ? items.OrderByDescending(i => ElementTitle(i.Element), StringComparer.OrdinalIgnoreCase) : items.OrderBy(i => ElementTitle(i.Element), StringComparer.OrdinalIgnoreCase),
            ColumnDps => sortDescending ? items.OrderByDescending(i => i.Dps) : items.OrderBy(i => i.Dps),
            _ => items
        };
    }

    private void SortBy(int column)
    {
        if (column > ColumnDps) return;
        bool firstDescending = column == ColumnTier || column == ColumnDps;
        if (sortColumn != column)
        {
            sortColumn = column;
            sortDescending = firstDescending;
        }
        else if (sortDescending == firstDescending)
        {
            sortDescending = !firstDescending;
        }
        else
        {
            sortColumn = -1;
        }
        Rebuild();
    }

    private static string SummaryOf(MapTestLoadoutFile.Item item)
    {
        if (item.Stats.Count == 0) return "";
        return string.Join("   |   ", item.Stats.Select(s => s.StartsWith("gun: ", StringComparison.Ordinal) ? s.Substring(5) : s));
    }

    private void Rebuild()
    {
        if (refilling) return;
        string[] words = searchBox.Text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        HashSet<string> tiers = Checked(tierChips);
        HashSet<string> elements = Checked(elementChips);
        HashSet<string> types = Checked(typeChips);
        List<MapTestLoadoutFile.Item> shown = Sorted(all.Where(i => Matches(i, words, tiers, elements, types))).ToList();

        refilling = true;
        try
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (MapTestLoadoutFile.Item item in shown)
            {
                string name = (string.Equals(item.Id, strongestId, StringComparison.OrdinalIgnoreCase) ? "★ " : "") + item.Name;
                var row = new ListViewItem(new[]
                {
                    name,
                    TypeTitle(item.Type),
                    item.Tier.ToString(),
                    ElementTitle(item.Element),
                    item.Dps > 0 ? Math.Round(item.Dps).ToString("0") : "",
                    item.Id,
                    SummaryOf(item)
                }) { Tag = item };
                if (item.Element.Length > 0) row.SubItems[ColumnElement].ForeColor = ElementColor(item.Element);
                row.SubItems[ColumnId].ForeColor = Theme.P.Muted;
                list.Items.Add(row);
            }
            UpdateHeaders();
            list.EndUpdate();
        }
        finally
        {
            refilling = false;
        }
        SelectRowOf(choice);
        emptyLabel.Visible = shown.Count == 0;
        countLabel.Text = shown.Count == all.Count ? L.F("{0} items", all.Count) : L.F("{0} of {1} items", shown.Count, all.Count);
        UpdateState();
        UpdateDetails();
    }

    private void UpdateHeaders()
    {
        for (int i = 0; i < list.Columns.Count && i < columnTitles.Length; i++)
        {
            string text = columnTitles[i] + (i == sortColumn ? (sortDescending ? " ▼" : " ▲") : "");
            if (list.Columns[i].Text != text) list.Columns[i].Text = text;
        }
        list.Invalidate();
    }

    private void UpdateState()
    {
        resetButton.Enabled = FiltersActive || sortColumn >= 0;
    }

    // ------------------------------------------------------------------ the item under the cursor

    private void UpdateDetails()
    {
        MapTestLoadoutFile.Item? shown = list.SelectedItems.Count > 0 ? (MapTestLoadoutFile.Item?)list.SelectedItems[0].Tag : FindItem(choice);
        if (shown == null)
        {
            nameLabel.Text = defaultTitle;
            metaLabel.Text = "";
            bodyBox.Text = defaultHelp;
            return;
        }

        bool strongest = string.Equals(shown.Id, strongestId, StringComparison.OrdinalIgnoreCase);
        nameLabel.Text = (strongest ? "★ " : "") + shown.Name;
        var meta = new List<string> { shown.IsSpecialTier ? L.F("Special (tier {0})", shown.Tier) : L.F("Tier {0}", shown.Tier) };
        if (shown.Type.Length > 0) meta.Add(TypeTitle(shown.Type));
        if (shown.Element.Length > 0) meta.Add(ElementTitle(shown.Element));
        if (shown.Dps > 0) meta.Add(L.F("DPS {0}", Math.Round(shown.Dps)));
        meta.Add(shown.Id);
        if (strongest) meta.Add(L.T("the strongest for this slot"));
        metaLabel.Text = string.Join("  ·  ", meta);

        var lines = new List<string>();
        if (shown.Description.Length > 0)
        {
            lines.Add(shown.Description);
            lines.Add("");
        }
        lines.AddRange(shown.Stats);
        bodyBox.Text = string.Join(Environment.NewLine, lines);
    }

    // ------------------------------------------------------------------ keyboard

    private void FocusList()
    {
        if (list.Items.Count == 0) return;
        list.Focus();
        if (list.SelectedItems.Count == 0) list.Items[0].Selected = true;
        ListViewItem row = list.SelectedItems.Count > 0 ? list.SelectedItems[0] : list.Items[0];
        row.Focused = true;
        row.EnsureVisible();
    }

    private void ChooseFirstShown()
    {
        if (list.Items.Count > 0) list.Items[0].Selected = true;
    }

    // Typing while the list has the focus goes to the search box (the list's own type-ahead would change the choice).
    private void OnListKeyPress(object? sender, KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar)) return;
        e.Handled = true;
        searchBox.Focus();
        searchBox.Text += e.KeyChar;
        searchBox.SelectionStart = searchBox.TextLength;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            FocusSearch();
            return true;
        }
        if (searchBox.Focused)
        {
            switch (keyData)
            {
                case Keys.Enter:
                    ChooseFirstShown();
                    return true;
                case Keys.Down:
                    FocusList();
                    return true;
                case Keys.Escape when searchBox.TextLength > 0:
                    searchBox.Clear();
                    return true;
            }
        }
        else if (list.Focused && keyData == Keys.Enter)
        {
            // The item under the cursor is already the choice: Enter does not close the window.
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
