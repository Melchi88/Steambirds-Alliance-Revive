using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// Settings > Units, two ways of looking at the same files:
//   Units     every unit of the game: where it comes from (server\unit-origins.json, UnitOriginsFile), which AI and formation
//             were made for it and who made them.
//   AI files  every AI, formation and behavior of server\ai: who made it, whether it is finished, which units it is for.
// The filters on top count and pick by who made it; the panel on the right shows the selected line and holds what can be done
// with it (several lines can be selected). The unit pickers of the launcher list under "Dungeons > <dungeon>", "World > <biome>",
// "Generic" and the leftover categories exactly the units assigned here.
//
// A change is saved at once. Without unit-origins.json the pickers list what the maps and the world lists use, so the first change
// builds the file from them (Fill from maps and world lists) before it applies the change: nothing disappears from a picker just
// because one unit was assigned.
//
// UnitOriginsPage.Units.cs and .Files.cs are the two lists, .Details.cs the panel on the right, .Actions.cs what changes files.
internal sealed partial class UnitOriginsPage : UserControl
{
    private const int ViewUnits = 0;
    private const int ViewFiles = 1;

    private readonly LauncherContext context;
    private readonly SegmentedSwitch viewSwitch;
    private readonly ThemedTextBox searchBox;
    private readonly ThemedComboBox placeBox;
    private readonly ThemedComboBox roleBox;
    private readonly ThemedComboBox typeBox;
    private readonly ThemedCheckBox armedOnly;
    private readonly ThemedCheckBox unfinishedOnly;
    private readonly ThemedComboBox defaultAiBox;
    private readonly Control defaultAiRow;
    private readonly Panel header;
    private readonly FlowLayoutPanel headerLeft;
    private readonly FlowLayoutPanel headerRight;
    private readonly FilterPills pills;
    private readonly NoticeStrip notice;
    private readonly SplitContainer split;
    private readonly Card unitFrame;
    private readonly Card fileFrame;
    private readonly Label status;
    private readonly Label hint;

    private UnitOriginsFile? file;
    private string fileError = "";
    private AiCreditIndex credits = new AiCreditIndex();
    private List<UnitPlace> dungeons = new List<UnitPlace>();
    private List<UnitPlace> biomes = new List<UnitPlace>();
    private bool loading;

    public UnitOriginsPage(LauncherContext context)
    {
        this.context = context;
        Dock = DockStyle.Fill;

        viewSwitch = new SegmentedSwitch(L.T("Units"), L.T("AI files"))
        {
            SelectedIndex = LayoutMemory.Get("units.view", ViewUnits),
            Margin = new Padding(3, 3, 12, 3),
            Tips = new[]
            {
                L.T("One line per unit of the game: where it comes from and who made its AI."),
                L.T("One line per AI, formation and behavior file: who made it and whether it is finished.")
            }
        };
        viewSwitch.SelectedIndexChanged += () =>
        {
            LayoutMemory.Set("units.view", viewSwitch.SelectedIndex);
            ApplyFilters();
        };

        searchBox = new ThemedTextBox { Width = LogicalToDeviceUnits(200), Margin = new Padding(3, 5, 8, 3) };
        searchBox.TextChanged += (_, _) => ApplyFilters();
        searchBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Escape) return;
            searchBox.Clear();
            e.Handled = e.SuppressKeyPress = true;
        };
        placeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(230), Margin = new Padding(3, 4, 8, 3) };
        placeBox.SelectedIndexChanged += (_, _) => ApplyFilters();
        roleBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(130), Margin = new Padding(3, 4, 8, 3) };
        FillRoleBox();
        roleBox.SelectedIndexChanged += (_, _) => ApplyFilters();
        typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(160), Margin = new Padding(3, 4, 8, 3) };
        typeBox.Items.AddRange(new object[] { L.T("All types"), L.T("AIs"), L.T("Formations"), L.T("Behaviors") });
        typeBox.SelectedIndex = 0;
        typeBox.SelectedIndexChanged += (_, _) => ApplyFilters();
        armedOnly = new ThemedCheckBox { Text = L.T("Armed only"), Margin = new Padding(3, 6, 10, 3) };
        armedOnly.CheckedChanged += (_, _) => ApplyFilters();
        unfinishedOnly = new ThemedCheckBox { Text = L.T("Unfinished only"), Margin = new Padding(3, 6, 10, 3) };
        unfinishedOnly.CheckedChanged += (_, _) => ApplyFilters();

        defaultAiBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(180), Margin = new Padding(3, 4, 3, 3) };
        defaultAiBox.SelectedIndexChanged += (_, _) => SaveDefaultAi();
        defaultAiRow = Ui.Flow(Ui.Note(L.T("Default AI:")), defaultAiBox,
            Ui.Help(L.T("The AI a unit runs when nothing more specific names one. A dungeon type with an empty AI, a summon with no AI, the Combat Sim and a unit spawned by name use it. A map, a biome row, a formation or an AI made for the unit still wins. The open world keeps its own picks in Server > Open world > Enemies of each biome; this AI is only the last fallback there, after the formation and the AI made for the unit."),
                L.T("Default AI")));

        ThemedButton options = Ui.Button(L.T("Options"));
        options.Click += (_, _) => ShowOptions(options);
        ThemedButton help = Ui.Button(L.T("Help"), (_, _) => ShowHelp());
        help.Tip = L.T("Opens the help of this page (F1).");

        Label searchLabel = Ui.Note(L.T("Find:"));
        headerLeft = Ui.WrapFlow(viewSwitch, searchLabel, searchBox, placeBox, roleBox, typeBox, armedOnly, unfinishedOnly);
        headerLeft.AutoSize = false;
        headerLeft.Dock = DockStyle.Fill;
        headerRight = Ui.Flow(defaultAiRow, options, help);
        headerRight.Dock = DockStyle.Right;
        header = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(36) };
        header.Controls.Add(headerLeft);
        header.Controls.Add(headerRight);
        header.SizeChanged += (_, _) => FitHeader();

        pills = new FilterPills { Dock = DockStyle.Top };
        pills.SelectedChanged += () => ApplyFilters();

        notice = new NoticeStrip();

        BuildUnitGrid();
        BuildFileGrid();
        unitFrame = Ui.Framed(units.View);
        fileFrame = Ui.Framed(files.View);

        split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, SplitterWidth = 6 };
        split.Panel1.Controls.Add(unitFrame);
        split.Panel1.Controls.Add(fileFrame);
        split.Panel2.Controls.Add(BuildDetails());
        split.SizeChanged += (_, _) => BindSplit();

        status = Ui.Note("");
        status.Anchor = AnchorStyles.Left;
        hint = Ui.Note("");
        hint.Anchor = AnchorStyles.Right;
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(30), ColumnCount = 2, RowCount = 1 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(hint, 1, 0);

        Controls.Add(split);
        Controls.Add(footer);
        Controls.Add(pills);
        Controls.Add(header);
        Controls.Add(notice);

        VisibleChanged += (_, _) => { if (Visible) Reload(); };
        Reload();
        SetUpHelp();
    }

    // The filters wrap onto a second row on a narrow window; the header is as tall as they need.
    private void FitHeader()
    {
        int room = header.ClientSize.Width - headerRight.Width;
        if (room <= 0) return;
        int height = Math.Max(headerLeft.GetPreferredSize(new Size(room, 0)).Height, headerRight.PreferredSize.Height);
        if (header.Height != height) header.Height = height;
    }

    private bool splitBound;

    // The splitter gets its limits once the page has its real size, then the width the user left (LayoutMemory).
    private void BindSplit()
    {
        if (splitBound || split.Width < LogicalToDeviceUnits(640)) return;
        splitBound = true;
        try
        {
            split.Panel1MinSize = LogicalToDeviceUnits(360);
            split.Panel2MinSize = LogicalToDeviceUnits(260);
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // Too narrow for those limits: the panels keep the default ones.
        }
        // 340 where there is room, narrower in a small window so the list keeps most of it.
        LayoutMemory.Bind(split, "units.details", () => Math.Clamp(split.Width * 96 / split.DeviceDpi * 29 / 100, 260, 340), true);
    }

    // The help of this page (the Help button, and F1 while the page or Settings has the focus and this page is showing).
    public void ShowHelp()
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "units", L.T("Help: Units"), UnitOriginsHelp.Topics, 0);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F1)
        {
            ShowHelp();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F))
        {
            searchBox.Focus();
            searchBox.SelectAll();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    private bool UnitsView => viewSwitch.SelectedIndex == ViewUnits;

    // ------------------------------------------------------------------ load

    // Reads every file again, then shows what the filters keep.
    private void Reload()
    {
        loading = true;
        try
        {
            file = UnitOriginsFile.TryLoad(out fileError);
            dungeons = UnitOriginsFile.DungeonPlaces();
            biomes = UnitOriginsFile.BiomePlaces();
            credits = AiCreditIndex.Load(LauncherPaths.AiFolder);
            ReadAiLadders();
            FillPlaceBox();
            FillDefaultAiBox();
            if (fileError.Length > 0)
                notice.Set(L.F("{0} cannot be read ({1}): the unit pickers list what the maps and the world lists use. Fix the file, or make a new one with Fill from maps and world lists.", UnitOriginsFile.FileName, fileError), TextRole.Bad);
            else if (file == null)
                notice.Set(L.F("{0} does not exist yet: the unit pickers list what the maps and the world lists use. The first change here (or Fill from maps and world lists) makes it.", UnitOriginsFile.FileName), TextRole.Warn);
            else
                notice.Clear();
            ReadUnitRows();
        }
        finally
        {
            loading = false;
        }
        ApplyFilters();
    }

    private void FillPlaceBox()
    {
        int keep = placeBox.SelectedIndex;
        placeBox.Items.Clear();
        placeBox.Items.Add(L.T("All places"));
        placeBox.Items.Add(L.T("With an origin"));
        placeBox.Items.Add(L.T("Units with no origin"));
        placeBox.Items.Add(L.T("Generic units"));
        foreach (UnitPlace d in dungeons) placeBox.Items.Add(L.T("Dungeon:") + " " + d.Label);
        foreach (UnitPlace b in biomes) placeBox.Items.Add(L.T("World:") + " " + b.Label);
        foreach (SteambirdsShared.UnitLeftoverCategories.Category category in SteambirdsShared.UnitLeftoverCategories.All)
            placeBox.Items.Add(L.T("Category:") + " " + L.T(category.Label));
        placeBox.SelectedIndex = keep >= 0 && keep < placeBox.Items.Count ? keep : 0;
    }

    private void FillDefaultAiBox()
    {
        string current = file?.DefaultAi ?? SteambirdsShared.DefaultUnitAi.Current;
        defaultAiBox.Items.Clear();
        foreach (string id in GenericAiIds()) defaultAiBox.Items.Add(id);
        if (current.Length > 0 && !defaultAiBox.Items.Contains(current)) defaultAiBox.Items.Insert(0, current);
        int index = defaultAiBox.Items.IndexOf(current);
        defaultAiBox.SelectedIndex = index >= 0 ? index : (defaultAiBox.Items.Count > 0 ? 0 : -1);
    }

    private static IEnumerable<string> GenericAiIds() =>
        UnitLists.BrainIds().Where(id => id.StartsWith("generic_", StringComparison.OrdinalIgnoreCase));

    private string PageDefaultAi => file?.DefaultAi ?? SteambirdsShared.DefaultUnitAi.Current;

    // ------------------------------------------------------------------ filters

    // What the search, the lists and the checks on top keep; the pills count inside that and pick by who made it.
    private void ApplyFilters()
    {
        if (loading) return;
        bool unitsView = UnitsView;
        // One by one, left to right: WinForms orders a control first shown late by when it is shown, so a chain (which runs right to
        // left) swapped the place and role lists on a page that opened on "AI files".
        placeBox.Visible = unitsView;
        roleBox.Visible = unitsView;
        armedOnly.Visible = unitsView;
        defaultAiRow.Visible = unitsView;
        typeBox.Visible = !unitsView;
        unitFrame.Visible = unitsView;
        fileFrame.Visible = !unitsView;
        FitHeader();
        if (unitsView) ShowUnits();
        else ShowFiles();
        ShowStatus();
        ShowDetails();
    }

    private static readonly CreditKind[] KindsInOrder = { CreditKind.Hand, CreditKind.Assisted, CreditKind.Original, CreditKind.Batch, CreditKind.Unsaid };

    private FilterPills.Pill KindPill(CreditKind kind, int count) =>
        new FilterPills.Pill(kind.ToString(), CreditLook.Label(kind), count, () => CreditLook.ColorOf(kind), CreditLook.Explanation(kind));

    private bool PillKeeps(Func<CreditKind, bool> has) =>
        !Enum.TryParse(pills.SelectedId, out CreditKind kind) || has(kind);

    private void ShowStatus()
    {
        if (UnitsView)
        {
            int assigned = file == null ? 0 : unitRows.Count(u => file.IsAssigned(u.Unit));
            status.Text = L.F("{0} of {1} units · {2} selected · {3} have an origin", units.Rows.Count, unitRows.Count, units.Selected().Count, assigned);
            hint.Text = L.T("Double-click: edit where it comes from. Right-click: more.");
        }
        else
        {
            status.Text = L.F("{0} of {1} files · {2} selected · {3} not finished", files.Rows.Count, credits.Files.Count, files.Selected().Count, credits.Files.Count(f => !f.Ready));
            hint.Text = L.T("Double-click: open in its editor. Right-click: more.");
        }
    }

    // ------------------------------------------------------------------ options

    private void ShowOptions(Control anchor)
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        void Switch(string text, bool on, Action<UnitOriginsFile, bool> change)
        {
            var item = new ToolStripMenuItem(text) { Checked = on };
            item.Click += (_, _) => Later(() => SaveOption(f => change(f, !on)));
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripMenuItem(L.T("Folders shown in the unit pickers")) { Enabled = false });
        Switch(L.T("All game units"), file?.ShowAllGameUnits ?? true, (f, on) => f.ShowAllGameUnits = on);
        Switch(L.T("Generic"), file?.ShowGeneric ?? true, (f, on) => f.ShowGeneric = on);
        Switch(L.T("Leftover categories"), file?.ShowUnassigned ?? true, (f, on) => f.ShowUnassigned = on);
        menu.Items.Add(new ToolStripSeparator());
        var fill = new ToolStripMenuItem(L.T("Fill from maps and world lists"), null, (_, _) => Later(FillFromProject))
        {
            ToolTipText = L.T("Adds what the project already uses (the units of the dungeon maps, the biomes and the event bosses). It never takes anything away.")
        };
        menu.Items.Add(fill);
        menu.Items.Add(L.T("Reload from disk"), null, (_, _) => Later(Reload));
        menu.Items.Add(L.T("Copy the list shown (for a spreadsheet)"), null, (_, _) => CopyList());
        menu.Items.Add(L.T("Open unit-origins.json"), null, (_, _) => Ui.OpenFile(FindForm(), UnitOriginsFile.FilePath)).Enabled = file != null;
        menu.ShowItemToolTips = true;
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void CopyList()
    {
        string text = UnitsView ? units.AsText() : files.AsText();
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            Ui.ShowError(FindForm(), L.F("Could not copy the list: {0}", e.Message));
        }
    }

    // Runs after the click or the choice is over: what it does rebuilds the panel that holds the control that asked.
    private void Later(Action action)
    {
        if (IsHandleCreated) BeginInvoke(action);
        else action();
    }
}
