using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Formation editor: who is born with a leader, where they sit, and the links between them. Each piece still has its own AI.
// The file list, the tabs and the simulator share one window. Members, links, points and summons are edited in the tabs.
internal sealed class FormationTab : UserControl
{
    private readonly LauncherContext context;
    private readonly AiStore aiStore;
    private readonly FormationStore store;
    private readonly TreeView files = new TreeView { Dock = DockStyle.Fill, HideSelection = false, ShowLines = true };
    private readonly Dictionary<FormationFile, TreeNode> fileNodes = new Dictionary<FormationFile, TreeNode>();
    // The name of a formation is its file name (its id): shown here, changed only with Rename (which also updates what points to it).
    private readonly ThemedTextBox idBox = new ThemedTextBox { ReadOnly = true };
    private ThemedButton renameButton = null!;
    private readonly ThemedTextBox descriptionBox = new ThemedTextBox();
    private readonly UnitTreeBox leaderUnit = new UnitTreeBox(UnitPickKind.GameUnit);
    private readonly ThemedComboBox leaderAi;
    private readonly NumberBox spacing = FormationFields.Number(1.7m, 0.4m, 20m, 0.1m);
    private readonly ThemedCheckBox bindToUnit = new ThemedCheckBox { AutoSize = true };
    private readonly ListBox members = new ListBox { IntegralHeight = false, Height = 120, Dock = DockStyle.Top };
    private readonly ListBox links = new ListBox { IntegralHeight = false, Height = 120, Dock = DockStyle.Top };
    private readonly ThemedComboBox phases = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly ListBox summons = new ListBox { IntegralHeight = false, Height = 100, Dock = DockStyle.Top };
    private readonly ListBox pointList = new ListBox { IntegralHeight = false, Height = 120, Dock = DockStyle.Top };
    private readonly ThemedCheckBox editPoints = new ThemedCheckBox { AutoSize = true };
    private readonly NumberBox polygonCount = FormationFields.Number(5, 3, 16, 1);
    private readonly NumberBox polygonRadius = FormationFields.Number(6, 1, 40, 0.5m);
    private readonly Label status = new Label { AutoSize = false, Height = 32, Dock = DockStyle.Fill, Tag = TextRole.Muted };
    private readonly MemberEditor memberEditor;
    private readonly LinkEditor linkEditor;
    private readonly PointEditor pointEditor;
    private readonly SummonEditor summonEditor;
    private readonly FormationCanvas canvas;
    private readonly SplitContainer fileSplit = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6 };
    private readonly SplitContainer editorSplit = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6 };
    private readonly HashSet<string> dirtyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private Button pauseButton = null!;
    private ToolStripMenuItem saveItem = null!;
    private ToolStripMenuItem duplicateItem = null!;
    private ToolStripMenuItem renameItem = null!;
    private ToolStripMenuItem deleteItem = null!;
    private FormationFile? current;
    private FormationLink? shownLink;
    private bool filling;
    private bool splittersPlaced;

    public FormationTab(LauncherContext context, AiStore aiStore)
    {
        this.context = context;
        this.aiStore = aiStore;
        store = new FormationStore(LauncherPaths.AiFolder);
        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);
        canvas = new FormationCanvas { Dock = DockStyle.Fill };
        leaderAi = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        memberEditor = new MemberEditor(context.ToolTip, id => context.OpenAiTab?.Invoke(id));
        linkEditor = new LinkEditor(context.ToolTip);
        pointEditor = new PointEditor(context.ToolTip);
        summonEditor = new SummonEditor(context.ToolTip, null, id => context.OpenAiTab?.Invoke(id));
        Dock = DockStyle.Fill;
        Build();
        SizeChanged += (_, _) => PlaceSplitters();
        AiReferences.Renamed += OnReferencesRenamed;
        LoadFiles(null);
    }

    // The world list and the map editor open a formation here.
    public void ShowId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        int index = store.Files.FindIndex(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (index < 0 && dirtyIds.Count == 0)
        {
            store.Reload();
            RefreshList(id);
            return;
        }
        if (index >= 0) SelectFile(store.Files[index]);
    }

    private void Build()
    {
        descriptionBox.Multiline = true;
        descriptionBox.Height = 52;
        descriptionBox.MinimumSize = new Size(160, 52);
        descriptionBox.ScrollBars = ScrollBars.Vertical;
        bindToUnit.Text = L.T("Use this formation for the leader unit when its AI is generic");

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8, 4, 4, 8) };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        left.Controls.Add(files, 0, 0);
        left.Controls.Add(status, 0, 1);
        files.AfterSelect += (_, _) => SelectListed();
        files.NodeMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            files.SelectedNode = e.Node;
            ShowFileMenu(e.Location);
        };
        context.ToolTip.SetToolTip(files, L.T("Right-click for New, Duplicate, Rename, Delete, Save and Reload."));

        var tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildFormationPage());
        tabs.TabPages.Add(BuildMembersPage());
        tabs.TabPages.Add(BuildLinksPage());
        tabs.TabPages.Add(BuildPointsPage());
        tabs.TabPages.Add(BuildSummonsPage());

        editorSplit.Panel1.Controls.Add(tabs);
        editorSplit.Panel2.Controls.Add(BuildPreview());
        fileSplit.Panel1.Controls.Add(left);
        fileSplit.Panel2.Controls.Add(editorSplit);
        Controls.Add(fileSplit);
        Controls.Add(BuildMenu());

        files.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is FormationFile) Rename();
        };
        files.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.F2) return;
            e.Handled = true;
            Rename();
        };
        descriptionBox.TextChanged += (_, _) => { if (!filling && current != null) { current.Description = descriptionBox.Text; Touch(); } };
        leaderUnit.ValueChanged += () =>
        {
            if (filling || current == null) return;
            current.Leader ??= new FormationWho();
            current.Leader.Unit = leaderUnit.Value;
            filling = true;
            AiFill.Apply(leaderAi, current.Leader.Unit, current.Leader.Ai);
            filling = false;
            current.Leader.Ai = AiFill.Id(leaderAi);
            Touch();
            RefreshCanvas();
            FillPhases();
        };
        leaderAi.SelectedIndexChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.Leader ??= new FormationWho();
            current.Leader.Ai = AiFill.Id(leaderAi);
            Touch();
            FillPhases();
        };
        spacing.ValueChanged += (_, _) =>
        {
            if (filling || current == null) return;
            current.Spacing = (float)spacing.Value;
            memberEditor.ApplyChainSpacing(current.Spacing);
            Touch();
            RefreshCanvas();
        };
        bindToUnit.CheckedChanged += (_, _) => { if (!filling && current != null) { current.BindToUnit = bindToUnit.Checked; Touch(); } };

        memberEditor.Changed += () =>
        {
            UpdateSpacing();
            if (current == null || members.SelectedIndex < 0 || members.SelectedIndex >= current.Members.Count) return;
            OnPieceEdited(members, members.SelectedIndex, MemberText(current.Members[members.SelectedIndex]));
        };
        linkEditor.Changed += () => RefreshLinks(LinkOf(links));
        pointEditor.Changed += () =>
        {
            if (current == null || pointList.SelectedIndex < 0 || pointList.SelectedIndex >= current.Points.Count) return;
            OnPieceEdited(pointList, pointList.SelectedIndex, PointText(current.Points[pointList.SelectedIndex]));
        };
        summonEditor.Changed += OnSummonEdited;
        canvas.Changed += OnCanvasChanged;

        members.SelectedIndexChanged += (_, _) => { if (!filling) ShowMember(); };
        links.SelectedIndexChanged += (_, _) => { if (!filling) ShowLink(); };
        pointList.SelectedIndexChanged += (_, _) => { if (!filling) ShowPoint(); };
        summons.SelectedIndexChanged += (_, _) => { if (!filling) ShowSummon(); };
        members.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; RemoveMember(); } };
        links.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; RemoveLink(); } };
        pointList.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; RemovePoint(); } };
        summons.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; RemoveSummon(); } };
    }

    private TabPage BuildFormationPage()
    {
        var page = new TabPage(L.T("Formation")) { Padding = new Padding(8, 4, 8, 8), AutoScroll = true };
        TableLayoutPanel grid = FormationFields.Grid();
        renameButton = Ui.Button(L.T("Rename..."), (_, _) => Rename());
        FormationFields.Add(grid, L.T("File name"), FormationFields.Beside(idBox, renameButton));
        FormationFields.Add(grid, L.T("Description"), descriptionBox);
        FormationFields.Add(grid, L.T("Spacing"), spacing, false);
        FormationFields.Add(grid, L.T("Leader unit"), leaderUnit);
        var open = Ui.Button(L.T("Open in Enemy AI"), (_, _) => OpenLeader());
        FormationFields.Add(grid, L.T("Leader AI"), FormationFields.Beside(leaderAi, open));
        var tip = context.ToolTip;
        tip.SetToolTip(idBox, L.T("The name of the formation is the name of its file. Rename (F2 in the list) changes it everywhere it is used: AIs, maps, enemies.json and the open world."));
        tip.SetToolTip(renameButton, L.T("Gives the file another name and updates every AI, map and list that points to the old one."));
        tip.SetToolTip(descriptionBox, L.T("What this formation is, in a few words. Shown to whoever you share the file with."));
        tip.SetToolTip(spacing, L.T("Default gap of a chain, in map units, when a member's Distance is 0. Gray until a member uses place chain. A ring and a slot use their own radius and offsets."));
        tip.SetToolTip(leaderUnit, L.T("The game unit of the leader, the only one a map places. The list is the same as the Enemy AI unit picker."));
        tip.SetToolTip(leaderAi, L.T("The AI file the leader runs. The list is the AIs made for this unit, then the generic ones. Phase summons are stored on this AI."));
        context.ToolTip.SetToolTip(open, L.T("The AI file the leader runs. Open in Enemy AI jumps to that file. Phase summons are stored on this AI, not in the formation file."));
        context.ToolTip.SetToolTip(bindToUnit, L.T("On: a generic AI, or no AI, on the leader unit still brings this formation. Off: it waits until an AI names it, or a map or a biome picks it."));
        page.Controls.Add(bindToUnit);
        bindToUnit.Dock = DockStyle.Top;
        bindToUnit.MaximumSize = new Size(520, 0);
        page.Controls.Add(grid);
        page.Controls.Add(FormationFields.Explain(page, L.T("The leader is the only unit a map, a biome or a dungeon places. Spacing is the default gap of a chain when a member's Distance is 0, and it stays gray until a member uses place chain. The leader AI is the file that leader runs, including its phase summons.")));
        return page;
    }

    private TabPage BuildMembersPage()
    {
        var page = new TabPage(L.T("Members")) { Padding = new Padding(6) };
        FlowLayoutPanel buttons = Buttons();
        buttons.Controls.Add(Ui.Button(L.T("Add"), (_, _) => AddMember()));
        Button repeat = Ui.Button(L.T("Repeat..."), (_, _) => RepeatMember());
        context.ToolTip.SetToolTip(repeat, L.T("Makes more copies of the selected piece, each one after the last: the number at the end of the id and of the unit name goes up and a ring piece turns by the angle you give. A clock face is one piece of a ring with Count 1, repeated 11 times by 30 degrees."));
        buttons.Controls.Add(repeat);
        buttons.Controls.Add(Ui.Danger(L.T("Delete"), (_, _) => RemoveMember()));
        buttons.Controls.Add(Ui.Button(L.T("Create AI"), (_, _) => CreateMemberAi()));
        page.Controls.Add(memberEditor);
        page.Controls.Add(buttons);
        page.Controls.Add(members);
        page.Controls.Add(FormationFields.Explain(page, L.T("A member is one kind of piece born with the leader. Place decides which fields do anything: chain uses Count and Distance, slot uses x and y, ring uses Count, Radius, Spin and Angle, points uses the polygon, and free only uses Count. Gray fields are kept, but the formation does not read them.")));
        return page;
    }

    private TabPage BuildLinksPage()
    {
        var page = new TabPage(L.T("Links")) { Padding = new Padding(6) };
        FlowLayoutPanel buttons = Buttons();
        buttons.Controls.Add(Ui.Button(L.T("Add"), (_, _) => AddLink()));
        buttons.Controls.Add(Ui.Danger(L.T("Delete"), (_, _) => RemoveLink()));
        page.Controls.Add(linkEditor);
        page.Controls.Add(buttons);
        page.Controls.Add(links);
        page.Controls.Add(FormationFields.Explain(page, L.T("One list for every rule: a shield that holds, kill all when someone dies, drop the next shield at a health percent, or heal a target. Kind stays on this row. Only the fields of the chosen kind stay on.")));
        return page;
    }

    private TabPage BuildPointsPage()
    {
        var page = new TabPage(L.T("Points")) { Padding = new Padding(6) };
        FlowLayoutPanel buttons = Buttons();
        buttons.Controls.Add(Ui.Button(L.T("Add"), (_, _) => AddPoint()));
        buttons.Controls.Add(Ui.Danger(L.T("Delete"), (_, _) => RemovePoint()));
        buttons.Controls.Add(Ui.Text(L.T("Count")));
        buttons.Controls.Add(polygonCount);
        buttons.Controls.Add(Ui.Text(L.T("Radius")));
        buttons.Controls.Add(polygonRadius);
        buttons.Controls.Add(Ui.Button(L.T("Make polygon"), (_, _) => MakePolygon()));
        context.ToolTip.SetToolTip(polygonCount, L.T("How many corners the polygon has. This replaces the points."));
        context.ToolTip.SetToolTip(polygonRadius, L.T("Distance from the leader to each corner, in map units. x is to the right and y is in front."));
        page.Controls.Add(pointEditor);
        page.Controls.Add(buttons);
        page.Controls.Add(pointList);
        page.Controls.Add(FormationFields.Explain(page, L.T("Points are places around the leader: x to the right, y in front. A member whose place is points walks them (patrol, stay, fly to one, or orbit one). Edit points on the preview does the same with the mouse.")));
        return page;
    }

    private TabPage BuildSummonsPage()
    {
        var page = new TabPage(L.T("Phase summons")) { Padding = new Padding(6) };
        var phaseRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        phaseRow.Controls.Add(Ui.Text(L.T("State of the leader AI")));
        phaseRow.Controls.Add(phases);
        phases.SelectedIndexChanged += (_, _) => { if (!filling) FillSummons(); };
        context.ToolTip.SetToolTip(phases, L.T("The state of the leader AI whose summon lines are listed below. The lines are saved into that AI, not into the formation."));
        FlowLayoutPanel buttons = Buttons();
        buttons.Controls.Add(Ui.Button(L.T("Add"), (_, _) => AddSummon()));
        buttons.Controls.Add(Ui.Danger(L.T("Delete"), (_, _) => RemoveSummon()));
        Button save = Ui.Primary(L.T("Save summons to the AI"), (_, _) => SaveSummons());
        context.ToolTip.SetToolTip(save, L.T("Writes the phase summons into the leader's AI file. The formation's own Save does not."));
        buttons.Controls.Add(save);
        page.Controls.Add(summonEditor);
        page.Controls.Add(buttons);
        page.Controls.Add(summons);
        page.Controls.Add(phaseRow);
        page.Controls.Add(FormationFields.Explain(page, L.T("Phase summons are units the leader's AI creates during a state. They are not born with the formation. Pick a state, edit the lines, then Save summons to the AI. A line with no unit, or with count 0, summons nothing, so its other fields stay gray.")));
        return page;
    }

    private Control BuildPreview()
    {
        var preview = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(4, 4, 8, 8) };
        preview.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        preview.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pauseButton = Ui.Button(L.T("Pause"), (_, _) => TogglePause());
        var speedBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 64 };
        speedBox.Items.AddRange(new object[] { "0.25x", "0.5x", "1x", "2x", "4x" });
        speedBox.SelectedIndex = 2;
        speedBox.SelectedIndexChanged += (_, _) =>
        {
            canvas.SpeedScale = speedBox.SelectedIndex switch { 0 => 0.25f, 1 => 0.5f, 3 => 2f, 4 => 4f, _ => 1f };
        };
        var motion = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        motion.Items.AddRange(new object[] { L.T("Flies in a circle"), L.T("Stands still"), L.T("Goes where I click") });
        motion.SelectedIndex = 0;
        motion.SelectedIndexChanged += (_, _) => canvas.Motion = motion.SelectedIndex;
        var damage = FormationFields.Number(25, 1, 100, 5);
        damage.ValueChanged += (_, _) => canvas.ClickDamage = (float)damage.Value / 100f;
        var drain = FormationFields.Number(0, 0, 100, 1);
        drain.ValueChanged += (_, _) => canvas.DrainPerSecond = (float)drain.Value / 100f;
        editPoints.Text = L.T("Edit points on the canvas");
        editPoints.CheckedChanged += (_, _) => canvas.EditPoints = editPoints.Checked;
        var respawn = new ThemedCheckBox { Text = L.T("Comes back after dying"), AutoSize = true, Checked = true };
        respawn.CheckedChanged += (_, _) => canvas.AutoRespawn = respawn.Checked;

        var tip = context.ToolTip;
        tip.SetToolTip(motion, L.T("How the leader moves in the test. Circle is the default. Stands still parks it. Goes where I click flies it to the point you click, unless Edit points is on."));
        tip.SetToolTip(damage, L.T("How much health a right click takes from the piece under the cursor (percent)."));
        tip.SetToolTip(drain, L.T("The pieces lose this percent of their health every second, so you can try shields and kill-all links."));
        tip.SetToolTip(respawn, L.T("A dead piece comes back after a moment, so the same link can fire again."));
        tip.SetToolTip(editPoints, L.T("Click the grid to add a point. Drag a point to move it. Right click a point to remove it."));

        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange(new Control[]
        {
            pauseButton, Ui.Button(L.T("Reset"), (_, _) => canvas.ResetView()),
            Pair(L.T("Speed"), speedBox), Pair(L.T("Leader motion"), motion),
            Pair(L.T("Right click takes %"), damage), Pair(L.T("Health lost %/s"), drain),
            Ui.Button(L.T("Heal"), (_, _) => canvas.Heal()), respawn, editPoints
        });
        preview.Controls.Add(bar, 0, 0);
        preview.Controls.Add(canvas, 0, 1);
        return preview;
    }

    private static FlowLayoutPanel Pair(string label, Control box) => Ui.Flow(Ui.Text(label), box);

    private static FlowLayoutPanel Buttons() => new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };

    // The list stays narrow and the simulator stays a side column, so the tabs keep the width.
    private void PlaceSplitters()
    {
        if (splittersPlaced || Width < 700) return;
        try
        {
            fileSplit.SplitterDistance = Math.Clamp(Width * 17 / 100, 170, 260);
            editorSplit.SplitterDistance = Math.Max(300, editorSplit.Width * 48 / 100);
            splittersPlaced = true;
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // Tried too early: the next resize tries again.
        }
    }

    private void TogglePause()
    {
        canvas.Playing = !canvas.Playing;
        pauseButton.Text = canvas.Playing ? L.T("Pause") : L.T("Play");
    }

    private MenuStrip BuildMenu()
    {
        var bar = new MenuStrip { Renderer = new EditorRenderer(), Dock = DockStyle.Top };
        saveItem = Item(L.T("Save"), Save, "Ctrl+S");
        duplicateItem = Item(L.T("Duplicate"), Duplicate);
        renameItem = Item(L.T("Rename"), Rename);
        deleteItem = Item(L.T("Delete"), Delete);

        var file = new ToolStripMenuItem(L.T("File"));
        file.DropDownItems.Add(Item(L.T("New"), NewFile, "Ctrl+N"));
        file.DropDownItems.Add(saveItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Reload"), ReloadFromDisk));

        var edit = new ToolStripMenuItem(L.T("Edit"));
        edit.DropDownItems.Add(duplicateItem);
        edit.DropDownItems.Add(renameItem);
        edit.DropDownItems.Add(deleteItem);

        var help = new ToolStripMenuItem(L.T("Help"));
        help.DropDownItems.Add(Item(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = FormationHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(Item(L.T(topics[i].Title), () => ShowHelp(index)));
        }
        bar.Items.AddRange(new ToolStripItem[] { file, edit, help });
        return bar;
    }

    private void ShowFileMenu(Point at)
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        menu.Items.Add(MenuItem(L.T("New"), NewFile));
        menu.Items.Add(MenuItem(L.T("Duplicate"), Duplicate, current != null));
        menu.Items.Add(MenuItem(L.T("Rename"), Rename, current != null));
        menu.Items.Add(MenuItem(L.T("Delete"), Delete, current != null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(L.T("Save"), Save, current != null));
        menu.Items.Add(MenuItem(L.T("Reload"), ReloadFromDisk));
        menu.Show(files, at);
    }

    private static ToolStripMenuItem MenuItem(string text, Action action, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text) { Enabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private static ToolStripMenuItem Item(string text, Action action, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "formation", L.T("Help: Formation editor"), FormationHelp.Topics, topic);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S:
                Save();
                return true;
            case Keys.Control | Keys.N:
                NewFile();
                return true;
            case Keys.F1:
            ShowHelp(0);
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    private void LoadFiles(string? selectId)
    {
        store.Reload();
        dirtyIds.Clear();
        RefreshList(selectId);
    }

    private void RefreshList(string? selectId)
    {
        filling = true;
        files.BeginUpdate();
        files.Nodes.Clear();
        fileNodes.Clear();
        var folders = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
        foreach (string standard in new[] { AiCatalog.GenericFolder, AiCatalog.WorldFolder, AiCatalog.DungeonsFolder })
            FolderNode(folders, standard);
        foreach (FormationFile file in store.Files.OrderBy(f => f.Id, StringComparer.OrdinalIgnoreCase))
            AddFileNode(folders, file);
        files.ExpandAll();
        files.EndUpdate();
        filling = false;
        FormationFile? pick = selectId == null ? store.Files.FirstOrDefault() : store.Files.FirstOrDefault(f => f.Id.Equals(selectId, StringComparison.OrdinalIgnoreCase));
        if (pick == null) Show(null);
        else SelectFile(pick);
        if (store.Problems.Count > 0) status.Text = store.Problems[0];
        else if (dirtyIds.Count == 0) status.Text = L.F("{0} formation(s).", store.Files.Count);
        UpdateFileMenu();
    }

    private TreeNode FolderNode(Dictionary<string, TreeNode> folders, string origin)
    {
        if (folders.TryGetValue(origin, out TreeNode? known)) return known;
        int cut = origin.LastIndexOf('/');
        TreeNode parent = cut < 0 ? null! : FolderNode(folders, origin.Substring(0, cut));
        var node = new TreeNode(origin.Substring(cut + 1)) { ForeColor = Theme.ColorOf(TextRole.Muted) };
        if (cut < 0) files.Nodes.Add(node);
        else parent.Nodes.Add(node);
        folders[origin] = node;
        return node;
    }

    private void AddFileNode(Dictionary<string, TreeNode> folders, FormationFile file)
    {
        string origin = string.IsNullOrWhiteSpace(file.Origin) ? AiCatalog.GenericFolder : file.Origin;
        TreeNode parent = FolderNode(folders, origin);
        if (origin.Equals(AiCatalog.WorldFolder, StringComparison.OrdinalIgnoreCase) || origin.StartsWith(AiCatalog.WorldFolder + "/", StringComparison.OrdinalIgnoreCase))
        {
            string biome = FormationOrigins.BiomeOf(file.Leader?.Unit ?? "");
            if (biome.Length > 0) parent = FolderNode(folders, AiCatalog.WorldFolder + "/" + biome);
        }
        var node = new TreeNode(LabelOf(file)) { Tag = file };
        parent.Nodes.Add(node);
        fileNodes[file] = node;
    }

    private void SelectFile(FormationFile file)
    {
        if (!fileNodes.TryGetValue(file, out TreeNode? node)) return;
        files.SelectedNode = node;
        node.EnsureVisible();
    }

    private string LabelOf(FormationFile file)
    {
        // The label is the file name, nothing else: a formation has no second name.
        return (dirtyIds.Contains(file.Id) ? "* " : "") + file.Id;
    }

    private void RefreshCurrentLabel()
    {
        if (current == null || !fileNodes.TryGetValue(current, out TreeNode? node)) return;
        node.Text = LabelOf(current);
    }

    private void SelectListed()
    {
        if (filling) return;
        if (files.SelectedNode?.Tag is not FormationFile file) return;
        Show(file);
    }

    private void UpdateSpacing()
    {
        bool chain = current != null && current.Members.Any(member =>
            string.Equals(member.Place?.Kind, "chain", StringComparison.OrdinalIgnoreCase));
        FormationFields.SetLive(spacing, current != null && chain);
    }

    private void Show(FormationFile? file)
    {
        current = file;
        filling = true;
        bool on = file != null;
        descriptionBox.Enabled = leaderUnit.Enabled = leaderAi.Enabled = bindToUnit.Enabled = renameButton.Enabled = on;
        UpdateSpacing();
        summonEditor.UseLists(file);
        idBox.Text = file?.Id ?? "";
        descriptionBox.Text = file?.Description ?? "";
        if (file != null) file.Leader ??= new FormationWho();
        leaderUnit.Value = file?.Leader?.Unit ?? "";
        AiFill.Apply(leaderAi, file?.Leader?.Unit ?? "", file?.LeaderAi ?? "");
        FormationFields.SetNumber(spacing, file?.Spacing ?? 1.7f);
        memberEditor.SetChainSpacing(file?.Spacing ?? 1.7f);
        bindToUnit.Checked = file?.BindToUnit ?? true;
        members.Items.Clear();
        if (file != null)
            foreach (FormationMember member in file.Members) members.Items.Add(MemberText(member));
        pointList.Items.Clear();
        if (file != null)
            foreach (FormationPoint point in file.Points) pointList.Items.Add(PointText(point));
        filling = false;
        if (members.Items.Count > 0) members.SelectedIndex = 0;
        else ShowMember();
        RefreshLinks(null);
        if (pointList.Items.Count > 0) pointList.SelectedIndex = 0;
        else ShowPoint();
        FillPhases();
        RefreshCanvas();
        UpdateFileMenu();
        if (file != null && dirtyIds.Contains(file.Id)) status.Text = L.T("Not saved yet.");
    }

    private void ShowMember()
    {
        memberEditor.Show(current != null && members.SelectedIndex >= 0 && members.SelectedIndex < current.Members.Count
            ? current.Members[members.SelectedIndex] : null);
    }

    private void ShowPoint()
    {
        pointEditor.Show(current != null && pointList.SelectedIndex >= 0 && pointList.SelectedIndex < current.Points.Count
            ? current.Points[pointList.SelectedIndex] : null);
    }

    private void ShowSummon()
    {
        JsonArray? lines = SummonLines();
        summonEditor.Show(lines != null && summons.SelectedIndex >= 0 && summons.SelectedIndex < lines.Count && lines[summons.SelectedIndex] is JsonObject line
            ? line : null);
    }

    private static string MemberText(FormationMember member)
    {
        FormationPlace place = member.Place ?? new FormationPlace();
        return member.Id + "  " + member.Unit + "  " + place.Kind + (place.Count > 1 ? " x" + place.Count : "") +
               (member.Ai.Length > 0 ? "  " + member.Ai : "") + (member.Summoned ? "  [" + L.T("summoned") + "]" : "");
    }

    private static string LinkText(FormationLink link)
    {
        if (link.Shield != null && link.Shield.Count > 0)
        {
            string whileWhat = link.WhileAlive ?? link.WhileRole ?? "";
            return L.T("Shield") + " " + string.Join(", ", link.Shield) + (whileWhat.Length > 0 ? " / " + whileWhat : "");
        }
        if (link.When != null && link.Do != null)
            return (link.When.Died ?? link.When.Role ?? "") + " -> " + link.Do.Kind + " " + link.Do.Target;
        return L.T("Link");
    }

    private static string PointText(FormationPoint point) =>
        point.Id + "   " + point.X.ToString("0.##") + ", " + point.Y.ToString("0.##");

    private void OnPieceEdited(ListBox box, int index, string text)
    {
        if (filling || current == null || index < 0) return;
        ReplaceItem(box, index, text);
        if (box == members)
        {
            linkEditor.Show(LinkOf(links), MemberIds());
        }
        Touch();
        RefreshCanvas();
    }

    private void OnSummonEdited()
    {
        if (filling || current == null || summons.SelectedIndex < 0) return;
        JsonArray? lines = SummonLines();
        if (lines == null || summons.SelectedIndex >= lines.Count || lines[summons.SelectedIndex] is not JsonObject line) return;
        ReplaceItem(summons, summons.SelectedIndex, SummonText(line));
        AiDoc? brain = LeaderBrain();
        if (brain != null) brain.Dirty = true;
        status.Text = L.T("Phase summons are not saved yet. Save summons to the AI writes them.");
    }

    private void OnCanvasChanged()
    {
        if (current == null || filling) return;
        int keep = pointList.SelectedIndex;
        filling = true;
        pointList.Items.Clear();
        foreach (FormationPoint point in current.Points) pointList.Items.Add(PointText(point));
        if (keep >= 0 && keep < pointList.Items.Count) pointList.SelectedIndex = keep;
        filling = false;
        if (keep >= 0 && keep < current.Points.Count) pointEditor.Show(current.Points[keep]);
        else ShowPoint();
        Touch();
    }

    private void ReplaceItem(ListBox box, int index, string text)
    {
        if (index < 0 || index >= box.Items.Count || Equals(box.Items[index], text)) return;
        bool was = filling;
        filling = true;
        int keep = box.SelectedIndex;
        box.Items[index] = text;
        if (keep >= 0 && keep < box.Items.Count && box.SelectedIndex != keep) box.SelectedIndex = keep;
        filling = was;
    }

    private void RefreshCanvas()
    {
        canvas.File = current;
        canvas.Invalidate();
    }

    private void Touch()
    {
        if (filling || current == null) return;
        dirtyIds.Add(current.Id);
        RefreshCurrentLabel();
        status.Text = L.T("Not saved yet.");
        UpdateFileMenu();
    }

    private void UpdateFileMenu()
    {
        bool on = current != null;
        if (saveItem != null) saveItem.Enabled = on;
        if (duplicateItem != null) duplicateItem.Enabled = on;
        if (renameItem != null) renameItem.Enabled = on;
        if (deleteItem != null) deleteItem.Enabled = on;
    }

    private void NewFile()
    {
        FormationFile file = store.Add("formation");
        RefreshList(file.Id);
        status.Text = L.F("Saved {0}.", file.Id);
    }

    private void Duplicate()
    {
        if (current == null) return;
        Pull();
        FormationFile copy = store.Duplicate(current);
        RefreshList(copy.Id);
        status.Text = L.F("Saved {0}.", copy.Id);
    }

    // The name of a formation is its file name. Renaming keeps what points to it pointing to it: the unit types of enemies.json and
    // of every map, the enemies of the open world and the AIs whose summons use one of its points.
    private void Rename()
    {
        if (current == null) return;
        string? typed = AiPrompt.Ask(FindForm()!, L.T("Rename"), L.T("New file name (lowercase letters, digits and _):"), current.Id);
        if (string.IsNullOrWhiteSpace(typed)) return;
        string next = AiCatalog.CleanId(typed);
        if (next.Length == 0 || next.Equals(current.Id, StringComparison.Ordinal)) return;

        string oldId = current.Id;
        List<RefUse> uses = AiReferences.Find(RefKind.Formation, oldId, aiStore);
        if (uses.Count > 0 && !Ui.Confirm(FindForm(), L.F("\"{0}\" is used in:\n{1}\n\nRename it to \"{2}\" and update all of those?", oldId, AiReferences.Describe(uses), next)))
            return;
        try
        {
            Pull();
            dirtyIds.Remove(oldId);
            store.Rename(current, next);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
            return;
        }
        AiReferences.Rename(RefKind.Formation, oldId, current.Id, aiStore, out List<string> problems);
        RefreshList(current.Id);
        if (problems.Count > 0) Ui.ShowError(FindForm(), L.F("Some places could not be updated:\n{0}", string.Join("\n", problems)));
        else status.Text = L.F("Renamed to {0}.", current.Id);
    }

    // An AI was renamed (in the Enemy AI tab): the formations that use it follow. The files were already changed on the disk, so only
    // the copies this tab holds in memory are brought along, and they do not become "unsaved".
    private void OnReferencesRenamed(RefKind kind, string oldId, string newId)
    {
        if (kind != RefKind.Brain) return;
        bool shown = false;
        foreach (FormationFile file in store.Files)
        {
            bool changed = false;
            if (file.Leader != null && AiCatalog.IdOfReference(file.Leader.Ai).Equals(oldId, StringComparison.OrdinalIgnoreCase))
            {
                file.Leader.Ai = newId;
                changed = true;
            }
            foreach (FormationMember member in file.Members)
            {
                if (!AiCatalog.IdOfReference(member.Ai).Equals(oldId, StringComparison.OrdinalIgnoreCase)) continue;
                member.Ai = newId;
                changed = true;
            }
            if (changed && ReferenceEquals(file, current)) shown = true;
        }
        if (shown && current != null) Show(current);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AiReferences.Renamed -= OnReferencesRenamed;
        base.Dispose(disposing);
    }

    private void Delete()
    {
        if (current == null) return;
        if (MessageBox.Show(FindForm(), L.F("Move \"{0}\" to the backup folder?", current.Id), L.T("Delete"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
        dirtyIds.Remove(current.Id);
        store.Delete(current);
        current = null;
        RefreshList(null);
    }

    private void Save()
    {
        if (current == null) return;
        Pull();
        try
        {
            store.Save(current);
            dirtyIds.Remove(current.Id);
            RefreshCurrentLabel();
            status.Text = L.F("Saved {0}.", current.Id);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
        }
    }

    private void ReloadFromDisk()
    {
        if (dirtyIds.Count > 0 && !Ui.Confirm(FindForm(), L.T("Reload the folder and drop changes that were not saved?"))) return;
        string? id = current?.Id;
        LoadFiles(id);
    }

    private void Pull()
    {
        if (current == null) return;
        current.Name = current.Id;
        current.Description = descriptionBox.Text;
        current.Leader ??= new FormationWho();
        current.Leader.Unit = leaderUnit.Value;
        current.Leader.Ai = AiFill.Id(leaderAi);
        current.Spacing = (float)spacing.Value;
        current.BindToUnit = bindToUnit.Checked;
    }

    private void AddMember()
    {
        if (current == null) return;
        string id = "m" + (current.Members.Count + 1);
        current.Members.Add(new FormationMember
        {
            Id = id,
            Unit = "pod",
            Ai = "world_formation_turret",
            Role = id,
            Place = new FormationPlace { Kind = "slot", Y = -4 }
        });
        Show(current);
        members.SelectedIndex = current.Members.Count - 1;
        Touch();
    }

    // More copies of the selected piece, each after the last (a clock face: twelve numbers around the center).
    private void RepeatMember()
    {
        if (current == null || members.SelectedIndex < 0 || members.SelectedIndex >= current.Members.Count) return;
        FormationMember source = current.Members[members.SelectedIndex];
        bool ring = string.Equals(source.Place?.Kind, "ring", StringComparison.OrdinalIgnoreCase);
        (int Copies, float Step, bool CountUp)? answer = AiPrompt.AskRepeat(FindForm()!, L.T("Repeat this piece"),
            L.T("Makes more copies of the selected piece, each one after the last. A clock face: a ring piece with Count 1, 11 copies, 30 degrees between them."),
            11, ring && (source.Place?.Count ?? 1) <= 1 ? 30f : 0f);
        if (answer == null) return;

        FormationMember last = source;
        for (int i = 0; i < answer.Value.Copies; i++)
        {
            FormationPlace place = last.Place ?? new FormationPlace();
            var copy = new FormationMember
            {
                Id = last.Id, Unit = last.Unit, Ai = last.Ai, Role = last.Role, Summoned = last.Summoned,
                Place = new FormationPlace
                {
                    Kind = place.Kind, X = place.X, Y = place.Y, Radius = place.Radius, Spin = place.Spin, Angle = place.Angle,
                    Count = place.Count, Distance = place.Distance, Motion = place.Motion, Point = place.Point, Pause = place.Pause,
                    Speed = place.Speed, OrbitRadius = place.OrbitRadius
                }
            };
            if (answer.Value.CountUp)
            {
                string unit = FormationNames.CountedUp(last.Unit);
                if (EditorAssets.Current.Units.ContainsKey(unit)) copy.Unit = unit;
                copy.Id = FormationNames.CountedUp(last.Id);
                if (last.Role.Equals(last.Id, StringComparison.OrdinalIgnoreCase)) copy.Role = copy.Id;
            }
            while (current.Members.Any(m => m.Id.Equals(copy.Id, StringComparison.OrdinalIgnoreCase))) copy.Id = FormationNames.CountedUp(copy.Id);
            if (ring) copy.Place.Angle = FormationNames.TurnAngle(place.Angle, answer.Value.Step);
            current.Members.Add(copy);
            last = copy;
        }
        Show(current);
        members.SelectedIndex = current.Members.Count - 1;
        Touch();
    }

    private void RemoveMember()
    {
        if (current == null || members.SelectedIndex < 0 || members.SelectedIndex >= current.Members.Count) return;
        current.Members.RemoveAt(members.SelectedIndex);
        Show(current);
        Touch();
    }

    private void CreateMemberAi()
    {
        if (current == null || members.SelectedIndex < 0 || members.SelectedIndex >= current.Members.Count) return;
        FormationMember member = current.Members[members.SelectedIndex];
        string wanted = "formation_" + current.Id + "_" + (member.Id.Length > 0 ? member.Id : member.Unit);
        var root = new JsonObject
        {
            ["name"] = (member.Unit.Length > 0 ? member.Unit : wanted),
            ["author"] = "",
            ["description"] = L.T("Created from the formation editor. It holds still and shoots; the formation places it."),
            ["initial"] = "main",
            ["units"] = new JsonArray(member.Unit),
            ["states"] = new JsonArray(new JsonObject
            {
                ["id"] = "main",
                ["move"] = new JsonObject { ["mode"] = "builtin", ["builtin"] = "turret" },
                ["fire"] = new JsonObject { ["enabled"] = true }
            })
        };
        try
        {
            AiDoc doc = aiStore.Add(AiKind.Brain, wanted, root, true, "world");
            member.Ai = doc.Id;
            Show(current);
            members.SelectedIndex = current.Members.FindIndex(m => ReferenceEquals(m, member));
            status.Text = L.F("Created the AI \"{0}\".", doc.Id);
            Touch();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
        }
    }

    private IEnumerable<string> MemberIds()
    {
        yield return "leader";
        if (current == null) yield break;
        foreach (FormationMember member in current.Members)
            if (member.Id.Length > 0) yield return member.Id;
    }

    private sealed class LinkItem
    {
        public LinkItem(FormationLink link) { Link = link; }
        public FormationLink Link { get; }
        public override string ToString() => LinkText(Link);
    }

    private static FormationLink? LinkOf(ListBox box) => (box.SelectedItem as LinkItem)?.Link;

    // Rebuilds the one list. The editor is reloaded only when the selected link object changes, so typing and
    // changing Kind do not wipe the row or move the caret.
    private void RefreshLinks(FormationLink? keep)
    {
        filling = true;
        links.Items.Clear();
        if (current != null)
            foreach (FormationLink link in current.Links) links.Items.Add(new LinkItem(link));
        int index = IndexOf(links, keep);
        if (index < 0 && keep == null && links.Items.Count > 0) index = 0;
        links.SelectedIndex = index;
        filling = false;
        if (LinkOf(links) != shownLink) ShowLink();
    }

    private void ShowLink()
    {
        shownLink = LinkOf(links);
        linkEditor.Show(shownLink, MemberIds());
    }

    private static int IndexOf(ListBox box, FormationLink? link)
    {
        if (link == null) return -1;
        for (int i = 0; i < box.Items.Count; i++)
            if (box.Items[i] is LinkItem item && ReferenceEquals(item.Link, link)) return i;
        return -1;
    }

    private void AddLink()
    {
        if (current == null) return;
        var link = new FormationLink { When = new FormationWhen { Died = "leader" }, Do = new FormationDo { Kind = "killAll" } };
        current.Links.Add(link);
        RefreshLinks(link);
        Touch();
    }

    private void RemoveLink()
    {
        if (current == null || LinkOf(links) is not FormationLink link) return;
        current.Links.Remove(link);
        RefreshLinks(null);
        Touch();
    }

    private void AddPoint()
    {
        if (current == null) return;
        current.Points.Add(new FormationPoint { Id = "p" + (current.Points.Count + 1), X = 0, Y = 6 });
        Show(current);
        pointList.SelectedIndex = current.Points.Count - 1;
        Touch();
    }

    private void RemovePoint()
    {
        if (current == null || pointList.SelectedIndex < 0 || pointList.SelectedIndex >= current.Points.Count) return;
        current.Points.RemoveAt(pointList.SelectedIndex);
        Show(current);
        Touch();
    }

    private void MakePolygon()
    {
        if (current == null) return;
        if (current.Points.Count > 0 && !Ui.Confirm(FindForm(), L.T("Replace the points with this polygon?"))) return;
        int count = (int)polygonCount.Value;
        float radius = (float)polygonRadius.Value;
        current.Points.Clear();
        for (int i = 0; i < count; i++)
        {
            float turn = i * 360f / count * MathF.PI / 180f;
            current.Points.Add(new FormationPoint
            {
                Id = "p" + (i + 1),
                X = MathF.Round(MathF.Sin(turn) * radius, 2),
                Y = MathF.Round(MathF.Cos(turn) * radius, 2)
            });
        }
        Show(current);
        Touch();
    }

    private void OpenLeader()
    {
        if (current == null || current.LeaderAi.Length == 0) return;
        context.OpenAiTab?.Invoke(current.LeaderAi);
    }

    private AiDoc? LeaderBrain()
    {
        if (current == null || current.LeaderAi.Length == 0) return null;
        return aiStore.Find(AiKind.Brain, current.LeaderAi);
    }

    private void FillPhases()
    {
        filling = true;
        phases.Items.Clear();
        summons.Items.Clear();
        AiDoc? brain = LeaderBrain();
        if (brain != null)
        {
        foreach (JsonObject state in Json.Objects(Json.ArrOrNull(brain.Root, "states")))
            phases.Items.Add(Json.Str(state, "id"));
        }
        filling = false;
        if (phases.Items.Count > 0) phases.SelectedIndex = 0;
        else { summonEditor.Show(null); }
    }

    private JsonObject? SelectedState()
    {
        AiDoc? brain = LeaderBrain();
        if (brain == null || phases.SelectedIndex < 0) return null;
        string id = phases.SelectedItem?.ToString() ?? "";
        return Json.Objects(Json.ArrOrNull(brain.Root, "states")).FirstOrDefault(s => Json.Str(s, "id") == id);
    }

    private JsonArray? SummonLines()
    {
        JsonObject? state = SelectedState();
        return state == null ? null : Json.ArrOrNull(state, "summons");
    }

    private void FillSummons()
    {
        summons.Items.Clear();
        JsonObject? state = SelectedState();
        if (state == null)
        {
            summonEditor.Show(null);
            return;
        }
        JsonArray? lines = Json.ArrOrNull(state, "summons");
        if ((lines == null || lines.Count == 0) && Json.Str(state, "summon").Length > 0)
        {
            AiDoc? brain = LeaderBrain();
            if (brain != null && !aiStore.IsProtected(brain)) lines = EnsureSummonList(state);
        }
        if (lines != null && lines.Count > 0)
        {
            foreach (JsonObject line in Json.Objects(lines)) summons.Items.Add(SummonText(line));
        }
        else if (Json.Str(state, "summon").Length > 0)
        {
            summons.Items.Add(Json.Str(state, "summon") + " x" + Json.Int(state, "summonCount", 1) + "  " + Json.Str(state, "summonPlace"));
        }
        if (summons.Items.Count > 0) summons.SelectedIndex = 0;
        else summonEditor.Show(null);
    }

    private static string SummonText(JsonObject line) =>
        Json.Str(line, "unit") + " x" + Json.Int(line, "count", 1) + "  " + Json.Str(line, "place") +
        (Json.Str(line, "role").Length > 0 ? "  " + Json.Str(line, "role") : "");

    private JsonArray EnsureSummonList(JsonObject state)
    {
        JsonArray? list = Json.ArrOrNull(state, "summons");
        if (list != null && list.Count > 0) return list;
        list = new JsonArray();
        if (Json.Str(state, "summon").Length > 0)
        {
            list.Add(new JsonObject
            {
                ["unit"] = Json.Str(state, "summon"),
                ["ai"] = Json.Str(state, "summonAi"),
                ["role"] = Json.Str(state, "summonRole"),
                ["place"] = Json.Str(state, "summonPlace").Length == 0 ? "behind" : Json.Str(state, "summonPlace"),
                ["count"] = Json.Int(state, "summonCount", 1),
                ["every"] = Json.Num(state, "summonEvery"),
                ["max"] = Json.Int(state, "summonMax"),
                ["distance"] = Json.Num(state, "summonDistance", 5),
                ["angle"] = Json.Num(state, "summonAngle"),
                ["on"] = Json.Str(state, "summonOn")
            });
        }
        state["summons"] = list;
        foreach (string key in new[] { "summon", "summonAi", "summonRole", "summonPlace", "summonCount", "summonEvery", "summonMax", "summonDistance", "summonAngle", "summonOn" })
            state.Remove(key);
        return list;
    }

    private bool GuardSummon(out JsonObject? state)
    {
        state = SelectedState();
        AiDoc? brain = LeaderBrain();
        if (state == null || brain == null) return false;
        if (!aiStore.IsProtected(brain)) return true;
        Ui.ShowError(FindForm(), L.T("This AI is in the generic folder and cannot be edited. Create an AI for the leader first."));
        state = null;
        return false;
    }

    private void AddSummon()
    {
        if (!GuardSummon(out JsonObject? state) || state == null) return;
        JsonArray lines = EnsureSummonList(state);
        lines.Add(new JsonObject
        {
            ["unit"] = "pod", ["ai"] = "", ["role"] = "", ["place"] = "behind",
            ["count"] = 1, ["every"] = 0, ["max"] = 0, ["distance"] = 5, ["angle"] = 0
        });
        AiDoc? brain = LeaderBrain();
        if (brain != null) brain.Dirty = true;
        FillSummons();
        summons.SelectedIndex = lines.Count - 1;
        status.Text = L.T("Phase summons are not saved yet. Save summons to the AI writes them.");
    }

    private void RemoveSummon()
    {
        if (!GuardSummon(out JsonObject? state) || state == null || summons.SelectedIndex < 0) return;
        JsonArray lines = EnsureSummonList(state);
        if (summons.SelectedIndex >= lines.Count) return;
        lines.RemoveAt(summons.SelectedIndex);
        AiDoc? brain = LeaderBrain();
        if (brain != null) brain.Dirty = true;
        FillSummons();
        status.Text = L.T("Phase summons are not saved yet. Save summons to the AI writes them.");
    }

    private void SaveSummons()
    {
        AiDoc? brain = LeaderBrain();
        if (brain == null) return;
        try
        {
            if (aiStore.IsProtected(brain))
            {
                Ui.ShowError(FindForm(), L.T("This AI is in the generic folder and cannot be edited. Create an AI for the leader first."));
                return;
            }
            brain.Dirty = true;
            aiStore.Save(brain);
            status.Text = L.F("Saved the summons of \"{0}\".", brain.Id);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
        }
    }

}
