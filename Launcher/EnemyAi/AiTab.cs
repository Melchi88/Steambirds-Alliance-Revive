using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The "Enemy AI" tab: the units (left), the editor of the AI that runs on the selected one (middle) and the simulator (right), under
// a context bar that says what is open, and over a bottom panel (problems, log, routes).
// Every AI and every behavior is its own .json file in the server's ai folder, so they can be copied, shared and loaded
// as needed; the server reads them again by itself when they change. The parts of the tab are in the AiTab.*.cs files:
// Units (the left panel and the unit), Header (context bar and notice), Picker (the AI on the unit), Actions (file actions),
// Bottom (problems, log, routes and the test), Keys (menus and shortcuts) and Empty (what the middle shows with nothing to edit).
internal sealed partial class AiTab : Panel
{
    private readonly LauncherContext context;
    private readonly AiStore store;
    private readonly AiBrainEditor brainEditor;
    private readonly AiBehaviorEditor behaviorEditor;
    private readonly AiSimView simView;
    private readonly SplitContainer outer;
    private readonly SplitContainer inner;
    private readonly MenuStrip menu;
    private bool splitsBound;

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
    // What the last pick on the map did besides setting the AI (a formation that went off), shown in the notice until the next unit.
    private string followNote = "";
    private Action? mapBefore;
    private Action? mapAfter;
    private AiDoc? picked;
    private AiDoc? loaded;
    private AiDoc? current;
    private bool building;
    // A generic AI was edited: the edits went to this new AI (shown in the notice until it is saved); the switch is queued.
    private AiDoc? divertedTo;
    private string divertedFrom = "";
    private bool diverting;

    public AiTab(LauncherContext context, AiStore store)
    {
        this.context = context;
        this.store = store;
        Dock = DockStyle.Fill;

        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);

        // ---- left: the units and the enemy types (folds to a rail)
        Control left = BuildLeft();

        // ---- middle: the editors, or what to do when there is nothing to edit
        brainEditor = new AiBrainEditor(store) { Visible = false };
        behaviorEditor = new AiBehaviorEditor(store) { Visible = false };
        brainEditor.Edited += OnEdited;
        brainEditor.ValuesFileEdited += OnValuesFileEdited;
        brainEditor.OpenBehaviorFile += OpenBehaviorFile;
        behaviorEditor.Edited += OnEdited;
        var middle = new Panel { Dock = DockStyle.Fill };
        middle.Controls.Add(brainEditor);
        middle.Controls.Add(behaviorEditor);
        middle.Controls.Add(BuildEmpty());

        // ---- right: the simulator
        simView = new AiSimView(context);
        simView.RunningStateChanged += id => brainEditor.SetRunningState(id);
        simView.SummonResolver = ResolveSummon;
        simView.BrainResolver = BrainOf;

        inner = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel2 };
        inner.Panel1.Controls.Add(middle);
        inner.Panel2.Controls.Add(simView);
        outer = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel1 };
        outer.Panel1.Controls.Add(left);
        outer.Panel2.Controls.Add(inner);
        // ---- bottom, under the editor and the simulator: the problems of the open file, the log of the test, the routes of the state
        outer.Panel2.Controls.Add(BuildBottom());

        // ---- top: the context bar (what is open) and the notice under it
        BuildHeader();
        menu = BuildMenu();

        Controls.Add(outer);
        Controls.Add(rail);
        Controls.Add(notice);
        Controls.Add(contextBar);
        Controls.Add(menu);

        store.Changed += OnStoreChanged;
        context.GameFolderChanged += OnGameFolderChanged;
        SizeChanged += (_, _) =>
        {
            BindSplits();
            UpdateLeft();
        };
        FillUnits(false);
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

    // The Formation tab's Phase summons: the AI opens on that state, with one of its sections open.
    public void OpenState(string id, string state, string section)
    {
        if (!OpenBrain(id) || current?.Kind != AiKind.Brain || !brainEditor.Visible) return;
        brainEditor.ShowState(state, section);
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

    // A file was saved, added or removed: the colors (who has an AI file), the AI picker and the enemy types follow, without
    // reloading the unit.
    private void OnStoreChanged()
    {
        unitList.Set(unitGroups, HasAiFile, choice?.Label ?? "", HasPersonalAi);
        if (typesPanel.Visible) typesPanel.Reload();
        UpdateHeader();
    }

    // ------------------------------------------------------------------ layout

    // The splitters are restored once the tab has its real size (a SplitContainer rejects values while it is still 150 px wide):
    // the left panel 300 px (240 on a small screen), the simulator 54% of the rest, both kept between sessions. The editor never
    // goes under 480 px and the simulator under 440 px.
    private void BindSplits()
    {
        if (splitsBound || Width < LogicalToDeviceUnits(1000)) return;
        splitsBound = true;
        try
        {
            outer.Panel1MinSize = LogicalToDeviceUnits(180);
            inner.Panel1MinSize = LogicalToDeviceUnits(EditorMinWidth);
            inner.Panel2MinSize = LogicalToDeviceUnits(SimulatorMinWidth);
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
        {
            // Too narrow for those limits: the panels keep the default ones.
        }
        LayoutMemory.Bind(outer, "ai.left", () => DefaultLeftWidth);
        LayoutMemory.Bind(inner, "ai.sim", () => (int)Math.Round(inner.Width * 96.0 / inner.DeviceDpi * 0.54), true);
    }

    private const int EditorMinWidth = 480;
    private const int SimulatorMinWidth = 440;

    private int DefaultLeftWidth => Screen.FromControl(this).WorkingArea.Width >= 1600 ? 300 : 240;

    // ------------------------------------------------------------------ what the editor shows

    // The editors, the context bar and the simulator follow the file that runs on the unit: the loaded one, else its own AI.
    private void Rebind(bool restart = true)
    {
        AiDoc? own = OwnDoc();
        current = loaded ?? own;
        picked = current;
        bool editable = current != null && current.LoadError == null;
        brainEditor.Visible = editable && current!.Kind == AiKind.Brain;
        behaviorEditor.Visible = editable && current!.Kind == AiKind.Behavior;
        if (editable)
        {
            if (current!.Kind == AiKind.Brain) brainEditor.Bind(current);
            else behaviorEditor.Bind(current);
        }
        UpdateHeader();
        Simulate(restart);
    }

    private void SelectNode(AiDoc doc)
    {
        picked = doc;
        UpdateHeader();
    }
}
