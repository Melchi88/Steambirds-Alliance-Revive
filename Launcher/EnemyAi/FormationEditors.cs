using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The field grid of the Formation tab, and the inline editors of one link and one point (MemberEditor.cs edits a member).
// They sit in the Formation tab; nothing here is a window.
internal static class FormationFields
{
    public static TableLayoutPanel Grid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Padding = new Padding(0, 4, 0, 8)
        };
        // The label column of the Enemy AI forms (AiBrainEditor.LabelWidth), so the two tabs line up.
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AiBrainEditor.LabelWidth));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return grid;
    }

    public static void Add(TableLayoutPanel grid, string label, Control box, bool stretch = true)
    {
        int row = grid.RowCount;
        grid.RowCount = row + 1;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            MaximumSize = new Size(AiBrainEditor.LabelWidth - 8, 0),
            // At the top of the row: a choice with its line under it is taller than its caption.
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(0, 7, 8, 0)
        }, 0, row);
        box.Margin = new Padding(0, 3, 8, 0);
        box.Anchor = stretch
            ? AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            : AnchorStyles.Left | AnchorStyles.Top;
        if (stretch) box.Width = Math.Max(box.Width, 160);
        grid.Controls.Add(box, 1, row);
    }

    // Turns a field (and its caption) on only when the current choice reads it. A gray field is kept in the file.
    public static void SetLive(Control box, bool on)
    {
        box.Enabled = on;
        // The choice may sit in a stack (the box, then the line that explains it) inside the grid cell.
        Control? cell = box;
        while (cell != null && cell.Parent is not TableLayoutPanel) cell = cell.Parent;
        if (cell?.Parent is not TableLayoutPanel grid) return;
        TableLayoutPanelCellPosition pos = grid.GetPositionFromControl(cell);
        if (pos.Row < 0) return;
        if (grid.GetControlFromPosition(0, pos.Row) is Control label)
            Ui.SetRole(label, on ? TextRole.Normal : TextRole.Muted);
    }

    // Hides a field and its caption (the fields a choice does not read, when Settings > General > Editors says so), or shows them.
    public static void SetShown(Control box, bool shown)
    {
        Control? cell = box;
        while (cell != null && cell.Parent is not TableLayoutPanel) cell = cell.Parent;
        // Visible reads false while the tab page is hidden, so it is set every time rather than compared: a field hidden while
        // another tab was in front would otherwise come back gray when its tab is shown.
        if (cell?.Parent is not TableLayoutPanel grid) return;
        TableLayoutPanelCellPosition pos = grid.GetPositionFromControl(cell);
        cell.Visible = shown;
        if (pos.Row >= 0 && grid.GetControlFromPosition(0, pos.Row) is Control label) label.Visible = shown;
    }

    // The value of a number field as a short text ("1.5", "-3").
    public static string Short(NumberBox box) => ((float)box.Value).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);

    public static NumberBox Number(decimal value, decimal min, decimal max, decimal step)
    {
        return new NumberBox
        {
            Minimum = min,
            Maximum = max,
            Increment = step,
            DecimalPlaces = step < 1m ? 1 : 0,
            Value = value,
            Width = 76
        };
    }

    public static void SetNumber(NumberBox box, float value)
    {
        decimal next = (decimal)value;
        if (next < box.Minimum) next = box.Minimum;
        if (next > box.Maximum) next = box.Maximum;
        box.Value = next;
    }

    // One stored id, the words shown in the list, and the sentence under the list for that choice.
    public sealed class NamedChoice
    {
        public NamedChoice(string id, string label, string detail)
        {
            Id = id;
            Label = L.T(label);
            Detail = L.T(detail);
        }

        public string Id { get; }
        public string Label { get; }
        public string Detail { get; }
        public override string ToString() => Label;
    }

    public static ThemedComboBox Choices(params NamedChoice[] items)
    {
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, DropDownWidth = 460 };
        box.Items.AddRange(items);
        if (box.Items.Count > 0) box.SelectedIndex = 0;
        return box;
    }

    public static string IdOf(ComboBox box) => box.SelectedItem is NamedChoice choice ? choice.Id : box.SelectedItem?.ToString() ?? "";

    public static void SelectId(ComboBox box, string id)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is NamedChoice choice && choice.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
        if (box.Items.Count > 0 && box.DropDownStyle == ComboBoxStyle.DropDownList) box.SelectedIndex = 0;
    }

    // The combo, and under it a line that says what the current choice does. The line also becomes the tooltip.
    public static Control Stack(ThemedComboBox box, ToolTip? tip = null, Func<string>? extra = null) =>
        Stacked(box, tip, () => extra != null ? extra() : box.SelectedItem is NamedChoice choice ? choice.Detail : "",
            show => box.SelectedIndexChanged += (_, _) => show());

    // The same for an effect field: the line says which effect the field holds.
    public static Control Stack(AssetPickerBox box, ToolTip? tip, Func<string> extra) => Stacked(box, tip, extra, _ => { });

    // A control and under it a line, read again whenever the control's text changes (and whenever "follow" says so).
    private static Control Stacked(Control box, ToolTip? tip, Func<string> line, Action<Action> follow)
    {
        var note = new Label { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 3, 0, 2) };
        Ui.SetRole(note, TextRole.Muted);
        void Show()
        {
            string text = line();
            note.Text = text;
            if (tip != null) tip.SetToolTip(box, text);
        }
        follow(Show);
        box.TextChanged += (_, _) => Show();
        Show();
        var panel = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        box.Dock = DockStyle.Top;
        box.Margin = new Padding(0);
        panel.Controls.Add(note);
        panel.Controls.Add(box);
        panel.Resize += (_, _) =>
        {
            int width = Math.Max(120, panel.Width - 8);
            if (note.MaximumSize.Width != width) note.MaximumSize = new Size(width, 0);
        };
        return panel;
    }

    // A field with a button on its right (the AI of a piece and the button that opens it in the Enemy AI tab).
    public static Control Beside(Control box, Control button)
    {
        var row = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 0, 6, 0);
        button.Margin = new Padding(0);
        row.Controls.Add(box, 0, 0);
        row.Controls.Add(button, 1, 0);
        return row;
    }

    // The AI a piece runs when its AI field is empty (what the server gives it: Server\Enemies.Formations.cs EnsureMemberType).
    public const string DefaultMemberAi = "world_formation_turret";
}

// One link: a shield that holds, or something that happens once (death, health, heal).
internal sealed class LinkEditor : UserControl
{
    private readonly ThemedComboBox kind = FormationFields.Choices(
        new FormationFields.NamedChoice("shield", "Shield these pieces", "The pieces named below take no damage while the condition holds. This does not shield players."),
        new FormationFields.NamedChoice("killAll", "Kill everyone in the formation", "When the piece named in Piece that dies dies, every other piece of this formation dies too. Players are not killed."),
        new FormationFields.NamedChoice("killBehind", "Kill the pieces behind the one that died", "When the piece named in Piece that dies dies, only the pieces of its chain that come after it die (a chain is a row of pieces that follow the leader's path, such as the Catipede's body). The pieces in front of it live. The leader dying takes the whole chain. Write any in Piece that dies and it fires for whichever piece of the chain dies. Players are not killed."),
        new FormationFields.NamedChoice("unshield", "Drop the next shield", "When the first living piece of Role falls under Health %, the next piece of that same role loses its shield."),
        new FormationFields.NamedChoice("heal", "Heal a piece of the formation", "When the piece named in Piece that dies dies, Target (a member id, or leader) gains Heal % of its health. Players are not healed."));
    private readonly ThemedTextBox who = new ThemedTextBox();
    private readonly ThemedComboBox hold = FormationFields.Choices(
        new FormationFields.NamedChoice("whileAlive", "While this one piece lives", "The shield stays up until this member id dies. Write leader for the leader. It drops when that one piece is dead."),
        new FormationFields.NamedChoice("whileRole", "While this role has a living piece", "The shield stays up while any piece with this role is alive. It drops when that role is wiped out."),
        new FormationFields.NamedChoice("whileAny", "While any of these pieces lives", "The shield stays up while at least one of these ids is alive. It drops when every one of them is dead. Separate ids with commas."),
        new FormationFields.NamedChoice("always", "For the whole fight", "This rule never drops the shield. The value under it is not used."));
    private readonly ThemedTextBox holdValue = new ThemedTextBox();
    private readonly AssetPickerBox effect = new AssetPickerBox(AssetCatalog.Effects) { EmptyText = L.T("(none)") };
    private readonly ThemedTextBox died = new ThemedTextBox();
    private readonly ThemedTextBox role = new ThemedTextBox();
    private readonly NumberBox health = FormationFields.Number(33, 0, 100, 1);
    private readonly ThemedTextBox target = new ThemedTextBox();
    private readonly NumberBox amount = FormationFields.Number(25, 0, 100, 5);
    private readonly Label ids = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Tag = TextRole.Muted };
    private FormationLink? link;
    private bool filling;

    public LinkEditor(ToolTip tip)
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), 0);

        void Tip(Control box, string text) => tip.SetToolTip(box, L.T(text));
        Tip(who, "Who is protected. leader, a member id, or role:name. Several names are separated by commas. Only a shield rule reads this. Players are not in this list.");
        Tip(holdValue, "The member id, the role, or the list of ids that Holds while is waiting on. Gray when the shield lasts the whole fight.");
        Tip(effect, "The bubble drawn while the shield is up. (none) draws nothing and the pieces still take no damage. tankShield is the player tank's bubble. Only a shield link reads this.");
        Tip(died, "A member id of this formation, leader, or any (kill-behind only: whichever piece of the chain dies). When that piece dies, the kill or heal fires. A chain piece has the id of its member and a number, such as 2#4. Players are not pieces of the formation.");
        Tip(role, "Role whose first living piece is watched. When its health falls under Health %, the next piece of that role loses its shield. Only unshield reads this.");
        Tip(health, "Percent of health. The unshield link fires when the watched piece falls under this. 33 means a third.");
        Tip(target, "Who is affected. For unshield, next is the following piece of the role. For heal, leader is the usual target. You can type a member id.");
        Tip(amount, "Percent of health the target gains when the chosen piece dies. Only a heal link reads this.");

        TableLayoutPanel grid = FormationFields.Grid();
        FormationFields.Add(grid, L.T("Rule"), FormationFields.Stack(kind, tip));
        FormationFields.Add(grid, L.T("Shielded pieces"), who);
        FormationFields.Add(grid, L.T("Holds while"), FormationFields.Stack(hold, tip));
        FormationFields.Add(grid, L.T("Waits for"), holdValue);
        FormationFields.Add(grid, L.T("Shield look"), FormationFields.Stack(effect, tip, EffectDetail));
        FormationFields.Add(grid, L.T("Piece that dies"), died);
        FormationFields.Add(grid, L.T("Role"), role);
        FormationFields.Add(grid, L.T("Health %"), health, false);
        FormationFields.Add(grid, L.T("Target"), target);
        FormationFields.Add(grid, L.T("Heal %"), amount, false);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        ids.Dock = DockStyle.Top;
        ids.Padding = new Padding(0, LogicalToDeviceUnits(4), 0, 0);
        grid.Dock = DockStyle.Top;
        // Last added is laid out first, so the fields stay above the id hint.
        scroll.Controls.Add(ids);
        scroll.Controls.Add(grid);
        Controls.Add(scroll);

        kind.SelectedIndexChanged += (_, _) => { ApplyKind(); Push(); };
        hold.SelectedIndexChanged += (_, _) => { ApplyKind(); Push(); };
        effect.ValueChanged += Push;
        who.TextChanged += (_, _) => Push();
        holdValue.TextChanged += (_, _) => Push();
        died.TextChanged += (_, _) => Push();
        role.TextChanged += (_, _) => Push();
        target.TextChanged += (_, _) => Push();
        health.ValueChanged += (_, _) => Push();
        amount.ValueChanged += (_, _) => Push();
        Show(null, Array.Empty<string>());
    }

    public event Action? Changed;

    public void Show(FormationLink? next, IEnumerable<string> memberIds)
    {
        link = next;
        filling = true;
        Enabled = next != null;
        ids.Text = L.T("Member ids here: ") + string.Join(", ", memberIds);
        bool shield = next?.Shield != null && next.Shield.Count > 0;
        FormationFields.SelectId(kind, shield ? "shield" : next?.Do?.Kind == "heal" ? "heal" : next?.Do?.Kind == "unshield" ? "unshield" : next?.Do?.Kind == "killBehind" ? "killBehind" : "killAll");
        who.Text = shield ? string.Join(", ", next!.Shield!) : "leader";
        if (!string.IsNullOrWhiteSpace(next?.WhileRole)) { FormationFields.SelectId(hold, "whileRole"); holdValue.Text = next!.WhileRole!; }
        else if (next?.WhileAnyAlive != null && next.WhileAnyAlive.Count > 0) { FormationFields.SelectId(hold, "whileAny"); holdValue.Text = string.Join(", ", next.WhileAnyAlive); }
        else if (!string.IsNullOrWhiteSpace(next?.WhileAlive)) { FormationFields.SelectId(hold, "whileAlive"); holdValue.Text = next!.WhileAlive!; }
        else { FormationFields.SelectId(hold, "always"); holdValue.Text = ""; }
        effect.Value = next?.Effect ?? "";
        died.Text = next?.When?.Died ?? "";
        role.Text = next?.When?.Role ?? "";
        float line = next?.When?.HealthBelow ?? 33f;
        FormationFields.SetNumber(health, line <= 1f ? line * 100f : line);
        target.Text = next?.Do?.Target ?? "";
        float heal = next?.Do?.Amount ?? 25f;
        FormationFields.SetNumber(amount, heal > 0f && heal <= 1f ? heal * 100f : heal > 0f ? heal : 25f);
        filling = false;
        ApplyKind();
    }

    private void ApplyKind()
    {
        bool on = Enabled && link != null;
        string chosen = FormationFields.IdOf(kind);
        if (chosen.Length == 0) chosen = "shield";
        bool shield = chosen == "shield";
        string mode = FormationFields.IdOf(hold);
        if (mode.Length == 0) mode = "always";
        FormationFields.SetLive(kind, on);
        FormationFields.SetLive(who, on && shield);
        FormationFields.SetLive(hold, on && shield);
        FormationFields.SetLive(holdValue, on && shield && mode != "always");
        FormationFields.SetLive(effect, on && shield);
        FormationFields.SetLive(died, on && (chosen == "killAll" || chosen == "killBehind" || chosen == "heal"));
        FormationFields.SetLive(role, on && chosen == "unshield");
        FormationFields.SetLive(health, on && chosen == "unshield");
        FormationFields.SetLive(target, on && (chosen == "unshield" || chosen == "heal"));
        FormationFields.SetLive(amount, on && chosen == "heal");
    }

    private void Push()
    {
        if (filling || link == null) return;
        string chosen = FormationFields.IdOf(kind);
        if (chosen.Length == 0) chosen = "shield";
        link.Shield = null;
        link.WhileAlive = null;
        link.WhileRole = null;
        link.WhileAnyAlive = null;
        link.Effect = null;
        link.When = null;
        link.Do = null;
        if (chosen == "shield")
        {
            link.Shield = Split(who.Text);
            if (link.Shield.Count == 0) link.Shield.Add("leader");
            string mode = FormationFields.IdOf(hold);
            if (mode.Length == 0) mode = "always";
            if (mode == "whileAlive") link.WhileAlive = holdValue.Text.Trim();
            else if (mode == "whileRole") link.WhileRole = holdValue.Text.Trim();
            else if (mode == "whileAny") link.WhileAnyAlive = Split(holdValue.Text);
            link.Effect = effect.Value;
            Changed?.Invoke();
            return;
        }
        link.When = new FormationWhen();
        link.Do = new FormationDo { Kind = chosen };
        if (chosen == "killAll" || chosen == "killBehind") link.When.Died = died.Text.Trim();
        else if (chosen == "unshield")
        {
            link.When.Role = role.Text.Trim();
            link.When.Which = "firstAlive";
            link.When.HealthBelow = (float)health.Value;
            link.Do.Target = target.Text.Trim().Length == 0 ? "next" : target.Text.Trim();
        }
        else
        {
            link.When.Died = died.Text.Trim();
            link.Do.Kind = "heal";
            link.Do.Target = target.Text.Trim().Length == 0 ? "leader" : target.Text.Trim();
            link.Do.Amount = (float)amount.Value;
        }
        Changed?.Invoke();
    }

    private string EffectDetail()
    {
        string look = effect.Value;
        if (look.Length == 0)
            return L.T("No bubble is drawn. The pieces still take no damage. tankShield is the player tank's bubble, so an enemy should pick another look.");
        return L.F("The bubble drawn on the shielded pieces is {0}.", look);
    }

    private static List<string> Split(string text) =>
        text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
}

// One point of the polygon, in leader space (x to the right, y in front).
internal sealed class PointEditor : UserControl
{
    private readonly ThemedTextBox id = new ThemedTextBox();
    private readonly NumberBox x = FormationFields.Number(0, -80, 80, 0.5m);
    private readonly NumberBox y = FormationFields.Number(6, -80, 80, 0.5m);
    private readonly TableLayoutPanel grid;
    private FormationPoint? point;
    private bool filling;

    public PointEditor(ToolTip tip)
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        tip.SetToolTip(id, L.T("Name of this point. A member or a summon place refers to it. point:formation/id uses the file id plus this name."));
        tip.SetToolTip(x, L.T("Map units to the right of the leader. Negative is to the left."));
        tip.SetToolTip(y, L.T("Map units in front of the leader. Negative is behind."));
        grid = FormationFields.Grid();
        FormationFields.Add(grid, L.T("Point id"), id);
        FormationFields.Add(grid, "x", x, false);
        FormationFields.Add(grid, "y", y, false);
        Controls.Add(grid);
        id.TextChanged += (_, _) => Push();
        x.ValueChanged += (_, _) => Push();
        y.ValueChanged += (_, _) => Push();
        Show(null);
    }

    public event Action? Changed;

    // As tall as its fields: the Points page stacks it over the polygon maker.
    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = proposedSize.Width > 1 && proposedSize.Width < int.MaxValue / 2 ? proposedSize.Width : Width;
        return new Size(width, grid.GetPreferredSize(new Size(width, 0)).Height + Padding.Vertical);
    }

    public void Show(FormationPoint? next)
    {
        point = next;
        filling = true;
        Enabled = next != null;
        id.Text = next?.Id ?? "";
        FormationFields.SetNumber(x, next?.X ?? 0f);
        FormationFields.SetNumber(y, next?.Y ?? 0f);
        filling = false;
    }

    private void Push()
    {
        if (filling || point == null) return;
        string next = id.Text.Trim();
        if (next.Length > 0) point.Id = next;
        point.X = (float)x.Value;
        point.Y = (float)y.Value;
        Changed?.Invoke();
    }
}
