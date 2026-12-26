using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

internal enum ScriptArgKind
{
    // A name of the map or of the script, picked from a drop-down that can also be typed in.
    Name,
    Text,
    Number,
    Check,

    // One of a few words (Options); the first, empty, one means "not written".
    Fixed,

    // The number of a stage, picked by its name.
    Stage
}

// One field of a condition or of an action: where it is in the object (a path), what it is called and what it holds.
internal sealed class ScriptArg
{
    public string Path { get; init; } = "";
    public string Label { get; init; } = "";
    public string Help { get; init; } = "";
    public ScriptArgKind Kind { get; init; }
    public Func<ScriptNames, IEnumerable<string>>? Choices { get; init; }
    public string[] Options { get; init; } = Array.Empty<string>();
    public double Min { get; init; }
    public double Max { get; init; } = 100000;
    public double Default { get; init; }
    public int Decimals { get; init; }

    // Written even when it holds its default value (the server needs it, or the field makes no sense without its value).
    public bool Always { get; init; }
    public int Width { get; init; } = 150;

    public static ScriptArg Name(string path, string label, Func<ScriptNames, IEnumerable<string>> choices, string help = "", int width = 150) =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Name, Choices = choices, Help = help, Width = width };

    public static ScriptArg Text(string path, string label, string help = "", int width = 220) =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Text, Help = help, Width = width };

    public static ScriptArg Number(string path, string label, double min, double max, double def, int decimals = 1, bool always = false, string help = "") =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Number, Min = min, Max = max, Default = def, Decimals = decimals, Always = always, Help = help };

    public static ScriptArg Check(string path, string label, string help = "") =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Check, Help = help };

    public static ScriptArg Fixed(string path, string label, string[] options, string help = "") =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Fixed, Options = options, Help = help, Width = 110 };

    public static ScriptArg Stage(string path, string label, string help = "") =>
        new ScriptArg { Path = path, Label = label, Kind = ScriptArgKind.Stage, Help = help, Width = 190 };

    // What the field holds when it is made new: the first name there is, a number's default, nothing for the rest.
    public JsonNode? NewValue(ScriptNames names)
    {
        switch (Kind)
        {
            case ScriptArgKind.Name:
                return JsonValue.Create(Choices?.Invoke(names).FirstOrDefault() ?? "");
            case ScriptArgKind.Number:
                return Decimals == 0 ? JsonValue.Create((int)Default) : JsonValue.Create(Json.Round(Default));
            case ScriptArgKind.Stage:
                return JsonValue.Create(0);
            case ScriptArgKind.Check:
                return JsonValue.Create(false);
            default:
                return JsonValue.Create("");
        }
    }
}

// Makes the small controls of the script editors. Each one shows a field of a JSON object of the map and writes the change straight
// into it, with an undo point first (like JsonForm does for the property pages).
internal sealed class ScriptBinder
{
    private static readonly ToolTip Tip = Ui.StyledTip(new ToolTip { AutoPopDelay = 14000 });

    private readonly EditorContext context;

    public ScriptBinder(EditorContext context)
    {
        this.context = context;
        Names = new ScriptNames(context);
    }

    public ScriptNames Names { get; }
    public MapSession Session => context.Session;

    // ------------------------------------------------------------------ one field

    // Adds the label and the editor of a field to a flow. `after` runs once the change was written (it may rebuild the editors, so the
    // caller defers it).
    public void AddArg(FlowLayoutPanel flow, JsonObject target, ScriptArg arg, Action? after = null)
    {
        if (arg.Kind != ScriptArgKind.Check && arg.Label.Length > 0)
        {
            Label label = Ui.Text(L.T(arg.Label));
            label.Margin = new Padding(6, 5, 1, 0);
            if (arg.Help.Length > 0) Tip.SetToolTip(label, L.T(arg.Help));
            flow.Controls.Add(label);
        }
        Control editor = arg.Kind switch
        {
            ScriptArgKind.Name => NameBox(target, arg, after),
            ScriptArgKind.Text => TextBox(target, arg, after),
            ScriptArgKind.Number => NumberField(target, arg, after),
            ScriptArgKind.Check => CheckBox(target, arg, after),
            ScriptArgKind.Fixed => FixedBox(target, arg, after),
            _ => StageBox(target, arg, after)
        };
        if (arg.Help.Length > 0) Tip.SetToolTip(editor, L.T(arg.Help));
        flow.Controls.Add(editor);
    }

    public static FlowLayoutPanel NewFlow()
    {
        return new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Anchor = AnchorStyles.Left | AnchorStyles.Right
        };
    }

    // ------------------------------------------------------------------ writing

    // Writes a value (null or an empty text removes the field). The undo point is made only when something changes.
    private void Write(JsonObject target, string path, JsonNode? value, Action? after)
    {
        JsonNode? old = ScriptJson.Get(target, path);
        bool same = value == null ? old == null : old != null && JsonNode.DeepEquals(old, value);
        if (same) return;
        Session.Checkpoint();
        if (value == null) ScriptJson.Clear(target, path);
        else ScriptJson.Set(target, path, value);
        Session.Touch();
        after?.Invoke();
    }

    private static string Current(JsonObject target, string path) => Json.AsString(ScriptJson.Get(target, path));

    private static void EnterCommits(KeyEventArgs e, Action commit)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        e.Handled = true;
        commit();
    }

    // ------------------------------------------------------------------ editors

    private Control NameBox(JsonObject target, ScriptArg arg, Action? after)
    {
        var combo = new ThemedComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Width = arg.Width,
            Margin = new Padding(2, 2, 2, 2),
            DropDownWidth = 300,
            Placeholder = L.T("(type or pick)")
        };
        string current = Current(target, arg.Path);
        FillNames(combo, arg, current);
        combo.Text = current;

        void Commit(string text)
        {
            text = text.Trim();
            Write(target, arg.Path, text.Length == 0 ? null : JsonValue.Create(text), after);
        }
        combo.SelectionChangeCommitted += (_, _) => Commit(combo.SelectedItem as string ?? combo.Text);
        combo.Validated += (_, _) => Commit(combo.Text);
        combo.KeyDown += (_, e) => EnterCommits(e, () => Commit(combo.Text));
        // The names may have changed since the row was built (a group made in the Spawns list): ask again when the list opens.
        combo.DropDown += (_, _) =>
        {
            string text = combo.Text;
            FillNames(combo, arg, text);
            combo.Text = text;
        };
        return combo;
    }

    private void FillNames(ComboBox combo, ScriptArg arg, string current)
    {
        var values = (arg.Choices?.Invoke(Names) ?? Enumerable.Empty<string>()).ToList();
        if (current.Length > 0 && !values.Contains(current)) values.Add(current);
        combo.BeginUpdate();
        combo.Items.Clear();
        foreach (string value in values) combo.Items.Add(value);
        combo.EndUpdate();
    }

    private Control TextBox(JsonObject target, ScriptArg arg, Action? after)
    {
        var box = new ThemedTextBox { Width = arg.Width, Margin = new Padding(2, 2, 2, 2), Text = Current(target, arg.Path) };
        void Commit()
        {
            string text = box.Text.Trim();
            Write(target, arg.Path, text.Length == 0 ? null : JsonValue.Create(text), after);
        }
        box.Validated += (_, _) => Commit();
        box.KeyDown += (_, e) => EnterCommits(e, Commit);
        return box;
    }

    private Control NumberField(JsonObject target, ScriptArg arg, Action? after)
    {
        JsonNode? stored = ScriptJson.Get(target, arg.Path);
        var number = new NumberBox
        {
            DecimalPlaces = arg.Decimals,
            Minimum = (decimal)arg.Min,
            Maximum = (decimal)arg.Max,
            Increment = arg.Decimals == 0 ? 1m : 0.5m,
            Width = 82,
            Margin = new Padding(2, 2, 2, 2),
            ThousandsSeparator = false,
            Value = (decimal)Math.Clamp(stored == null ? arg.Default : Json.AsNumber(stored, arg.Default), arg.Min, arg.Max)
        };
        number.ValueChanged += (_, _) =>
        {
            double value = (double)number.Value;
            JsonNode? old = ScriptJson.Get(target, arg.Path);
            if (old != null && Math.Abs(Json.AsNumber(old) - value) < 1e-9) return;
            if (old == null && !arg.Always && Math.Abs(arg.Default - value) < 1e-9) return;
            bool clear = !arg.Always && Math.Abs(arg.Default - value) < 1e-9;
            Write(target, arg.Path, clear ? null : arg.Decimals == 0 ? JsonValue.Create((int)Math.Round(value)) : JsonValue.Create(Json.Round(value)), after);
        };
        return number;
    }

    private Control CheckBox(JsonObject target, ScriptArg arg, Action? after)
    {
        var box = new ThemedCheckBox
        {
            Text = L.T(arg.Label),
            AutoSize = true,
            Margin = new Padding(6, 4, 2, 0),
            Checked = Json.AsBool(ScriptJson.Get(target, arg.Path))
        };
        box.CheckedChanged += (_, _) => Write(target, arg.Path, box.Checked ? JsonValue.Create(true) : null, after);
        return box;
    }

    private Control FixedBox(JsonObject target, ScriptArg arg, Action? after)
    {
        var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = arg.Width, Margin = new Padding(2, 2, 2, 2) };
        string current = Current(target, arg.Path);
        var options = arg.Options.ToList();
        if (current.Length > 0 && !options.Contains(current)) options.Add(current);
        foreach (string option in options) combo.Items.Add(option.Length == 0 ? L.T("(default)") : option);
        combo.SelectedIndex = Math.Max(0, options.IndexOf(current));
        combo.SelectedIndexChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            string chosen = options[combo.SelectedIndex];
            Write(target, arg.Path, chosen.Length == 0 ? null : JsonValue.Create(chosen), after);
        };
        return combo;
    }

    private Control StageBox(JsonObject target, ScriptArg arg, Action? after)
    {
        var combo = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = arg.Width, Margin = new Padding(2, 2, 2, 2), DropDownWidth = 300 };
        List<string> stages = Names.Stages();
        int current = Json.Int(target, arg.Path);
        for (int i = 0; i < Math.Max(stages.Count, current + 1); i++)
            combo.Items.Add(i.ToString(CultureInfo.InvariantCulture) + ": " + (i < stages.Count ? stages[i] : L.T("(no such stage)")));
        combo.SelectedIndex = current;
        combo.SelectedIndexChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) Write(target, arg.Path, JsonValue.Create(combo.SelectedIndex), after);
        };
        return combo;
    }
}
