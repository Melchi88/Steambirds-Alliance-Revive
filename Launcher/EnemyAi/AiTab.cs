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
    // Undo and Redo of the open file (and of the behavior files its states change); restoring = a step is being put back, so what the
    // editors say while they show it again is not an edit.
    private readonly AiHistory history = new AiHistory();
    private bool restoring;

    public AiTab(LauncherContext context, AiStore store)
    {
        this.context = context;
        this.store = store;
        store.FirstSave = AskFirstSave;
        Dock = DockStyle.Fill;

        if (EditorAssets.Current.Folder.Length == 0) PerfLog.Time("game assets", () => EditorAssets.Load(context.GameFolder));

        // ---- left: the units and the enemy types (folds to a rail)
        Control left = PerfLog.Time("units list", BuildLeft);

        // ---- middle: the editors, or what to do when there is nothing to edit
        brainEditor = PerfLog.Time("brain editor", () => new AiBrainEditor(store) { Visible = false });
        behaviorEditor = PerfLog.Time("behavior editor", () => new AiBehaviorEditor(store) { Visible = false });
        brainEditor.Edited += OnEdited;
        brainEditor.ValuesFileEdited += OnValuesFileEdited;
        brainEditor.OpenBehaviorFile += OpenBehaviorFile;
        behaviorEditor.Edited += OnEdited;
        brainEditor.BeforeValuesFileEdit += history.Track;
        var middle = new Panel { Dock = DockStyle.Fill };
        middle.Controls.Add(brainEditor);
        middle.Controls.Add(behaviorEditor);
        middle.Controls.Add(BuildEmpty());

        // ---- right: the simulator
        simView = PerfLog.Time("simulator view", () => new AiSimView(context));
        simView.RunningStateChanged += id => brainEditor.SetRunningState(id);
        simView.SummonResolver = ResolveSummon;
        simView.BrainResolver = BrainOf;
        // The speed and turn multipliers of the type are in the simulator: the notes beside the speed and spin fields follow them.
        simView.TuningEdited += () =>
        {
            AiUnitBase.Set(simView.UnitStats, simView.UnitTuning);
            brainEditor.RefreshNotes();
            behaviorEditor.RefreshNotes();
        };

        inner = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel2 };
        inner.Panel1.Controls.Add(middle);
        inner.Panel2.Controls.Add(simView);
        outer = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5, FixedPanel = FixedPanel.Panel1 };
        outer.Panel1.Controls.Add(left);
        outer.Panel2.Controls.Add(inner);
        // ---- bottom, under the editor and the simulator: the problems of the open file, the log of the test, the routes of the state
        outer.Panel2.Controls.Add(PerfLog.Time("problems and log", BuildBottom));

        // ---- top: the context bar (what is open) and the notice under it
        PerfLog.Time("header", BuildHeader);
        menu = PerfLog.Time("menu", BuildMenu);

        Controls.Add(outer);
        Controls.Add(rail);
        Controls.Add(notice);
        Controls.Add(unitInfo.Bar);
        Controls.Add(contextBar);
        Controls.Add(menu);

        store.Changed += OnStoreChanged;
        context.GameFolderChanged += OnGameFolderChanged;
        SizeChanged += (_, _) =>
        {
            BindSplits();
            UpdateLeft();
        };
        PerfLog.Time("fill the unit list", () => FillUnits(false));
        SetUpHelp();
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
        // A new AI for this unit goes to the folder of the dungeon it was sent from.
        mapChoice.AiFolder = IsWorldEnemy ? AiCatalog.WorldFolder : AiHomeFolders.Of(mapChoice.UnitName, EnemyAiEditors.OpenMapFile?.Invoke() ?? "");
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

    // A brain, a behavior or a package dropped on the launcher. A file already in the ai folder just opens.
    // One from anywhere else is added unsaved: Save writes it into brains\ or behaviors\ (the folder the path names,
    // or brains\world when it names none or names generic, which would be locked as soon as it was saved).
    // The note is set when an id that already existed was given another name, so nothing already here is overwritten.
    public string? OpenDropped(string path, string text)
    {
        string full = Path.GetFullPath(path);
        AiDoc? known = store.FindByPath(full);
        if (known != null)
        {
            ShowDoc(known);
            return null;
        }
        if (JsonFileDrop.IsInside(store.BrainsFolder, full) || JsonFileDrop.IsInside(store.BehaviorsFolder, full))
        {
            AiKind kind = JsonFileDrop.IsInside(store.BrainsFolder, full) ? AiKind.Brain : AiKind.Behavior;
            string id = AiCatalog.CleanId(Path.GetFileNameWithoutExtension(full));
            if (id.Length == 0) throw new FormatException(L.T("The file name is not a valid id (lowercase letters, digits and _)."));
            if (store.Find(kind, id) != null) throw new IOException(L.F("There is already a file called \"{0}\".", id));
            ShowDoc(store.AdoptOnDisk(kind, full, text));
            return null;
        }

        AiPackage.Contents contents = AiPackage.Read(text, Path.GetFileNameWithoutExtension(full));
        string? fromPath = JsonFileDrop.BrainOrigin(full);
        // A copy of a generic AI is not saved into generic: that folder is protected the moment the file is on the disk.
        string origin = fromPath == null || fromPath.Length == 0 || AiLibrary.IsGenericOrigin(fromPath) ? AiCatalog.WorldFolder : fromPath;
        List<AiDoc> added = store.Import(contents, false, contents.Brains.Count > 0 ? (origin, "") : null);
        AiDoc? open = added.FirstOrDefault(d => d.Kind == AiKind.Brain) ?? added.FirstOrDefault();
        if (open == null) throw new FormatException(L.T("This is not a map, a room, a formation or an AI file."));
        ShowDoc(open);

        var renamed = new List<string>();
        int n = 0;
        foreach ((string id, _) in contents.Behaviors.Concat(contents.Brains))
        {
            if (n >= added.Count) break;
            AiDoc doc = added[n++];
            string clean = AiCatalog.CleanId(id);
            if (clean.Length == 0 || doc.Id.Equals(clean, StringComparison.OrdinalIgnoreCase)) continue;
            renamed.Add(L.F("\"{0}\" is already an AI file, so this file was opened as \"{1}\". Save writes it to the AI folder.", clean, doc.Id));
        }
        return renamed.Count == 0 ? null : string.Join("\n", renamed);
    }

    // Shows this document: a brain on the unit that uses it, when one does, and a behavior on its own.
    private void ShowDoc(AiDoc doc)
    {
        if (doc.Kind == AiKind.Brain)
        {
            AiUnitChoice? owner = byLabel.Values.FirstOrDefault(c => string.Equals(c.OwnAi, doc.Id, StringComparison.OrdinalIgnoreCase));
            if (owner != null && !ReferenceEquals(owner, choice) && owner.Label != choice?.Label) ApplyChoice(owner, false);
        }
        SelectNode(doc);
        picked = doc;
        LoadPicked();
    }

    // The Formation tab's Summons tab: the AI opens on that state, with one of its sections open.
    public void OpenState(string id, string state, string section)
    {
        if (!OpenBrain(id) || current?.Kind != AiKind.Brain || !brainEditor.Visible) return;
        brainEditor.ShowState(state, section);
    }

    // The files with unsaved changes, and saving them all: for Save all and the window that asks when the launcher closes.
    public IReadOnlyList<AiDoc> Unsaved()
    {
        // An edit of a generic AI that still waits to become a copy (the value was in its field until now) is moved first.
        if (diverting) DivertToCopy();
        return store.Unsaved();
    }

    public bool SaveUnsaved() => TrySaveAll();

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
        // A file that was saved is what the disk holds: Undo back to it makes it clean again.
        foreach (AiDoc saved in HistoryDocs().Where(d => !d.Dirty && !d.IsNew)) history.Saved(saved);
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
        // The file as it is shown now is where its history goes on from (a file read from the disk again starts a new one).
        foreach (AiDoc shown in HistoryDocs()) history.Track(shown);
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
