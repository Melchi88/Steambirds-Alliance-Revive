using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// The "Units" list of Settings > Units.
internal sealed partial class UnitOriginsPage
{
    private sealed class UnitRow
    {
        public string Unit = "";
        public string Name = "";
        public GameUnit? Game;
        public UnitOrigin? Origin;
        public string Places = "";
        public bool Leftover;
        public UnitCredits Credits = UnitCredits.Nothing;
        public string Search = "";
        // What the unit is in a fight, and its crowd resistance now (UnitOriginsPage.Resistance.cs).
        public SteambirdsShared.UnitRole Role;
        public bool AiLadder;
        public bool ResistanceOwn;
        public string ResistanceShort = "";
        public string ResistanceLong = "";

        public int Guns => Game?.Guns.Count(g => g.Damage > 0f) ?? 0;
        public double Health => Game?.MaxHealth ?? 0;
        public CreditKind Kind => Credits.Primary?.Credit ?? CreditKind.None;
    }

    private RecordGrid<UnitRow> units = null!;
    private List<UnitRow> unitRows = new List<UnitRow>();

    private void BuildUnitGrid()
    {
        units = new RecordGrid<UnitRow>("units.list", u => u.Unit,
            new RecordColumn<UnitRow> { Header = L.T("Unit"), Width = 160, Bold = true, Text = u => u.Unit, CellTip = u => u.Unit },
            new RecordColumn<UnitRow> { Header = L.T("Name in the game"), Width = 100, Text = u => u.Name, Muted = _ => true, CellTip = u => u.Name },
            RoleColumn(),
            ResistanceColumn(),
            new RecordColumn<UnitRow> { Header = L.T("Comes from"), Width = 120, Text = u => u.Places, Muted = u => u.Leftover, CellTip = u => u.Places },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Own AI"), Width = 120, Fill = true,
                Tip = L.T("The AI made for the unit (+ how many more there are)."),
                Text = u => u.Credits.Ais.Count > 0 ? u.Credits.Ais[0].Id + More(u.Credits.Ais.Count) : "",
                CellTip = u => string.Join("\n", u.Credits.Ais.Select(a => a.Id + "  ·  " + CreditLook.Label(a.Credit)))
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Default AI"), Width = 130,
                Tip = L.T("The AI the unit runs when nothing else names one. Click the arrow to pick another."),
                Text = DefaultAiOf,
                // Gray: it follows the default of the page. White: picked for this unit.
                Muted = u => string.IsNullOrEmpty(u.Origin?.Ai),
                CellTip = u => string.IsNullOrEmpty(u.Origin?.Ai) ? L.F("{0}  (default of the page)", PageDefaultAi) : L.F("{0}  (picked for this unit)", u.Origin!.Ai),
                Pick = ShowAiPicker
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Made by"), Width = 126,
                Tip = L.T("Who made its AI or formation."),
                Text = u => u.Credits.Primary == null ? "" : CreditLook.Label(u.Kind),
                Order = (a, b) => a.Kind.CompareTo(b.Kind),
                CellTip = u => u.Credits.Primary == null ? "" : CreditLook.Explanation(u.Kind),
                Paint = (g, room, u, back) =>
                {
                    if (u.Credits.Primary != null) CreditLook.DrawBadge(g, units.View, room, u.Kind, units.View.Font, back);
                }
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Ready"), Width = 58,
                Tip = L.T("Finished: the open world keeps the unit when only finished units spawn."),
                Text = u => u.Credits.Primary == null ? "" : u.Credits.Primary.Ready ? L.T("yes") : L.T("no"),
                Order = (a, b) => ReadyRank(a.Credits.Primary).CompareTo(ReadyRank(b.Credits.Primary)),
                Paint = (g, room, u, _) => PaintReady(g, room, u.Credits.Primary)
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Formation"), Width = 96,
                Tip = L.T("The formation the unit leads."),
                Text = u => u.Credits.Formations.Count == 0 ? "" : u.Credits.Formations[0].Id + More(u.Credits.Formations.Count),
                CellTip = u => string.Join(", ", u.Credits.Formations.Select(f => f.Id))
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Guns"), Width = 50, Right = true, DescendingFirst = true,
                Tip = L.T("Guns that do damage."),
                Text = u => u.Guns > 0 ? u.Guns.ToString() : "",
                Order = (a, b) => a.Guns.CompareTo(b.Guns)
            },
            new RecordColumn<UnitRow>
            {
                Header = L.T("Health"), Width = 64, Right = true, DescendingFirst = true,
                Text = u => u.Game == null ? "" : Short(u.Health),
                CellTip = u => u.Game == null ? "" : u.Health.ToString("N0"),
                Order = (a, b) => a.Health.CompareTo(b.Health)
            });
        units.SelectionChanged += () => { ShowStatus(); ShowDetails(); };
        units.Activated += u => Later(() => EditPlaces(u.Unit));
        units.MenuRequested += ShowUnitMenu;
    }

    private static int ReadyRank(CreditFile? file) => file == null ? 2 : file.Ready ? 0 : 1;

    private void PaintReady(Graphics g, Rectangle room, CreditFile? entry)
    {
        if (entry == null) return;
        var box = new Rectangle(room.X, room.Y, Math.Min(room.Width, units.View.LogicalToDeviceUnits(24)), room.Height);
        if (!Icons.Available)
        {
            TextRenderer.DrawText(g, entry.Ready ? L.T("yes") : L.T("no"), units.View.Font, room, Theme.P.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return;
        }
        // Segoe MDL2: a check mark, or a warning sign.
        Icons.Draw(g, entry.Ready ? "\uE73E" : "\uE7BA", box, entry.Ready ? Theme.P.Good : Theme.P.Warn, 10f);
    }

    private static string More(int count) => count > 1 ? "  +" + (count - 1) : "";

    // Walls and test dummies have health in the billions: the column says "1 B", the tooltip the whole number.
    private static string Short(double value) =>
        value >= 1e9 ? (value / 1e9).ToString("0.#") + " B" : value >= 1e6 ? (value / 1e6).ToString("0.#") + " M" : value.ToString("N0");

    private string DefaultAiOf(UnitRow u) => u.Origin?.Ai is { Length: > 0 } own ? own : PageDefaultAi;

    // The drop-down of the "Default AI" cell.
    private void ShowAiPicker(UnitRow u, Point screen)
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        AddDefaultAiChoices(menu.Items, new List<UnitRow> { u });
        menu.Show(screen);
    }

    // The default AI of the picked units as menu items: the page default, the AIs made for the unit (one unit only), the
    // generic ones. The one they all have is ticked.
    private void AddDefaultAiChoices(ToolStripItemCollection items, List<UnitRow> picked)
    {
        List<string> names = picked.Select(u => u.Unit).ToList();
        List<string> now = picked.Select(u => u.Origin?.Ai ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        void Choice(string id, string text)
        {
            var item = new ToolStripMenuItem(text) { Checked = now.Count == 1 && id.Equals(now[0], StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) => Later(() => SetUnitAi(names, id));
            items.Add(item);
        }
        void Group(string title, List<string> ids)
        {
            if (ids.Count == 0) return;
            items.Add(new ToolStripSeparator());
            items.Add(new ToolStripMenuItem(title) { Enabled = false });
            foreach (string id in ids) Choice(id, id);
        }
        Choice("", L.F("{0}  (default of the page)", PageDefaultAi));
        if (names.Count == 1)
        {
            var fit = UnitLists.Applicable(names[0]);
            Group(L.T("Made for this unit"), fit.Where(r => r.Specific).Select(r => r.Id).ToList());
            Group(L.T("Generic AIs"), fit.Where(r => !r.Specific).Select(r => r.Id).ToList());
        }
        else
            Group(L.T("Generic AIs"), GenericAiIds().ToList());
    }

    // ------------------------------------------------------------------ the rows

    private void ReadUnitRows()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameUnit unit in EditorAssets.Current.ListedUnits) names.Add(unit.Name);
        if (file != null)
        {
            foreach (string name in file.Units.Keys) names.Add(name);
        }
        unitRows = names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(MakeRow).ToList();
    }

    private UnitRow MakeRow(string name)
    {
        UnitOrigin? o = null;
        file?.Units.TryGetValue(name, out o);
        EditorAssets.Current.Units.TryGetValue(name, out GameUnit? game);
        var row = new UnitRow
        {
            Unit = name,
            Name = EditorAssets.UnitNames.TryGetValue(name, out string? shown) ? shown : "",
            Game = game,
            Origin = o,
            Credits = credits.Of(name)
        };
        if (o != null && o.Any)
        {
            var places = o.Dungeons.OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .Concat(o.World.OrderBy(w => w, StringComparer.OrdinalIgnoreCase)).ToList();
            if (o.Generic) places.Add(L.T("Generic"));
            row.Places = string.Join(", ", places);
        }
        else
        {
            row.Leftover = true;
            row.Places = L.T(SteambirdsShared.UnitLeftoverCategories.LabelOf(CategoryOf(name, game)));
        }
        FillResistance(row);
        row.Search = string.Join("\n", new[] { row.Unit, row.Name }
            .Concat(row.Credits.Own.SelectMany(f => new[] { f.Id, f.Author })));
        return row;
    }

    private string CategoryOf(string name, GameUnit? game) => file != null
        ? file.CategoryOf(name, game?.Wall ?? false, game?.Player ?? false, game?.Boss ?? false, game?.Armed ?? false)
        : SteambirdsShared.UnitLeftoverCategories.Classify(name, game?.Wall ?? false, game?.Player ?? false, game?.Boss ?? false, game?.Armed ?? false);

    private bool PlaceKeeps(UnitRow u)
    {
        const int all = 0, withOrigin = 1, noOrigin = 2, generic = 3, firstPlace = 4;
        int show = placeBox.SelectedIndex < 0 ? all : placeBox.SelectedIndex;
        UnitOrigin? origin = u.Origin;
        if (show == all) return true;
        if (show == withOrigin) return origin != null && origin.Any;
        if (show == noOrigin) return origin == null || !origin.Any;
        if (show == generic) return origin != null && origin.Generic;
        int place = show - firstPlace;
        if (place < dungeons.Count) return origin != null && origin.Dungeons.Contains(dungeons[place].Id);
        place -= dungeons.Count;
        if (place < biomes.Count) return origin != null && origin.World.Contains(biomes[place].Id);
        place -= biomes.Count;
        if (place < 0 || place >= SteambirdsShared.UnitLeftoverCategories.All.Length) return false;
        if (origin != null && origin.Any) return false;
        return CategoryOf(u.Unit, u.Game).Equals(SteambirdsShared.UnitLeftoverCategories.All[place].Id, StringComparison.OrdinalIgnoreCase);
    }

    private void ShowUnits()
    {
        string find = searchBox.Text.Trim();
        List<UnitRow> scoped = unitRows.Where(u =>
            (find.Length == 0 || u.Search.Contains(find, StringComparison.OrdinalIgnoreCase)) &&
            (!armedOnly.Checked || u.Game?.Armed == true) &&
            (!unfinishedOnly.Checked || u.Credits.Primary is { Ready: false }) &&
            RoleKeeps(u) &&
            PlaceKeeps(u)).ToList();

        var choices = new List<FilterPills.Pill> { new FilterPills.Pill("all", L.T("All"), scoped.Count) };
        choices.AddRange(KindsInOrder.Select(kind => KindPill(kind, scoped.Count(u => u.Credits.Has(kind)))));
        choices.Add(KindPill(CreditKind.None, scoped.Count(u => u.Credits.Primary == null)));
        pills.Set(choices);

        units.Show(scoped.Where(u => PillKeeps(kind => kind == CreditKind.None ? u.Credits.Primary == null : u.Credits.Has(kind))));
    }

    private UnitRow? RowOf(string unit) => unitRows.FirstOrDefault(u => u.Unit.Equals(unit, StringComparison.OrdinalIgnoreCase));

    // Shows one unit in the list, clearing the filters that would keep it out.
    private void GoToUnit(string unit)
    {
        loading = true;
        searchBox.Clear();
        placeBox.SelectedIndex = 0;
        roleBox.SelectedIndex = 0;
        armedOnly.Checked = false;
        unfinishedOnly.Checked = false;
        viewSwitch.SelectedIndex = ViewUnits;
        LayoutMemory.Set("units.view", ViewUnits);
        loading = false;
        pills.Select("all");
        ApplyFilters();
        units.Select(u => u.Unit.Equals(unit, StringComparison.OrdinalIgnoreCase));
        ShowStatus();
        ShowDetails();
    }

    private void ShowUnitMenu(Point screen)
    {
        List<UnitRow> picked = units.Selected();
        if (picked.Count == 0) return;
        List<string> names = picked.Select(u => u.Unit).ToList();
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        if (picked.Count == 1)
        {
            menu.Items.Add(L.T("Edit where it comes from..."), null, (_, _) => Later(() => EditPlaces(names[0])));
            if (picked[0].Credits.Ais.Count > 0 && context.OpenAiTab != null)
                menu.Items.Add(L.T("Open in Enemy AI"), null, (_, _) => context.OpenAiTab?.Invoke(picked[0].Credits.Ais[0].Id));
            if (picked[0].Credits.Formations.Count > 0 && context.OpenFormationTab != null)
                menu.Items.Add(L.T("Open formation"), null, (_, _) => context.OpenFormationTab?.Invoke(picked[0].Credits.Formations[0].Id));
        }
        menu.Items.Add(L.T("Add to..."), null, (_, _) => Later(() => Apply(UnitOriginsMode.Add, names)));
        menu.Items.Add(L.T("Take out of..."), null, (_, _) => Later(() => Apply(UnitOriginsMode.Remove, names))).Enabled = file != null;
        var defaultAi = new ToolStripMenuItem(L.T("Default AI"));
        AddDefaultAiChoices(defaultAi.DropDownItems, picked);
        defaultAi.DropDown.Renderer = new EditorRenderer();
        menu.Items.Add(defaultAi);
        var resistance = new ToolStripMenuItem(L.T("Crowd resistance"));
        AddResistanceChoices(resistance.DropDownItems, picked);
        resistance.DropDown.Renderer = new EditorRenderer();
        menu.Items.Add(resistance);
        // Only the action that would change something.
        if (!picked.All(u => u.Origin?.Generic == true))
            menu.Items.Add(L.T("Mark generic"), null, (_, _) => Later(() => SetGeneric(names, true)));
        if (picked.Any(u => u.Origin?.Generic == true))
            menu.Items.Add(L.T("Unmark generic"), null, (_, _) => Later(() => SetGeneric(names, false)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(picked.Count == 1 ? L.T("Copy the unit name") : L.T("Copy the unit names"), null, (_, _) => Clipboard.SetText(string.Join(Environment.NewLine, names)));
        menu.Show(screen);
    }
}
