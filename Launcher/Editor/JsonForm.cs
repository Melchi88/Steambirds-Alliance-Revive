using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

internal enum FieldKind
{
    Header,
    Text,
    MultiText,
    Int,
    Number,

    // Number that may be missing from the file (empty box = field removed).
    OptionalNumber,
    Bool,
    Choice,
    EditableChoice,

    // A choice with an order, drawn as a slider with a stop per choice (FieldSpec.Choices, labels from ChoiceLabel).
    Steps,
    IntList,
    StringList,
    Positions,

    // The gun mounts of a unit as a checklist (needs FieldSpec.Guns); stored as a list of indexes, empty = all of them.
    GunMounts,

    // A condition ("cleared:<room>+death:<type>") edited with drop-downs (needs FieldSpec.Condition).
    Condition,

    // A game unit or a summon, picked from the same folders as the Enemy AI unit list.
    UnitTree,

    // A visual effect of the client, picked from a window with a picture of each one (AssetPickerBox). Empty = the field is removed.
    Effect,

    // An asset of the game picked from a window with a big picture of each one, grouped (needs FieldSpec.Catalog): the ground assets.
    Asset,

    // A list of ground asset ids (the floor pieces of a map), picked by ticking pictures in the same window (needs FieldSpec.Catalog).
    AssetList,

    // A control the page makes (FieldSpec.Create), as wide as the form and with no caption. FieldSpec.Load puts the values in it.
    Custom
}

// One field of a property page: the key in the JSON object ("a.b" reaches the object "a" inside it), the label
// (English text; the form translates it), the kind of control and a few options.
internal sealed class FieldSpec
{
    public FieldSpec(string key, string label, FieldKind kind)
    {
        Key = key;
        Label = label;
        Kind = kind;
    }

    public string Key { get; }
    public string Label { get; }
    public FieldKind Kind { get; }

    // Tooltip (English text).
    public string Help { get; init; } = "";

    // Help is already in the language of the launcher (built from translated parts, such as the list of movement modes), so the
    // form shows it as it is instead of looking it up again.
    public bool HelpTranslated { get; init; }

    // Values of a Choice or EditableChoice, asked every time the form is bound.
    public Func<IEnumerable<string>>? Choices { get; init; }

    // Choice: an empty first entry (the field is removed from the file when chosen).
    public bool AllowEmpty { get; init; } = true;

    public double Min { get; init; } = -100000;
    public double Max { get; init; } = 100000;
    public double Default { get; init; }
    public bool DefaultBool { get; init; }
    public bool ReadOnly { get; init; }
    public double Increment { get; init; } = -1;

    // GunMounts: the guns of the unit the form is about (asked every time the form shows its values).
    public Func<IReadOnlyList<SteambirdsAi.AiGunStats>>? Guns { get; init; }

    // Positions: write only "u" and "v" (routes have no rotation).
    public bool NoRotation { get; init; }

    // Choice and EditableChoice: the picture of a choice (a unit, a floor piece), drawn next to its name in the list.
    public Func<string, AssetPicture?>? Picture { get; init; }

    // Side of that picture in pixels. 0 = the usual small icon. The color palette uses a large one.
    public int PictureSize { get; init; }

    // Width of the open list in pixels. 0 = the usual one (wider with a large picture). The lists with long labels ask for more.
    public int DropDownWidth { get; init; }

    // Stretch the picture to the full height of the row (a color strip). Other pictures keep their shape.
    public bool PictureStretch { get; init; }

    // UnitTree: true writes the game unit name (a map template). False writes a type id when the row is a type.
    public bool PickGameUnit { get; init; }

    // Choice: text shown for an id. The file still stores the id, not this text.
    public Func<string, string>? ChoiceLabel { get; init; }

    // ChoiceLabel: the stored value is an id as it is. Without this the value is read as an AI reference (a folder before "/" and a
    // ".json" are dropped), which would cut a summon place such as "point:formation/id".
    public bool PlainIds { get; init; }

    // Choice: a shorter text for the closed box when the label is a long line. The open list still shows the label.
    public Func<string, string>? ClosedLabel { get; init; }

    // Asset: what the picker lists (AssetCatalog.Ground).
    public AssetCatalog? Catalog { get; init; }

    // AssetList stored as something other than ground-asset ids (the wall sets store territory ids).
    public Func<JsonObject, IReadOnlyList<string>>? ReadAssets { get; init; }
    public Action<JsonObject, IReadOnlyList<string>>? WriteAssets { get; init; }

    // Effect: what the empty choice is called (English text; the form translates it). Empty field = "(none)".
    public string EmptyText { get; init; } = "";

    // Text and choice fields: called inside the change, after the new value is written (the data, the old and the new value).
    public Action<JsonObject, string, string>? OnChanged { get; init; }

    // Condition: the kinds of condition the field accepts.
    public ConditionSpec? Condition { get; init; }

    // A field that is not stored under its own key: how its value is read from the object and written back
    // (the key only names it). Written values go through OnChanged like any other.
    public Func<JsonObject, string>? Reader { get; init; }
    public Action<JsonObject, string>? Writer { get; init; }

    // The field is greyed out while this is false (it depends on another field of the same object).
    public Func<JsonObject, bool>? EnabledWhen { get; init; }

    // The field is greyed out for good, because the server does not use it yet. Its tip says so.
    public bool Disabled { get; init; }

    // Custom: makes the control (once), and shows the values of the object in it (every time the form is bound or refreshed).
    public Func<Control>? Create { get; init; }
    public Action<Control, JsonObject?>? Load { get; init; }

    public static FieldSpec Header(string label) => new FieldSpec("", label, FieldKind.Header);
}

// Property editor made from a list of fields. It shows the values of a JsonObject and writes the changes straight
// into it (calling "beforeChange" first, for the undo point, and "afterChange" after). Fields that are not in the
// file show their default value and are written only when the user changes them; an empty text removes the field.
internal sealed class JsonForm : Panel
{
    private sealed class Row
    {
        public FieldSpec Spec = null!;
        public Control Editor = null!;
        public Label? Caption;
        public bool Hidden;
    }

    private readonly List<Row> rows = new List<Row>();
    private readonly Action beforeChange;
    private readonly Action<FieldSpec> afterChange;
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
    private readonly TableLayoutPanel table;
    private bool loading;
    private bool fit;
    private bool hideUnread;
    private int minLabelWidth;

    public JsonForm(IEnumerable<FieldSpec> fields, Action beforeChange, Action<FieldSpec> afterChange)
    {
        this.beforeChange = beforeChange;
        this.afterChange = afterChange;
        AutoScroll = true;
        Dock = DockStyle.Fill;

        table = new TableLayoutPanel
        {
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Padding = new Padding(2, 2, 6, 2)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(table);

        // one layout pass for all the rows, not one per row (the table is laid out again every time a row is added: 3 ms a row in a form of thirty)
        table.SuspendLayout();
        foreach (FieldSpec spec in fields) AddRow(spec);
        table.ResumeLayout(true);
        SetEnabled(false);
    }

    public JsonObject? Data { get; private set; }

    // Fields this says are locked stay off whatever the data is (room mode: the fields that are the dungeon's or the host's). Call RefreshValues after changing it.
    public Func<FieldSpec, bool>? Locked { get; set; }

    // Inside a page of sections (the Enemy AI editor): the form is as tall as its fields and has no scroll bar of its own; the
    // page around it scrolls. The map editor keeps the scrolling form.
    public void FitToContent()
    {
        fit = true;
        AutoScroll = false;
        Dock = DockStyle.None;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (!fit) return base.GetPreferredSize(proposedSize);
        Size inner = table.GetPreferredSize(new Size(Math.Max(1, proposedSize.Width), 0));
        return new Size(proposedSize.Width > 1 ? proposedSize.Width : inner.Width, inner.Height);
    }

    // Fields a choice does not read (EnabledWhen false) are hidden instead of grayed. Fields off for good or locked stay gray.
    public bool HideUnread
    {
        get => hideUnread;
        set
        {
            if (hideUnread == value) return;
            hideUnread = value;
            ApplyDependencies();
        }
    }

    // The label column is at least this wide (pixels at 96 dpi), so the forms of one page line up. 0 = as wide as the longest label.
    public int MinimumLabelWidth
    {
        get => minLabelWidth;
        set
        {
            minLabelWidth = value;
            int width = value <= 0 ? 0 : LogicalToDeviceUnits(value);
            foreach (Row row in rows)
                if (row.Caption != null) row.Caption.MinimumSize = new Size(width, 0);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ building

    private void AddRow(FieldSpec spec)
    {
        int rowIndex = table.RowCount;
        table.RowCount = rowIndex + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        if (spec.Kind == FieldKind.Header)
        {
            Label header = Ui.Bold(L.T(spec.Label));
            header.Margin = new Padding(3, rowIndex == 0 ? 3 : 12, 3, 2);
            table.Controls.Add(header, 0, rowIndex);
            table.SetColumnSpan(header, 2);
            return;
        }

        if (spec.Kind == FieldKind.Custom && spec.Create != null)
        {
            Control custom = spec.Create();
            custom.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            custom.Margin = new Padding(3, 2, 3, 2);
            rows.Add(new Row { Spec = spec, Editor = custom });
            table.Controls.Add(custom, 0, rowIndex);
            table.SetColumnSpan(custom, 2);
            return;
        }

        Control editor = CreateEditor(spec);
        var row = new Row { Spec = spec, Editor = editor };
        rows.Add(row);

        if (spec.Kind == FieldKind.Bool)
        {
            editor.Margin = new Padding(3, 3, 3, 1);
            table.Controls.Add(editor, 1, rowIndex);
        }
        else
        {
            Label caption = Ui.Text(L.T(spec.Label));
            caption.Anchor = spec.Kind is FieldKind.MultiText or FieldKind.Positions or FieldKind.GunMounts or FieldKind.Condition ? AnchorStyles.Top | AnchorStyles.Left : AnchorStyles.Left;
            row.Caption = caption;
            table.Controls.Add(caption, 0, rowIndex);
            table.Controls.Add(editor, 1, rowIndex);
            if (spec.PictureSize > 0)
            {
                // Same height as a thumbnail row (the wall-art and floor-piece lists are 44).
                int h = editor.LogicalToDeviceUnits(spec.PictureSize);
                editor.MinimumSize = new Size(120, h);
                editor.Height = h;
                // A combo box with tall rows is taller than its rows, and only gets its real height with its window: the row follows
                // it, so the next field is not covered.
                void FitPictureRow()
                {
                    float need = Math.Max(h, editor.Height) + editor.Margin.Vertical;
                    if (table.RowStyles[rowIndex].SizeType != SizeType.Absolute || Math.Abs(table.RowStyles[rowIndex].Height - need) > 0.5f)
                        table.RowStyles[rowIndex] = new RowStyle(SizeType.Absolute, need);
                }
                FitPictureRow();
                editor.SizeChanged += (_, _) => FitPictureRow();
            }
            if (spec.Help.Length > 0) tip.SetToolTip(caption, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
        }
        if (spec.Help.Length > 0) tip.SetToolTip(editor, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
    }

    private Control CreateEditor(FieldSpec spec)
    {
        switch (spec.Kind)
        {
            case FieldKind.Bool:
            {
                var box = new ThemedCheckBox { Text = L.T(spec.Label), AutoSize = true };
                box.CheckedChanged += (_, _) => CommitBool(spec, box);
                return box;
            }
            case FieldKind.Int:
            case FieldKind.Number:
            {
                bool whole = spec.Kind == FieldKind.Int;
                var number = new NumberBox
                {
                    DecimalPlaces = whole ? 0 : 2,
                    Minimum = (decimal)spec.Min,
                    Maximum = (decimal)spec.Max,
                    Increment = spec.Increment > 0 ? (decimal)spec.Increment : (whole ? 1m : 0.5m),
                    Width = 110,
                    Anchor = AnchorStyles.Left,
                    Margin = new Padding(3, 2, 3, 2),
                    ThousandsSeparator = false
                };
                number.ValueChanged += (_, _) => CommitNumber(spec, number);
                return number;
            }
            case FieldKind.Choice:
            case FieldKind.EditableChoice:
            {
                var combo = new ThemedComboBox
                {
                    DropDownStyle = spec.Kind == FieldKind.Choice ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    DropDownWidth = spec.DropDownWidth > 0 ? spec.DropDownWidth : spec.PictureSize > 40 ? 480 : 320
                };
                combo.StretchChoiceImage = spec.PictureStretch;
                if (spec.PictureSize > 0) combo.ChoiceImageSize = spec.PictureSize;
                if (spec.Picture != null)
                {
                    Func<string, AssetPicture?> picture = spec.Picture;
                    bool stretch = spec.PictureStretch;
                    combo.ItemImage = (id, size) =>
                    {
                        AssetPicture? found = picture(id);
                        if (found == null) return EditorAssets.Current.HasPictures ? AssetPicture.Placeholder(size) : null;
                        return stretch ? found.Image : found.Thumb(size);
                    };
                }
                if (spec.Kind == FieldKind.Choice) combo.SelectedIndexChanged += (_, _) => CommitText(spec, ComboValue(combo));
                else
                {
                    combo.SelectionChangeCommitted += (_, _) => CommitText(spec, ComboValue(combo, committed: true));
                    combo.Validated += (_, _) => CommitText(spec, ComboValue(combo));
                    combo.KeyDown += (_, e) => EnterCommits(e, () => CommitText(spec, ComboValue(combo)));
                }
                return combo;
            }
            case FieldKind.Steps:
            {
                var slider = new StepSlider { Dock = DockStyle.Fill, Margin = new Padding(3, 2, 3, 2) };
                slider.SetSteps((spec.Choices?.Invoke() ?? Enumerable.Empty<string>()).Select(id => (id, spec.ChoiceLabel != null ? spec.ChoiceLabel(id) : id)));
                slider.ValueChanged += () => CommitText(spec, slider.Value);
                return slider;
            }
            case FieldKind.Condition:
            {
                var condition = new ConditionEditor(spec.Condition ?? new ConditionSpec(false, new ConditionKind("", "(none)")), spec.Help);
                condition.Edited += () => CommitText(spec, condition.Value);
                return condition;
            }
            case FieldKind.Effect:
            case FieldKind.Asset:
            {
                var effect = new AssetPickerBox(spec.Catalog ?? AssetCatalog.Effects)
                {
                    AllowEmpty = spec.AllowEmpty || spec.Kind == FieldKind.Effect,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    MinimumSize = new Size(120, 28),
                    EmptyText = L.T(spec.EmptyText.Length > 0 ? spec.EmptyText : "(none)")
                };
                effect.ValueChanged += () => CommitText(spec, effect.Value);
                return effect;
            }
            case FieldKind.AssetList:
            {
                var list = new AssetListBox(spec.Catalog ?? AssetCatalog.Ground)
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    MinimumSize = new Size(120, 40)
                };
                list.ValuesChanged += () => CommitAssetList(spec, list);
                return list;
            }
            case FieldKind.UnitTree:
            {
                var units = new UnitTreeBox(spec.PickGameUnit ? UnitPickKind.GameUnit : UnitPickKind.Summon)
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    MinimumSize = new Size(80, 28)
                };
                units.ValueChanged += () => CommitText(spec, units.Value);
                return units;
            }
            case FieldKind.GunMounts:
            {
                var list = new GunMountList { Anchor = AnchorStyles.Left | AnchorStyles.Top };
                list.Changed += on => CommitGuns(spec, on);
                return list;
            }
            default:
            {
                bool multi = spec.Kind is FieldKind.MultiText or FieldKind.Positions;
                var text = new ThemedTextBox
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    ReadOnly = spec.ReadOnly,
                    Multiline = multi,
                    AcceptsReturn = multi,
                    ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None,
                    Height = spec.Kind == FieldKind.Positions ? 84 : (multi ? 56 : 23)
                };
                if (multi) text.MinimumSize = new Size(60, text.Height);
                if (spec.Kind == FieldKind.Positions) text.Font = new Font(FontFamily.GenericMonospace, 9f);
                text.Validated += (_, _) => CommitTextBox(spec, text);
                if (!multi) text.KeyDown += (_, e) => EnterCommits(e, () => CommitTextBox(spec, text));
                return text;
            }
        }
    }

    private static void EnterCommits(KeyEventArgs e, Action commit)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        e.Handled = true;
        commit();
    }

    // ------------------------------------------------------------------ binding

    public void SetEnabled(bool enabled)
    {
        foreach (Row row in rows)
        {
            row.Editor.Enabled = enabled && !(row.Spec.ReadOnly && row.Spec.Kind != FieldKind.Bool && row.Editor is not TextBox);
            if (row.Caption != null) row.Caption.Enabled = enabled;
        }
        // Switching the whole form on must not wake the fields that depend on another one (or that are off for good).
        ApplyDependencies();
    }

    // Shows the values of this object (null = nothing selected: the fields are disabled and empty).
    public void Bind(JsonObject? data)
    {
        Data = data;
        heldSpec = null;
        Refresh_();
    }

    // Reads the values again from the same object.
    public void RefreshValues() => Refresh_();

    private void Refresh_()
    {
        loading = true;
        try
        {
            SetEnabled(Data != null);
            foreach (Row row in rows) Load(row);
            ApplyDependencies();
        }
        finally
        {
            loading = false;
        }
    }

    // Fields that depend on another field, or that the server does not use yet, are greyed out (with their caption faint,
    // but not disabled: a disabled caption shows no tip).
    private void ApplyDependencies()
    {
        bool layout = false;
        foreach (Row row in rows)
        {
            FieldSpec spec = row.Spec;
            bool unread = Data != null && spec.EnabledWhen != null && !spec.EnabledWhen(Data);
            bool off = spec.Disabled || (Locked?.Invoke(spec) ?? false) || unread;
            if (off) row.Editor.Enabled = false;
            if (row.Caption != null) Ui.SetRole(row.Caption, off ? TextRole.Muted : TextRole.Normal);
            // A disabled text box keeps the theme's text color: gray it like the other fields that are off.
            if (row.Editor is TextBoxBase) Ui.SetRole(row.Editor, row.Editor.Enabled ? TextRole.Normal : TextRole.Muted);
            bool hide = hideUnread && unread && !spec.Disabled;
            if (hide == row.Hidden) continue;
            if (!layout) table.SuspendLayout();
            layout = true;
            row.Hidden = hide;
            row.Editor.Visible = !hide;
            if (row.Caption != null) row.Caption.Visible = !hide;
        }
        if (layout) table.ResumeLayout(true);
    }

    private void Load(Row row)
    {
        FieldSpec spec = row.Spec;
        if (spec.Kind == FieldKind.Custom)
        {
            spec.Load?.Invoke(row.Editor, Data);
            return;
        }
        JsonNode? node = Data == null ? null : spec.Reader != null ? JsonValue.Create(spec.Reader(Data)) : Read(Data, spec.Key);
        switch (row.Editor)
        {
            case ConditionEditor condition:
                condition.Value = Json.AsString(node);
                break;
            case StepSlider slider:
                slider.Value = Json.AsString(node);
                break;
            case CheckBox box:
                box.Checked = node == null ? spec.DefaultBool : Json.AsBool(node, spec.DefaultBool);
                break;
            case NumberBox number:
            {
                double value = node == null ? spec.Default : Json.AsNumber(node, spec.Default);
                number.Value = (decimal)Math.Clamp(value, spec.Min, spec.Max);
                break;
            }
            case GunMountList guns:
                guns.Show(spec.Guns?.Invoke() ?? Array.Empty<SteambirdsAi.AiGunStats>(), Json.Ints(node).ToList());
                break;
            case UnitTreeBox units:
                units.Value = Json.AsString(node);
                break;
            case AssetPickerBox effect:
                effect.Value = Json.AsString(node);
                break;
            case AssetListBox assets:
                assets.Values = spec.ReadAssets != null && Data != null
                    ? spec.ReadAssets(Data).ToList()
                    : Json.Ints(node).Select(AssetNameOfId).ToList();
                break;
            case ComboBox combo:
                LoadCombo(combo, spec, Json.AsString(node));
                break;
            case TextBox text:
                text.Text = TextOf(spec, node);
                break;
        }
    }

    private static void LoadCombo(ComboBox combo, FieldSpec spec, string current)
    {
        // A list with labels shows "id  (made for this unit)": a value saved with that label (an older bug) still means the id.
        if (spec.ChoiceLabel != null) current = spec.PlainIds ? current.Trim() : SteambirdsAi.AiCatalog.IdOfReference(current);
        // Build the wanted list first (a set avoids the quadratic Items.Contains) and touch the combo only when it
        // differs: this runs on every change the canvas makes, and rebuilding long lists made painting freeze.
        var wanted = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (spec.AllowEmpty || spec.Kind == FieldKind.EditableChoice)
        {
            wanted.Add("");
            seen.Add("");
        }
        IEnumerable<string> choices = spec.Choices?.Invoke() ?? Enumerable.Empty<string>();
        foreach (string choice in choices)
        {
            if (seen.Add(choice)) wanted.Add(choice);
        }
        if (current.Length > 0 && seen.Add(current)) wanted.Add(current);

        bool labeled = spec.ChoiceLabel != null;
        bool same = combo.Items.Count == wanted.Count;
        for (int i = 0; same && i < wanted.Count; i++)
            same = labeled ? combo.Items[i] is ChoiceRow row && row.Id.Equals(wanted[i], StringComparison.OrdinalIgnoreCase) : combo.Items[i] as string == wanted[i];
        if (!same)
        {
            combo.BeginUpdate();
            combo.Items.Clear();
            foreach (string item in wanted)
                combo.Items.Add(labeled
                    ? new ChoiceRow(item, item.Length == 0 ? "" : spec.ChoiceLabel!(item), item.Length == 0 ? null : spec.ClosedLabel?.Invoke(item))
                    : item);
            combo.EndUpdate();
        }

        if (labeled)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ChoiceRow row && row.Id.Equals(current, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            combo.SelectedIndex = -1;
            return;
        }
        if (spec.Kind == FieldKind.EditableChoice) combo.Text = current;
        else combo.SelectedItem = current.Length > 0 || seen.Contains("") ? current : null;
    }

    // The value a combo stands for: the id of the row, never its label ("generic_chase  (made for this unit)"). While a pick is
    // being committed the text of the combo still shows the old choice, so the picked row is the value, not the text.
    private static string ComboValue(ComboBox combo, bool committed = false)
    {
        if (combo.SelectedItem is ChoiceRow picked &&
            (committed || combo.DropDownStyle == ComboBoxStyle.DropDownList || string.Equals(combo.Text, picked.Text, StringComparison.Ordinal)))
            return picked.Id;
        string text = combo.Text.Trim();
        // Text that is the label of a row (typed, pasted or left from the last pick) stands for that row.
        foreach (object item in combo.Items)
            if (item is ChoiceRow row && string.Equals(row.Text, text, StringComparison.Ordinal)) return row.Id;
        return text;
    }

    private sealed class ChoiceRow : IChoiceId
    {
        public ChoiceRow(string id, string text, string? closedText = null)
        {
            Id = id;
            Text = text;
            ClosedText = closedText;
        }

        public string Id { get; }
        public string Text { get; }
        public string? ClosedText { get; }
        public override string ToString() => Text;
    }

    private static string TextOf(FieldSpec spec, JsonNode? node)
    {
        switch (spec.Kind)
        {
            case FieldKind.OptionalNumber:
                return node == null ? "" : Number(Json.AsNumber(node));
            case FieldKind.IntList:
                return string.Join(", ", Json.Ints(node).Select(i => i.ToString(CultureInfo.InvariantCulture)));
            case FieldKind.StringList:
                return string.Join(", ", Json.Strings(node));
            case FieldKind.Positions:
            {
                var text = new StringBuilder();
                foreach (JsonObject pos in Json.Objects(node as JsonArray))
                {
                    if (text.Length > 0) text.Append("\r\n");
                    text.Append(Number(Json.Num(pos, "u"))).Append(", ").Append(Number(Json.Num(pos, "v")));
                    if (!spec.NoRotation) text.Append(", ").Append(Number(Json.Num(pos, "rot", MapCoords.FaceMinusV)));
                }
                return text.ToString();
            }
            default:
                return Json.AsString(node);
        }
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ reading and writing the JSON

    private static JsonNode? Read(JsonObject data, string path)
    {
        JsonObject? parent = Resolve(data, path, false, out string leaf);
        return parent?[leaf];
    }

    private static JsonObject? Resolve(JsonObject data, string path, bool create, out string leaf)
    {
        string[] parts = path.Split('.');
        JsonObject current = data;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is JsonObject child)
            {
                current = child;
                continue;
            }
            if (!create)
            {
                leaf = "";
                return null;
            }
            child = new JsonObject();
            current[parts[i]] = child;
            current = child;
        }
        leaf = parts[parts.Length - 1];
        return current;
    }

    // Removes the field and the objects around it that became empty.
    private static void Remove(JsonObject data, string path)
    {
        JsonObject? parent = Resolve(data, path, false, out string leaf);
        if (parent == null) return;
        parent.Remove(leaf);

        string[] parts = path.Split('.');
        for (int depth = parts.Length - 1; depth >= 1; depth--)
        {
            JsonObject holder = data;
            for (int i = 0; i < depth - 1; i++) holder = (JsonObject)holder[parts[i]]!;
            if (holder[parts[depth - 1]] is JsonObject inner && inner.Count == 0) holder.Remove(parts[depth - 1]);
            else break;
        }
    }

    private static void Write(JsonObject data, string path, JsonNode value)
    {
        JsonObject parent = Resolve(data, path, true, out string leaf)!;
        parent[leaf] = value;
    }

    // ------------------------------------------------------------------ commits

    private FieldSpec? heldSpec;
    private long heldAt;

    private void Apply(FieldSpec spec, Action change)
    {
        if (loading || Data == null) return;
        // A spin button held down or a slider being dragged changes the field many times in one gesture: only its first change
        // makes the undo point, so one undo takes the whole gesture back (and the map is not written out again on every step).
        long now = Environment.TickCount64;
        bool sameGesture = ReferenceEquals(spec, heldSpec) && now - heldAt < 700 && SettledRefresh.Editing;
        heldSpec = spec;
        heldAt = now;
        if (!sameGesture) beforeChange();
        change();
        afterChange(spec);
    }

    private void CommitBool(FieldSpec spec, CheckBox box)
    {
        if (loading || Data == null) return;
        JsonNode? old = Read(Data, spec.Key);
        bool current = old == null ? spec.DefaultBool : Json.AsBool(old, spec.DefaultBool);
        if (current == box.Checked && old != null) return;
        if (old == null && box.Checked == spec.DefaultBool) return;
        JsonObject data = Data;
        Apply(spec, () => Write(data, spec.Key, JsonValue.Create(box.Checked)!));
        // Shield lasts and Shield look follow this checkbox, so the whole form is read again. Any other checkbox only
        // turns dependent fields on or off.
        if (spec.Key == "shield") RefreshDependents();
        else if (rows.Any(r => r.Spec.EnabledWhen != null)) ApplyEnabled();
    }

    // Turns every field on, then greys out the ones that depend on another field. Does not reload values.
    private void ApplyEnabled()
    {
        SetEnabled(Data != null);
        ApplyDependencies();
    }

    private void CommitNumber(FieldSpec spec, NumberBox number)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        double value = (double)number.Value;
        JsonNode? old = Read(data, spec.Key);
        if (old != null && Math.Abs(Json.AsNumber(old) - value) < 1e-9) return;
        if (old == null && Math.Abs(spec.Default - value) < 1e-9) return;
        Apply(spec, () =>
        {
            if (spec.Kind == FieldKind.Int) Write(data, spec.Key, JsonValue.Create((int)Math.Round(value))!);
            else Write(data, spec.Key, JsonValue.Create(Json.Round(value))!);
        });
        // Amount 0 turns the rest of a summon line off. Other numbers do not gate fields, so they must not reload
        // the form (a reload fights the spin buttons).
        if (spec.Key == "summonCount") RefreshDependents();
    }

    // A checkbox or a number can turn other fields on or off (shield, summon count). Show that immediately.
    private void RefreshDependents()
    {
        if (rows.Any(r => r.Spec.EnabledWhen != null)) Refresh_();
    }

    private void CommitGuns(FieldSpec spec, List<int> on)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        List<int> old = Json.Ints(Read(data, spec.Key)).ToList();
        if (old.SequenceEqual(on)) return;
        Apply(spec, () =>
        {
            if (on.Count == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, Json.IntArray(on));
        });
    }

    private void CommitText(FieldSpec spec, string text)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        string value = text.Trim();
        string old = spec.Reader != null ? spec.Reader(data) : Json.AsString(Read(data, spec.Key));
        if (old == value) return;
        Apply(spec, () =>
        {
            if (spec.Writer != null) spec.Writer(data, value);
            else if (value.Length == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, JsonValue.Create(value)!);
            spec.OnChanged?.Invoke(data, old, value);
        });
        // The change may have written other fields (the display name follows the game unit) or switch others on or off: show them.
        if (spec.OnChanged != null || spec.Writer != null || rows.Any(r => r.Spec.EnabledWhen != null)) Refresh_();
    }

    // A ground asset has an id and a name: the picker works with names, the file keeps ids. An id the game does not know shows as "#id".
    private static string AssetNameOfId(int id)
    {
        string name = EditorAssets.Current.GroundName(id);
        return name.Length > 0 ? name : "#" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryAssetId(string name, out int id)
    {
        id = 0;
        if (name.StartsWith('#')) return int.TryParse(name.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
        foreach (KeyValuePair<int, string> pair in EditorAssets.Current.GroundNames)
        {
            if (!pair.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            id = pair.Key;
            return true;
        }
        return false;
    }

    private void CommitAssetList(FieldSpec spec, AssetListBox box)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        var ids = new List<int>();
        foreach (string name in box.Values)
        {
            if (TryAssetId(name, out int id)) ids.Add(id);
        }
        Apply(spec, () =>
        {
            if (spec.WriteAssets != null) spec.WriteAssets(data, box.Values);
            else if (ids.Count == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, Json.IntArray(ids));
        });
    }

    private void CommitTextBox(FieldSpec spec, TextBox box)
    {
        if (loading || Data == null || spec.ReadOnly) return;
        JsonObject data = Data;
        string shown = box.Text;
        JsonNode? old = Read(data, spec.Key);
        if (TextOf(spec, old) == shown) return;

        switch (spec.Kind)
        {
            case FieldKind.OptionalNumber:
            {
                string trimmed = shown.Trim().Replace(',', '.');
                if (trimmed.Length == 0)
                {
                    Apply(spec, () => Remove(data, spec.Key));
                    break;
                }
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                    (old != null && Math.Abs(Json.AsNumber(old) - number) < 1e-9))
                {
                    box.Text = TextOf(spec, old);
                    break;
                }
                bool whole = number == Math.Floor(number) && Math.Abs(number) < 1e9;
                Apply(spec, () => Write(data, spec.Key, whole ? JsonValue.Create((long)number)! : JsonValue.Create(Json.Round(number))!));
                break;
            }
            case FieldKind.IntList:
            {
                var values = new List<int>();
                foreach (string part in shown.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) values.Add(value);
                }
                Apply(spec, () =>
                {
                    if (values.Count == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, Json.IntArray(values));
                });
                break;
            }
            case FieldKind.StringList:
            {
                List<string> values = shown.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                Apply(spec, () =>
                {
                    if (values.Count == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, Json.StringArray(values));
                });
                break;
            }
            case FieldKind.Positions:
            {
                JsonArray? oldArray = old as JsonArray;
                var positions = new JsonArray();
                int index = 0;
                foreach (string line in shown.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = line.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double u) ||
                        !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
                    double rot = MapCoords.FaceMinusV;
                    if (parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double r)) rot = r;
                    else if (oldArray != null && index < oldArray.Count && oldArray[index] is JsonObject previous) rot = Json.Num(previous, "rot", rot);
                    if (spec.NoRotation) positions.Add(new JsonObject { ["u"] = Json.Round(u), ["v"] = Json.Round(v) });
                    else positions.Add(Json.NewPoint(u, v, rot));
                    index++;
                }
                Apply(spec, () => Write(data, spec.Key, positions));
                break;
            }
            default:
            {
                string value = shown.Trim();
                string before = TextOf(spec, old).Trim();
                Apply(spec, () =>
                {
                    if (value.Length == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, JsonValue.Create(shown.TrimEnd())!);
                    spec.OnChanged?.Invoke(data, before, value);
                });
                // A hook may have changed other fields of this object (a rename follows everywhere): show them.
                if (spec.OnChanged != null) Refresh_();
                break;
            }
        }
    }
}
