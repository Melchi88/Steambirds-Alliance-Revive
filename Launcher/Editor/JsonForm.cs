using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// Property editor made from a list of fields. It shows the values of a JsonObject and writes the changes straight
// into it (calling "beforeChange" first, for the undo point, and "afterChange" after). Fields that are not in the
// file show their default value and are written only when the user changes them; an empty text removes the field.
internal sealed partial class JsonForm : Panel
{
    private sealed class Row
    {
        public FieldSpec Spec = null!;
        public Control Editor = null!;
        // What goes in the table: the editor itself, or the editor with its note beside it.
        public Control? Holder;
        public Label? Caption;
        public Label? Note;
        public bool Hidden;
        public FoldState? Fold;

        public Control Cell => Holder ?? Editor;
    }

    private readonly List<Row> rows = new List<Row>();
    private readonly Action beforeChange;
    private readonly Action<FieldSpec> afterChange;
    private readonly ToolTip tip = Ui.StyledTip(new ToolTip { AutoPopDelay = 12000 });
    private readonly TableLayoutPanel table;
    private bool loading;
    private bool fit;
    private bool hideUnread;
    private int minLabelWidth;
    // The label of a field goes above its box instead of beside it, and the note of a field wraps under its box when the line is full:
    // for a form in a narrow column (the Enemy types list), where two columns would leave the boxes no room.
    private readonly bool stacked;

    public JsonForm(IEnumerable<FieldSpec> fields, Action beforeChange, Action<FieldSpec> afterChange, bool stacked = false)
    {
        this.beforeChange = beforeChange;
        this.afterChange = afterChange;
        this.stacked = stacked;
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

    // The line the paired checkboxes that follow one another go in.
    private FlowLayoutPanel? pair;

    private void AddPaired(FieldSpec spec)
    {
        if (pair == null)
        {
            int line = table.RowCount;
            table.RowCount = line + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pair = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
                Margin = new Padding(0)
            };
            table.Controls.Add(pair, 0, line);
            table.SetColumnSpan(pair, 2);
        }
        Control box = CreateEditor(spec);
        box.Margin = new Padding(3, 3, 3, 1);
        box.MinimumSize = new Size(LogicalToDeviceUnits(200), 0);
        rows.Add(new Row { Spec = spec, Editor = box, Fold = fold });
        pair.Controls.Add(box);
        if (spec.Help.Length > 0) tip.SetToolTip(box, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
    }

    private void AddRow(FieldSpec spec)
    {
        if (spec.Kind == FieldKind.Bool && spec.Paired)
        {
            AddPaired(spec);
            return;
        }
        pair = null;
        int rowIndex = table.RowCount;
        table.RowCount = rowIndex + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        if (spec.Kind == FieldKind.Header)
        {
            fold = null;
            if (spec.Folds)
            {
                AddFold(spec, rowIndex);
                return;
            }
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
            var made = new Row { Spec = spec, Editor = custom, Fold = fold };
            rows.Add(made);
            if (spec.Captioned)
            {
                Label caption = Ui.Text(L.T(spec.Label));
                caption.Anchor = AnchorStyles.Left;
                made.Caption = caption;
                table.Controls.Add(caption, 0, rowIndex);
                if (stacked)
                {
                    table.SetColumnSpan(caption, 2);
                    caption.Margin = new Padding(3, 6, 3, 0);
                    table.Controls.Add(custom, 0, NextEditorRow());
                    table.SetColumnSpan(custom, 2);
                }
                else table.Controls.Add(custom, 1, rowIndex);
                if (spec.Help.Length > 0) tip.SetToolTip(caption, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
            }
            else
            {
                table.Controls.Add(custom, 0, rowIndex);
                table.SetColumnSpan(custom, 2);
            }
            if (spec.Help.Length > 0) tip.SetToolTip(custom, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
            return;
        }

        Control editor = CreateEditor(spec);
        var row = new Row { Spec = spec, Editor = editor, Fold = fold };
        rows.Add(row);

        if (spec.Kind == FieldKind.Bool)
        {
            editor.Margin = new Padding(3, 3, 3, 1);
            table.Controls.Add(editor, stacked ? 0 : 1, rowIndex);
            if (stacked) table.SetColumnSpan(editor, 2);
        }
        else
        {
            Label caption = Ui.Text(L.T(spec.Label));
            caption.Anchor = spec.Kind is FieldKind.MultiText or FieldKind.LineList or FieldKind.Positions or FieldKind.GunMounts or FieldKind.Condition ? AnchorStyles.Top | AnchorStyles.Left : AnchorStyles.Left;
            row.Caption = caption;
            table.Controls.Add(caption, 0, rowIndex);
            // The row the box goes in: the same one, or (stacked) the one under the label.
            int boxRow = rowIndex;
            // The list of mounts needs the whole width of the form, whatever the layout of the other fields.
            bool stack = stacked || spec.Kind == FieldKind.GunMounts;
            if (stack)
            {
                table.SetColumnSpan(caption, 2);
                caption.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                caption.Margin = new Padding(3, 6, 3, 0);
                boxRow = NextEditorRow();
            }
            Control cell = editor;
            if (spec.Note != null && spec.Kind is FieldKind.Int or FieldKind.Number or FieldKind.OptionalNumber or FieldKind.Choice or FieldKind.StringList)
            {
                row.Holder = Beside(row, spec);
                cell = row.Holder;
            }
            table.Controls.Add(cell, stack ? 0 : 1, boxRow);
            if (stack) table.SetColumnSpan(cell, 2);
            if (spec.Kind == FieldKind.GunMounts)
            {
                // The height of a list of mounts depends on its width (the chips wrap) and changes when a card opens. The row takes the
                // height the list has, instead of trusting the table to measure it at the width it will get (it keeps a stale height
                // when the width grows); a hidden list takes no room.
                void FitMountsRow()
                {
                    float need = editor.Visible ? editor.Height + editor.Margin.Vertical : 0f;
                    if (table.RowStyles[boxRow].SizeType != SizeType.Absolute || Math.Abs(table.RowStyles[boxRow].Height - need) > 0.5f)
                        table.RowStyles[boxRow] = new RowStyle(SizeType.Absolute, need);
                }
                FitMountsRow();
                editor.SizeChanged += (_, _) => FitMountsRow();
                editor.VisibleChanged += (_, _) => FitMountsRow();
            }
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
                    if (table.RowStyles[boxRow].SizeType != SizeType.Absolute || Math.Abs(table.RowStyles[boxRow].Height - need) > 0.5f)
                        table.RowStyles[boxRow] = new RowStyle(SizeType.Absolute, need);
                }
                FitPictureRow();
                editor.SizeChanged += (_, _) => FitPictureRow();
            }
            if (spec.Help.Length > 0) tip.SetToolTip(caption, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
        }
        if (spec.Help.Length > 0) tip.SetToolTip(editor, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
    }

    // The editor of a number, a choice or a list with the gray note of the field beside it (FieldSpec.Note): both in one small cell, so the
    // note sits right after the box and not at the far edge of the column. The box of an optional number is a text box that fills its
    // column; with a note it gets the width of a number box (a list or a choice, a little more).
    private Control Beside(Row row, FieldSpec spec)
    {
        if (stacked) return BesideWrapping(row, spec);
        Control editor = row.Editor;
        if (editor is TextBox or ComboBox)
        {
            editor.Dock = DockStyle.None;
            editor.Anchor = AnchorStyles.Left;
            editor.Width = LogicalToDeviceUnits(editor is ComboBox ? 150 : spec.Kind == FieldKind.StringList ? 190 : 110);
        }
        var note = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 0, 3, 0) };
        Ui.SetRole(note, TextRole.Muted);
        row.Note = note;
        var holder = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        holder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        holder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        holder.Controls.Add(editor, 0, 0);
        holder.Controls.Add(note, 1, 0);
        if (spec.Help.Length > 0) tip.SetToolTip(note, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
        return holder;
    }

    // A row under the one just added, for the box of a stacked field.
    private int NextEditorRow()
    {
        int index = table.RowCount;
        table.RowCount = index + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return index;
    }

    // Stacked form: the box and its note in a line that wraps, so the note goes under the box when the column is too narrow for both.
    private Control BesideWrapping(Row row, FieldSpec spec)
    {
        Control editor = row.Editor;
        if (editor is TextBox or ComboBox)
        {
            editor.Dock = DockStyle.None;
            editor.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            editor.Width = LogicalToDeviceUnits(editor is ComboBox ? 150 : spec.Kind == FieldKind.StringList ? 190 : 110);
        }
        var note = new Label { AutoSize = true, Margin = new Padding(4, LogicalToDeviceUnits(6), 3, 0) };
        Ui.SetRole(note, TextRole.Muted);
        row.Note = note;
        var holder = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            Margin = Padding.Empty
        };
        holder.Controls.Add(editor);
        holder.Controls.Add(note);
        // A note longer than the line wraps inside it.
        holder.SizeChanged += (_, _) => note.MaximumSize = new Size(Math.Max(LogicalToDeviceUnits(60), holder.Width - note.Margin.Horizontal), 0);
        if (spec.Help.Length > 0) tip.SetToolTip(note, spec.HelpTranslated ? spec.Help : L.T(spec.Help));
        return holder;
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
                // A box left empty says what empty means (the choice list of a field that may be left out, or an editable box).
                if (spec.Kind == FieldKind.EditableChoice) combo.Placeholder = L.T(spec.Placeholder.Length > 0 ? spec.Placeholder : "(type or pick)");
                else if (spec.AllowEmpty) combo.Placeholder = L.T(spec.Placeholder.Length > 0 ? spec.Placeholder : spec.EmptyText.Length > 0 ? spec.EmptyText : "(not set)");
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
                // as wide as the column of the fields, whatever the condition chosen needs
                condition.Dock = DockStyle.None;
                condition.Anchor = AnchorStyles.Left | AnchorStyles.Right;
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
                var list = new GunMountList { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, EmptyMeansNone = spec.EmptyMeansNone, Compact = spec.Compact };
                list.Changed += on => CommitGuns(spec, on);
                return list;
            }
            default:
            {
                bool multi = spec.Kind is FieldKind.MultiText or FieldKind.LineList or FieldKind.Positions;
                var text = new ThemedTextBox
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(3, 2, 3, 2),
                    ReadOnly = spec.ReadOnly,
                    Multiline = multi,
                    AcceptsReturn = multi,
                    ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None,
                    Height = spec.Kind == FieldKind.Positions ? 84 : (multi ? (spec.Lines > 0 ? 8 + spec.Lines * 16 : 56) : 23)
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
        bool other = !ReferenceEquals(Data, data);
        Data = data;
        heldSpec = null;
        // Another object: a fold opens when it has something to show.
        if (other && folds.Count > 0)
        {
            foreach (FoldState state in folds)
                state.Open = data != null && rows.Any(r => r.Fold == state && r.Spec.Key.Length > 0 && Read(data, r.Spec.Key) != null);
            foreach (FoldState state in folds) state.Button.Glyph = state.Open ? "\uE70D" : "\uE76C";
        }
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
            RefreshNotes();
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
            // A field that is off has nothing to compare its value with: the note goes away with it.
            if (row.Note != null && row.Note.Visible == off) row.Note.Visible = !off;
            bool hide = (hideUnread && unread && !spec.Disabled) || row.Fold is { Open: false };
            if (hide == row.Hidden) continue;
            if (!layout) table.SuspendLayout();
            layout = true;
            row.Hidden = hide;
            row.Cell.Visible = !hide;
            if (row.Caption != null) row.Caption.Visible = !hide;
        }
        if (layout) table.ResumeLayout(true);
    }

    // Writes the notes beside the fields again from the data. They follow the values (a note about Speed also reads Top speed) and the
    // unit in the simulator, so they are asked after every change and by whoever knows the unit changed.
    public void RefreshNotes()
    {
        foreach (Row row in rows)
        {
            if (row.Note == null || row.Spec.Note == null) continue;
            string text = Data == null ? "" : row.Spec.Note(Data);
            if (row.Note.Text != text) row.Note.Text = text;
        }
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
                text.Text = TextOf(spec, node, Data);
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

    // "data" = the object being edited (the default rotation of a position depends on it).
    private static string TextOf(FieldSpec spec, JsonNode? node, JsonObject? data = null)
    {
        switch (spec.Kind)
        {
            case FieldKind.OptionalNumber:
                return node == null ? "" : Number(Json.AsNumber(node));
            case FieldKind.IntList:
                return string.Join(", ", Json.Ints(node).Select(i => i.ToString(CultureInfo.InvariantCulture)));
            case FieldKind.StringList:
                return string.Join(", ", Json.Strings(node));
            case FieldKind.LineList:
                return string.Join("\r\n", Json.Strings(node));
            case FieldKind.Positions:
            {
                var text = new StringBuilder();
                foreach (JsonObject pos in Json.Objects(node as JsonArray))
                {
                    if (text.Length > 0) text.Append("\r\n");
                    text.Append(Number(Json.Num(pos, "u"))).Append(", ").Append(Number(Json.Num(pos, "v")));
                    if (!spec.NoRotation) text.Append(", ").Append(Number(Json.Num(pos, "rot", (data == null ? null : spec.DefaultRotation?.Invoke(data)) ?? MapCoords.FaceMinusV)));
                }
                return text.ToString();
            }
            default:
                return Json.AsString(node);
        }
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
