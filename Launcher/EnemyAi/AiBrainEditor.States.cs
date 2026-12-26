using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The States page: the states pane (list or graph) over the sections of the selected state, and the commands on states.
internal sealed partial class AiBrainEditor
{
    private ListEditor statesList = null!;
    private AiGraphView graph = null!;
    private SplitContainer statesSplit = null!;
    private SectionStack sections = null!;
    private Label noState = null!;
    private CollapsibleSection stateSection = null!;
    private CollapsibleSection lookSection = null!;
    private CollapsibleSection shieldSection = null!;
    private AiStateOverview overview = null!;
    private JsonForm stateForm = null!;
    private JsonForm lookForm = null!;
    private JsonForm shieldForm = null!;
    private bool userMovedSplit;

    private void BuildStatesPage()
    {
        // Two states never share a name: a new state and a copy get a free one, and a rename to a used name is refused.
        statesList = new ListEditor(() => AiFields.NewState(StateIds()), DescribeState, 120, copyItem: source => AiFields.CopyState(source, StateIds()),
            addText: "Add state");
        statesList.DrawRows(PaintStateRow, 28);
        statesList.SelectionChanged += OnStateSelected;
        // A state added, copied, moved or deleted: the lists of state names (first state, "goes to") follow, and the file is edited.
        statesList.Edited += () =>
        {
            info.RefreshValues();
            toForm.RefreshValues();
            aiSummonsForm.RefreshValues();
            UpdateWholeSummaries();
            Changed();
        };
        statesList.List.ContextMenuStrip = StateMenu();
        statesList.Toolbar.AddButton.Tip = L.T("New state (Ctrl+Shift+N, Insert in the list)");

        graph = new AiGraphView();
        graph.StateChosen += id => statesList.SelectById(id);
        graph.Edited += () => Edited?.Invoke();

        sections = new SectionStack();
        noState = Hint(L.T("This AI has no states yet. Add the first state with \"Add state\" above."));
        sections.Add(noState);
        overview = new AiStateOverview { Visible = false };
        overview.SectionRequested += name => SectionNamed(name)?.Reveal();
        overview.WayRequested += index =>
        {
            transitionsSection.Reveal();
            transitions.SelectIndex(index);
        };
        overview.RenameRequested += RenameSelectedState;
        overview.SetFirstRequested += SetFirstState;
        sections.Add(overview);

        // The sections go from what is changed most (movement, weapons, ways out) to what is rarely set; the card above
        // says what each one holds. Look, shield and the events of the start open closed.
        BuildBehaviorSections();
        BuildTransitionsSection();
        BuildSummonsSection();
        BuildWorldSection();

        shieldSection = Section(sections, L.T("Shield"), "ai.section.shield", open: false);
        shieldSection.Add(Hint(L.T("The shield of this state. Shield look is the same list as the Formation tab: empty means no bubble, and the unit still takes no damage. tankShield is the player tank.")));
        shieldForm = SectionForm(AiFields.Shield(), _ => StatePartEdited());
        shieldSection.Add(shieldForm);

        lookSection = Section(sections, L.T("Look"), "ai.section.look", open: false);
        lookForm = SectionForm(AiFields.Look(), _ => StatePartEdited());
        lookSection.Add(lookForm);

        stateSection = Section(sections, L.T("Name and events"), "ai.section.state", open: false);
        stateForm = SectionForm(AiFields.State(() => Json.Str(state, "becomes"), () => Json.Str(state, "becomesAi")), OnStateField);
        stateSection.Add(stateForm);

        var top = new Panel { Dock = DockStyle.Fill };
        top.Controls.Add(statesList);
        top.Controls.Add(graph);
        statesSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = LogicalToDeviceUnits(5),
            FixedPanel = FixedPanel.Panel1,
            // A new SplitContainer is 150 x 100 px: on a scaled screen (175%) the minimum sizes below do not fit in it and throw
            // InvalidOperationException, so the tab did not open. Dock gives it its real size afterwards.
            Size = new System.Drawing.Size(LogicalToDeviceUnits(1000), LogicalToDeviceUnits(1000)),
            Panel1MinSize = LogicalToDeviceUnits(90),
            Panel2MinSize = LogicalToDeviceUnits(120)
        };
        statesSplit.Panel1.Controls.Add(top);
        statesSplit.Panel2.Controls.Add(sections);
        // The split is kept for each view: the graph wants more height than the list.
        statesSplit.SplitterMoving += (_, _) => userMovedSplit = true;
        statesSplit.SplitterMoved += (_, _) =>
        {
            if (!userMovedSplit) return;
            userMovedSplit = false;
            LayoutMemory.Set(SplitKey, (int)Math.Round(statesSplit.SplitterDistance * 96.0 / DeviceDpi));
        };
        statesSplit.SizeChanged += (_, _) => RestoreSplit();
        statesSplit.HandleCreated += (_, _) => RestoreSplit();
        statesPage.Controls.Add(statesSplit);
        ShowStateSections(false);
    }

    private string SplitKey => viewSwitch.SelectedIndex == 1 ? "ai.states.graph" : "ai.states.list";

    private int restoredFor = -1;

    private void RestoreSplit()
    {
        if (statesSplit.Height < LogicalToDeviceUnits(260) || restoredFor == viewSwitch.SelectedIndex) return;
        restoredFor = viewSwitch.SelectedIndex;
        int fallback = viewSwitch.SelectedIndex == 1 ? 300 : 190;
        LayoutMemory.Apply(statesSplit, LogicalToDeviceUnits(LayoutMemory.Get(SplitKey, fallback)));
    }

    private void ShowView()
    {
        bool graphView = viewSwitch.SelectedIndex == 1;
        graph.Visible = graphView;
        statesList.Visible = !graphView;
        LayoutMemory.Set("ai.view", viewSwitch.SelectedIndex);
        restoredFor = -1;
        RestoreSplit();
    }

    private string DescribeState(JsonObject item)
    {
        string id = Json.Str(item, "id");
        bool first = doc != null && id.Length > 0 && id == Json.Str(doc.Root, "initial");
        // A behavior of this AI shows by its name (kite), not by its id (new_x_ai_kite).
        string prefix = EmbeddedOf(Json.Str(item, "behavior")) != null ? EmbeddedPrefix : "";
        return AiFields.DescribeState(item, first, runningId.Length > 0 && id == runningId, prefix);
    }

    // The values that run in a state: its own, the behavior of this AI it acts like, or the behavior file.
    private JsonObject? ValuesOf(JsonObject item)
    {
        string behavior = Json.Str(item, "behavior");
        if (behavior.Length == 0) return item;
        JsonObject? embedded = EmbeddedOf(behavior);
        if (embedded != null) return embedded;
        AiDoc? file = store.Find(AiKind.Behavior, behavior);
        return file is { LoadError: null } ? file.Root : null;
    }

    private void PaintStateRow(Graphics g, Rectangle bounds, JsonObject item, bool selected)
    {
        string id = Json.Str(item, "id");
        string behavior = Json.Str(item, "behavior");
        JsonObject? values = ValuesOf(item);
        string what = behavior.Length > 0 ? (EmbeddedOf(behavior) != null ? WithoutPrefix(behavior) : behavior) : Json.Str(Json.ObjOrNull(item, "move"), "mode", "orbit");
        AiStateRows.Paint(g, bounds, item, values, doc != null && id.Length > 0 && id == Json.Str(doc.Root, "initial"),
            runningId.Length > 0 && id == runningId, selected, what, statesList.List.Font);
    }

    private ContextMenuStrip StateMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        menu.Items.Add(MenuItem(L.T("New state"), NewState, "Ctrl+Shift+N"));
        menu.Items.Add(MenuItem(L.T("Duplicate"), DuplicateState, "Ctrl+D"));
        menu.Items.Add(MenuItem(L.T("Rename state..."), RenameSelectedState, "F2"));
        menu.Items.Add(MenuItem(L.T("Set as first state"), SetFirstState));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem(L.T("Move up"), () => MoveState(-1), "Alt+Up"));
        menu.Items.Add(MenuItem(L.T("Move down"), () => MoveState(1), "Alt+Down"));
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem delete = MenuItem(L.T("Delete"), DeleteState, "Delete");
        delete.Tag = TextRole.Bad;
        menu.Items.Add(delete);
        menu.Opening += (_, e) =>
        {
            if (state == null) e.Cancel = true;
        };
        return menu;
    }

    private static ToolStripMenuItem MenuItem(string text, Action action, string? keys = null)
    {
        var item = new ToolStripMenuItem(text);
        if (keys != null) item.ShortcutKeyDisplayString = keys;
        item.Click += (_, _) => action();
        return item;
    }

    // ------------------------------------------------------------------ selection

    private void OnStateSelected(JsonObject? selected)
    {
        state = selected;
        stateId = Json.Str(selected, "id");
        stateForm.Bind(selected);
        lookForm.Bind(selected);
        shieldForm.Bind(selected);
        BindBehavior();
        BindSummons();
        BindWorld();
        BindTransitions();
        graph.SelectState(stateId);
        ShowStateSections(selected != null);
        UpdateSummaries();
    }

    private void ShowStateSections(bool any)
    {
        sections.BeginUpdate();
        noState.Visible = !any;
        noState.Text = doc != null && statesList.Count == 0
            ? L.T("This AI has no states yet. Add the first state with \"Add state\" above.")
            : L.T("Pick a state in the list above to edit it here.");
        overview.Visible = any;
        foreach (CollapsibleSection section in new[] { stateSection, behaviorSection, movementSection, weaponsSection, summonsSection, worldSection, lookSection, shieldSection, transitionsSection })
            section.Visible = any;
        sections.EndUpdate();
    }

    // The summaries of the closed sections, and the colors of the ones that warn.
    private void UpdateSummaries()
    {
        if (state == null) return;
        stateSection.Summary = AiFields.SummaryOfState(state, doc != null && stateId == Json.Str(doc.Root, "initial"));
        lookSection.Summary = AiFields.SummaryOfLook(state);
        shieldSection.Summary = AiFields.SummaryOfShield(state);
        transitionsSection.Summary = AiFields.SummaryOfTransitions(state);
        summonsSection.Summary = AiFields.SummaryOfSummons(state);
        worldSection.Summary = AiFields.SummaryOfActions(state);
        UpdateBehaviorSummaries();
        UpdateOverview();
    }

    // The card over the sections: what the state does, at a glance.
    private void UpdateOverview()
    {
        if (state == null || doc == null) return;
        string id = Json.Str(state, "id");
        var chips = new List<AiStateOverview.Chip>();
        string behavior = Json.Str(state, "behavior");
        if (behavior.Length > 0)
        {
            string name = EmbeddedOf(behavior) != null ? WithoutPrefix(behavior) : behavior;
            chips.Add(new AiStateOverview.Chip("behavior", AiStateStyle.BehaviorGlyph, L.T("Acts like"), name, AiStateStyle.Behavior, true));
        }
        chips.Add(new AiStateOverview.Chip("movement", AiStateStyle.MoveGlyph, L.T("Moves"), AiFields.SummaryOfMovement(values), AiStateStyle.Move, values != null));
        chips.Add(new AiStateOverview.Chip("weapons", AiStateStyle.WeaponGlyph, L.T("Weapons"), AiFields.SummaryOfWeapons(values), AiStateStyle.Weapon,
            values != null && AiStateStyle.Shoots(values)));
        if (AiStateStyle.HasSummons(state))
            chips.Add(new AiStateOverview.Chip("summons", AiStateStyle.SummonGlyph, L.T("Summons"), AiFields.SummaryOfSummons(state), AiStateStyle.Summon, true));
        if (Json.Bool(state, "shield"))
            chips.Add(new AiStateOverview.Chip("shield", AiStateStyle.ShieldGlyph, L.T("Shield"), AiFields.SummaryOfShield(state), AiStateStyle.Shield, true));
        if (AiStateStyle.HasLook(state))
            chips.Add(new AiStateOverview.Chip("look", AiStateStyle.LookGlyph, L.T("Look"), AiFields.SummaryOfLook(state), AiStateStyle.Look, true));
        if (AiStateStyle.HasEvents(state))
            chips.Add(new AiStateOverview.Chip("state", AiStateStyle.EventGlyph, L.T("On start"), AiFields.SummaryOfEvents(state), AiStateStyle.Event, true));
        List<AiStateOverview.Way> ways = Json.Objects(Json.ArrOrNull(state, "transitions"))
            .Select(t => new AiStateOverview.Way(AiFields.WayTarget(t), AiFields.DescribeWhen(t))).ToList();
        overview.Show(id, id == Json.Str(doc.Root, "initial"), runningId.Length > 0 && id == runningId, chips, ways);
    }

    // Look, shield and the like: the list row and the summaries follow.
    private void StatePartEdited()
    {
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    private void OnStateField(FieldSpec spec)
    {
        if (state == null || doc == null) return;
        if (spec.Key == "id") RenameState();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    // A state got a new name: the transitions that go to it and the "first state" follow.
    private void RenameState()
    {
        if (state == null || doc == null) return;
        string newId = Json.Str(state, "id").Trim();
        List<JsonObject> others = Json.Objects(Json.ArrOrNull(doc.Root, "states")).Where(s => !ReferenceEquals(s, state)).ToList();
        // Case is ignored: with "attack" in the list, "Attack" is taken too.
        JsonObject? taken = others.FirstOrDefault(s => AiCatalog.StateIdComparer.Equals(Json.Str(s, "id").Trim(), newId));
        if (newId.Length == 0 || taken != null)
        {
            Ui.ShowError(this, newId.Length == 0 ? L.T("A state needs a name.") : L.F("There is already a state called \"{0}\".", Json.Str(taken, "id")));
            state["id"] = stateId;
            stateForm.RefreshValues();
            return;
        }
        state["id"] = newId;
        // A file edited by hand may have two states with this old name: the transitions and "first state" then stay with the other one,
        // which keeps the name, so renaming one of the two is how such a file is fixed.
        bool oldNameStays = others.Any(s => Json.Str(s, "id") == stateId);
        if (!oldNameStays)
        {
            foreach (JsonObject other in Json.Objects(Json.ArrOrNull(doc.Root, "states")))
            {
                foreach (JsonObject transition in Json.Objects(Json.ArrOrNull(other, "transitions")))
                {
                    if (Json.Str(transition, "to") == stateId) transition["to"] = newId;
                    AiFields.RenameInOptions(transition, stateId, newId);
                }
            }
            if (Json.Str(doc.Root, "initial") == stateId) doc.Root["initial"] = newId;
            if (Json.Str(doc.Root, "downedState") == stateId) doc.Root["downedState"] = newId;
        }
        stateId = newId;
        info.RefreshValues();
        aiSummonsForm.RefreshValues();
        RefreshTransitions();
    }

    // ------------------------------------------------------------------ commands (menus, keys, the list's right-click menu)

    // True when the states list or the graph has the focus: F2 renames the state then, not the file.
    public bool StatesFocused => statesPage.Visible && (statesList.ListFocused || graph.ContainsFocus);

    public bool HasState => state != null;

    public void NewState()
    {
        if (doc == null) return;
        ShowStatesPage();
        statesList.AddItem();
        statesList.FocusList();
    }

    public void DuplicateState()
    {
        if (state == null) return;
        statesList.DuplicateItem();
    }

    public void DeleteState()
    {
        if (state == null) return;
        statesList.DeleteItem();
    }

    public void MoveState(int delta)
    {
        if (state == null) return;
        statesList.MoveItem(delta);
    }

    public void SetFirstState()
    {
        if (state == null || doc == null || stateId.Length == 0) return;
        if (Json.Str(doc.Root, "initial") == stateId) return;
        doc.Root["initial"] = stateId;
        info.RefreshValues();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    // F2 on the list or the graph: asks the new name, with the same rules as the name field of the State section.
    public void RenameSelectedState()
    {
        if (state == null) return;
        string? typed = AiPrompt.Ask(FindForm() ?? (IWin32Window)this, L.T("Rename state"), L.T("New name of the state:"), stateId);
        if (typed == null || typed.Trim() == stateId) return;
        state["id"] = typed.Trim();
        RenameState();
        stateForm.RefreshValues();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    // Shows a state and opens one of its sections ("transitions", "behavior"...): the problems list goes there.
    public void ShowState(string id, string section = "")
    {
        ShowStatesPage();
        if (id.Length > 0) statesList.SelectById(id);
        SectionNamed(section)?.Reveal();
    }

    private CollapsibleSection? SectionNamed(string name) => name switch
    {
        "state" => stateSection,
        "behavior" => behaviorSection,
        "movement" => movementSection,
        "weapons" => weaponsSection,
        "summons" => summonsSection,
        "actions" => worldSection,
        "look" => lookSection,
        "shield" => shieldSection,
        "transitions" => transitionsSection,
        _ => null
    };

    private void ShowStatesPage()
    {
        if (pageSwitch.SelectedIndex != 0) pageSwitch.SelectedIndex = 0;
    }
}
