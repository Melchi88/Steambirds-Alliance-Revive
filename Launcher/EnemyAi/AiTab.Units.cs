using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The left panel of the Enemy AI tab (Units and Enemy types, folded to a rail with Ctrl+B) and the unit in the simulator.
internal sealed partial class AiTab
{
    private AiUnitList unitList = null!;
    private EnemyTypesPanel typesPanel = null!;
    private SegmentedSwitch leftSwitch = null!;
    private SideRail rail = null!;
    private List<AiUnitGroup> unitGroups = new List<AiUnitGroup>();
    private readonly Dictionary<string, AiUnitChoice> byLabel = new Dictionary<string, AiUnitChoice>(StringComparer.OrdinalIgnoreCase);
    private static string lastChoiceLabel = "";
    // The left panel: open when the user wants it (kept between sessions) and there is room for it; forced open by a click on the
    // rail even when there is not.
    private bool leftWanted = true;
    private bool leftDecided;
    private bool leftForced;

    private Control BuildLeft()
    {
        unitList = new AiUnitList(L.T("Click a unit to fly it in the simulator."));
        unitList.Chosen += OnUnitChosen;
        typesPanel = new EnemyTypesPanel(() => store.Brains.Select(b => b.Id)) { Visible = false };
        typesPanel.TypeChosen += OnTypeChosen;
        // Types were added, changed or deleted: the unit list shows them.
        typesPanel.TypesChanged += () => FillUnits(true);

        leftSwitch = new SegmentedSwitch(L.T("Units"), L.T("Enemy types"))
        {
            Tips = new[]
            {
                L.T("Every unit, by where it lives: dungeons, biomes of the open world, the enemy types (Generic) and all game units."),
                L.T("The types of enemies.json: their name, template, AI and death unit.")
            }
        };
        leftSwitch.SelectedIndexChanged += ShowLeftTab;
        HelpButton legend = Ui.Help(L.T("Green: the unit already has its own AI (not a generic one). Another color: the unit has no AI file. Any other unit runs the AI its type or its folder gives it.\n\nClick a unit to fly it in the simulator; its AI opens in the editor. The Kind box has \"Any armed unit\" to hide the walls, the scenery and the units with no guns."),
            L.T("Units"));
        legend.Anchor = AnchorStyles.Right;
        var collapse = new ThemedButton { Glyph = "", Compact = true, Kind = ButtonKind.Quiet, Tip = L.T("Hide the left panel (Ctrl+B)") };
        collapse.Click += (_, _) => SetLeftOpen(false);
        collapse.Anchor = AnchorStyles.Right;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(LogicalToDeviceUnits(2), LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(2))
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(leftSwitch, 0, 0);
        header.Controls.Add(legend, 2, 0);
        header.Controls.Add(collapse, 3, 0);

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(unitList);
        body.Controls.Add(typesPanel);
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(body);
        left.Controls.Add(header);

        rail = new SideRail(L.T("Units"), L.T("Show the left panel (Ctrl+B)")) { Visible = false };
        rail.Opened += () => SetLeftOpen(true);
        leftSwitch.SelectedIndex = Math.Clamp(LayoutMemory.Get("ai.left.tab", 0), 0, 1);
        ShowLeftTab();
        return left;
    }

    private void ShowLeftTab()
    {
        bool types = leftSwitch.SelectedIndex == 1;
        if (types)
        {
            typesPanel.Reload();
            ShowTypeOfChoice();
        }
        typesPanel.Visible = types;
        unitList.Visible = !types;
        LayoutMemory.Set("ai.left.tab", leftSwitch.SelectedIndex);
    }

    // Enemy types selects the type of the unit in the simulator, when it is one of enemies.json.
    private void ShowTypeOfChoice()
    {
        if (typesPanel.Visible || leftSwitch.SelectedIndex == 1) typesPanel.ShowType(choice != null && choice.InEnemiesJson ? choice.TypeId : "");
    }

    // Opens the left panel on the Enemy types tab (Unit > Enemy types).
    private void ShowEnemyTypes()
    {
        leftSwitch.SelectedIndex = 1;
        SetLeftOpen(true);
    }

    // Ctrl+B, the rail and the button of the panel: the choice is kept between sessions.
    private void SetLeftOpen(bool open)
    {
        leftWanted = open;
        leftForced = open;
        leftDecided = true;
        LayoutMemory.SetFlag("ai.left.open", open);
        UpdateLeft();
    }

    // Folds the left panel when the user closed it, or when the editor and the simulator would get narrower than they can be.
    // The first time, a small screen (under 1600 px) starts with it folded.
    private void UpdateLeft()
    {
        if (!leftDecided && Width >= LogicalToDeviceUnits(1000))
        {
            leftDecided = true;
            leftWanted = LayoutMemory.Flag("ai.left.open", Screen.FromControl(this).WorkingArea.Width >= 1600);
        }
        if (!leftDecided) return;
        int leftWidth = outer.Panel1Collapsed ? LogicalToDeviceUnits(LayoutMemory.Get("ai.left", DefaultLeftWidth)) : outer.SplitterDistance;
        bool fits = Width >= leftWidth + outer.SplitterWidth + LogicalToDeviceUnits(EditorMinWidth + SimulatorMinWidth) + inner.SplitterWidth;
        bool show = leftWanted && (fits || leftForced);
        if (outer.Panel1Collapsed == !show) return;
        SuspendLayout();
        outer.Panel1Collapsed = !show;
        rail.Visible = !show;
        ResumeLayout(true);
    }

    private void OnUnitChosen(AiUnitChoice unit)
    {
        if (building) return;
        if (choice != null && unit.Label == choice.Label && ReferenceEquals(choice, unit)) return;
        ApplyChoice(unit, false);
    }

    // A type picked in Enemy types goes into the simulator like its entry of the Generic folder.
    private void OnTypeChosen(string id)
    {
        AiUnitChoice? unit = byLabel.Values.FirstOrDefault(c => c.InEnemiesJson && c.TypeId.Equals(id, StringComparison.OrdinalIgnoreCase));
        // A type that Settings > Units keeps out of the Generic folder is still the type of enemies.json: it goes into the simulator.
        unit ??= AiUnits.EnemyTypes(System.IO.Path.Combine(LauncherPaths.ServerFolder, "enemies.json"))
            .FirstOrDefault(c => c.TypeId.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (unit != null) OnUnitChosen(unit);
    }

    // ------------------------------------------------------------------ the unit

    // Fills the list of units (the enemy types of enemies.json first, then the game units) and picks one.
    // keepState: the same unit stays (and what is loaded on it) instead of starting over.
    private void FillUnits(bool keepState, string? force = null, Func<AiUnitChoice, bool>? find = null)
    {
        string wanted = force ?? choice?.Label ?? lastChoiceLabel;
        unitGroups = PerfLog.Time("unit groups", () => AiUnitOrigins.Build(LauncherPaths.ServerFolder, false, mapChoice));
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
        PerfLog.Time("unit list rows", () => unitList.Set(unitGroups, HasAiFile, pick?.Label ?? "", HasPersonalAi));
        PerfLog.Time("load the first unit", () => ApplyChoice(pick, keepState && sameUnit));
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
        ShowTypeOfChoice();
        simView.SetUnit(unit, unit?.LeaderChoice == null ? null : AiSimSetups.Build(unit.LeaderChoice, BrainOf));
        AiUnits.CurrentGuns = simView.UnitGuns.ToList();
        AiUnitBase.Set(simView.UnitStats, simView.UnitTuning);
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

    // The unit the new AIs are made for (the game unit of the type, else its name) and the folder they go to.
    private string UnitForAi() => choice == null ? "" : choice.UnitName.Length > 0 ? choice.UnitName : choice.IsType ? choice.TypeName : "";

    private string FolderForAi() => choice != null && choice.AiFolder.Length > 0 ? choice.AiFolder : AiHomeFolders.Of(UnitForAi(), "");

    private bool IsDungeonChoice() =>
        choice != null && choice.AiFolder.StartsWith("dungeons/", StringComparison.OrdinalIgnoreCase);

    // True when the unit is the type the map editor (or the open world list) opened the tab for.
    private bool IsMapChoice() =>
        mapChoice != null && choice != null && (ReferenceEquals(choice, mapChoice) || choice.Label == mapChoice.Label);
}
