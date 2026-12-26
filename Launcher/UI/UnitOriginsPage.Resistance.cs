using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// Crowd resistance in Settings > Units: the role of each unit (Boss, Miniboss, Boss part, Spawn, Common, Other), the Role and Resistance
// columns, the filter by role, and the panel that sets a unit's resistance (a ready-made setting or a formula of x, the pilots near the
// unit; one or many units at once). The file is server\unit-origins.json ("resistance", "resistanceRadius"); the server reads it again by
// itself. Shared\Units\UnitResistance.cs says what the settings mean and Server\Enemies.Resistance.cs applies them.
internal sealed partial class UnitOriginsPage
{
    // The units whose own AI file carries a crowd ladder (AiBrainFile.CrowdResistance), for the "game ladder (AI file)" text.
    private HashSet<string> aiLadderUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (DateTime Stamp, bool Has)> ladderCache = new Dictionary<string, (DateTime, bool)>(StringComparer.OrdinalIgnoreCase);

    private static readonly UnitRole[] RolesInOrder =
        { UnitRole.Boss, UnitRole.Miniboss, UnitRole.BossPart, UnitRole.Spawn, UnitRole.Common, UnitRole.Other };

    private static string RoleLabel(UnitRole role) => role switch
    {
        UnitRole.Boss => L.T("Boss"),
        UnitRole.Miniboss => L.T("Miniboss"),
        UnitRole.BossPart => L.T("Boss part"),
        UnitRole.Spawn => L.T("Spawn"),
        UnitRole.Common => L.T("Common"),
        _ => L.T("Other")
    };

    private static string RoleHelp(UnitRole role) => role switch
    {
        UnitRole.Boss => L.T("The boss of a fight."),
        UnitRole.Miniboss => L.T("A unit the maps mark as a miniboss, and its kin."),
        UnitRole.BossPart => L.T("A piece of a boss that is shot at: claws, fists, nodes, turrets."),
        UnitRole.Spawn => L.T("A minion a boss or a map sends out."),
        UnitRole.Common => L.T("An ordinary armed enemy."),
        _ => L.T("Not a fighter: walls, chests, wrecks, shots, mines, markers, spawners, planes and gear.")
    };

    private static string PresetLabel(string id) => id switch
    {
        "none" => L.T("No resistance: always 100%"),
        "original" => L.T("The game's ladder: 90% at 3 pilots, 60% at 9, 20% at 17, 10% from 36"),
        "tenPerPilot" => L.T("10% less for each pilot, down to 10%"),
        "fivePerPilot" => L.T("5% less for each pilot, down to 25%"),
        "twentyPerPilot" => L.T("20% less for each pilot, down to 20%"),
        "fromFourth" => L.T("10% less for each pilot from the 4th, down to 10%"),
        _ => id
    };

    // ------------------------------------------------------------------ the rows

    private void ReadAiLadders()
    {
        aiLadderUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CreditFile f in credits.Files)
        {
            if (f.Type != AiFileType.Ai || !HasLadder(f.Path)) continue;
            foreach (string unit in f.Units) aiLadderUnits.Add(unit);
        }
    }

    private static bool HasLadder(string path)
    {
        try
        {
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            if (ladderCache.TryGetValue(path, out (DateTime Stamp, bool Has) known) && known.Stamp == stamp) return known.Has;
            bool has = File.ReadAllText(path).Contains("\"crowdResistance\"", StringComparison.Ordinal);
            ladderCache[path] = (stamp, has);
            return has;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The role, and what the unit's resistance is now and why, for the list and the panel.
    private void FillResistance(UnitRow row)
    {
        GameUnit? g = row.Game;
        row.Role = UnitRoles.Of(row.Unit, g?.Wall ?? false, g?.Player ?? false, g?.Boss ?? false, g?.Armed ?? false, UnitRoles.IsInvisibleArt(g?.Art));
        row.AiLadder = aiLadderUnits.Contains(row.Unit);
        string own = row.Origin?.Resistance ?? "";
        row.ResistanceOwn = own.Length > 0;
        if (row.ResistanceOwn)
        {
            UnitResistance.Preset? preset = UnitResistance.PresetOf(own);
            row.ResistanceShort = preset?.Id switch { "none" => L.T("None"), "original" => L.T("Game ladder"), _ => own };
            row.ResistanceLong = L.F("Set here: {0}", preset != null ? PresetLabel(preset.Id) : L.F("the formula {0}", own));
        }
        else if (row.AiLadder)
        {
            row.ResistanceShort = L.T("Game ladder (AI file)");
            row.ResistanceLong = L.T("Not set here: the AI file made for it carries the game's ladder, so that is what it uses.");
        }
        else if (UnitRoles.UsesLadder(row.Role))
        {
            row.ResistanceShort = L.T("Game ladder (role)");
            row.ResistanceLong = L.F("Not set here: a {0} has the game's ladder by default.", RoleLabel(row.Role).ToLowerInvariant());
        }
        else
        {
            row.ResistanceShort = L.T("None");
            row.ResistanceLong = L.T("Not set here: it takes every hit in full, whatever the crowd.");
        }
    }

    private bool RoleKeeps(UnitRow u)
    {
        int at = roleBox.SelectedIndex;
        return at <= 0 || at > RolesInOrder.Length || u.Role == RolesInOrder[at - 1];
    }

    private void FillRoleBox()
    {
        if (roleBox.Items.Count > 0) return;
        roleBox.Items.Add(L.T("All roles"));
        foreach (UnitRole role in RolesInOrder) roleBox.Items.Add(RoleLabel(role));
        roleBox.SelectedIndex = 0;
    }

    private RecordColumn<UnitRow> RoleColumn() => new RecordColumn<UnitRow>
    {
        Header = L.T("Role"), Width = 86,
        Tip = L.T("What the unit is in a fight: boss, miniboss, boss part, spawn, common or other. Bosses, minibosses and boss parts have the game's crowd ladder by default."),
        Text = u => RoleLabel(u.Role),
        Muted = u => u.Role == UnitRole.Common || u.Role == UnitRole.Other,
        Order = (a, b) => b.Role.CompareTo(a.Role),
        CellTip = u => RoleLabel(u.Role) + ": " + RoleHelp(u.Role)
    };

    private RecordColumn<UnitRow> ResistanceColumn() => new RecordColumn<UnitRow>
    {
        Header = L.T("Crowd resistance"), Width = 150,
        Tip = L.T("How much less of each hit the unit takes when many pilots are near it. White: set here. Gray: not set, so its AI file or its role decides."),
        Text = u => u.ResistanceShort,
        Muted = u => !u.ResistanceOwn,
        Order = (a, b) => a.ResistanceOwn != b.ResistanceOwn ? b.ResistanceOwn.CompareTo(a.ResistanceOwn) : string.Compare(a.ResistanceShort, b.ResistanceShort, StringComparison.OrdinalIgnoreCase),
        CellTip = u => u.ResistanceLong + (u.ResistanceOwn && UnitResistance.PresetOf(u.Origin!.Resistance) == null ? "\n" + u.Origin!.Resistance : "")
    };

    // ------------------------------------------------------------------ changes

    // text: "" = not set, "none", "original" or a formula. The radius of a setting stays unless one is given.
    private void SetResistance(List<string> names, string text, float? radius)
    {
        if (names.Count == 0) return;
        UnitOriginsFile f = EnsureFile();
        foreach (string unit in names)
        {
            UnitOrigin origin = f.Origin(unit);
            origin.Resistance = text;
            if (text.Length == 0) origin.ResistanceRadius = null;
            else if (radius.HasValue) origin.ResistanceRadius = radius.Value;
        }
        Save(f);
        Reload();
    }

    private void SetResistanceRadius(List<string> names, float radius)
    {
        UnitOriginsFile f = EnsureFile();
        float standard = f.ResistanceRadius;
        foreach (string unit in names)
        {
            UnitOrigin origin = f.Origin(unit);
            if (origin.Resistance.Length == 0) continue;
            origin.ResistanceRadius = Math.Abs(radius - standard) < 0.001f ? null : radius;
        }
        Save(f);
        Reload();
    }

    // The ready-made settings as menu items (the right click of the list).
    private void AddResistanceChoices(ToolStripItemCollection items, List<UnitRow> picked)
    {
        List<string> names = picked.Select(u => u.Unit).ToList();
        List<string> now = picked.Select(u => u.Origin?.Resistance ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        void Choice(string text, string label)
        {
            var item = new ToolStripMenuItem(label) { Checked = now.Count == 1 && text.Equals(now[0], StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) => Later(() => SetResistance(names, text, null));
            items.Add(item);
        }
        Choice("", L.T("Not set: its AI file or its role decides"));
        items.Add(new ToolStripSeparator());
        foreach (UnitResistance.Preset preset in UnitResistance.Presets) Choice(preset.Text, PresetLabel(preset.Id));
    }

    // ------------------------------------------------------------------ the panel

    // The curve a unit has now, as percent of each hit for n pilots; null for a mixed selection.
    private Func<int, double>? CurveOf(List<UnitRow> picked)
    {
        if (picked.Count != 1) return null;
        UnitRow u = picked[0];
        if (u.ResistanceOwn)
        {
            float radius = u.Origin!.ResistanceRadius ?? -1f;
            return UnitResistance.TryMake(u.Origin!.Resistance, radius, out UnitResistance.Setting setting, out _) ? setting.Percent : null;
        }
        if (u.AiLadder || UnitRoles.UsesLadder(u.Role)) return n => UnitResistance.OriginalShareOf(n) * 100.0;
        return _ => 100.0;
    }

    private void ResistanceSection(TableLayoutPanel stack, List<UnitRow> picked)
    {
        List<string> names = picked.Select(u => u.Unit).ToList();
        List<string> own = picked.Select(u => u.Origin?.Resistance ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool one = own.Count == 1;
        string current = one ? own[0] : "";
        bool allSet = picked.All(u => u.ResistanceOwn);
        int width = Math.Min(TextWidthOfDetails, LogicalToDeviceUnits(310));

        Put(stack, Section(L.T("Crowd resistance")));
        Put(stack, Wrapped(L.T("How much less of each hit a unit takes when many pilots fly near it, so a crowd cannot melt a boss that a few pilots are meant to fight. It holds wherever the unit appears: the open world, the dungeons and the Combat Sim."), true));
        Put(stack, picked.Count == 1
            ? Wrapped(picked[0].ResistanceLong, false)
            : Wrapped(L.F("{0} of these {1} units have a resistance set here.", picked.Count(u => u.ResistanceOwn), picked.Count), false));

        // Ready-made settings.
        var presets = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Margin = new Padding(3, 2, 3, 3) };
        var ids = new List<string>();
        void Item(string id, string text)
        {
            presets.Items.Add(text);
            ids.Add(id);
        }
        if (!one) Item("?", L.T("Different ones"));
        Item("", L.T("Not set: its AI file or its role decides"));
        foreach (UnitResistance.Preset preset in UnitResistance.Presets) Item(preset.Id, PresetLabel(preset.Id));
        Item("custom", L.T("A formula of my own"));
        string known = !one ? "?" : current.Length == 0 ? "" : UnitResistance.PresetOf(current)?.Id ?? "custom";
        presets.SelectedIndex = Math.Max(0, ids.IndexOf(known));

        // The formula.
        var formula = new ThemedTextBox { Width = width, Text = current, PlaceholderText = "lower(110-(x*10),10)", Margin = new Padding(3, 2, 3, 3) };
        Label problem = Ui.Wrapping("", TextWidthOfDetails, false);
        Ui.SetRole(problem, TextRole.Bad);
        problem.Visible = false;
        ThemedButton apply = Ui.Primary(L.T("Apply"));
        apply.Enabled = false;
        apply.Tip = L.T("Sets this formula for the selected units.");
        ThemedButton clear = Ui.Button(L.T("Not set"), (_, _) => Later(() => SetResistance(names, "", null)));
        clear.Tip = L.T("Takes the setting away: the unit goes back to its AI file or its role.");
        clear.Enabled = picked.Any(u => u.ResistanceOwn);

        var chart = new ResistanceChart { Width = TextWidthOfDetails - LogicalToDeviceUnits(6), Height = LogicalToDeviceUnits(124) };
        Label chartCaption = Ui.Note(L.T("Damage the unit takes, by the pilots near it:"));
        Label chartHint = Wrapped(L.T("Type a formula to see what it does."), true);
        Func<int, double>? shown = CurveOf(picked);
        void ShowChart(Func<int, double>? curve)
        {
            chart.SetValues(curve);
            chart.Visible = chartCaption.Visible = curve != null;
            chartHint.Visible = curve == null;
        }
        ShowChart(shown);

        void Check()
        {
            string text = formula.Text.Trim();
            if (text.Length == 0)
            {
                problem.Visible = false;
                apply.Enabled = false;
                ShowChart(shown);
                return;
            }
            if (UnitResistance.TryMake(text, -1f, out UnitResistance.Setting setting, out string error))
            {
                problem.Visible = false;
                apply.Enabled = !(one && text.Equals(current, StringComparison.OrdinalIgnoreCase));
                ShowChart(setting.Percent);
            }
            else
            {
                problem.Text = error;
                problem.Visible = true;
                apply.Enabled = false;
                ShowChart(shown);
            }
        }
        formula.TextChanged += (_, _) => Check();
        formula.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            if (apply.Enabled) apply.PerformClick();
        };
        apply.Click += (_, _) =>
        {
            string text = formula.Text.Trim();
            Later(() => SetResistance(names, text, null));
        };

        presets.SelectedIndexChanged += (_, _) =>
        {
            string id = ids[presets.SelectedIndex];
            if (id == "?") return;
            if (id == "custom")
            {
                formula.Focus();
                formula.SelectAll();
                return;
            }
            if (id.Length == 0)
            {
                Later(() => SetResistance(names, "", null));
                return;
            }
            string text = UnitResistance.Presets.First(p => p.Id == id).Text;
            Later(() => SetResistance(names, text, null));
        };

        Put(stack, presets);
        Put(stack, Row(Ui.Note(L.T("Formula:")), Ui.Help(L.T("x is the number of pilots near the unit, the one who shoots included. The formula gives the percent of each hit the unit takes: 100 is all of it, 50 is half, 0 is none.\n\nlower(110-(x*10),10) takes 10 points off for each pilot and stops at 10%: lower(a, b) is a, but never below b. upper(a, b) is a, but never above b.\n\nAlso min, max, clamp(value, low, high), round, floor, ceil, abs, sqrt and pow, the signs + - * / % ^ and parentheses. Decimals use a dot."), L.T("Crowd resistance formula"))));
        Put(stack, formula);
        Put(stack, problem);
        Put(stack, Row(apply, clear));

        // How far a pilot counts.
        float standard = file?.ResistanceRadius ?? UnitResistance.DefaultRadius;
        List<float> radii = picked.Where(u => u.ResistanceOwn).Select(u => u.Origin!.ResistanceRadius ?? standard).Distinct().ToList();
        var radius = new NumberBox { Minimum = 0, Maximum = (decimal)UnitResistance.MaxRadius, DecimalPlaces = 0, Value = (decimal)(radii.Count == 1 ? radii[0] : standard), Width = LogicalToDeviceUnits(74), Enabled = allSet };
        radius.ValueChanged += (_, _) =>
        {
            float value = (float)radius.Value;
            Later(() => SetResistanceRadius(names, value));
        };
        Put(stack, Row(Ui.Note(L.T("Pilots count within")), radius, Ui.Note(L.T("units")),
            Ui.Help(L.F("How far from the unit a pilot has to be to count as near it. {0} is the original game's distance. 0 counts every pilot of the room. A unit with no setting of its own uses {0}.", UnitResistance.DefaultRadius), L.T("Pilots near the unit"))));

        Put(stack, chartCaption);
        Put(stack, chart);
        Put(stack, chartHint);
    }
}
