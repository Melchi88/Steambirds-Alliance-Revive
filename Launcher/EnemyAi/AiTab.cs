using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The "Enemy AI" tab: the units (left), the editor of the AI that runs on the selected one (middle) and the simulator (right).
// Every AI and every behavior is its own .json file in the server's ai folder, so they can be copied, shared and loaded
// as needed; the server reads them again by itself when they change.
internal sealed class AiTab : Panel
{
    private readonly LauncherContext context;
    private readonly AiStore store;
    private readonly AiUnitList unitList;
    private readonly AiBrainEditor brainEditor;
    private readonly AiBehaviorEditor behaviorEditor;
    private readonly Label placeholder;
    private readonly TextBox problems;
    private readonly AiSimView simView;
    private readonly SplitContainer outer;
    private readonly SplitContainer inner;
    private readonly ToolStripMenuItem duplicateItem;
    private readonly ToolStripMenuItem renameItem;
    private readonly ToolStripMenuItem moveItem;
    private readonly ToolStripMenuItem deleteItem;
    private readonly ToolStripMenuItem saveItem;
    private readonly ToolStripMenuItem saveAllItem;
    private readonly ToolStripMenuItem saveAsItem;
    private readonly ToolStripMenuItem revertItem;
    private readonly ToolStripMenuItem exportItem;
    private readonly MenuStrip menu;
    private readonly Button copyIdButton;
    private readonly Button renameButton;
    private readonly Button setDefaultButton;
    private readonly Label fileLabel;
    private readonly ComboBox aiBox;
    private readonly Button loadOtherButton;
    private List<AiUnitGroup> unitGroups = new List<AiUnitGroup>();
    private bool fillingAiBox;
    private readonly CheckBox armedOnly;
    private readonly Label banner;
    private readonly Button backButton;
    private readonly Dictionary<string, AiUnitChoice> byLabel = new Dictionary<string, AiUnitChoice>(StringComparer.OrdinalIgnoreCase);
    private static string lastChoiceLabel = "";

    // The unit in the simulator, the file the Edit menu acts on (the one open in the editor), the file loaded on the unit
    // just to be edited (null = the unit's own AI), and the file the editors show: loaded ?? the unit's own AI.
    private AiUnitChoice? choice;
    // The unit type the map editor opened here last (kept in the list of units while the tab lives).
    private AiUnitChoice? mapChoice;
    // The unit type of the map the tab was opened for (the live object of the map document) and how to tell the map editor about a change.
    // A name that starts with "world/" is an enemy of a biome of the open world (the Server > Open world > Enemies list).
    private JsonObject? mapType;
    private string mapTypeName = "";
    private bool IsWorldEnemy => mapTypeName.StartsWith("world/", StringComparison.Ordinal);
    // What the last pick on the map did besides setting the AI (a formation that went off), shown in the banner until the next unit.
    private string followNote = "";
    private Action? mapBefore;
    private Action? mapAfter;
    private AiDoc? picked;
    private AiDoc? loaded;
    private AiDoc? current;
    private bool placed;
    private bool building;
    // A generic AI was edited: the edits went to this new AI (shown in the banner until it is saved); the switch is queued.
    private AiDoc? divertedTo;
    private string divertedFrom = "";
    private bool diverting;

    public AiTab(LauncherContext context, AiStore store)
    {
        this.context = context;
        this.store = store;
        Dock = DockStyle.Fill;

        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);

        // ---- menu (the same kind of menu bar as the map editor's)
        saveItem = Item(L.T("Save"), SaveCurrent, "Ctrl+S");
        saveAllItem = Item(L.T("Save all"), SaveAll, "Ctrl+Shift+S");
        saveAsItem = Item(L.T("Save as..."), SaveAs);
        saveAsItem.ToolTipText = L.T("Saves what is open under a new name. A generic AI is never overwritten: it is saved as a new AI made for the unit.");
        revertItem = Item(L.T("Revert"), Revert);
        duplicateItem = Item(L.T("Duplicate"), DuplicateCurrent);
        renameItem = Item(L.T("Rename..."), RenameCurrent);
        moveItem = Item(L.T("Move to folder..."), MoveCurrent);
        deleteItem = Item(L.T("Delete"), DeleteCurrent);
        exportItem = Item(L.T("Export..."), ExportCurrent);
        exportItem.ToolTipText = L.T("Writes one file with this AI and the behaviors it uses, to send to someone else (Import... reads it).");
        menu = BuildMenu();

        // ---- the AI of the unit selected on the left: what the editor shows and what the simulator runs
        aiBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
        aiBox.DropDownWidth = 520;
        aiBox.SelectedIndexChanged += (_, _) => AiBoxChosen();
        loadOtherButton = Ui.Button(L.T("Load another AI..."), (_, _) => ShowLoadOtherMenu());
        copyIdButton = Ui.Button(L.T("Copy id"), (_, _) =>
        {
            if (current != null) Clipboard.SetText(current.Id);
        });
        renameButton = Ui.Button(L.T("Rename..."), (_, _) => RenameCurrent());
        setDefaultButton = Ui.Button(L.T("Set as the default AI for this unit"), (_, _) => SetAsDefault());
        fileLabel = new Label { AutoSize = true, Margin = new Padding(8, 8, 3, 3), Tag = TextRole.Muted };
        backButton = Ui.Button(L.T("Back to the unit's AI"), (_, _) => BackToOwn());
        banner = Ui.Wrapping("", 800, false);
        context.ToolTip.SetToolTip(aiBox, L.T("The AIs that fit this unit: the ones made for it first, then the generic ones. Picking one loads it on the unit to edit and test; \"Back to the unit's AI\" returns to the AI the unit really runs."));
        context.ToolTip.SetToolTip(loadOtherButton, L.T("Loads an AI that is not made for this unit, or a file from anywhere on this computer, on the unit."));
        context.ToolTip.SetToolTip(copyIdButton, L.T("Copies the id of the file that is open."));
        context.ToolTip.SetToolTip(renameButton, L.T("Gives the open file another name (F2). The name of an AI is its file name, and everything that points to the old name is updated: unit types, maps, formations, the open world and other AIs."));
        context.ToolTip.SetToolTip(setDefaultButton, L.T("Sets this AI as the default for this unit and adds it to the unit's specific AI list. A unit in a biome of the open world is saved for that biome. A type of enemies.json is updated there. For dungeons it does not change every dungeon map."));
        context.ToolTip.SetToolTip(fileLabel, L.T("The file that is open, inside the ai folder of the server."));
        context.ToolTip.SetToolTip(backButton, L.T("Stops testing the loaded file on this unit and goes back to the AI the unit really uses."));
        var unitBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 4, 0, 0) };
        unitBar.Controls.AddRange(new Control[] { Ui.Flow(Ui.Bold(L.T("AI")), aiBox), loadOtherButton, setDefaultButton, renameButton, copyIdButton, backButton, fileLabel, banner });
        unitBar.SetFlowBreak(fileLabel, true);

        // ---- left: the units, with the same folders and filter as the old unit drop-down
        unitList = new AiUnitList(L.T("Green: the unit already has its own AI. Another color: no AI file. Click one to fly it in the simulator."));
        unitList.Chosen += OnUnitChosen;
        armedOnly = new ThemedCheckBox { Text = L.T("Armed units only"), AutoSize = true, Checked = false, Margin = new Padding(6, 6, 4, 2) };
        armedOnly.CheckedChanged += (_, _) => FillUnits(true);
        context.ToolTip.SetToolTip(armedOnly, L.T("Hides the units that have no guns (walls, scenery, units that only fly). Off, every unit of the game is listed, like in the other unit lists."));
        var armedRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 2, 0, 0) };
        armedRow.Controls.Add(armedOnly);
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(unitList);
        left.Controls.Add(armedRow);

        // ---- middle: the editors
        brainEditor = new AiBrainEditor(store) { Visible = false };
        behaviorEditor = new AiBehaviorEditor(store) { Visible = false };
        placeholder = Ui.Wrapping(
            L.T("Pick a unit on the left. Its AI opens here, and the AI box above lists the AIs that fit it.\n\nAn AI is a set of states (for example: wait, chase, retreat). Each state acts like a behavior and has transitions that say when to change to another state. A behavior is one way of acting: how to move and shoot.\n\nThe simulator on the right shows what you build, with the art and the guns of any game unit."),
            400, true);
        placeholder.Padding = new Padding(10);
        brainEditor.Edited += OnEdited;
        behaviorEditor.Edited += OnEdited;

        problems = new ThemedTextBox
        {
            Dock = DockStyle.Bottom, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Height = 70, Font = new Font(FontFamily.GenericMonospace, 8.5f)
        };
        var middle = new Panel { Dock = DockStyle.Fill };
        middle.Controls.Add(brainEditor);
        middle.Controls.Add(behaviorEditor);
        middle.Controls.Add(placeholder);
        middle.Controls.Add(problems);

        // ---- right: the simulator
        simView = new AiSimView(context);
        simView.RunningStateChanged += id => brainEditor.SetRunningState(id);
        simView.SummonResolver = ResolveSummon;

        inner = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5 };
        inner.Panel1.Controls.Add(middle);
        inner.Panel2.Controls.Add(simView);
        outer = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5 };
        outer.Panel1.Controls.Add(left);
        outer.Panel2.Controls.Add(inner);

        Controls.Add(outer);
        Controls.Add(unitBar);
        Controls.Add(menu);

        store.Changed += OnStoreChanged;
        context.GameFolderChanged += OnGameFolderChanged;
        SizeChanged += (_, _) =>
        {
            banner.MaximumSize = new Size(Math.Max(300, Width - 40), 0);
            PlaceSplitters();
        };
        FillUnits(false);
    }

    // ------------------------------------------------------------------ menu

    private static ToolStripMenuItem Item(string text, Action action, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    private MenuStrip BuildMenu()
    {
        var bar = new MenuStrip { Renderer = new EditorRenderer(), Dock = DockStyle.Top };

        var file = new ToolStripMenuItem(L.T("File"));
        file.DropDownItems.Add(Item(L.T("New AI"), () => NewDoc(AiKind.Brain), "Ctrl+N"));
        file.DropDownItems.Add(Item(L.T("New behavior"), () => NewDoc(AiKind.Behavior)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(saveItem);
        file.DropDownItems.Add(saveAsItem);
        file.DropDownItems.Add(saveAllItem);
        file.DropDownItems.Add(revertItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Import..."), ImportFile));
        file.DropDownItems.Add(exportItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Open folder"), OpenFolder));
        file.DropDownItems.Add(Item(L.T("Reload"), ReloadFromDisk));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Enemy types..."), OpenEnemyTypes));

        var edit = new ToolStripMenuItem(L.T("Edit"));
        edit.DropDownItems.Add(duplicateItem);
        edit.DropDownItems.Add(renameItem);
        edit.DropDownItems.Add(moveItem);
        edit.DropDownItems.Add(deleteItem);

        var help = new ToolStripMenuItem(L.T("Help"));
        help.DropDownItems.Add(Item(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = AiHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(Item(L.T(topics[i].Title), () => ShowHelp(index)));
        }

        bar.Items.AddRange(new ToolStripItem[] { file, edit, help });
        return bar;
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "ai", L.T("Help: Enemy AI editor"), AiHelp.Topics, topic);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S:
                if (saveItem.Enabled) SaveCurrent();
                return true;
            case Keys.Control | Keys.Shift | Keys.S:
                if (saveAllItem.Enabled) SaveAll();
                return true;
            case Keys.Control | Keys.N:
                NewDoc(AiKind.Brain);
                return true;
            case Keys.F2:
                if (renameButton.Enabled) RenameCurrent();
                return true;
            case Keys.F1:
                ShowHelp(0);
                return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // The map editor's "Load unit in the AI editor": the unit type goes into the simulator with its game unit, its speed, fire
    // rate and aim values, and its AI opens in the editor. Without an AI the unit is ready for one to be loaded on it.
    public void OpenType(string typeName, JsonObject type, Action? beforeChange = null, Action? afterChange = null)
    {
        mapType = type;
        mapTypeName = typeName;
        followNote = "";
        mapBefore = beforeChange ?? mapBefore;
        mapAfter = afterChange ?? mapAfter;
        mapChoice = AiUnits.FromType(typeName, type, IsWorldEnemy ? L.T("world enemy") : L.T("map type"));
        FillUnits(false, mapChoice.Label);
        AiDoc? own = OwnDoc();
        if (own != null) SelectNode(own);
    }

    // The unit types page and the map checks ask the tab to show an AI: it goes on the unit that uses it in
    // enemies.json (the first one), or is loaded on the current unit when no type uses it.
    public bool OpenBrain(string? id)
    {
        AiDoc? doc = string.IsNullOrWhiteSpace(id) ? null : store.Find(AiKind.Brain, id.Trim());
        if (doc == null) return false;
        AiUnitChoice? owner = byLabel.Values.FirstOrDefault(c => string.Equals(c.OwnAi, doc.Id, StringComparison.OrdinalIgnoreCase));
        if (owner != null && !ReferenceEquals(owner, choice) && owner.Label != choice?.Label) ApplyChoice(owner, false);
        SelectNode(doc);
        picked = doc;
        LoadPicked();
        return true;
    }

    // True when nothing is lost: nothing is unsaved, or the user chose to save / discard.
    public bool ConfirmDiscard()
    {
        if (!store.AnyDirty) return true;
        DialogResult answer = MessageBox.Show(this,
            L.T("Some AI files were changed and not saved.\n\nSave them before closing?"), LauncherInfo.Title,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.Cancel) return false;
        if (answer == DialogResult.Yes) return TrySaveAll();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            store.Changed -= OnStoreChanged;
            context.GameFolderChanged -= OnGameFolderChanged;
        }
        base.Dispose(disposing);
    }

    private void OnGameFolderChanged()
    {
        EditorAssets.Load(context.GameFolder);
        FillUnits(true);
    }

    // Widths are set once the tab has its real size (a SplitContainer rejects values while it is still 150 px wide).
    private void PlaceSplitters()
    {
        if (placed || Width < 700) return;
        try
        {
            outer.SplitterDistance = Math.Clamp(Width * 30 / 100, 300, 460);
            inner.SplitterDistance = Math.Max(300, inner.Width * 48 / 100);
            placed = true;
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // Tried too early: it is tried again on the next resize.
        }
    }

    // ------------------------------------------------------------------ the unit list

    // A file was saved, added or removed: the colors (who has an AI file) and the AI box follow, without reloading the unit.
    private void OnStoreChanged()
    {
        unitList.Set(unitGroups, HasAiFile, choice?.Label ?? "", HasPersonalAi);
        UpdateAiBox();
        UpdateButtons();
    }

    private void OnUnitChosen(AiUnitChoice unit)
    {
        if (building) return;
        if (choice != null && unit.Label == choice.Label && ReferenceEquals(choice, unit)) return;
        ApplyChoice(unit, false);
    }

    private void SelectNode(AiDoc doc)
    {
        picked = doc;
        UpdateButtons();
    }

    // ------------------------------------------------------------------ the unit

    // Fills the list of units (the enemy types of enemies.json first, then the game units) and picks one.
    // keepState: the same unit stays (and what is loaded on it) instead of starting over.
    private void FillUnits(bool keepState, string? force = null, Func<AiUnitChoice, bool>? find = null)
    {
        string wanted = force ?? choice?.Label ?? lastChoiceLabel;
        unitGroups = AiUnitOrigins.Build(LauncherPaths.ServerFolder, armedOnly.Checked, mapChoice);
        List<AiUnitChoice> list = unitGroups.SelectMany(g => g.AllUnits()).ToList();
        building = true;
        try
        {
            byLabel.Clear();
            foreach (AiUnitChoice c in list) byLabel.TryAdd(c.Label, c);
        }
        finally
        {
            building = false;
        }
        AiUnitChoice? pick = find == null ? null : list.FirstOrDefault(find);
        pick ??= wanted.Length > 0 && byLabel.TryGetValue(wanted, out AiUnitChoice? same) ? same : DefaultChoice(list);
        bool sameUnit = pick != null && pick.Label == choice?.Label;
        unitList.Set(unitGroups, HasAiFile, pick?.Label ?? "", HasPersonalAi);
        ApplyChoice(pick, keepState && sameUnit);
    }

    // The first enemy type that has an AI file; without one, a mobile armed unit of middle strength.
    private AiUnitChoice? DefaultChoice(List<AiUnitChoice> list)
    {
        AiUnitChoice? withAi = list.FirstOrDefault(c => c.IsType && c.OwnAi.Length > 0 && store.Find(AiKind.Brain, c.OwnAi) != null);
        if (withAi != null) return withAi;
        List<GameUnit> candidates = EditorAssets.Current.Units.Values
            .Where(u => u.Armed && !u.Wall && !u.Boss && u.VelMax >= 3 && u.VelMax <= 12 && u.Art.Length > 0 && !u.Art.StartsWith("!") &&
                        !u.Name.StartsWith("tut", StringComparison.OrdinalIgnoreCase) && !u.Name.StartsWith("ally", StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.MaxHealth).ThenBy(u => u.Name, StringComparer.Ordinal).ToList();
        GameUnit? middle = candidates.Count == 0 ? null : candidates[candidates.Count / 3];
        return list.FirstOrDefault(c => !c.IsType && middle != null && c.UnitName == middle.Name) ?? list.FirstOrDefault(c => !c.IsType);
    }

    // True when the unit's own AI file exists (a unit written in another color in the list has none).
    private bool HasAiFile(AiUnitChoice unit) => unit.OwnAi.Length > 0 && store.Find(AiKind.Brain, unit.OwnAi) != null;

    // True when that file is one made for the unit, not a generic AI (drawn green in the list).
    private bool HasPersonalAi(AiUnitChoice unit)
    {
        if (unit.OwnAi.Length == 0 || unit.OwnAi.StartsWith("generic_", StringComparison.OrdinalIgnoreCase)) return false;
        AiDoc? doc = store.Find(AiKind.Brain, unit.OwnAi);
        return doc != null && doc.LoadError == null && !AiLibrary.IsGenericOrigin(doc.Origin);
    }

    // Puts a unit in the simulator. What was loaded on the previous unit goes away (an unsaved file stays unsaved).
    private void ApplyChoice(AiUnitChoice? unit, bool keepLoaded)
    {
        choice = unit;
        if (!keepLoaded) loaded = null;
        if (unit != null) lastChoiceLabel = unit.Label;
        unitList.ShowSelection(unit);
        simView.SetUnit(unit, unit?.LeaderChoice == null ? null : AiSimSetups.Build(unit.LeaderChoice, BrainOf));
        AiUnits.CurrentGuns = simView.UnitGuns.ToList();
        Rebind();
    }

    // The compiled AI with this id (null when there is no such file or it does not compile): for the units the simulator adds
    // next to the edited one (its leader, what it summons).
    private AiBrain? BrainOf(string id)
    {
        AiDoc? doc = store.Find(AiKind.Brain, id);
        return doc == null || doc.LoadError != null ? null : store.Compile(doc, new List<AiProblem>());
    }

    // A unit the AI summons, by the name it gives: a type of the same group as the edited unit (same dungeon or biome) first, then any type,
    // then a game unit of that name. Null when there is none.
    private AiSimSetup? ResolveSummon(string name)
    {
        AiUnitChoice? found = null;
        if (choice != null)
            found = unitGroups.SelectMany(LeafGroups).FirstOrDefault(g => g.Units.Contains(choice))?.Units
                .FirstOrDefault(u => u.TypeId.Equals(name, StringComparison.OrdinalIgnoreCase));
        found ??= unitGroups.SelectMany(g => g.AllUnits()).FirstOrDefault(u => u.TypeId.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (found == null && EditorAssets.Current.Units.ContainsKey(name)) found = new AiUnitChoice { Label = name, UnitName = name };
        return found == null ? null : AiSimSetups.Build(found, BrainOf);
    }

    private static IEnumerable<AiUnitGroup> LeafGroups(AiUnitGroup group)
    {
        yield return group;
        foreach (AiUnitGroup child in group.Children.SelectMany(LeafGroups)) yield return child;
    }

    // The AI file the enemy type of the unit really uses (null for a plain unit or a missing file).
    private AiDoc? OwnDoc()
    {
        return choice == null || choice.OwnAi.Length == 0 ? null : store.Find(AiKind.Brain, choice.OwnAi);
    }

    private void LoadPicked()
    {
        if (picked == null) return;
        if (picked.LoadError != null)
        {
            Ui.ShowError(this, L.F("This file could not be read, so it cannot be edited here:\n\n{0}\n\nFix it with a text editor (the file is in the ai folder) and press Reload.", picked.LoadError));
            return;
        }
        loaded = ReferenceEquals(picked, OwnDoc()) ? null : picked;
        Rebind();
    }

    private void BackToOwn()
    {
        if (loaded == null) return;
        if (loaded.Dirty)
        {
            DialogResult answer = MessageBox.Show(this,
                L.F("\"{0}\" has changes that are not saved.\n\nYes: save it and go back.\nNo: go back without saving (it stays marked as unsaved in the list).", loaded.Id),
                LauncherInfo.Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.Yes)
            {
                try
                {
                    store.Save(loaded);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
                {
                    Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
                    return;
                }
            }
        }
        loaded = null;
        Rebind();
    }

    // ------------------------------------------------------------------ what the editor shows

    // The editors, the banner and the simulator follow the file that runs on the unit: the loaded one, else its own AI.
    private void Rebind(bool restart = true)
    {
        AiDoc? own = OwnDoc();
        current = loaded ?? own;
        picked = current;
        bool editable = current != null && current.LoadError == null;
        brainEditor.Visible = editable && current!.Kind == AiKind.Brain;
        behaviorEditor.Visible = editable && current!.Kind == AiKind.Behavior;
        placeholder.Visible = !editable;
        if (current != null && current.LoadError != null)
            placeholder.Text = L.F("This file could not be read, so it cannot be edited here:\n\n{0}\n\nFix it with a text editor (the file is in the ai folder) and press Reload.", current.LoadError);
        else if (!editable)
            placeholder.Text = L.T("Nothing is loaded on this unit, so there is nothing to edit.\n\nPick an AI in the box above (the ones made for this unit, then the generic ones), or use \"Load another AI...\" for any other file. \"Back to the unit's AI\" returns the unit to its own AI.\n\nAn AI is a set of states (for example: wait, chase, retreat). Each state acts like a behavior and has transitions that say when to change to another state. A behavior is one way of acting: how to move and shoot.");

        if (editable)
        {
            if (current!.Kind == AiKind.Brain) brainEditor.Bind(current);
            else behaviorEditor.Bind(current);
        }
        UpdateBanner(own);
        UpdateButtons();
        UpdateAiBox();
        Simulate(restart);
    }

    // ------------------------------------------------------------------ the AI of the unit

    private sealed class AiPick
    {
        public AiPick(string id, string text)
        {
            Id = id;
            Text = text;
        }

        public string Id { get; }
        public string Text { get; }
        public override string ToString() => Text;
    }

    // The AIs that fit the unit in the simulator: the ones made for it, then the generic ones. The AI that runs now is selected.
    private void UpdateAiBox()
    {
        fillingAiBox = true;
        try
        {
            aiBox.Items.Clear();
            loadOtherButton.Enabled = choice != null;
            aiBox.Enabled = choice != null;
            if (choice == null) return;
            string own = OwnDoc()?.Id ?? "";
            string now = current != null && current.Kind == AiKind.Brain ? current.Id : "";
            var names = new List<string>();
            if (choice.UnitName.Length > 0) names.Add(choice.UnitName);
            List<(string Id, bool Specific)> fit = store.ApplicableBrains(names);
            if (now.Length > 0 && !fit.Any(f => f.Id.Equals(now, StringComparison.OrdinalIgnoreCase)))
                aiBox.Items.Add(new AiPick(now, L.F("{0}  (not made for this unit)", now)));
            foreach ((string id, bool specific) in fit)
            {
                string text = id;
                if (id.Equals(own, StringComparison.OrdinalIgnoreCase)) text = L.F("{0}  (the unit's AI)", id);
                else if (specific) text = L.F("{0}  (made for this unit)", id);
                aiBox.Items.Add(new AiPick(id, text));
            }
            int index = now.Length == 0 ? -1 : aiBox.Items.Cast<AiPick>().ToList().FindIndex(p => p.Id.Equals(now, StringComparison.OrdinalIgnoreCase));
            aiBox.SelectedIndex = index;
        }
        finally
        {
            fillingAiBox = false;
        }
    }

    private void AiBoxChosen()
    {
        if (fillingAiBox || aiBox.SelectedItem is not AiPick pick) return;
        AiDoc? doc = store.Find(AiKind.Brain, pick.Id);
        if (doc == null || doc.LoadError != null) return;
        SelectNode(doc);
        if (!FollowOnMap(doc)) LoadPicked();
    }

    // The tab was opened for a unit type of the map: picking another AI here picks it on that type too, so the map, the unit in the
    // simulator and the editor all agree and there is no "this is not the unit's AI" to warn about. False = not the case, nothing changed.
    private bool FollowOnMap(AiDoc doc)
    {
        if (mapType == null || mapChoice == null || choice == null || doc.Kind != AiKind.Brain) return false;
        if (!ReferenceEquals(choice, mapChoice) && !string.Equals(choice.Label, mapChoice.Label, StringComparison.Ordinal)) return false;
        if (string.Equals(Json.Str(mapType, EnemyAiEditors.AiField).Trim(), doc.Id, StringComparison.OrdinalIgnoreCase)) return false;
        mapBefore?.Invoke();
        string formation = Json.Str(mapType, "formation").Trim();
        mapType[EnemyAiEditors.AiField] = doc.Id;
        // An AI on a type means no formation picked on it (the map editor does the same when the AI field changes).
        mapType.Remove("formation");
        mapAfter?.Invoke();
        OpenType(mapTypeName, mapType);
        if (formation.Length > 0)
        {
            followNote = L.F("The formation \"{0}\" is off for this unit now: an AI and a formation are not both set.", formation);
            UpdateBanner(OwnDoc());
        }
        return true;
    }

    // "Load another AI...": any AI of the folders (also the ones made for other units), or a file from anywhere on the computer.
    private void ShowLoadOtherMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        foreach (IGrouping<string, AiDoc> folder in store.Brains.Where(d => d.LoadError == null)
                     .GroupBy(d => d.Origin.Length == 0 ? L.T("(no folder)") : d.Origin).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var sub = new ToolStripMenuItem(folder.Key);
            foreach (AiDoc doc in folder.OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase))
            {
                AiDoc captured = doc;
                var item = new ToolStripMenuItem(doc.Id);
                item.Click += (_, _) =>
                {
                    SelectNode(captured);
                    if (!FollowOnMap(captured)) LoadPicked();
                };
                sub.DropDownItems.Add(item);
            }
            menu.Items.Add(sub);
        }
        menu.Items.Add(new ToolStripSeparator());
        var file = new ToolStripMenuItem(L.T("A file on this computer..."));
        file.Click += (_, _) => LoadAiFromFile();
        menu.Items.Add(file);
        menu.Show(loadOtherButton, new Point(0, loadOtherButton.Height));
    }

    private void LoadAiFromFile()
    {
        using var dialog = new OpenFileDialog { Title = L.T("Load an AI file"), Filter = L.T("AI files") + " (*.json)|*.json|" + L.T("All files") + "|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            AiPackage.Contents contents = AiStore.ReadShared(dialog.FileName);
            if (contents.Brains.Count == 0)
            {
                Ui.ShowError(this, L.T("That file has no AI in it (only behaviors, or something else)."));
                return;
            }
            // The file goes into the list as new, unsaved files (nothing is written to the ai folder until you save them).
            List<AiDoc> added = store.Import(contents, false, (FolderForAi(), UnitForAi()));
            AiDoc? brain = added.FirstOrDefault(d => d.Kind == AiKind.Brain);
            if (brain == null) return;
            SelectNode(brain);
            if (!FollowOnMap(brain)) LoadPicked();
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not read the file: {0}", e.Message));
        }
    }

    private void UpdateBanner(AiDoc? own)
    {
        string unit = choice == null ? "" : choice.IsType ? choice.TypeName + " (" + choice.TypeId + ")" : choice.Label;
        string text;
        TextRole role = TextRole.Normal;
        if (choice == null)
        {
            text = "";
        }
        else if (loaded != null && ReferenceEquals(loaded, divertedTo) && loaded.IsNew)
        {
            text = L.F("\"{0}\" is a generic AI and is never overwritten, so your changes went to a new AI, \"{1}\", made for {2}. Save it (Ctrl+S) to keep it; the generic AI is as it was.", divertedFrom, loaded.Id, unit);
            role = TextRole.Warn;
        }
        else if (loaded != null)
        {
            string ownText = own != null ? L.F("The unit's own AI is \"{0}\".", own.Id) : L.T("This unit has no AI file of its own.");
            text = L.F("Testing {0} \"{1}\" on {2}. {3} What you edit here is this file, not the unit's AI.", loaded.Kind == AiKind.Brain ? L.T("the AI") : L.T("the behavior"), loaded.Id, unit, ownText);
            role = TextRole.Warn;
        }
        else if (own != null)
        {
            bool fromMap = mapChoice != null && (ReferenceEquals(choice, mapChoice) || choice.Label == mapChoice.Label);
            bool inWorldList = choice.IsType && choice.Label.StartsWith(L.T("world") + " ", StringComparison.Ordinal);
            text = fromMap
                ? L.F("{0} runs the AI \"{1}\" in {2}. What you edit here is this AI. Picking another AI in the box above sets it on this unit there.", unit, own.Id,
                    IsWorldEnemy ? L.T("the open world") : L.T("the map you are editing"))
                : inWorldList
                    ? L.F("{0} runs the AI \"{1}\" in this biome of the open world (the AI picked in Server > Open world > Enemies of each biome, else the default). What you edit here is this AI.", unit, own.Id)
                    : L.F("{0} runs the AI \"{1}\" (the \"ai\" of the type in enemies.json). What you edit here is this AI.", unit, own.Id);
            if (fromMap && followNote.Length > 0) text += " " + followNote;
            role = TextRole.Good;
        }
        else if (choice.IsType && choice.OwnAi.Length > 0)
        {
            text = L.F("{0} uses the AI \"{1}\", but there is no such file in the ai folder (the server falls back to its normal behavior).", unit, choice.OwnAi);
            role = TextRole.Bad;
        }
        else if (choice.IsType && choice.BuiltInBehavior.Length > 0)
        {
            text = L.F("{0} uses the built-in behavior \"{1}\", which is not an AI file, so there is nothing to edit. Pick an AI in the box above to see it act on this unit.", unit, choice.BuiltInBehavior);
        }
        else if (choice.IsType)
        {
            text = L.F("{0} has no AI file. Pick an AI in the box above to see it act on this unit.", unit);
        }
        else
        {
            text = L.F("{0} is a plain game unit: it has no AI of its own. Pick an AI in the box above to edit it and try it on this unit.", unit);
        }
        banner.Text = text;
        Ui.SetRole(banner, role);

        string caption = current == null ? "" : current.Kind == AiKind.Behavior ? L.T("behavior") + " " + current.Id : current.Id;
        simView.SetCaptions(caption, loaded != null);
    }

    private void UpdateButtons()
    {
        bool has = picked != null;
        bool pickedOk = has && picked!.LoadError == null;
        bool editing = current != null && current.LoadError == null;
        bool locked = has && store.IsProtected(picked!);
        duplicateItem.Enabled = pickedOk;
        renameItem.Enabled = has && !locked;
        // Enabled for a generic AI too: it answers why it cannot be renamed (the disabled menu item says nothing).
        renameButton.Enabled = has;
        fileLabel.Text = picked == null ? "" : L.F("File: {0}", System.IO.Path.GetRelativePath(store.Folder, store.FileOf(picked)));
        moveItem.Enabled = has && picked!.Kind == AiKind.Brain && !locked;
        deleteItem.Enabled = has && !locked;
        saveAsItem.Enabled = editing;
        exportItem.Enabled = pickedOk;
        copyIdButton.Enabled = current != null;
        setDefaultButton.Enabled = pickedOk && picked!.Kind == AiKind.Brain && choice != null && UnitForAi().Length > 0;
        backButton.Visible = loaded != null;
        saveItem.Enabled = editing && (current!.Dirty || current.IsNew);
        revertItem.Enabled = editing && current!.Dirty && !current.IsNew;
        saveAllItem.Enabled = store.AnyDirty;
    }

    // Sets the open brain as the unit's specific AI. A generic brain becomes a saved copy made for the unit; an already specific
    // brain gets the unit in "units". Where that AI is written depends on the row: the open map type, the biome of a world row
    // (world-enemies.json; a world row's id is the game unit, not a type of enemies.json), or a type of enemies.json.
    // Dungeon maps are intentionally not rewritten here: every dungeon file would need to be found.
    private void SetAsDefault()
    {
        if (picked == null || picked.Kind != AiKind.Brain || choice == null) return;
        string unit = UnitForAi();
        if (unit.Length == 0) return;
        string biome = choice.WorldBiome;
        string typeId = choice.TypeId;
        bool enemiesJson = choice.InEnemiesJson;
        try
        {
            AiDoc defaultDoc = picked;
            if (store.IsProtected(picked))
            {
                defaultDoc = store.AddSpecific(picked,
                    (JsonObject)picked.Root.DeepClone(),
                    AiStore.SpecificName(AiKind.Brain, unit),
                    unit,
                    FolderForAi(),
                    true);
            }
            else
            {
                var units = Json.Strings(defaultDoc.Root["units"]).ToList();
                if (!units.Contains(unit, StringComparer.OrdinalIgnoreCase))
                {
                    units.Add(unit);
                    defaultDoc.Root["units"] = new JsonArray(units.Select(name => (JsonNode?)JsonValue.Create(name)).ToArray());
                }
                if (defaultDoc.Dirty || defaultDoc.IsNew) store.Save(defaultDoc);
            }

            loaded = defaultDoc;
            SelectNode(defaultDoc);

            // The row the map editor or the world list opened here is that live object. Any other row is written on its own.
            bool openedHere = mapType != null && mapChoice != null &&
                (ReferenceEquals(choice, mapChoice) || string.Equals(choice.Label, mapChoice.Label, StringComparison.Ordinal));
            bool wroteIdentity = false;
            if (openedHere)
            {
                if (!IsDungeonChoice())
                    FollowOnMap(defaultDoc);
            }
            else if (biome.Length > 0)
            {
                // The id of a biome row is the game unit (flamer), which enemies.json does not have as a type.
                WorldEnemyFiles.SetBiomeAi(biome, typeId, defaultDoc.Id);
                wroteIdentity = true;
            }
            else if (enemiesJson && !IsDungeonChoice())
            {
                EnemyTypeFile.SetAi(typeId, defaultDoc.Id);
                wroteIdentity = true;
            }

            if (wroteIdentity)
            {
                FillUnits(true, null, c => biome.Length > 0
                    ? c.WorldBiome.Equals(biome, StringComparison.OrdinalIgnoreCase) && c.TypeId.Equals(typeId, StringComparison.OrdinalIgnoreCase)
                    : c.InEnemiesJson && c.TypeId.Equals(typeId, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                FillUnits(true);
            }

            if (loaded != null && OwnDoc() != null && loaded.Id.Equals(OwnDoc()!.Id, StringComparison.OrdinalIgnoreCase))
                loaded = null;
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is FormatException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not set \"{0}\" as the default AI: {1}", picked.Id, e.Message));
        }
    }

    private bool IsDungeonChoice() =>
        choice != null && choice.AiFolder.StartsWith("dungeons/", StringComparison.OrdinalIgnoreCase);

    private void OnEdited()
    {
        if (current == null) return;
        if (store.IsProtected(current))
        {
            // A generic AI is never changed: the edit is moved to a new AI made for the unit once the field that raised it is done.
            if (diverting) return;
            diverting = true;
            if (IsHandleCreated) BeginInvoke(new Action(DivertToCopy));
            else DivertToCopy();
            return;
        }
        current.Dirty = true;
        UpdateButtons();
        Simulate(false);
    }

    // The unit the new AIs are made for (the game unit of the type, else its name) and the folder they go to.
    private string UnitForAi() => choice == null ? "" : choice.UnitName.Length > 0 ? choice.UnitName : choice.IsType ? choice.TypeName : "";

    private string FolderForAi() => choice != null && choice.AiFolder.Length > 0 ? choice.AiFolder : AiCatalog.WorldFolder;

    // The open file is generic (or a behavior one uses) and was changed in memory: the changes become "new <unit> AI" (unsaved, in the
    // folder of the unit, offered to the unit) and the generic file is read from the disk again. The simulation goes on.
    private void DivertToCopy()
    {
        diverting = false;
        AiDoc? source = current;
        if (source == null || !store.IsProtected(source)) return;
        try
        {
            AiDoc copy = store.DivertEdits(source, UnitForAi(), FolderForAi());
            divertedFrom = source.Id;
            divertedTo = copy;
            loaded = copy;
            SelectNode(copy);
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not keep the generic AI as it was: {0}", e.Message));
        }
    }

    // Compiles what is open and shows the problems. Another AI (restart = true) starts the simulator again; an edit of the
    // same one is handed to the simulation that is running, which goes on from where it is: only the Restart button
    // starts it again. An edit that does not compile leaves the last good version running.
    private void Simulate(bool restart)
    {
        var found = new List<AiProblem>();
        AiBrain? brain = current == null ? null : store.Compile(current, found);
        ShowProblems(found);
        string name = current == null ? "" : current.DisplayName;
        if (restart || current == null) simView.SetBrain(brain, name);
        else if (brain != null) simView.ReplaceBrain(brain, name);
    }

    private void ShowProblems(List<AiProblem> found)
    {
        if (current == null)
        {
            problems.Text = "";
            return;
        }
        bool errors = found.Any(p => p.Error);
        problems.Text = found.Count == 0
            ? L.T("No problems found.")
            : string.Join("\r\n", found.Select(p => (p.Error ? L.T("ERROR") : L.T("warning")) + ": " + p.Where + " - " + p.Text));
        Ui.SetRole(problems, found.Count == 0 ? TextRole.Good : errors ? TextRole.Bad : TextRole.Warn);
    }

    // ------------------------------------------------------------------ actions

    private void NewDoc(AiKind kind)
    {
        string? name = AiPrompt.Ask(this, kind == AiKind.Brain ? L.T("New AI") : L.T("New behavior"),
            L.T("Name (the file name is made from it):"), kind == AiKind.Brain ? L.T("My AI") : L.T("My behavior"));
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            JsonObject root = kind == AiKind.Brain ? AiFields.NewBrain(name) : AiFields.NewBehavior(name);
            string unit = UnitForAi();
            // A new AI is made for the unit in the simulator and goes to its folder (a generic AI is protected, so none is made by accident).
            if (kind == AiKind.Brain && unit.Length > 0) root["units"] = new JsonArray(unit);
            AiDoc doc = store.Add(kind, name, root, true, kind == AiKind.Brain ? FolderForAi() : null);
            SelectNode(doc);
            LoadPicked();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void DuplicateCurrent()
    {
        if (picked == null) return;
        AiDoc copy = store.Duplicate(picked, UnitForAi(), FolderForAi());
        SelectNode(copy);
        LoadPicked();
    }

    // The enemy types of enemies.json that run an AI file (those are told to change if the file goes away or changes id).
    private IEnumerable<string> TypesUsing(AiDoc doc)
    {
        if (doc.Kind != AiKind.Brain) return Enumerable.Empty<string>();
        return byLabel.Values.Where(c => c.IsType && c.Label.StartsWith(L.T("type") + ":", StringComparison.Ordinal) &&
                                         string.Equals(c.OwnAi, doc.Id, StringComparison.OrdinalIgnoreCase)).Select(c => c.TypeId).ToList();
    }

    // The name of an AI is its file name. Renaming keeps everything that points to the file pointing to it: the unit types of
    // enemies.json and of every map, the enemies of the open world, the formations and the AIs that summon it.
    private void RenameCurrent()
    {
        if (picked == null) return;
        if (Protected(picked)) return;
        string? typed = AiPrompt.Ask(this, L.T("Rename"), L.T("New file name (lowercase letters, digits and _):"), picked.Id);
        if (string.IsNullOrWhiteSpace(typed)) return;
        string id = AiCatalog.CleanId(typed);
        if (id.Length == 0 || string.Equals(id, picked.Id, StringComparison.Ordinal)) return;

        AiDoc doc = picked;
        string oldId = doc.Id;
        bool wasClean = !doc.Dirty && !doc.IsNew;
        List<RefUse> uses = doc.Kind == AiKind.Brain ? AiReferences.Find(RefKind.Brain, oldId, store) : new List<RefUse>();
        if (uses.Count > 0 && !Ui.Confirm(this, L.F("\"{0}\" is used in:\n{1}\n\nRename it to \"{2}\" and update all of those?", oldId, AiReferences.Describe(uses), id)))
            return;
        try
        {
            store.Rename(doc, id);
        }
        catch (Exception e) when (e is InvalidOperationException || e is IOException)
        {
            Ui.ShowError(this, e.Message);
            return;
        }

        if (doc.Kind == AiKind.Brain)
        {
            AiReferences.Rename(RefKind.Brain, oldId, doc.Id, store, out List<string> problems);
            // The type the tab was opened for may not be in the open map (a world enemy is a copy made for the tab): it follows too.
            if (mapType != null && string.Equals(Json.Str(mapType, EnemyAiEditors.AiField).Trim(), oldId, StringComparison.OrdinalIgnoreCase))
                mapType[EnemyAiEditors.AiField] = doc.Id;
            if (problems.Count > 0) Ui.ShowError(this, L.F("Some places could not be updated:\n{0}", string.Join("\n", problems)));
        }
        // A file that had nothing unsaved gets the new name written inside it at once (id and name), so the file and what it says agree.
        if (wasClean)
        {
            try
            {
                store.Save(doc);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {
                Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
            }
        }
        SelectNode(doc);
        RefreshAfterRename();
    }

    // The labels of the unit list carry the AI of each type ("type: boss1 - AI old_id"), so the list is made again, on the same unit.
    private void RefreshAfterRename()
    {
        AiUnitChoice? was = choice;
        AiDoc? keepLoaded = loaded;
        if (mapType != null && mapChoice != null && was != null && (ReferenceEquals(was, mapChoice) || was.Label == mapChoice.Label))
        {
            OpenType(mapTypeName, mapType);
        }
        else
        {
            string typeId = was?.IsType == true ? was.TypeId : "";
            string kind = was?.IsType == true && was.Label.Contains(':') ? was.Label.Substring(0, was.Label.IndexOf(':') + 1) : "";
            FillUnits(false, was != null && !was.IsType ? was.Label : null,
                typeId.Length == 0 ? null : c => c.IsType && c.TypeId == typeId && c.Label.StartsWith(kind, StringComparison.Ordinal));
        }
        if (keepLoaded != null && !ReferenceEquals(keepLoaded, OwnDoc()))
        {
            loaded = keepLoaded;
            Rebind();
        }
        else UpdateButtons();
    }

    private void MoveCurrent()
    {
        if (picked == null || picked.Kind != AiKind.Brain) return;
        if (Protected(picked)) return;
        string? typed = AiPrompt.Ask(this, L.T("Move to folder"),
            L.T("Folder: generic, world or dungeons/<name> (the tutorial is a dungeon):"), picked.Origin.Length > 0 ? picked.Origin : AiCatalog.GenericFolder);
        if (string.IsNullOrWhiteSpace(typed)) return;
        string? origin = AiStore.NormalizeOrigin(typed);
        if (origin == null)
        {
            Ui.ShowError(this, L.T("Use generic, world, or dungeons/<name> (for example dungeons/arena)."));
            return;
        }
        try
        {
            store.Move(picked, origin);
            SelectNode(picked);
        }
        catch (Exception e) when (e is IOException || e is InvalidOperationException)
        {
            Ui.ShowError(this, e.Message);
        }
    }

    // A generic AI (or a behavior one uses) is never renamed, moved or deleted from here: says so and returns true.
    private bool Protected(AiDoc doc)
    {
        if (!store.IsProtected(doc)) return false;
        Ui.ShowInfo(this, L.T(AiStore.ProtectedText));
        return true;
    }

    private void DeleteCurrent()
    {
        if (picked == null) return;
        if (Protected(picked)) return;
        string extra = picked.Kind == AiKind.Behavior && store.UsedBy(picked).Any()
            ? "\n\n" + L.F("These AIs use it and will have a state with a missing behavior: {0}", string.Join(", ", store.UsedBy(picked)))
            : "";
        List<string> types = TypesUsing(picked).ToList();
        if (types.Count > 0) extra += "\n\n" + L.F("The enemy types {0} (enemies.json) use this AI and will fall back to their normal behavior.", string.Join(", ", types));
        if (!Ui.Confirm(this, L.F("Delete \"{0}\"?\n\nThe file goes to server\\_backup, it is not lost for good.", picked.Id) + extra)) return;
        try
        {
            AiDoc doc = picked;
            if (ReferenceEquals(loaded, doc)) loaded = null;
            picked = null;
            store.Delete(doc);
            Rebind();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not delete the file: {0}", e.Message));
        }
    }

    private void SaveCurrent()
    {
        if (current == null) return;
        try
        {
            store.Save(current);
            UpdateBanner(OwnDoc());
            UpdateButtons();
            Simulate(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    // "Save as...": the open file under a new name, saved now in the folder of the unit (a generic AI becomes an AI made for the unit).
    private void SaveAs()
    {
        if (current == null || current.LoadError != null) return;
        string unit = UnitForAi();
        bool generic = current.Kind == AiKind.Brain && AiLibrary.IsGenericOrigin(current.Origin);
        string suggestion = generic || store.IsProtected(current) ? AiStore.SpecificName(current.Kind, unit) : current.DisplayName + " " + L.T("(copy)");
        string? name = AiPrompt.Ask(this, L.T("Save as"), L.T("Name (the file name is made from it):"), suggestion);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            AiDoc made = store.SaveAs(current, name, unit, FolderForAi());
            loaded = ReferenceEquals(made, OwnDoc()) ? null : made;
            divertedTo = null;
            SelectNode(made);
            Rebind(false);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is System.Text.Json.JsonException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void SaveAll()
    {
        TrySaveAll();
        UpdateButtons();
    }

    private bool TrySaveAll()
    {
        try
        {
            store.SaveAll();
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
            return false;
        }
    }

    // Throws away the changes of the open file and reads it from the disk again.
    private void Revert()
    {
        if (current == null || current.IsNew) return;
        if (!Ui.Confirm(this, L.F("Throw away the changes of \"{0}\" and read it from the disk again?", current.Id))) return;
        current.Dirty = false;
        ReloadStore();
    }

    private void ReloadFromDisk()
    {
        ReloadStore();
        FillUnits(true);
        if (store.AnyDirty) Ui.ShowInfo(this, L.T("Files with unsaved changes were kept as they are in the launcher."));
    }

    // Reads the ai folder again; the file loaded on the unit and the selected one are found again in the new documents.
    private void ReloadStore()
    {
        (AiKind Kind, string Id)? loadedKey = loaded == null ? null : (loaded.Kind, loaded.Id);
        (AiKind Kind, string Id)? pickedKey = picked == null ? null : (picked.Kind, picked.Id);
        store.Reload();
        loaded = loadedKey == null ? null : store.Find(loadedKey.Value.Kind, loadedKey.Value.Id);
        picked = pickedKey == null ? null : store.Find(pickedKey.Value.Kind, pickedKey.Value.Id);
        if (picked != null) SelectNode(picked);
        Rebind();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(store.BrainsFolder);
            Directory.CreateDirectory(store.BehaviorsFolder);
        }
        catch (IOException)
        {
            // Opening the folder reports it.
        }
        Ui.OpenFolder(this, store.Folder);
    }

    private void OpenEnemyTypes()
    {
        using var dialog = new EnemyTypesForm(store.Brains.Select(b => b.Id));
        dialog.ShowDialog(FindForm());
        // Types were added, changed or deleted: the unit list shows them.
        FillUnits(true);
    }

    private void ExportCurrent()
    {
        if (picked == null) return;
        using var dialog = new SaveFileDialog
        {
            Title = L.T("Export"),
            Filter = L.T("AI files") + " (*.json)|*.json",
            FileName = picked.Id + ".ai.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            // A generic AI is exported as an AI made for the unit in the simulator, never as the generic one.
            string exported = store.Export(picked, dialog.FileName, UnitForAi(), FolderForAi());
            int behaviors = picked.Kind == AiKind.Brain ? AiPackage.UsedBehaviors(picked.Root).Count(id => store.Find(AiKind.Behavior, id) != null) : 0;
            Ui.ShowInfo(this, L.F("Saved {0}\n\nIt holds \"{1}\"{2}.", dialog.FileName, exported,
                behaviors > 0 ? " " + L.F("and {0} behavior(s) it uses", behaviors) : ""));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
    }

    private void ImportFile()
    {
        using var dialog = new OpenFileDialog { Title = L.T("Import"), Filter = L.T("AI files") + " (*.json)|*.json|" + L.T("All files") + "|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            AiPackage.Contents contents = AiStore.ReadShared(dialog.FileName);
            string what = string.Join(", ", contents.Brains.Select(b => b.Id).Concat(contents.Behaviors.Select(b => b.Id)));
            if (!Ui.Confirm(this, L.F("Add {0} AI(s) and {1} behavior(s) to your files?\n\n{2}\n\nNothing of yours is overwritten: a file with the same id gets a new one.",
                    contents.Brains.Count, contents.Behaviors.Count, what))) return;
            List<AiDoc> added = store.Import(contents, true, (FolderForAi(), UnitForAi()));
            AiDoc? first = added.FirstOrDefault(d => d.Kind == AiKind.Brain) ?? added.FirstOrDefault();
            if (first != null)
            {
                SelectNode(first);
                LoadPicked();
            }
        }
        catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not read the file: {0}", e.Message));
        }
    }
}

// What the map editor uses to reach the Enemy AI tab: the "ai" field of a unit type names an AI file.
internal sealed class AiEditorBridge : IEnemyAiEditor
{
    private readonly AiStore store;
    private readonly Action<string, JsonObject, Action, Action> open;

    public AiEditorBridge(AiStore store, Action<string, JsonObject, Action, Action> open)
    {
        this.store = store;
        this.open = open;
    }

    public string DisplayName => L.T("Enemy AI");

    public IEnumerable<string> BrainIds() => store.Brains.Select(b => b.Id).ToList();

    public IEnumerable<string> ApplicableBrainIds(IEnumerable<string> unitNames) => store.ApplicableBrainIds(unitNames);

    public void Edit(IWin32Window owner, string typeName, JsonObject unitType, Action beforeChange, Action afterChange)
    {
        open(typeName, unitType, beforeChange, afterChange);
    }

    public IEnumerable<string> Validate(string typeName, JsonObject unitType)
    {
        string id = Json.Str(unitType, EnemyAiEditors.AiField).Trim();
        if (id.Length > 0 && store.Find(AiKind.Brain, id) == null)
            yield return L.F("The unit type \"{0}\" uses the AI \"{1}\", which is not in the ai folder (the server will use its normal behavior).", typeName, id);
    }
}
