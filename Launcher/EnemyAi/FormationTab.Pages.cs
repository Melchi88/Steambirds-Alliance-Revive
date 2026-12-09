using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The editor tabs of the Formation tab: Leader and settings (sections Leader, Formation, About), Members, Links, Points and Phase
// summons. Members, Links and Points are a list with the shared list toolbar over the fields of the selected row; the split between
// them is kept between sessions. What each tab is for is in its "?" button.
internal sealed partial class FormationTab
{
    private ThemedTabControl tabs = null!;
    private readonly ThemedTextBox descriptionBox = new ThemedTextBox();
    private readonly UnitTreeBox leaderUnit = new UnitTreeBox(UnitPickKind.GameUnit);
    private readonly ThemedComboBox leaderAi = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly NumberBox spacing = FormationFields.Number(1.7m, 0.4m, 20m, 0.1m);
    private readonly ThemedCheckBox bindToUnit = new ThemedCheckBox { AutoSize = true };
    private ThemedButton openLeaderButton = null!;
    private CollapsibleSection leaderSection = null!;
    private CollapsibleSection settingsSection = null!;
    private CollapsibleSection aboutSection = null!;
    private readonly ListBox members = new ListBox();
    private readonly ListBox links = new ListBox();
    private readonly ListBox pointList = new ListBox();
    private ListToolbar memberTools = null!;
    private ListToolbar linkTools = null!;
    private ListToolbar pointTools = null!;
    private ThemedButton repeatButton = null!;
    private ThemedButton createAiButton = null!;
    private MemberEditor memberEditor = null!;
    private LinkEditor linkEditor = null!;
    private PointEditor pointEditor = null!;
    private readonly NumberBox polygonCount = FormationFields.Number(5, 3, 16, 1);
    private readonly NumberBox polygonRadius = FormationFields.Number(6, 1, 40, 0.5m);

    private Control BuildPages()
    {
        memberEditor = new MemberEditor(context.ToolTip, id => context.OpenAiTab?.Invoke(id));
        linkEditor = new LinkEditor(context.ToolTip);
        pointEditor = new PointEditor(context.ToolTip);

        // Five tabs share the middle column: half the usual room beside each name keeps all of them in view at 1366 x 768, also in a
        // longer translation.
        tabs = new ThemedTabControl { Dock = DockStyle.Fill, Padding = new Point(8, 8) };
        tabs.TabPages.Add(BuildLeaderPage());
        tabs.TabPages.Add(BuildMembersPage());
        tabs.TabPages.Add(BuildLinksPage());
        tabs.TabPages.Add(BuildPointsPage());
        tabs.TabPages.Add(BuildSummonsPage());
        tabs.SelectedIndex = Math.Clamp(LayoutMemory.Get("formation.page", 0), 0, tabs.TabCount - 1);
        tabs.SelectedIndexChanged += (_, _) =>
        {
            LayoutMemory.Set("formation.page", tabs.SelectedIndex);
            if (tabs.SelectedTab == summonsPage) FillSummons();
        };

        memberEditor.Changed += () =>
        {
            UpdateSpacing();
            if (current == null || members.SelectedIndex < 0 || members.SelectedIndex >= current.Members.Count) return;
            OnPieceEdited(members, members.SelectedIndex, MemberText(current.Members[members.SelectedIndex]));
        };
        linkEditor.Changed += () =>
        {
            RefreshLinks(LinkOf(links));
            Touch();
        };
        pointEditor.Changed += () =>
        {
            if (current == null || pointList.SelectedIndex < 0 || pointList.SelectedIndex >= current.Points.Count) return;
            OnPieceEdited(pointList, pointList.SelectedIndex, PointText(current.Points[pointList.SelectedIndex]));
        };
        canvas.Changed += OnCanvasChanged;
        return tabs;
    }

    // ------------------------------------------------------------------ Leader and settings

    private TabPage BuildLeaderPage()
    {
        var page = new TabPage(L.T("Leader and settings"));
        var stack = new SectionStack();
        page.Controls.Add(stack);
        var tip = context.ToolTip;

        leaderSection = new CollapsibleSection(L.T("Leader")) { MemoryKey = "formation.section.leader" };
        leaderSection.Tools.Controls.Add(Ui.Help(L.T("The leader is the only unit a map, a biome or a dungeon places; the members are born with it. The leader AI is the file that leader runs, including its phase summons. Spacing is the default gap of a chain when a member's Distance is 0, and it stays gray until a member uses place chain."),
            L.T("Leader and settings")));
        TableLayoutPanel leaderGrid = SectionGrid(leaderSection);
        openLeaderButton = Ui.Button(L.T("Open in Enemy AI"), (_, _) => OpenLeader());
        FormationFields.Add(leaderGrid, L.T("Leader unit"), leaderUnit);
        FormationFields.Add(leaderGrid, L.T("Leader AI"), FormationFields.Beside(leaderAi, openLeaderButton));
        stack.Add(leaderSection);

        settingsSection = new CollapsibleSection(L.T("Formation")) { MemoryKey = "formation.section.settings" };
        TableLayoutPanel settingsGrid = SectionGrid(settingsSection);
        FormationFields.Add(settingsGrid, L.T("Spacing"), spacing, false);
        bindToUnit.Text = L.T("Use this formation for the leader unit when its AI is generic");
        bindToUnit.Margin = new Padding(0, 4, 0, 6);
        settingsSection.Add(bindToUnit);
        stack.Add(settingsSection);

        aboutSection = new CollapsibleSection(L.T("About")) { MemoryKey = "formation.section.about" };
        TableLayoutPanel aboutGrid = SectionGrid(aboutSection);
        descriptionBox.Multiline = true;
        descriptionBox.Height = 52;
        descriptionBox.MinimumSize = new Size(160, 52);
        descriptionBox.ScrollBars = ScrollBars.Vertical;
        FormationFields.Add(aboutGrid, L.T("Description"), descriptionBox);
        stack.Add(aboutSection);

        tip.SetToolTip(descriptionBox, L.T("What this formation is, in a few words. Shown to whoever you share the file with."));
        tip.SetToolTip(spacing, L.T("Default gap of a chain, in map units, when a member's Distance is 0. Gray until a member uses place chain. A ring and a slot use their own radius and offsets."));
        tip.SetToolTip(leaderUnit, L.T("The game unit of the leader, the only one a map places. The list is the same as the Enemy AI unit picker."));
        tip.SetToolTip(leaderAi, L.T("The AI file the leader runs. The list is the AIs made for this unit, then the generic ones. Phase summons are stored on this AI."));
        tip.SetToolTip(openLeaderButton, L.T("Opens the leader's AI in the Enemy AI tab. Phase summons are stored on this AI, not in the formation file."));
        tip.SetToolTip(bindToUnit, L.T("On: a generic AI, or no AI, on the leader unit still brings this formation. Off: it waits until an AI names it, or a map or a biome picks it."));

        descriptionBox.TextChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.Description = descriptionBox.Text;
            UpdateLeaderSummaries();
            Touch();
        };
        leaderUnit.ValueChanged += () =>
        {
            if (filling || current == null) return;
            current.Leader ??= new FormationWho();
            current.Leader.Unit = leaderUnit.Value;
            filling = true;
            AiFill.Apply(leaderAi, current.Leader.Unit, current.Leader.Ai);
            filling = false;
            current.Leader.Ai = AiFill.Id(leaderAi);
            OnLeaderChanged();
            NameAfterLeader();
        };
        leaderAi.SelectedIndexChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.Leader ??= new FormationWho();
            current.Leader.Ai = AiFill.Id(leaderAi);
            OnLeaderChanged();
        };
        spacing.ValueChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.Spacing = (float)spacing.Value;
            memberEditor.ApplyChainSpacing(current.Spacing);
            UpdateLeaderSummaries();
            Touch();
            RefreshCanvas();
        };
        bindToUnit.CheckedChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.BindToUnit = bindToUnit.Checked;
            UpdateLeaderSummaries();
            Touch();
        };
        return page;
    }

    private static TableLayoutPanel SectionGrid(CollapsibleSection section)
    {
        TableLayoutPanel grid = FormationFields.Grid();
        grid.Dock = DockStyle.None;
        grid.Padding = new Padding(0, 0, 0, 4);
        section.Add(grid);
        return grid;
    }

    private void OnLeaderChanged()
    {
        openLeaderButton.Enabled = current != null && current.LeaderAi.Length > 0;
        UpdateLeaderSummaries();
        Touch();
        RefreshCanvas();
        FillSummons();
    }

    private void ShowLeader(FormationFile? file)
    {
        bool on = file != null;
        descriptionBox.Enabled = leaderUnit.Enabled = leaderAi.Enabled = bindToUnit.Enabled = spacing.Enabled = on;
        descriptionBox.Text = file?.Description ?? "";
        leaderUnit.Value = file?.Leader?.Unit ?? "";
        AiFill.Apply(leaderAi, file?.Leader?.Unit ?? "", file?.LeaderAi ?? "");
        FormationFields.SetNumber(spacing, file?.Spacing ?? 1.7f);
        bindToUnit.Checked = file?.BindToUnit ?? true;
        openLeaderButton.Enabled = on && file!.LeaderAi.Length > 0;
        UpdateSpacing();
        UpdateLeaderSummaries();
    }

    // Spacing is read only by a chain: gray until a member uses place chain.
    private void UpdateSpacing()
    {
        bool chain = current != null && current.Members.Any(member =>
            string.Equals(member.Place?.Kind, "chain", StringComparison.OrdinalIgnoreCase));
        FormationFields.SetLive(spacing, current != null && chain);
    }

    private void UpdateLeaderSummaries()
    {
        if (current == null)
        {
            leaderSection.Summary = settingsSection.Summary = aboutSection.Summary = "";
            return;
        }
        string unit = current.Leader?.Unit ?? "";
        leaderSection.Summary = (unit.Length > 0 ? unit : L.T("(no unit)")) + " · " + (current.LeaderAi.Length > 0 ? current.LeaderAi : L.T("(no AI)"));
        settingsSection.Summary = L.T("Spacing") + " " + FormationFields.Short(spacing) + " · " +
                                  (current.BindToUnit ? L.T("used when the leader's AI is generic") : L.T("only when an AI, a map or a biome names it"));
        string about = (current.Description ?? "").Trim();
        int cut = about.IndexOfAny(new[] { '\r', '\n' });
        aboutSection.Summary = cut >= 0 ? about.Substring(0, cut) : about;
    }

    private void OpenLeader()
    {
        if (current == null || current.LeaderAi.Length == 0) return;
        context.OpenAiTab?.Invoke(current.LeaderAi);
    }

    // ------------------------------------------------------------------ Members, Links, Points

    private TabPage BuildMembersPage()
    {
        var page = new TabPage(L.T("Members"));
        memberTools = new ListToolbar("Add") { ShowMove = false, ShowDuplicate = false };
        memberTools.AddButton.Tip = L.T("Adds a member (Insert in the list).");
        memberTools.AddButton.Click += (_, _) => AddMember();
        memberTools.DeleteButton.Tip = L.T("Deletes the selected member (Delete in the list).");
        memberTools.DeleteButton.Click += (_, _) => RemoveMember();
        repeatButton = memberTools.AddExtra(Ui.Button(L.T("Repeat..."), (_, _) => RepeatMember()));
        repeatButton.Compact = true;
        repeatButton.Tip = L.T("Makes more copies of the selected piece, each one after the last: the number at the end of the id and of the unit name goes up and a ring piece turns by the angle you give. A clock face is one piece of a ring with Count 1, repeated 11 times by 30 degrees.");
        createAiButton = memberTools.AddExtra(Ui.Button(L.T("Create AI"), (_, _) => CreateMemberAi()));
        createAiButton.Compact = true;
        createAiButton.Tip = L.T("Makes a new AI file for the selected piece (it holds still and shoots; the formation places it) and puts it on the piece.");
        memberTools.AddExtra(PageHelp(L.T("A member is one kind of piece born with the leader (or summoned by the leader's AI). Place decides which fields do anything: chain uses Count and Distance, slot and follow use x and y, ring uses Count, Radius, Spin and Angle, points uses the polygon, and free only uses Count. The fields a place does not read are hidden, or gray (Settings > General > Editors); they are kept in the file."),
            L.T("Members")));
        members.SelectedIndexChanged += (_, _) =>
        {
            if (!filling) ShowMember();
            UpdateListButtons();
        };
        ListKeys(members, AddMember, RemoveMember);
        page.Controls.Add(ListPage(members, memberTools, memberEditor, "formation.members"));
        return page;
    }

    private TabPage BuildLinksPage()
    {
        var page = new TabPage(L.T("Links"));
        linkTools = new ListToolbar("Add") { ShowMove = false, ShowDuplicate = false };
        linkTools.AddButton.Tip = L.T("Adds a link (Insert in the list).");
        linkTools.AddButton.Click += (_, _) => AddLink();
        linkTools.DeleteButton.Tip = L.T("Deletes the selected link (Delete in the list).");
        linkTools.DeleteButton.Click += (_, _) => RemoveLink();
        linkTools.AddExtra(PageHelp(L.T("One list for every rule: a shield that holds, kill all when someone dies, drop the next shield at a health percent, or heal a target. Kind stays on this row. Only the fields of the chosen kind stay on."),
            L.T("Links")));
        links.SelectedIndexChanged += (_, _) =>
        {
            if (!filling) ShowLink();
            UpdateListButtons();
        };
        ListKeys(links, AddLink, RemoveLink);
        page.Controls.Add(ListPage(links, linkTools, linkEditor, "formation.links"));
        return page;
    }

    private TabPage BuildPointsPage()
    {
        var page = new TabPage(L.T("Points"));
        pointTools = new ListToolbar("Add") { ShowMove = false, ShowDuplicate = false };
        pointTools.AddButton.Tip = L.T("Adds a point (Insert in the list).");
        pointTools.AddButton.Click += (_, _) => AddPoint();
        pointTools.DeleteButton.Tip = L.T("Deletes the selected point (Delete in the list).");
        pointTools.DeleteButton.Click += (_, _) => RemovePoint();
        pointTools.AddExtra(PageHelp(L.T("Points are places around the leader: x to the right, y in front. A member whose place is points walks them (patrol, stay, fly to one, or orbit one). Edit points on the simulator bar does the same with the mouse."),
            L.T("Points")));
        pointList.SelectedIndexChanged += (_, _) =>
        {
            if (!filling) ShowPoint();
            UpdateListButtons();
        };
        ListKeys(pointList, AddPoint, RemovePoint);

        var polygon = new CollapsibleSection(L.T("Make a polygon"), L.T("replaces the points with the corners of a regular polygon")) { Expanded = false };
        polygon.MemoryKey = "formation.section.polygon";
        var make = Ui.Button(L.T("Make polygon"), (_, _) => MakePolygon());
        polygon.Add(Ui.Flow(Ui.Text(L.T("Count")), polygonCount, Ui.Text(L.T("Radius")), polygonRadius, make));
        context.ToolTip.SetToolTip(polygonCount, L.T("How many corners the polygon has. This replaces the points."));
        context.ToolTip.SetToolTip(polygonRadius, L.T("Distance from the leader to each corner, in map units. x is to the right and y is in front."));

        var fields = new SectionStack();
        fields.Add(pointEditor);
        fields.Add(polygon);
        page.Controls.Add(ListPage(pointList, pointTools, fields, "formation.points"));
        return page;
    }

    private HelpButton PageHelp(string text, string title)
    {
        HelpButton help = Ui.Help(text, title);
        help.Margin = new Padding(LogicalToDeviceUnits(6), LogicalToDeviceUnits(4), 0, 0);
        return help;
    }

    // A list with its toolbar over the fields of the selected row; the split is kept between sessions.
    private Control ListPage(ListBox list, ListToolbar toolbar, Control fields, string memoryKey)
    {
        list.Dock = DockStyle.Fill;
        list.IntegralHeight = false;
        list.HorizontalScrollbar = true;
        list.BorderStyle = BorderStyle.FixedSingle;
        toolbar.Dock = DockStyle.Top;
        var top = new Panel { Dock = DockStyle.Fill, Padding = new Padding(LogicalToDeviceUnits(6), LogicalToDeviceUnits(6), LogicalToDeviceUnits(6), 0) };
        top.Controls.Add(list);
        top.Controls.Add(toolbar);
        fields.Dock = DockStyle.Fill;
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = LogicalToDeviceUnits(5),
            FixedPanel = FixedPanel.Panel1,
            Panel1MinSize = LogicalToDeviceUnits(90),
            Panel2MinSize = LogicalToDeviceUnits(120)
        };
        split.Panel1.Controls.Add(top);
        split.Panel2.Controls.Add(fields);
        LayoutMemory.Bind(split, memoryKey, 180);
        return split;
    }

    // The keys of a list: Insert adds, Delete deletes (F2 renames: ProcessCmdKey).
    private static void ListKeys(ListBox list, Action add, Action remove)
    {
        list.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Insert) add();
            else if (e.KeyData == Keys.Delete) remove();
            else return;
            e.Handled = true;
            e.SuppressKeyPress = true;
        };
    }

    // The buttons of the lists follow the selection.
    private void UpdateListButtons()
    {
        bool open = current != null;
        bool member = open && members.SelectedIndex >= 0;
        memberTools.AddButton.Enabled = open;
        memberTools.DeleteButton.Enabled = member;
        repeatButton.Enabled = member;
        createAiButton.Enabled = member;
        linkTools.AddButton.Enabled = open;
        linkTools.DeleteButton.Enabled = open && LinkOf(links) != null;
        pointTools.AddButton.Enabled = open;
        pointTools.DeleteButton.Enabled = open && pointList.SelectedIndex >= 0;
    }
}
