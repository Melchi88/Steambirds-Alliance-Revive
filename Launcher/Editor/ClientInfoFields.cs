using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// The small controls of the "Hints and events" editor. Each one shows a field of a JSON object and writes the change straight into it,
// with an undo point first and a "changed" call after (the host: the map editor's session or the world file).
internal sealed class ClientInfoFields
{
    public static readonly ToolTip Tip = Ui.StyledTip(new ToolTip { AutoPopDelay = 14000 });

    public ClientInfoFields(IClientInfoHost host)
    {
        Host = host;
    }

    public IClientInfoHost Host { get; }

    // The section while the file has none: forms bind to it, and the first change puts it in the file (so opening the tab writes nothing).
    public JsonObject? Loose { get; set; }

    public JsonObject EnsureSection()
    {
        JsonObject? section = Host.Section;
        if (section != null) return section;
        section = Loose ?? new JsonObject();
        Host.Attach(section);
        return section;
    }

    // A value, or null to take the key out. Nothing happens (no undo point) when it is the same.
    public void Write(JsonObject target, string key, JsonNode? value, Action? after = null)
    {
        JsonNode? old = target[key];
        bool same = value == null ? old == null : old != null && JsonNode.DeepEquals(old, value);
        if (same) return;
        Host.Checkpoint();
        if (target.Parent == null && ReferenceEquals(target, Loose)) EnsureSection();
        if (value == null) target.Remove(key);
        else target[key] = value;
        Host.Touch();
        after?.Invoke();
    }

    public static Label Caption(string english, string help = "")
    {
        Label label = Ui.Text(L.T(english));
        label.Margin = new Padding(6, 6, 1, 0);
        if (help.Length > 0) Tip.SetToolTip(label, L.T(help));
        return label;
    }

    public static FlowLayoutPanel NewFlow() => ScriptBinder.NewFlow();

    // ------------------------------------------------------------------ editors

    public ThemedTextBox TextBox(JsonObject target, string key, int width, string help = "", Action? after = null)
    {
        var box = new ThemedTextBox { Width = width, Margin = new Padding(2), Text = Json.Str(target, key) };
        void Commit() => Write(target, key, box.Text.Trim().Length == 0 ? null : JsonValue.Create(box.Text.Trim()), after);
        box.Validated += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Commit();
        };
        if (help.Length > 0) Tip.SetToolTip(box, L.T(help));
        return box;
    }

    // A drop-down of values the game uses. Editable unless `onlyThese`: other values still work in the client.
    public ThemedComboBox Combo(JsonObject target, string key, IEnumerable<string> values, int width, bool onlyThese = false, string help = "",
        Action? after = null, Func<IEnumerable<string>>? lazy = null)
    {
        var combo = new ThemedComboBox
        {
            DropDownStyle = onlyThese ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown,
            Width = width,
            DropDownWidth = Math.Max(width, 300),
            Margin = new Padding(2)
        };
        if (!onlyThese) combo.Placeholder = L.T("(type or pick)");
        string current = Json.Str(target, key);
        void Fill(string keep)
        {
            var list = (lazy?.Invoke() ?? values).ToList();
            if (keep.Length > 0 && !list.Contains(keep)) list.Add(keep);
            combo.BeginUpdate();
            combo.Items.Clear();
            foreach (string value in list) combo.Items.Add(value);
            combo.EndUpdate();
        }
        Fill(current);
        combo.Text = current;
        void Commit(string text) => Write(target, key, text.Trim().Length == 0 ? null : JsonValue.Create(text.Trim()), after);
        combo.SelectionChangeCommitted += (_, _) => Commit(combo.SelectedItem as string ?? combo.Text);
        combo.Validated += (_, _) => Commit(combo.Text);
        combo.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Commit(combo.Text);
        };
        if (lazy != null)
        {
            combo.DropDown += (_, _) =>
            {
                string text = combo.Text;
                Fill(text);
                combo.Text = text;
            };
        }
        if (help.Length > 0) Tip.SetToolTip(combo, L.T(help));
        return combo;
    }

    // A choice among a few words, stored as the value (the label is only what the box shows). A missing key is the first option.
    public ThemedComboBox Choice(JsonObject target, string key, IReadOnlyList<(string Value, string Label)> options, int width, string help = "",
        Action? after = null)
    {
        var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, DropDownWidth = Math.Max(width, 260), Margin = new Padding(2) };
        foreach ((string _, string label) in options) combo.Items.Add(L.T(label));
        string current = Json.Str(target, key);
        int at = -1;
        for (int i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Value, current, StringComparison.OrdinalIgnoreCase)) at = i;
        combo.SelectedIndex = at >= 0 ? at : 0;
        combo.SelectionChangeCommitted += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            string value = options[combo.SelectedIndex].Value;
            Write(target, key, value.Length == 0 ? null : JsonValue.Create(value), after);
        };
        if (help.Length > 0) Tip.SetToolTip(combo, L.T(help));
        return combo;
    }

    // true, false or not written (the game's own value).
    public ThemedComboBox TriState(JsonObject target, string key, string yes, string no, string help = "", Action? after = null)
    {
        var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(2) };
        combo.Items.Add(L.T("As the game has it"));
        combo.Items.Add(L.T(yes));
        combo.Items.Add(L.T(no));
        JsonNode? stored = target[key];
        combo.SelectedIndex = stored == null ? 0 : Json.AsBool(stored) ? 1 : 2;
        combo.SelectionChangeCommitted += (_, _) =>
            Write(target, key, combo.SelectedIndex == 0 ? null : JsonValue.Create(combo.SelectedIndex == 1), after);
        if (help.Length > 0) Tip.SetToolTip(combo, L.T(help));
        return combo;
    }

    public ThemedCheckBox Check(JsonObject target, string key, string label, string help = "", Action? after = null)
    {
        var box = new ThemedCheckBox { Text = L.T(label), AutoSize = true, Margin = new Padding(6, 4, 2, 0), Checked = Json.AsBool(target[key]) };
        box.CheckedChanged += (_, _) => Write(target, key, box.Checked ? JsonValue.Create(true) : null, after);
        if (help.Length > 0) Tip.SetToolTip(box, L.T(help));
        return box;
    }

    // A number. 0 is not written unless `always` (the field has a default other than 0, and 0 is then something the author chose).
    public NumberBox Number(JsonObject target, string key, double min, double max, int decimals, double fallback, bool always, string help = "",
        Action? after = null, int width = 82)
    {
        JsonNode? stored = target[key];
        var number = new NumberBox
        {
            DecimalPlaces = decimals,
            Minimum = (decimal)min,
            Maximum = (decimal)max,
            Increment = decimals == 0 ? 1m : 0.5m,
            Width = width,
            Margin = new Padding(2),
            ThousandsSeparator = false,
            Value = (decimal)Math.Clamp(stored == null ? fallback : Json.AsNumber(stored, fallback), min, max)
        };
        number.ValueChanged += (_, _) =>
        {
            double value = (double)number.Value;
            bool clear = !always && Math.Abs(value) < 1e-9;
            if (clear && target[key] == null) return;
            if (!clear && target[key] != null && Math.Abs(Json.AsNumber(target[key]) - value) < 1e-9) return;
            Write(target, key, clear ? null : decimals == 0 ? JsonValue.Create((int)Math.Round(value)) : JsonValue.Create(Json.Round(value)), after);
        };
        if (help.Length > 0) Tip.SetToolTip(number, L.T(help));
        return number;
    }

    // ------------------------------------------------------------------ catalog fields

    // One field of a condition or of a reaction (ClientInfoCatalog): its caption and an editor that suits what it holds.
    public void AddField(FormTable table, JsonObject target, ClientField field, Action? after = null)
    {
        string key = field.Slot;
        Control editor;
        switch (field.Kind)
        {
            case ClientFieldKind.Text:
                editor = field.Known != null && field.Known.Length > 0
                    ? Combo(target, key, field.Known, 230, field.NoOthers, field.Hint, after)
                    : TextBox(target, key, 260, field.Hint, after);
                break;
            case ClientFieldKind.Count:
            case ClientFieldKind.Level:
                editor = Number(target, key, 0, 100000, 0, field.Default, field.Default != 0f, field.Hint, after);
                break;
            case ClientFieldKind.Seconds:
                editor = Number(target, key, 0, 86400, 1, field.Default, field.Default != 0f, field.Hint, after);
                break;
            case ClientFieldKind.Distance:
                editor = Number(target, key, -100000, 100000, 1, field.Default, field.Default != 0f, field.Hint, after);
                break;
            default:
                editor = Number(target, key, -100000, 100000, 2, field.Default, field.Default != 0f, field.Hint, after);
                break;
        }
        table.Add(field.Label, editor, field.Hint);
    }

    // ------------------------------------------------------------------ a spot

    // Where something is: a named point of the map, or u and v (map units; the open world has no points). A point wins over u and v.
    public void AddSpot(FormTable table, JsonObject target, Action? after = null)
    {
        var coordinates = new List<Control>();
        // u and v go together: writing one writes the other too (a lone one is refused by the checks).
        void Both()
        {
            if (target["u"] == null) target["u"] = 0;
            if (target["v"] == null) target["v"] = 0;
            Host.Touch();
            after?.Invoke();
        }
        bool pointPicked = Json.Str(target, "point").Length > 0;
        Control uBox = Number(target, "u", -100000, 100000, 1, 0, true, "East-west position in map units (used when no point is picked).", Both, 76);
        Control vBox = Number(target, "v", -100000, 100000, 1, 0, true, "North-south position in map units (used when no point is picked).", Both, 76);
        uBox.Enabled = vBox.Enabled = !pointPicked;
        coordinates.Add(uBox);
        coordinates.Add(vBox);

        if (Host.HasPoints)
        {
            var points = Host.PointNames().ToList();
            string current = Json.Str(target, "point");
            if (current.Length > 0 && !points.Contains(current)) points.Add(current);
            var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, DropDownWidth = 260, Margin = new Padding(2) };
            combo.Items.Add(L.T("(use u and v)"));
            foreach (string p in points) combo.Items.Add(p);
            combo.SelectedIndex = current.Length == 0 ? 0 : points.IndexOf(current) + 1;
            combo.SelectionChangeCommitted += (_, _) =>
            {
                string pick = combo.SelectedIndex <= 0 ? "" : points[combo.SelectedIndex - 1];
                Write(target, "point", pick.Length == 0 ? null : JsonValue.Create(pick), after);
                foreach (Control box in coordinates) box.Enabled = pick.Length == 0;
            };
            Tip.SetToolTip(combo, L.T("A point of this map (Objects > points). Move the point on the map and the spot moves with it."));
            ThemedButton make = Ui.Quiet(L.T("New point"), (_, _) =>
            {
                Host.Checkpoint();
                string? name = Host.CreatePoint("hint spot");
                if (name == null) return;
                target["point"] = name;
                target.Remove("u");
                target.Remove("v");
                Host.Touch();
                after?.Invoke();
                foreach (Control box in coordinates) box.Enabled = false;
            });
            make.AutoSize = false;
            make.Size = new Size(100, 26);
            Tip.SetToolTip(make, L.T("Makes a point at the entrance of the map and uses it here. Drag it on the map to where the spot should be."));
            table.Add("Spot", Row(combo, make), "Where it is on the map: a point you placed (Objects > points), or u and v. A tile is 12 u.");
        }
        table.Add(Host.HasPoints ? "or u, v" : "Spot (u, v)", Row(uBox, Caption("v"), vBox),
            "Position in map units (a tile is 12). Used when no point is picked.");
    }

    // Controls side by side on one line (it never wraps: a row of a form is as wide as its content).
    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0), Padding = new Padding(0) };
        flow.Controls.AddRange(controls);
        return flow;
    }

    // "1.5" as the invariant text the checks print.
    public static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

// A form made of rows "caption | editor": the captions line up, a row is as tall as its editor, and nothing wraps (so the heights are right the
// first time the page is laid out).
internal sealed class FormTable : TableLayoutPanel
{
    public FormTable()
    {
        ColumnCount = 2;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new Padding(0);
        Padding = new Padding(0);
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
    }

    public void Add(string caption, Control editor, string help = "")
    {
        Label label = ClientInfoFields.Caption(caption, help);
        int row = RowCount;
        RowCount = row + 1;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        label.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        editor.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        Controls.Add(label, 0, row);
        Controls.Add(editor, 1, row);
    }

    // A line that spans both columns (a note under a field).
    public void AddNote(Control control)
    {
        int row = RowCount;
        RowCount = row + 1;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        Controls.Add(control, 0, row);
        SetColumnSpan(control, 2);
    }
}
