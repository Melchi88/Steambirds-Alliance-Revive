using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Editor of one AI (brain), on two pages. States: the states (a list or a graph) at the top and, under them, the sections of the
// selected state (State, Behavior, Movement, Weapons, Summons, Look, Shield, Transitions). Whole AI: what belongs to the AI
// whatever the state (About, The unit, When it dies). The parts are in the AiBrainEditor.*.cs files.
internal sealed partial class AiBrainEditor : Panel
{
    // Width of the label column of every form of the editor, so the sections line up (pixels at 96 dpi).
    public const int LabelWidth = 168;

    private readonly AiStore store;
    private readonly SegmentedSwitch pageSwitch;
    private readonly SegmentedSwitch viewSwitch;
    private readonly Panel statesPage;
    private readonly Panel wholePage;
    private AiDoc? doc;
    private JsonObject? state;
    private string stateId = "";
    private string runningId = "";
    private FormationLibrary? formations;

    public AiBrainEditor(AiStore store)
    {
        this.store = store;
        Dock = DockStyle.Fill;

        pageSwitch = new SegmentedSwitch(L.T("States"), L.T("Whole AI"))
        {
            Tips = new[] { L.T("The states of the AI and what each one does."), L.T("What belongs to the AI whatever the state: about it, the unit, when it dies.") }
        };
        pageSwitch.SelectedIndexChanged += ShowPage;
        viewSwitch = new SegmentedSwitch(L.T("List"), L.T("Graph"))
        {
            Tips = new[] { L.T("The states as a list (Ctrl+G switches)."), L.T("The states as boxes and arrows (Ctrl+G switches).") }
        };
        viewSwitch.SelectedIndexChanged += ShowView;
        HelpButton help = Ui.Help(L.T("An AI is a set of states (for example: wait, chase, retreat). The unit is in one state at a time. Each state acts like a behavior (how it moves and shoots), may summon units, show a shield or an effect, and has ways out: transitions that say when to change to another state, checked in order.\n\nStates: pick a state in the list (or a box of the graph) and edit it in the sections under it. A closed section shows a summary of what is inside.\nWhole AI: what belongs to the AI whatever the state.\n\nF2 renames the state when the list or the graph has the focus, and the file anywhere else."), L.T("Enemy AI editor"));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), LogicalToDeviceUnits(2))
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(pageSwitch, 0, 0);
        header.Controls.Add(viewSwitch, 2, 0);
        header.Controls.Add(help, 3, 0);
        help.Anchor = AnchorStyles.Right;

        statesPage = new Panel { Dock = DockStyle.Fill };
        wholePage = new Panel { Dock = DockStyle.Fill, Visible = false };
        PerfLog.Time("states page", BuildStatesPage);
        PerfLog.Time("whole AI page", BuildWholePage);

        Controls.Add(statesPage);
        Controls.Add(wholePage);
        Controls.Add(header);

        pageSwitch.SelectedIndex = LayoutMemory.Get("ai.page", 0);
        viewSwitch.SelectedIndex = LayoutMemory.Get("ai.view", 0);
        ShowPage();
        ShowView();
        EditorPrefs.HideUnreadFieldsChanged += ApplyHideUnread;
        ApplyHideUnread();
    }

    // The AI changed (a field, a state, a transition...). Not raised for a behavior file: that is ValuesFileEdited.
    public event Action? Edited;

    // The values of a behavior file were changed from a state that acts like it: that file is unsaved now.
    public event Action<AiDoc>? ValuesFileEdited;

    // Just before such a change is written into the behavior file (the tab keeps the file as it was, for Undo).
    public event Action<AiDoc>? BeforeValuesFileEdit;

    // "Open the file": the editor should show that behavior file.
    public event Action<AiDoc>? OpenBehaviorFile;

    // The state the simulator is running now ("" = none): the graph and the list mark it.
    public void SetRunningState(string id)
    {
        if (id == runningId) return;
        runningId = id;
        graph.SetRunningState(id);
        statesList.List.Invalidate();
        overview.SetRunning(runningId.Length > 0 && stateId == runningId);
    }

    public AiDoc? Doc => doc;

    // What it takes to leave the selected state and to arrive at it (the Routes tab of the bottom panel).
    public string RoutesText => graph.RoutesText;

    public event Action? RoutesChanged
    {
        add => graph.RoutesChanged += value;
        remove => graph.RoutesChanged -= value;
    }

    public string SelectedStateId => stateId;

    protected override void Dispose(bool disposing)
    {
        if (disposing) EditorPrefs.HideUnreadFieldsChanged -= ApplyHideUnread;
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ pages

    // 0 = States, 1 = Whole AI.
    public int Page
    {
        get => pageSwitch.SelectedIndex;
        set => pageSwitch.SelectedIndex = value;
    }

    // 0 = List, 1 = Graph.
    public int View
    {
        get => viewSwitch.SelectedIndex;
        set => viewSwitch.SelectedIndex = value;
    }

    private void ShowPage()
    {
        bool states = pageSwitch.SelectedIndex == 0;
        statesPage.Visible = states;
        wholePage.Visible = !states;
        viewSwitch.Visible = states;
        LayoutMemory.Set("ai.page", pageSwitch.SelectedIndex);
    }

    // A form of a section: as tall as its fields, with the label column of the editor.
    private static JsonForm SectionForm(IEnumerable<FieldSpec> fields, Action<FieldSpec> afterChange, Action? beforeChange = null)
    {
        var form = new JsonForm(fields, beforeChange ?? (() => { }), afterChange);
        form.FitToContent();
        form.MinimumLabelWidth = LabelWidth;
        return form;
    }

    // "open" is how the section starts when the person never opened or closed it.
    private static CollapsibleSection Section(SectionStack stack, string title, string memoryKey, bool open = true)
    {
        var section = new CollapsibleSection(title) { Expanded = open, MemoryKey = memoryKey };
        stack.Add(section);
        return section;
    }

    private static Label Hint(string text)
    {
        Label label = Ui.Wrapping(text, 420, true);
        label.Margin = new Padding(3, 2, 3, 6);
        label.MaximumSize = Size.Empty;
        label.AutoSize = true;
        label.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        return label;
    }

    private void ApplyHideUnread()
    {
        movementForm.HideUnread = EditorPrefs.HideUnreadFields;
    }

    // The unit in the simulator changed: the notes beside the speed and spin fields show its numbers.
    public void RefreshNotes() => movementForm.RefreshNotes();

    // ------------------------------------------------------------------ binding

    public void Bind(AiDoc document)
    {
        doc = document;
        formations = null;
        BindWholeAi();
        JsonArray? states = Json.ArrOrNull(document.Root, "states");
        int keep = Json.Objects(states).Select((s, i) => (s, i)).FirstOrDefault(p => stateId.Length > 0 && Json.Str(p.s, "id") == stateId).i;
        bool found = stateId.Length > 0 && Json.Objects(states).Any(s => Json.Str(s, "id") == stateId);
        statesList.Bind(states, () => Json.Arr(document.Root, "states"), found ? keep : -1);
        graph.Bind(document.Root);
        graph.SelectState(stateId);
    }

    private IEnumerable<string> StateIds()
    {
        return doc == null ? Enumerable.Empty<string>() : Json.Objects(Json.ArrOrNull(doc.Root, "states")).Select(s => Json.Str(s, "id")).Where(s => s.Length > 0).ToList();
    }

    // The formation files, read once per AI shown (the AI's formation names its summoned pieces, the places member:<id>).
    private FormationLibrary Formations()
    {
        if (formations != null) return formations;
        try
        {
            formations = FormationLibrary.Load(LauncherPaths.AiFolder);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            formations = new FormationLibrary();
        }
        return formations;
    }

    private IEnumerable<string> FormationIds() => Formations().ById.Keys.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();

    // The formation this AI brings: its "formation" field, else the formation whose leader runs this AI.
    private FormationFile? FormationOfAi()
    {
        if (doc == null) return null;
        FormationLibrary library = Formations();
        return library.Get(Json.Str(doc.Root, "formation")) ?? library.ForAi(doc.Id);
    }

    private void Changed()
    {
        graph.RedrawFromFile();
        UpdateOverview();
        statesList.List.Invalidate();
        Edited?.Invoke();
    }
}
