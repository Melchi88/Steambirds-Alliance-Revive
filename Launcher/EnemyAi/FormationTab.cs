using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The "Formation" tab: who is born with a leader, where they sit, and the links between them. Each piece still has its own AI.
// The formation files are on the left (they fold to a rail), the editor tabs of the open formation in the middle and its simulator
// on the right, under a context bar that says what is open and over a bottom panel with the problems. The parts of the tab are in
// the FormationTab.*.cs files: Files (the file list and the file actions), Header (context bar), Pages (the editor tabs), Lists
// (members, links and points), Rows (how their rows are drawn), Summons (the phase summons overview), Simulator, Problems
// (bottom panel) and Keys (menus, shortcuts).
internal sealed partial class FormationTab : UserControl
{
    private readonly LauncherContext context;
    private readonly AiStore aiStore;
    private readonly FormationStore store;
    private readonly AiSimView simView;
    private readonly SplitContainer outer;
    private readonly SplitContainer inner;
    private FormationFile? current;
    private bool filling;
    private bool splitsBound;
    private MenuStrip menuBar = null!;

    // store: owned by the window, like the AI store, so the unsaved formations outlive this tab.
    public FormationTab(LauncherContext context, AiStore aiStore, FormationStore store)
    {
        this.context = context;
        this.aiStore = aiStore;
        this.store = store;
        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);
        simView = new AiSimView(context, true) { Dock = DockStyle.Fill };
        Dock = DockStyle.Fill;

        // ---- left: the formation files (folds to a rail)
        Control left = BuildFiles();

        // ---- middle: the editor tabs; right: the simulator
        inner = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel2 };
        inner.Panel1.Controls.Add(BuildPages());
        inner.Panel2.Controls.Add(BuildPreview());
        outer = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel1 };
        outer.Panel1.Controls.Add(left);
        outer.Panel2.Controls.Add(inner);
        // ---- bottom, under the editor and the simulator: the problems
        outer.Panel2.Controls.Add(BuildBottom());

        // ---- top: the context bar (what is open)
        BuildHeader();
        menuBar = BuildMenu();

        Controls.Add(outer);
        Controls.Add(rail);
        Controls.Add(contextBar);
        Controls.Add(menuBar);

        SizeChanged += (_, _) =>
        {
            BindSplits();
            UpdateLeft();
        };
        // The leader's AI may have been edited in the Enemy AI tab: the overview of its summons and the simulator follow when this
        // tab shows again.
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            FillSummons();
            ReloadSimulator();
        };
        AiReferences.Renamed += OnReferencesRenamed;
        LoadFiles(null);
        SetUpHelp();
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

    private const int EditorMinWidth = 540;
    private const int SimulatorMinWidth = 360;

    private int DefaultLeftWidth => Screen.FromControl(this).WorkingArea.Width >= 1600 ? 240 : 200;

    // The splitters get their limits once the tab has its real size, then the widths the user left (LayoutMemory).
    private void BindSplits()
    {
        if (splitsBound || Width < LogicalToDeviceUnits(900)) return;
        splitsBound = true;
        try
        {
            outer.Panel1MinSize = LogicalToDeviceUnits(150);
            inner.Panel1MinSize = LogicalToDeviceUnits(EditorMinWidth);
            inner.Panel2MinSize = LogicalToDeviceUnits(SimulatorMinWidth);
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // Too narrow for those limits: the panels keep the default ones.
        }
        LayoutMemory.Bind(outer, "formation.left", () => DefaultLeftWidth);
        LayoutMemory.Bind(inner, "formation.sim", () => (int)Math.Round(inner.Width * 96.0 / inner.DeviceDpi * 0.5), true);
    }

    // ------------------------------------------------------------------ the open formation

    private void Show(FormationFile? file)
    {
        current = file;
        filling = true;
        if (file != null) file.Leader ??= new FormationWho();
        ShowLeader(file);
        memberEditor.SetChainSpacing(file?.Spacing ?? 1.7f);
        members.Items.Clear();
        if (file != null)
            foreach (FormationMember member in file.Members) members.Items.Add(MemberText(member));
        pointList.Items.Clear();
        if (file != null)
            foreach (FormationPoint point in file.Points) pointList.Items.Add(PointText(point));
        FillStates();
        FillStartState();
        filling = false;
        if (members.Items.Count > 0) members.SelectedIndex = 0;
        else ShowMember();
        RefreshLinks(null);
        if (pointList.Items.Count > 0) pointList.SelectedIndex = 0;
        else ShowPoint();
        if (stateList.Items.Count > 0) stateList.SelectedIndex = 0;
        else ShowState();
        FillSummons();
        RefreshCanvas();
        UpdateListButtons();
        UpdateHeader();
        UpdateTabTitles();
        ShowProblems();
    }

    // Something of the open formation changed: it is unsaved until Save.
    private void Touch()
    {
        if (filling || current == null) return;
        dirtyIds.Add(current.Id);
        RefreshCurrentLabel();
        UpdateHeader();
        UpdateTabTitles();
        ShowProblems();
    }

    // The ids of the formations changed and not saved.
    private HashSet<string> dirtyIds => store.Dirty;

    // Before this tab is built again: what its fields still hold goes into the open formation, which the store keeps.
    public void TakeFields() => Pull();

    // What the fields hold goes into the formation before it is written.
    private void Pull()
    {
        if (current == null) return;
        // A state id still being typed goes in first.
        stateEditor.Commit();
        current.Name = current.Id;
        current.Description = descriptionBox.Text;
        current.Leader ??= new FormationWho();
        current.Leader.Unit = leaderUnit.Value;
        current.Leader.Ai = AiFill.Id(leaderAi);
        current.Spacing = (float)spacing.Value;
        current.BindToUnit = bindToUnit.Checked;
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
}
