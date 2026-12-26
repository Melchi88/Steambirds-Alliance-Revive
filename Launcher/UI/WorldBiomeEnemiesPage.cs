using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// Server > Open world > Enemies of each biome. The list is grouped (what the biome keeps, then each spawn group) and the
// panel on the right edits the selected enemy: AI, forms, amount, minimum and wait. A unit can be born as more than one
// formation (WorldFormationVariants): a spawn picks one, or the biome keeps one of each when the minimum covers them.
internal sealed partial class WorldBiomeEnemiesPage : UserControl
{
    private enum RowKind { Section, Group, Unit }

    private sealed class Row
    {
        public RowKind Kind;
        public string Section = "";
        public int Group = -1;
        public string Unit = "";
        public bool Leader;
        public bool Part;
        public bool Boss;
    }

    private readonly LauncherContext context;
    private readonly ThemedComboBox regionBox;
    private readonly ThemedComboBox bossBox;
    private readonly ThemedTextBox filterBox;
    private readonly StatusPill unsavedPill;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly ThemedListView list;
    private readonly Label statusLabel;
    private readonly NoticeStrip notice;
    private readonly Panel inspectorBody;
    private readonly Panel stack;
    private readonly List<Control> inspectorBlocks = new List<Control>();
    private readonly PictureBox picture;
    private readonly Label nameLabel;
    private readonly Label metaLabel;
    private readonly Label usedLabel;
    private readonly ThemedButton aiButton;
    private readonly Label aiNote;
    private readonly Panel formsHost;
    private readonly ThemedButton addFormButton;
    private readonly Label ruleLabel;
    private readonly NumberBox amountBox;
    private readonly NumberBox minimumBox;
    private readonly NumberBox waitBox;
    private readonly NumberBox frequencyBox;
    private readonly Control frequencyRow;
    private readonly Control amountRow;
    private readonly Control minimumRow;
    private readonly Control waitRow;
    private readonly ThemedButton openAiButton;
    private readonly ThemedButton openFormButton;
    private readonly ThemedTextBox groupNameBox;
    private readonly ThemedCheckBox soloBox;
    private readonly ThemedButton randomButton;
    private readonly Label hintLabel;
    private readonly Font headerFont;

    private List<WorldEnemyRegion> defaults = new List<WorldEnemyRegion>();
    private Dictionary<string, WorldEnemyRegion> edits = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
    private FormationLibrary formations = new FormationLibrary();
    private DateTime formationsStamp = DateTime.MinValue;
    private DateTime defaultsStamp = DateTime.MinValue;
    private bool listsDirty;
    private bool fillingRegion;
    private bool fillingList;
    private bool fillingInspector;
    private bool layingOut;

    public WorldBiomeEnemiesPage(LauncherContext context)
    {
        this.context = context;
        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);
        headerFont = new Font(Font, FontStyle.Bold);
        ToolTip tip = context.ToolTip;

        notice = new NoticeStrip();
        notice.Set(L.T("A spawn site picks one group. A unit with more than one form is born as one of them at random, or the biome keeps one of each when the minimum covers every form. Frequency sets how often each enemy is picked: weak ones can be common and strong ones rare."), TextRole.Muted);

        regionBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        regionBox.SelectedIndexChanged += (_, _) =>
        {
            if (!fillingRegion) ShowRegion();
        };
        bossBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 160, Placeholder = L.T("(type or pick)") };
        bossBox.SelectedIndexChanged += (_, _) => BossEdited();
        bossBox.Leave += (_, _) => BossEdited();
        bossBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            BossEdited();
        };
        tip.SetToolTip(bossBox, L.T("The boss that \"Spawn boss here\" (right click on the map) creates in this biome. The list has the boss units of the game for the biome; you can also type the name of any unit."));

        filterBox = new ThemedTextBox { Width = 150, PlaceholderText = L.T("Filter enemies") };
        tip.SetToolTip(filterBox, L.T("Shows the enemies whose name, group or form contains this text."));
        filterBox.TextChanged += (_, _) =>
        {
            if (!fillingRegion) Fill();
        };

        unsavedPill = new StatusPill { Visible = false, Margin = new Padding(8, 6, 3, 3) };
        unsavedPill.Set(L.T("Unsaved"), TextRole.Warn);
        tip.SetToolTip(unsavedPill, L.T("These lists are not saved yet. Save lists writes world-enemies.json. The server reads it by itself."));

        var more = Ui.Button(L.T("More"), (_, _) => ShowMoreMenu());
        tip.SetToolTip(more, L.T("Put this biome, or every biome, back to the game's lists."));
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => LoadLists(true));
        saveButton = Ui.Primary(L.T("Save lists"), (_, _) => SaveLists());

        var bar = new ContextBar();
        bar.Start.Controls.Add(Group(ContextBar.Item(L.T("Biome:")), regionBox));
        bar.Start.Controls.Add(Group(ContextBar.Item(L.T("Boss of the biome:")), bossBox));
        bar.Start.Controls.Add(filterBox);
        bar.Start.Controls.Add(unsavedPill);
        bar.End.Controls.Add(more);
        bar.End.Controls.Add(undoButton);
        bar.End.Controls.Add(saveButton);

        list = Ui.Grid((L.T("Enemy"), 260), (L.T("Role"), 88), (L.T("Formation"), 220), (L.T("Amount"), 80), (L.T("Min in biome"), 96), (L.T("Frequency"), 100));
        list.MultiSelect = true;
        list.PictureColumn = 0;
        list.PictureOf = UnitThumb;
        list.RowHeight = 44;
        list.PictureSize = 36;
        list.IsHeader = item => item.Tag is Row row && row.Kind != RowKind.Unit;
        list.SelectedIndexChanged += (_, _) =>
        {
            if (!fillingList) ShowInspector();
        };
        list.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            ListViewHitTestInfo hit = list.HitTest(e.Location);
            if (hit.Item != null && !hit.Item.Selected)
            {
                list.SelectedItems.Clear();
                hit.Item.Selected = true;
            }
            ShowRowMenu(hit.Item?.Tag as Row, list.PointToScreen(e.Location));
        };
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                RemoveSelected();
            }
            else if (e.KeyCode == Keys.F2)
            {
                e.Handled = true;
                RenameSelectedGroup();
            }
        };

        statusLabel = Ui.Wrapping("", 640, gray: true);
        statusLabel.Dock = DockStyle.Bottom;

        picture = new PictureBox { Height = 64, Width = 64, SizeMode = PictureBoxSizeMode.Zoom };
        nameLabel = new Label { Height = 40, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = headerFont };
        var pictureRow = new Panel { Height = 64 };
        picture.Dock = DockStyle.Left;
        nameLabel.Dock = DockStyle.Fill;
        pictureRow.Controls.Add(nameLabel);
        pictureRow.Controls.Add(picture);

        metaLabel = new Label { Height = 20, AutoEllipsis = true };
        usedLabel = new Label { Height = 32, AutoEllipsis = true };
        aiButton = Ui.Button(L.T("Change AI"));
        aiButton.AutoSize = false;
        aiButton.Height = 30;
        aiButton.Click += (_, _) => ShowAiMenu(aiButton, PrimaryRow()?.Unit ?? "");
        tip.SetToolTip(aiButton, L.T("Choosing an AI turns the forms of this unit off. The list is the AIs made for it, then the generic ones."));
        aiNote = new Label { Height = 32, AutoEllipsis = true };
        Ui.SetRole(aiNote, TextRole.Muted);

        formsHost = new Panel { Height = 4 };
        formsHost.Resize += (_, _) =>
        {
            foreach (Control child in formsHost.Controls) child.Width = formsHost.Width;
        };
        addFormButton = Ui.Button(L.T("Duplicate with another formation"));
        addFormButton.AutoSize = false;
        addFormButton.Height = 30;
        addFormButton.Click += (_, _) =>
        {
            string unit = PrimaryRow()?.Unit ?? "";
            if (unit.Length > 0) ShowFormationMenu(addFormButton, unit, -1);
        };
        tip.SetToolTip(addFormButton, L.T("Adds another formation whose leader is this unit. A spawn then picks one of the forms, or keeps one of each when the minimum covers them."));
        ruleLabel = new Label { Height = 48 };

        amountBox = Number(WorldEnemyGroup.MaxCount);
        minimumBox = Number(SteambirdsShared.WorldBiomeMinimum.Max);
        waitBox = Number(SteambirdsShared.WorldBiomeMinimum.MaxWait);
        amountBox.ValueChanged += (_, _) => { if (!fillingInspector) CommitAmount(); };
        minimumBox.ValueChanged += (_, _) => { if (!fillingInspector) CommitMinimum(); };
        waitBox.ValueChanged += (_, _) => { if (!fillingInspector) CommitWait(); };
        frequencyBox = new NumberBox
        {
            Minimum = 0,
            Maximum = (decimal)SteambirdsShared.WorldEnemyFrequency.Max,
            DecimalPlaces = 2,
            Increment = 0.25m,
            Value = 1,
            Width = 84,
            Height = 26
        };
        frequencyBox.ValueChanged += (_, _) => { if (!fillingInspector) CommitFrequency(); };
        frequencyRow = NumberRow(L.T("Frequency"), frequencyBox, L.T("How often a spawn site picks this enemy. 1 is the normal chance, 0.25 a quarter as often, 3 three times as often, 0 never. Make weak enemies common and strong ones rare. A group is picked by the mean frequency of the enemies that start it (its leaders, or its solo enemies); inside a group each enemy is picked by its own frequency. The pieces of a formation are not listed: they come with their leader."));
        amountRow = NumberRow(L.T("Amount in this group"), amountBox, L.T("How many of this enemy the group creates each time. Random takes the amounts off and the group size comes from the Enemies tab."));
        minimumRow = NumberRow(L.T("Min in biome"), minimumBox, L.T("How many of this unit the biome keeps alive while a player is nearby. 0 means no minimum. City Ruins keeps 2 Five Star leaders and 2 trains."));
        waitRow = NumberRow(L.T("Wait time for spawn"), waitBox, L.T("Seconds after one dies before the next appears. 0 replaces it at once. A boss waits 120. The Five Star and the train wait 0."));

        openAiButton = Ui.Button(L.T("Load unit in the AI editor"), (_, _) => LoadInAiEditor());
        tip.SetToolTip(openAiButton, L.T("Goes to the Enemy AI tab with this enemy and its AI loaded, ready to edit and test. With a formation it opens the AI of the formation's leader. Picking another AI there sets it on this enemy in this biome."));
        openFormButton = Ui.Button(L.T("Open formation"), (_, _) => OpenFormation(null));
        tip.SetToolTip(openFormButton, L.T("Opens this formation in the Formation tab."));
        var actionRow = new FlowLayoutPanel { Height = 36, WrapContents = false, FlowDirection = FlowDirection.LeftToRight };
        actionRow.Controls.Add(openAiButton);
        actionRow.Controls.Add(openFormButton);

        groupNameBox = new ThemedTextBox { Height = 24 };
        groupNameBox.Leave += (_, _) => CommitGroupName();
        groupNameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            CommitGroupName();
        };
        var groupNameRow = Labeled(L.T("Group name:"), groupNameBox);
        soloBox = new ThemedCheckBox { Text = L.T("One enemy at a time (solo)"), Height = 28, AutoSize = true };
        soloBox.CheckedChanged += (_, _) => { if (!fillingInspector) CommitSolo(); };
        tip.SetToolTip(soloBox, L.T("A spawn site creates one enemy of this group, alone. Off: a leader and followers."));
        randomButton = Ui.Button(L.T("Random group"), (_, _) => RandomSelectedGroup());
        randomButton.AutoSize = false;
        randomButton.Height = 30;
        tip.SetToolTip(randomButton, L.T("Takes the amounts off the selected groups: they go back to a leader and a random number of members (the group size of world.json)."));

        hintLabel = new Label { Height = 72 };
        Ui.SetRole(hintLabel, TextRole.Muted);
        hintLabel.Text = L.T("Select an enemy or a group. Right click for the same actions as this panel. Delete removes the selection. F2 renames the group.");

        var formsTitle = new Label { Text = L.T("Forms"), Height = 22, TextAlign = ContentAlignment.BottomLeft, Font = headerFont };
        stack = new Panel { Location = new Point(0, 0) };
        inspectorBlocks.AddRange(new Control[]
        {
            hintLabel, pictureRow, metaLabel, usedLabel, aiButton, aiNote, formsTitle, formsHost, addFormButton, ruleLabel,
            amountRow, frequencyRow, minimumRow, waitRow, actionRow, groupNameRow, soloBox, randomButton
        });
        foreach (Control block in inspectorBlocks) stack.Controls.Add(block);

        inspectorBody = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        inspectorBody.Controls.Add(stack);
        inspectorBody.Resize += (_, _) => LayoutInspector();
        var inspectorCard = Ui.Framed(inspectorBody);
        inspectorCard.Dock = DockStyle.Right;
        inspectorCard.Width = 360;

        var addEnemy = Ui.Button(L.T("Add enemy..."), (_, _) => AddEnemies());
        var addGroup = Ui.Button(L.T("Add group"), (_, _) => AddGroup());
        tip.SetToolTip(addEnemy, L.T("Adds units of the game to a group of this biome, or to a new group."));
        tip.SetToolTip(addGroup, L.T("Adds an empty group. Add enemies to it, or right click it."));
        FlowLayoutPanel listButtons = Ui.WrapFlow(addEnemy, addGroup);
        listButtons.Dock = DockStyle.Top;

        var listBody = new Panel { Dock = DockStyle.Fill };
        listBody.Controls.Add(Ui.Framed(list));
        listBody.Controls.Add(listButtons);

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(listBody);
        body.Controls.Add(inspectorCard);

        Controls.Add(body);
        Controls.Add(statusLabel);
        Controls.Add(notice);
        Controls.Add(bar);

        AiReferences.Renamed += OnReferencesRenamed;
        WorldEnemyFiles.BiomeAiChanged += OnBiomeAiChanged;
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            if (!listsDirty && DefaultsStampNow() != defaultsStamp) LoadLists(true);
        };
        LoadLists(false);
    }

    private static FlowLayoutPanel Group(params Control[] controls)
    {
        FlowLayoutPanel group = Ui.Flow(controls);
        group.WrapContents = false;
        group.Margin = new Padding(0, 0, 8, 0);
        return group;
    }

    private static NumberBox Number(int maximum) => new NumberBox
    {
        Minimum = 0,
        Maximum = maximum,
        DecimalPlaces = 0,
        Value = 0,
        Width = 84,
        Height = 26
    };

    private Control NumberRow(string caption, NumberBox box, string tipText)
    {
        var row = new Panel { Height = 30 };
        var label = new Label { Text = caption, Dock = DockStyle.Left, Width = 160, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        box.Dock = DockStyle.Right;
        row.Controls.Add(label);
        row.Controls.Add(box);
        context.ToolTip.SetToolTip(label, tipText);
        context.ToolTip.SetToolTip(box, tipText);
        return row;
    }

    private static Control Labeled(string caption, Control field)
    {
        var row = new Panel { Height = 30 };
        var label = new Label { Text = caption, Dock = DockStyle.Left, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
        field.Dock = DockStyle.Fill;
        row.Controls.Add(field);
        row.Controls.Add(label);
        return row;
    }

    private void LayoutInspector()
    {
        if (layingOut || stack == null || inspectorBody == null) return;
        layingOut = true;
        try
        {
            int width = Math.Max(180, inspectorBody.ClientSize.Width - (inspectorBody.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            stack.Width = width;
            int y = 8;
            foreach (Control block in inspectorBlocks)
            {
                if (!block.Visible) continue;
                block.SetBounds(8, y, Math.Max(40, width - 16), block.Height);
                y += block.Height + 6;
            }
            stack.Height = y + 8;
        }
        finally
        {
            layingOut = false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            SaveLists();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            AiReferences.Renamed -= OnReferencesRenamed;
            WorldEnemyFiles.BiomeAiChanged -= OnBiomeAiChanged;
            headerFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private static DateTime DefaultsStampNow()
    {
        try
        {
            return File.Exists(WorldEnemyFiles.DefaultsPath) ? File.GetLastWriteTimeUtc(WorldEnemyFiles.DefaultsPath) : DateTime.MinValue;
        }
        catch (Exception)
        {
            return DateTime.MinValue;
        }
    }

    private WorldEnemyRegion? Current => regionBox.SelectedIndex >= 0 && regionBox.SelectedIndex < defaults.Count ? defaults[regionBox.SelectedIndex] : null;

    private WorldEnemyRegion? EditOf(WorldEnemyRegion region) => edits.TryGetValue(region.Key, out WorldEnemyRegion? edit) ? edit : null;

    private List<WorldEnemyGroup> EffectiveGroups(WorldEnemyRegion region) => EditOf(region)?.Groups ?? region.Groups ?? new List<WorldEnemyGroup>();

    private List<WorldEnemyGroup> Customize(WorldEnemyRegion region)
    {
        WorldEnemyRegion edit = EnsureEdit(region);
        edit.Groups ??= (region.Groups ?? new List<WorldEnemyGroup>()).Select(g => g.Copy()).ToList();
        return edit.Groups;
    }

    private WorldEnemyRegion EnsureEdit(WorldEnemyRegion region)
    {
        if (EditOf(region) is WorldEnemyRegion edit) return edit;
        edit = new WorldEnemyRegion { Key = region.Key };
        edits[region.Key] = edit;
        return edit;
    }

    private void LoadLists(bool keepRegion)
    {
        string? keep = keepRegion ? Current?.Key : null;
        defaultsStamp = DefaultsStampNow();
        string? error = null;
        List<WorldEnemyRegion>? loaded = WorldEnemyFiles.LoadDefaults(out error);
        defaults = loaded ?? new List<WorldEnemyRegion>();
        try
        {
            edits = WorldEnemyFiles.LoadEdits();
        }
        catch (Exception e)
        {
            edits = new Dictionary<string, WorldEnemyRegion>(StringComparer.OrdinalIgnoreCase);
            error = L.F("Could not read {0}: {1}", WorldEnemyFiles.EditsFileName, e.Message);
        }
        listsDirty = false;

        fillingRegion = true;
        regionBox.Items.Clear();
        foreach (WorldEnemyRegion region in defaults)
            regionBox.Items.Add((region.Zone.Length > 0 ? region.Zone : region.Key) + "  (" + region.Key + ", " + L.F("tier {0}", region.Tier) + ")");
        int index = keep == null ? 0 : Math.Max(0, defaults.FindIndex(r => r.Key.Equals(keep, StringComparison.OrdinalIgnoreCase)));
        if (defaults.Count > 0) regionBox.SelectedIndex = index;
        fillingRegion = false;
        if (defaults.Count == 0)
        {
            list.Items.Clear();
            bossBox.Items.Clear();
            bossBox.Text = "";
            Ui.SetStatus(statusLabel, error ?? "", TextRole.Warn);
            ShowInspector();
            UpdateSaveButtons();
            return;
        }
        ShowRegion();
    }

    private void ShowRegion()
    {
        WorldEnemyRegion? region = Current;
        if (region == null) return;
        fillingRegion = true;
        bossBox.Items.Clear();
        foreach (string choice in region.BossChoices) bossBox.Items.Add(choice);
        string boss = EditOf(region)?.Boss ?? "";
        bossBox.Text = boss.Length > 0 ? boss : region.Boss;
        fillingRegion = false;
        Fill();
    }

    private void Fill()
    {
        WorldEnemyRegion? region = Current;
        if (region == null) return;
        if (DropAiWhereFormationWins(region)) listsDirty = true;
        string filter = filterBox.Text.Trim();
        HashSet<string> selected = new HashSet<string>(SelectedRows().Select(KeyOf), StringComparer.Ordinal);

        fillingList = true;
        list.BeginUpdate();
        list.Items.Clear();
        AddKept(region, filter);
        AddGroups(region, filter);
        foreach (ListViewItem item in list.Items)
        {
            if (item.Tag is Row row && selected.Contains(KeyOf(row))) item.Selected = true;
        }
        if (list.SelectedItems.Count == 0 && list.Items.Count > 0)
        {
            foreach (ListViewItem item in list.Items)
            {
                if (item.Tag is Row row && row.Kind == RowKind.Unit)
                {
                    item.Selected = true;
                    break;
                }
            }
        }
        list.EndUpdate();
        fillingList = false;

        WorldEnemyRegion? edit = EditOf(region);
        string state = edit?.Groups != null
            ? L.T("The list of this biome is yours (changed from the game's).")
            : L.T("This biome uses the game's own list.");
        if (listsDirty) state += " " + L.T("Not saved yet.");
        List<WorldEnemyGroup> groups = EffectiveGroups(region);
        int total = groups.Sum(g => g.Leaders.Count + g.Members.Count);
        string counts = L.F("{0} group(s), {1} enemy entries.", groups.Count, total);
        if (filter.Length > 0 && !list.Items.Cast<ListViewItem>().Any(item => item.Tag is Row row && row.Kind == RowKind.Unit))
            counts = L.T("No enemies match this filter.") + "  " + counts;
        Ui.SetStatus(statusLabel, state + "  " + counts, listsDirty ? TextRole.Warn : TextRole.Muted);
        UpdateSaveButtons();
        ShowInspector();
    }

    private void AddKept(WorldEnemyRegion region, string filter)
    {
        List<WorldBossGroup> bosses = region.Bosses.Count > 0
            ? region.Bosses.ToList()
            : region.BossChoices.Select(name => new WorldBossGroup { Name = name }).ToList();
        string chosen = ChosenBoss(region);
        if (chosen.Length > 0 && !bosses.Any(b => b.Name.Equals(chosen, StringComparison.OrdinalIgnoreCase)))
            bosses.Add(new WorldBossGroup { Name = chosen });

        var rows = new List<ListViewItem>();
        foreach (WorldBossGroup boss in bosses)
        {
            if (boss.Name.Length == 0) continue;
            bool bossMatch = Matches(filter, boss.Name, region);
            bool partMatch = boss.Parts.Any(part => Matches(filter, part, region));
            if (filter.Length > 0 && !bossMatch && !partMatch) continue;
            rows.Add(UnitItem(region, new Row { Kind = RowKind.Unit, Unit = boss.Name, Leader = true, Boss = true }, L.T("Boss"), ""));
            HashSet<string> bossPieces = SteambirdsShared.WorldFormationPieces.Of(new[] { boss.Name }, Array.Empty<string>(), unit => FormationsOfUnit(region, unit));
            foreach (string part in boss.Parts.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (bossPieces.Contains(part)) continue;
                if (filter.Length > 0 && !bossMatch && !Matches(filter, part, region)) continue;
                var row = UnitItem(region, new Row { Kind = RowKind.Unit, Unit = part, Part = true }, L.T("Part"), "");
                row.IndentCount = 2;
                rows.Add(row);
            }
        }
        foreach (string unit in KeptUnits(region))
        {
            if (bosses.Any(b => b.Name.Equals(unit, StringComparison.OrdinalIgnoreCase))) continue;
            if (filter.Length > 0 && !Matches(filter, unit, region)) continue;
            rows.Add(UnitItem(region, new Row { Kind = RowKind.Unit, Unit = unit, Leader = true }, L.T("Kept"), ""));
        }
        if (rows.Count == 0) return;
        list.Items.Add(Header(L.T("Kept in this biome"), "kept"));
        foreach (ListViewItem item in rows)
        {
            if (item.IndentCount == 0) item.IndentCount = 1;
            list.Items.Add(item);
        }
    }

    private void AddGroups(WorldEnemyRegion region, string filter)
    {
        List<WorldEnemyGroup> groups = EffectiveGroups(region);
        string[] chances = GroupChances(region, groups);
        var blocks = new List<List<ListViewItem>>();
        for (int g = 0; g < groups.Count; g++)
        {
            WorldEnemyGroup group = groups[g];
            // The pieces of a formation come with their leader: they are not listed (unless the host gave them an amount of their own).
            HashSet<string> pieces = PiecesOfGroup(region, group);
            bool Hidden(string unit) => pieces.Contains(unit) && !(group.Counts != null && group.Counts.Keys.Any(k => k.Equals(unit, StringComparison.OrdinalIgnoreCase)));
            bool nameMatch = filter.Length == 0 || GroupName(group, g).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
            var units = new List<ListViewItem>();
            if (group.Leaders.Count == 0 && group.Members.Count == 0)
            {
                if (!nameMatch && filter.Length > 0) continue;
            }
            else
            {
                foreach (string leader in group.Leaders)
                {
                    if (Hidden(leader)) continue;
                    if (!nameMatch && !Matches(filter, leader, region)) continue;
                    var item = UnitItem(region, new Row { Kind = RowKind.Unit, Group = g, Unit = leader, Leader = true }, L.T("Leader"), CountText(group, leader));
                    item.IndentCount = 1;
                    units.Add(item);
                }
                foreach (string member in group.Members)
                {
                    if (Hidden(member)) continue;
                    if (!nameMatch && !Matches(filter, member, region)) continue;
                    var item = UnitItem(region, new Row { Kind = RowKind.Unit, Group = g, Unit = member, Leader = false }, group.Solo ? L.T("Alone") : L.T("Follower"), CountText(group, member));
                    item.IndentCount = 1;
                    units.Add(item);
                }
                if (units.Count == 0) continue;
            }
            string title = GroupName(group, g);
            if (group.Solo) title += "   ·   " + L.T("one enemy at a time");
            else title += "   ·   " + L.T("leader and followers");
            var header = Header(title, "group");
            header.Tag = new Row { Kind = RowKind.Group, Group = g };
            header.SubItems[1].Text = L.T("Group");
            header.SubItems[3].Text = (group.Leaders.Concat(group.Members).Count(unit => !Hidden(unit))).ToString();
            header.SubItems[5].Text = chances[g];
            var block = new List<ListViewItem> { header };
            block.AddRange(units);
            blocks.Add(block);
        }
        if (blocks.Count == 0 && filter.Length > 0) return;
        list.Items.Add(Header(L.T("Spawn groups"), "groups"));
        if (blocks.Count == 0)
        {
            var empty = Header(L.T("No groups yet. Add an enemy or a group."), "empty");
            empty.Font = Font;
            list.Items.Add(empty);
            return;
        }
        foreach (List<ListViewItem> block in blocks)
        {
            foreach (ListViewItem item in block) list.Items.Add(item);
        }
    }

    private ListViewItem Header(string text, string section)
    {
        var item = new ListViewItem(text) { Tag = new Row { Kind = RowKind.Section, Section = section }, Font = headerFont };
        item.SubItems.Add("");
        item.SubItems.Add("");
        item.SubItems.Add("");
        item.SubItems.Add("");
        item.SubItems.Add("");
        return item;
    }

    private ListViewItem UnitItem(WorldEnemyRegion region, Row row, string role, string amount)
    {
        string gameName = EditorAssets.UnitDisplayName(row.Unit);
        string shown = row.Unit + (gameName.Length > 0 && !gameName.Equals(row.Unit, StringComparison.OrdinalIgnoreCase) ? "  (" + gameName + ")" : "");
        var item = new ListViewItem(shown) { Tag = row };
        item.SubItems.Add(role);
        item.SubItems.Add(FormationText(region, row.Unit));
        item.SubItems.Add(amount);
        item.SubItems.Add(MinimumText(region, row.Unit));
        item.SubItems.Add(row.Group >= 0 && !row.Part && !row.Boss ? FrequencyText(region, row.Unit) : "");
        return item;
    }

    private static Image? UnitThumb(ListViewItem item, int size)
    {
        if (!EditorAssets.Current.HasPictures) return null;
        string unit = item.Tag is Row row ? row.Unit : "";
        if (unit.Length == 0) return null;
        return EditorAssets.Current.PictureOfUnit(unit)?.Thumb(size) ?? AssetPicture.Placeholder(size);
    }

    private bool Matches(string filter, string unit, WorldEnemyRegion region)
    {
        if (filter.Length == 0) return true;
        if (unit.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        string game = EditorAssets.UnitDisplayName(unit);
        if (game.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return ShownForms(region, unit).Any(id => id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    private IEnumerable<string> KeptUnits(WorldEnemyRegion region)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string unit, int count) in SteambirdsShared.WorldBiomeMinimum.BuiltInOf(region.Key))
        {
            if (count > 0 && seen.Add(unit)) yield return unit;
        }
        foreach (string name in region.BossChoices)
        {
            if (name.Length > 0 && seen.Add(name)) yield return name;
        }
        string chosen = ChosenBoss(region);
        if (chosen.Length > 0 && seen.Add(chosen)) yield return chosen;
        if (EditOf(region)?.Minimum != null)
        {
            foreach (KeyValuePair<string, int> pair in EditOf(region)!.Minimum!)
            {
                if (pair.Value > 0 && seen.Add(pair.Key)) yield return pair.Key;
            }
        }
    }

    private void ShowInspector()
    {
        Row? row = PrimaryRow();
        WorldEnemyRegion? region = Current;
        bool unit = row != null && row.Kind == RowKind.Unit && region != null && row.Unit.Length > 0;
        bool group = row != null && row.Kind == RowKind.Group && region != null && row.Group >= 0;
        hintLabel.Visible = !unit && !group;
        picture.Parent!.Visible = unit;
        metaLabel.Visible = unit;
        usedLabel.Visible = unit;
        aiButton.Visible = unit;
        aiNote.Visible = unit;
        inspectorBlocks.First(block => block is Label label && label.Text == L.T("Forms")).Visible = unit;
        formsHost.Visible = unit;
        addFormButton.Visible = unit;
        ruleLabel.Visible = unit;
        amountRow.Visible = unit && row!.Group >= 0;
        minimumRow.Visible = unit;
        frequencyRow.Visible = unit && row!.Group >= 0 && !row.Part && !row.Boss;
        waitRow.Visible = unit;
        openAiButton.Parent!.Visible = unit;
        groupNameBox.Parent!.Visible = group;
        soloBox.Visible = group;
        randomButton.Visible = group;

        fillingInspector = true;
        try
        {
            if (unit)
            {
                string name = row!.Unit;
                Image? thumb = EditorAssets.Current.HasPictures ? EditorAssets.Current.PictureOfUnit(name)?.Thumb(64) : null;
                picture.Image = thumb ?? (EditorAssets.Current.HasPictures ? AssetPicture.Placeholder(64) : null);
                string game = EditorAssets.UnitDisplayName(name);
                nameLabel.Text = game.Length > 0 && !game.Equals(name, StringComparison.OrdinalIgnoreCase) ? name + "\n" + game : name;
                GameUnit? catalog = EditorAssets.Current.Units.TryGetValue(name, out GameUnit? found) ? found : null;
                metaLabel.Text = catalog == null ? "" : L.F("Tier {0}    Health {1}", catalog.Tier, catalog.MaxHealth.ToString("0"));
                usedLabel.Text = UsedIn(region!, name);
                List<string> forms = ShownForms(region!, name);
                aiButton.Text = AiLabel(region!, name);
                aiNote.Text = forms.Count > 0 && !TurnedOff(forms)
                    ? L.T("Choosing an AI turns the forms of this unit off.")
                    : L.T("No form is set, so this AI runs. A form replaces it.");
                RebuildForms(region!, name, forms);
                ruleLabel.Text = RuleText(region!, name, forms);
                ruleLabel.Visible = ruleLabel.Text.Length > 0;
                addFormButton.Enabled = FormationsLedBy(name).Any(id => !forms.Any(have => have.Equals(id, StringComparison.OrdinalIgnoreCase)));
                if (row.Group >= 0)
                {
                    List<WorldEnemyGroup> groups = EffectiveGroups(region!);
                    int amount = row.Group < groups.Count && groups[row.Group].Counts != null ? groups[row.Group].CountOf(name) : 1;
                    amountBox.Value = Math.Clamp(amount, 0, WorldEnemyGroup.MaxCount);
                }
                frequencyBox.Value = (decimal)SteambirdsShared.WorldEnemyFrequency.Of(EditOf(region!)?.Frequency, name);
                bool boss = BossOfBiome(region!, name);
                minimumBox.Value = SteambirdsShared.WorldBiomeMinimum.Resolve(region!.Key, name, EditOf(region)?.Minimum, boss);
                waitBox.Value = SteambirdsShared.WorldBiomeMinimum.ResolveWait(name, EditOf(region)?.Wait, boss);
                openAiButton.Enabled = EnemyAiEditors.Available;
                string openId = forms.Count > 0 ? forms[0] : "";
                openFormButton.Enabled = openId.Length > 0 && !TurnedOff(forms) && context.OpenFormationTab != null;
                openFormButton.Tag = openId;
            }
            if (group)
            {
                List<WorldEnemyGroup> groups = EffectiveGroups(region!);
                if (row!.Group < groups.Count)
                {
                    WorldEnemyGroup entry = groups[row.Group];
                    groupNameBox.Text = GroupName(entry, row.Group);
                    soloBox.Checked = entry.Solo;
                    randomButton.Enabled = entry.Counts != null;
                }
            }
        }
        finally
        {
            fillingInspector = false;
        }
        LayoutInspector();
    }

    private void RebuildForms(WorldEnemyRegion region, string unit, List<string> forms)
    {
        while (formsHost.Controls.Count > 0)
        {
            Control child = formsHost.Controls[0];
            formsHost.Controls.RemoveAt(0);
            child.Dispose();
        }
        for (int i = 0; i < forms.Count; i++)
        {
            int index = i;
            string id = forms[i];
            var row = new Panel { Height = 30, Top = i * 30, Width = Math.Max(40, formsHost.Width) };
            var label = new Label { Text = id, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            var change = Small(L.T("Change"), (_, _) => ShowFormationMenu(row, unit, index));
            var open = Small(L.T("Open"), (_, _) => OpenFormation(id));
            var remove = Small(L.T("Remove"), (_, _) => RemoveForm(unit, index));
            context.ToolTip.SetToolTip(change, L.T("Picks another formation whose leader is this unit."));
            context.ToolTip.SetToolTip(open, L.T("Opens this formation in the Formation tab."));
            context.ToolTip.SetToolTip(remove, L.T("Takes this form off the unit. The last stored form goes back to the game's forms."));
            remove.Enabled = forms.Count > 1 || HostForms(region, unit) != null;
            open.Enabled = context.OpenFormationTab != null && !FormationLibrary.IsNoFormation(id);
            row.Controls.Add(label);
            row.Controls.Add(change);
            row.Controls.Add(open);
            row.Controls.Add(remove);
            formsHost.Controls.Add(row);
        }
        formsHost.Height = Math.Max(4, forms.Count * 30);
    }

    private static ThemedButton Small(string text, EventHandler onClick)
    {
        ThemedButton button = Ui.Quiet(text, onClick);
        button.Compact = true;
        button.Dock = DockStyle.Right;
        button.Margin = new Padding(2, 2, 0, 2);
        return button;
    }

    private string UsedIn(WorldEnemyRegion region, string unit)
    {
        var names = new List<string>();
        List<WorldEnemyGroup> groups = EffectiveGroups(region);
        for (int i = 0; i < groups.Count; i++)
        {
            WorldEnemyGroup group = groups[i];
            if (group.Leaders.Any(n => n.Equals(unit, StringComparison.OrdinalIgnoreCase)) ||
                group.Members.Any(n => n.Equals(unit, StringComparison.OrdinalIgnoreCase)))
                names.Add(GroupName(group, i));
        }
        if (names.Count == 0) return L.T("Not in a spawn group.");
        return L.F("In groups: {0}", string.Join(", ", names));
    }

    private string RuleText(WorldEnemyRegion region, string unit, List<string> forms)
    {
        if (forms.Count < 2) return forms.Count == 1 ? "" : L.T("No form of its own. It is born with the formation bound to it, or with none.");
        int minimum = SteambirdsShared.WorldBiomeMinimum.Resolve(region.Key, unit, EditOf(region)?.Minimum, BossOfBiome(region, unit));
        if (SteambirdsShared.WorldFormationVariants.KeepsOneOfEach(minimum, forms.Count))
            return L.T("The minimum covers every form, so the biome keeps one of each.");
        return L.T("Each spawn picks one of these at random.");
    }

    private void UpdateSaveButtons()
    {
        unsavedPill.Visible = listsDirty;
        saveButton.Enabled = listsDirty;
        undoButton.Enabled = listsDirty;
    }

    private Row? PrimaryRow()
    {
        Row? unit = null;
        Row? group = null;
        foreach (Row row in SelectedRows())
        {
            if (row.Kind == RowKind.Unit && unit == null) unit = row;
            if (row.Kind == RowKind.Group && group == null) group = row;
        }
        return unit ?? group;
    }

    private IEnumerable<Row> SelectedRows()
    {
        foreach (ListViewItem item in list.SelectedItems)
        {
            if (item.Tag is Row row) yield return row;
        }
    }

    private static string KeyOf(Row row) => row.Kind + "|" + row.Section + "|" + row.Group + "|" + row.Unit + "|" + row.Leader + "|" + row.Part;

    private static string GroupName(WorldEnemyGroup group, int index) => group.Name.Length > 0 ? group.Name : L.F("group {0}", index + 1);

    private static string CountText(WorldEnemyGroup group, string unit) => group.Counts == null ? L.T("random") : group.CountOf(unit).ToString();
}
