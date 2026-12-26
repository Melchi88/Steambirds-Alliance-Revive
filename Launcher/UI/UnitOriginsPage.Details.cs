using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.EnemyAi;

namespace SteambirdsLauncher.UI;

// The panel on the right of Settings > Units: the selected unit or file, and what can be done with it.
internal sealed partial class UnitOriginsPage
{
    private Panel details = null!;
    private int detailsWidth;

    private Control BuildDetails()
    {
        details = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        details.Resize += (_, _) =>
        {
            // The texts wrap at the width of the panel.
            if (Math.Abs(details.Width - detailsWidth) > LogicalToDeviceUnits(12)) Later(ShowDetails);
        };
        return Ui.Framed(details);
    }

    private int TextWidthOfDetails => Math.Max(LogicalToDeviceUnits(220), details.ClientSize.Width - LogicalToDeviceUnits(34));

    private void ShowDetails()
    {
        if (loading || details == null || units == null || files == null) return;
        detailsWidth = details.Width;
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(8, 4, 8, 12)
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        if (UnitsView) UnitDetails(stack);
        else FileDetails(stack);

        details.SuspendLayout();
        List<Control> old = details.Controls.Cast<Control>().ToList();
        details.Controls.Clear();
        details.AutoScrollPosition = Point.Empty;
        details.Controls.Add(stack);
        details.ResumeLayout();
        foreach (Control control in old) control.Dispose();
    }

    // ------------------------------------------------------------------ pieces

    private static void Put(TableLayoutPanel stack, Control control) => Ui.AddRow(stack, control);

    private Label Wrapped(string text, bool gray) => Ui.Wrapping(text, TextWidthOfDetails, gray);

    private Label Title(string text)
    {
        Label label = Ui.Wrapping(text, TextWidthOfDetails, false);
        label.Font = Theme.Heading(13f);
        label.UseMnemonic = false;
        label.Margin = new Padding(3, 4, 3, 0);
        return label;
    }

    private static Label Section(string text)
    {
        Label label = Ui.Note(text);
        label.Font = Ui.BoldFont;
        label.Margin = new Padding(3, 16, 3, 4);
        return label;
    }

    private FlowLayoutPanel Row(params Control[] controls)
    {
        FlowLayoutPanel row = Ui.WrapFlow(controls);
        row.MaximumSize = new Size(TextWidthOfDetails + LogicalToDeviceUnits(8), 0);
        return row;
    }

    // One file of server\ai: its name, who made it, what it is, and the two things that are set about it here.
    private Control FileCard(CreditFile f, bool named = true)
    {
        int width = TextWidthOfDetails - LogicalToDeviceUnits(22);
        var inside = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty };
        inside.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        if (named)
        {
            Label id = Ui.Wrapping(f.Id, width, false);
            id.Font = Ui.BoldFont;
            id.UseMnemonic = false;
            id.Margin = new Padding(3, 0, 3, 2);
            Ui.AddRow(inside, id);
        }

        FlowLayoutPanel who = Ui.WrapFlow(new CreditBadge(f.Credit));
        if (f.Author.Length > 0)
        {
            Label author = Ui.Note(f.Author);
            author.UseMnemonic = false;
            author.Margin = new Padding(3, 6, 3, 3);
            who.Controls.Add(author);
        }
        who.MaximumSize = new Size(width, 0);
        Ui.AddRow(inside, who);

        if (f.Description.Length > 0)
        {
            const int most = 260;
            Label about = Ui.Wrapping(f.Description.Length > most ? f.Description.Substring(0, most).TrimEnd() + "…" : f.Description, width, true);
            about.UseMnemonic = false;
            Ui.AddRow(inside, about);
        }

        var made = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Math.Min(width, LogicalToDeviceUnits(250)), Margin = new Padding(3, 4, 3, 3) };
        int shift = 0;
        if (f.Credit == CreditKind.Unsaid)
        {
            made.Items.Add(L.T("Not said"));
            shift = 1;
        }
        foreach ((string _, string label) in AiCredits.MadeBy) made.Items.Add(L.T(label));
        made.SelectedIndex = shift == 1 ? 0 : Array.FindIndex(AiCredits.MadeBy, o => o.Id.Equals(f.MadeBy, StringComparison.OrdinalIgnoreCase));
        made.SelectedIndexChanged += (_, _) =>
        {
            int at = made.SelectedIndex - shift;
            if (at >= 0) Later(() => ChangeCredits(new List<CreditFile> { f }, AiCredits.MadeBy[at].Id, null));
        };
        Ui.AddRow(inside, made);

        var finished = new ThemedCheckBox { Text = L.T("Finished"), Checked = f.Ready, Switch = true, Margin = new Padding(3, 6, 10, 3) };
        finished.CheckedChanged += (_, _) =>
        {
            bool on = finished.Checked;
            Later(() => ChangeCredits(new List<CreditFile> { f }, null, on));
        };
        FlowLayoutPanel actions = Ui.WrapFlow(finished);
        if (f.Type == AiFileType.Ai && context.OpenAiTab != null) actions.Controls.Add(Ui.Button(L.T("Open in Enemy AI"), (_, _) => OpenFile(f)));
        else if (f.Type == AiFileType.Formation && context.OpenFormationTab != null) actions.Controls.Add(Ui.Button(L.T("Open formation"), (_, _) => OpenFile(f)));
        else actions.Controls.Add(Ui.Button(L.T("Show the file"), (_, _) => Ui.ShowFile(this, f.Path)));
        actions.MaximumSize = new Size(width, 0);
        Ui.AddRow(inside, actions);

        var card = new Card
        {
            ContentPadding = new Padding(8, 8, 8, 6),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8)
        };
        card.Controls.Add(inside);
        return card;
    }

    private Control KindCounts(IEnumerable<CreditKind> kinds)
    {
        var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = new Padding(0, 6, 0, 0) };
        foreach (IGrouping<CreditKind, CreditKind> group in kinds.GroupBy(k => k).OrderBy(g => g.Key))
            Ui.AddRow(table, new CreditBadge(group.Key), Ui.Text(group.Count().ToString("N0")));
        return table;
    }

    // ------------------------------------------------------------------ units

    private void UnitDetails(TableLayoutPanel stack)
    {
        List<UnitRow> picked = units.Selected();
        if (picked.Count == 0)
        {
            Put(stack, Wrapped(unitRows.Count == 0
                ? L.T("No units to list: the game data was not found. Set the game folder in Settings > Game.")
                : L.T("Select a unit to see where it comes from and who made its AI. Select several to change them together."), true));
            return;
        }
        if (picked.Count > 1)
        {
            ManyUnits(stack, picked);
            return;
        }

        UnitRow u = picked[0];
        List<string> one = new List<string> { u.Unit };
        Put(stack, Title(u.Unit));
        if (u.Name.Length > 0) Put(stack, Wrapped(u.Name, true));
        if (u.Game != null)
        {
            var facts = new List<string> { L.F("Tier {0}", u.Game.Tier), L.F("{0} health", u.Health.ToString("N0")), u.Guns > 0 ? L.F("{0} guns", u.Guns) : L.T("unarmed") };
            if (u.Game.Boss) facts.Add(L.T("boss"));
            if (u.Game.Wall) facts.Add(L.T("wall"));
            if (u.Game.Player) facts.Add(L.T("player unit"));
            Put(stack, Wrapped(string.Join("  ·  ", facts), true));
        }
        Put(stack, Wrapped(L.F("Role: {0}. {1}", RoleLabel(u.Role), RoleHelp(u.Role)), true));
        ResistanceSection(stack, picked);

        Put(stack, Section(L.T("Comes from")));
        if (u.Leftover)
            Put(stack, Wrapped(L.F("No dungeon or biome. The pickers list it under {0}.", u.Places), true));
        else
        {
            foreach (string id in u.Origin!.Dungeons.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                Put(stack, Wrapped(L.T("Dungeon:") + " " + (dungeons.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Label ?? id), false));
            foreach (string id in u.Origin!.World.OrderBy(w => w, StringComparer.OrdinalIgnoreCase))
                Put(stack, Wrapped(L.T("World:") + " " + (biomes.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Label ?? id), false));
        }
        var generic = new ThemedCheckBox { Text = L.T("Generic (tests and commands)"), Checked = u.Origin?.Generic ?? false, Switch = true };
        generic.CheckedChanged += (_, _) =>
        {
            bool on = generic.Checked;
            Later(() => SetGeneric(one, on));
        };
        Put(stack, generic);
        Put(stack, Row(Ui.Primary(L.T("Edit..."), (_, _) => Later(() => EditPlaces(u.Unit))),
            Ui.Button(L.T("Add to..."), (_, _) => Later(() => Apply(UnitOriginsMode.Add, one)))));

        Put(stack, Section(L.T("AI made for it")));
        if (u.Credits.Ais.Count == 0) Put(stack, Wrapped(L.T("None: it runs the default AI below."), true));
        foreach (CreditFile f in u.Credits.Ais) Put(stack, FileCard(f));

        if (u.Credits.Formations.Count > 0 || u.Credits.PartOf.Count > 0)
        {
            Put(stack, Section(L.T("Formation")));
            foreach (CreditFile f in u.Credits.Formations) Put(stack, FileCard(f));
            if (u.Credits.PartOf.Count > 0) Put(stack, Wrapped(L.F("A piece of: {0}", string.Join(", ", u.Credits.PartOf.Select(f => f.Id))), true));
        }

        Put(stack, Section(L.T("Default AI")));
        Put(stack, UnitAiBox(new List<UnitRow> { u }));
        Put(stack, Wrapped(L.T("Used when nothing else names an AI for it: a dungeon enemy or a summon with none."), true));
    }

    // The default AI of the selected units, already selected: the one they have in common, else "different ones".
    private Control UnitAiBox(List<UnitRow> picked)
    {
        List<string> names = picked.Select(u => u.Unit).ToList();
        List<string> now = picked.Select(u => u.Origin?.Ai ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Math.Min(TextWidthOfDetails, LogicalToDeviceUnits(290)), Margin = new Padding(3, 2, 3, 3) };
        var ids = new List<string>();
        if (now.Count > 1)
        {
            box.Items.Add(L.T("Different ones"));
            ids.Add("?");
        }
        box.Items.Add(L.F("{0}  (default of the page)", PageDefaultAi));
        ids.Add("");
        foreach (string id in names.Count == 1 ? UnitLists.Applicable(names[0]).Select(row => row.Id) : GenericAiIds())
        {
            box.Items.Add(id);
            ids.Add(id);
        }
        if (now.Count == 1 && now[0].Length > 0 && !ids.Contains(now[0], StringComparer.OrdinalIgnoreCase))
        {
            box.Items.Add(now[0]);
            ids.Add(now[0]);
        }
        box.SelectedIndex = now.Count > 1 ? 0 : Math.Max(0, ids.FindIndex(id => id.Equals(now[0], StringComparison.OrdinalIgnoreCase)));
        box.SelectedIndexChanged += (_, _) =>
        {
            int at = box.SelectedIndex;
            if (at >= 0 && ids[at] != "?") Later(() => SetUnitAi(names, ids[at]));
        };
        return box;
    }

    private void ManyUnits(TableLayoutPanel stack, List<UnitRow> picked)
    {
        List<string> names = picked.Select(u => u.Unit).ToList();
        Put(stack, Title(L.F("{0} units selected", picked.Count)));
        Put(stack, KindCounts(picked.Select(u => u.Kind)));
        Put(stack, Wrapped(string.Join("  ·  ", RolesInOrder.Select(role => new { role, count = picked.Count(u => u.Role == role) }).Where(r => r.count > 0)
            .Select(r => r.count + " " + RoleLabel(r.role).ToLowerInvariant())), true));
        ResistanceSection(stack, picked);

        Put(stack, Section(L.T("Comes from")));
        Put(stack, Row(Ui.Primary(L.T("Add to..."), (_, _) => Later(() => Apply(UnitOriginsMode.Add, names))),
            Ui.Button(L.T("Take out of..."), (_, _) => Later(() => Apply(UnitOriginsMode.Remove, names)))));
        Put(stack, Row(Ui.Button(L.T("Mark generic"), (_, _) => Later(() => SetGeneric(names, true))),
            Ui.Button(L.T("Unmark generic"), (_, _) => Later(() => SetGeneric(names, false)))));

        Put(stack, Section(L.T("Default AI")));
        Put(stack, UnitAiBox(picked));
    }

    // ------------------------------------------------------------------ files

    private void FileDetails(TableLayoutPanel stack)
    {
        List<CreditFile> picked = files.Selected();
        if (picked.Count == 0)
        {
            Put(stack, Wrapped(L.T("Select a file to see who made it. Select several to mark them together."), true));
            return;
        }
        if (picked.Count > 1)
        {
            Put(stack, Title(L.F("{0} files selected", picked.Count)));
            Put(stack, KindCounts(picked.Select(f => f.Credit)));
            Put(stack, Section(L.T("Finished")));
            Put(stack, Row(Ui.Primary(L.T("Mark as finished"), (_, _) => Later(() => ChangeCredits(picked, null, true))),
                Ui.Button(L.T("Mark as not finished"), (_, _) => Later(() => ChangeCredits(picked, null, false)))));
            Put(stack, Section(L.T("How it was made")));
            var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Math.Min(TextWidthOfDetails, LogicalToDeviceUnits(280)) };
            List<string> now = picked.Select(f => f.MadeBy).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int common = now.Count == 1 ? Array.FindIndex(AiCredits.MadeBy, o => o.Id.Equals(now[0], StringComparison.OrdinalIgnoreCase)) : -1;
            if (common < 0) box.Items.Add(L.T("Different ones"));
            int shift = common < 0 ? 1 : 0;
            foreach ((string _, string label) in AiCredits.MadeBy) box.Items.Add(L.T(label));
            box.SelectedIndex = common < 0 ? 0 : common;
            box.SelectedIndexChanged += (_, _) =>
            {
                int at = box.SelectedIndex - shift;
                if (at >= 0) Later(() => ChangeCredits(picked, AiCredits.MadeBy[at].Id, null));
            };
            Put(stack, box);
            return;
        }

        CreditFile one = picked[0];
        Put(stack, Title(one.Id));
        Put(stack, Wrapped(TypeName(one) + (one.Folder.Length > 0 ? "  ·  " + one.Folder : ""), true));
        Put(stack, FileCard(one, false));
        if (one.BasedOn.Length > 0)
        {
            Put(stack, Section(L.T("Based on")));
            Label basedOn = Wrapped(one.BasedOn, false);
            basedOn.UseMnemonic = false;
            Put(stack, basedOn);
        }
        if (one.Units.Count > 0)
        {
            Put(stack, Section(L.T("For the units")));
            var buttons = one.Units.Distinct(StringComparer.OrdinalIgnoreCase).Select(name =>
            {
                string unit = name;
                ThemedButton button = Ui.Button(unit, (_, _) => Later(() => GoToUnit(unit)));
                button.Tip = L.T("Shows this unit in the Units list.");
                return (Control)button;
            }).ToArray();
            Put(stack, Row(buttons));
        }
    }
}
