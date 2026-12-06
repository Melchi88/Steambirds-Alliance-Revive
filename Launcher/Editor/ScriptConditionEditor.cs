using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// Where a condition lives in the map: the field of an object ("when" of a rule, "if" of an action, "not" of another condition) or an
// entry of an "any" / "all" list.
internal interface IConditionHost
{
    JsonObject? Get();
    JsonObject Create();

    // The condition has no terms left: a field goes away (no condition), an entry of a list stays as an empty condition.
    void Prune();
}

internal sealed class KeyedConditionHost : IConditionHost
{
    private readonly JsonObject owner;
    private readonly string key;

    public KeyedConditionHost(JsonObject owner, string key)
    {
        this.owner = owner;
        this.key = key;
    }

    public JsonObject? Get() => owner[key] as JsonObject;

    public JsonObject Create()
    {
        var created = new JsonObject();
        owner[key] = created;
        return created;
    }

    public void Prune()
    {
        if (owner[key] is JsonObject condition && condition.Count == 0) owner.Remove(key);
    }
}

internal sealed class EntryConditionHost : IConditionHost
{
    private readonly JsonObject entry;

    public EntryConditionHost(JsonObject entry)
    {
        this.entry = entry;
    }

    public JsonObject? Get() => entry;
    public JsonObject Create() => entry;

    public void Prune()
    {
    }
}

// A condition of a script ("when" of a rule) edited as rows: each row is one test (a kind from a drop-down and the names it points to), and
// all of them must be true. "Any of these", "All of these" and "The opposite of" hold more conditions inside, so a test can be as
// deep as the script needs. Nobody has to type a field name or a brace.
internal sealed class ScriptConditionEditor : TableLayoutPanel
{
    private readonly ScriptBinder binder;
    private readonly IConditionHost host;
    private readonly string emptyText;
    private bool rebuildQueued;

    public ScriptConditionEditor(ScriptBinder binder, IConditionHost host, string emptyText)
    {
        this.binder = binder;
        this.host = host;
        this.emptyText = emptyText;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(0);
        Dock = DockStyle.Top;
        Rebuild();
    }

    // The structure changed (a row added, removed or changed): the editor above it builds itself again.
    public event Action? Restructured;

    private ScriptNames Names => binder.Names;
    private MapSession Session => binder.Session;

    private IEnumerable<ScriptTerm> Available(JsonObject? condition) =>
        ScriptTerm.All.Where(t => (condition == null || !HasTerm(condition, t)) && !(t.NotInRoom && Names.RoomMode));

    private static bool HasTerm(JsonObject condition, ScriptTerm term) => condition.ContainsKey(term.Key);

    // ------------------------------------------------------------------ building

    public void Rebuild()
    {
        SuspendLayout();
        try
        {
            foreach (Control old in Controls.Cast<Control>().ToList())
            {
                Controls.Remove(old);
                old.Dispose();
            }
            JsonObject? condition = host.Get();
            var shown = new List<ScriptTerm>();
            if (condition != null) shown.AddRange(ScriptTerm.All.Where(t => HasTerm(condition, t)));
            foreach (ScriptTerm term in shown) Controls.Add(BuildRow(condition!, term));

            if (shown.Count == 0 && emptyText.Length > 0)
            {
                Label none = Ui.Note(L.T(emptyText));
                none.Margin = new Padding(3, 3, 3, 3);
                Controls.Add(none);
            }
            ThemedButton add = Ui.Quiet(L.T("+ Add a condition"), (_, _) => ShowMenu());
            add.AutoSize = false;
            add.Width = 150;
            add.Margin = new Padding(0, 3, 0, 3);
            add.Anchor = AnchorStyles.Left;
            Controls.Add(add);
        }
        finally
        {
            RowStyles.Clear();
            RowCount = Controls.Count;
            for (int i = 0; i < Controls.Count; i++) RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ResumeLayout(true);
        }
    }

    private Control BuildRow(JsonObject condition, ScriptTerm term)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 1, 0, 1)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));

        FlowLayoutPanel flow = ScriptBinder.NewFlow();
        flow.Dock = DockStyle.Fill;
        flow.Controls.Add(KindBox(condition, term));
        if (!term.Nested)
        {
            foreach (ScriptArg arg in term.Args) binder.AddArg(flow, condition, arg);
        }
        row.Controls.Add(flow, 0, 0);

        ThemedButton remove = Ui.Quiet("x", (_, _) => RemoveTerm(condition, term));
        remove.AutoSize = false;
        remove.Size = new Size(26, 26);
        remove.Margin = new Padding(2, 2, 0, 0);
        SetTip(remove, "Remove this condition.");
        row.Controls.Add(remove, 1, 0);

        if (!term.Nested) return row;

        var column = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        column.Controls.Add(row);
        column.Controls.Add(BuildNested(condition, term));
        return column;
    }

    private static readonly ToolTip RowTip = new ToolTip { AutoPopDelay = 12000 };

    private static void SetTip(Control control, string english) => RowTip.SetToolTip(control, L.T(english));

    private ThemedComboBox KindBox(JsonObject condition, ScriptTerm term)
    {
        var kinds = Available(condition).ToList();
        kinds.Insert(0, term);
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Margin = new Padding(2, 2, 2, 2), DropDownWidth = 320 };
        foreach (ScriptTerm kind in kinds) box.Items.Add(L.T(kind.Label));
        box.SelectedIndex = 0;
        RowTip.SetToolTip(box, L.T(term.Help));
        box.SelectedIndexChanged += (_, _) =>
        {
            if (box.SelectedIndex <= 0) return;
            ChangeKind(condition, term, kinds[box.SelectedIndex]);
        };
        return box;
    }

    // The conditions inside "any", "all" and "not", indented under their row.
    private Control BuildNested(JsonObject condition, ScriptTerm term)
    {
        var holder = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = new Padding(0),
            Padding = new Padding(22, 0, 0, 4)
        };
        holder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        if (term.Key == "not")
        {
            holder.Controls.Add(NestedEditor(new KeyedConditionHost(condition, "not"), "Nothing inside yet: add a condition."));
            return holder;
        }

        if (condition[term.Key] is not JsonArray list) return holder;
        string joiner = L.T(term.Key == "any" ? "or" : "and");
        bool first = true;
        foreach (JsonObject entry in Json.Objects(list).ToList())
        {
            if (!first)
            {
                Label word = Ui.Note(joiner);
                word.Margin = new Padding(3, 2, 3, 0);
                holder.Controls.Add(word);
            }
            first = false;

            var line = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            line.Controls.Add(NestedEditor(new EntryConditionHost(entry), "Always true: add a condition."), 0, 0);
            ThemedButton remove = Ui.Quiet("x", (_, _) => RemoveEntry(condition, term, list, entry));
            remove.AutoSize = false;
            remove.Size = new Size(26, 26);
            remove.Margin = new Padding(2, 2, 0, 0);
            SetTip(remove, "Remove this group of conditions.");
            line.Controls.Add(remove, 1, 0);
            holder.Controls.Add(line);
        }

        ThemedButton addEntry = Ui.Quiet(L.T(term.Key == "any" ? "+ Add an alternative" : "+ Add another group"), (_, _) =>
        {
            Session.Checkpoint();
            list.Add(new JsonObject());
            Session.Touch();
            QueueRebuild();
        });
        addEntry.AutoSize = false;
        addEntry.Width = 170;
        addEntry.Margin = new Padding(0, 3, 0, 3);
        addEntry.Anchor = AnchorStyles.Left;
        holder.Controls.Add(addEntry);
        return holder;
    }

    private ScriptConditionEditor NestedEditor(IConditionHost nestedHost, string emptyText)
    {
        var editor = new ScriptConditionEditor(binder, nestedHost, emptyText);
        editor.Restructured += QueueRebuild;
        return editor;
    }

    private void ShowMenu()
    {
        JsonObject? condition = host.Get();
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        foreach (ScriptTerm term in Available(condition))
        {
            ScriptTerm chosen = term;
            ToolStripItem item = menu.Items.Add(L.T(term.Label), null, (_, _) => AddTerm(chosen));
            item.ToolTipText = L.T(term.Help);
        }
        menu.ShowItemToolTips = true;
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        Control? button = Controls.OfType<ThemedButton>().LastOrDefault();
        if (button != null) menu.Show(button, new Point(0, button.Height));
    }

    // ------------------------------------------------------------------ changes

    private void AddTerm(ScriptTerm term)
    {
        Session.Checkpoint();
        JsonObject condition = host.Get() ?? host.Create();
        Populate(condition, term);
        Session.Touch();
        QueueRebuild();
    }

    // Gives a new condition row what it needs to exist in the file: the name it points to (the first there is), a list inside for the nested kinds.
    private void Populate(JsonObject condition, ScriptTerm term)
    {
        if (term.Nested)
        {
            if (term.Key == "not") condition["not"] = new JsonObject();
            else condition[term.Key] = new JsonArray { new JsonObject() };
            return;
        }
        foreach (ScriptArg arg in term.Args)
        {
            if (arg.Kind == ScriptArgKind.Number && !arg.Always) continue;
            ScriptJson.Set(condition, arg.Path, arg.NewValue(Names)!);
        }
    }

    private void RemoveTerm(JsonObject condition, ScriptTerm term)
    {
        Session.Checkpoint();
        foreach (string key in term.Keys) condition.Remove(key);
        if (condition.Count == 0) host.Prune();
        Session.Touch();
        QueueRebuild();
    }

    private void RemoveEntry(JsonObject condition, ScriptTerm term, JsonArray list, JsonObject entry)
    {
        Session.Checkpoint();
        list.Remove(entry);
        if (list.Count == 0) condition.Remove(term.Key);
        if (condition.Count == 0) host.Prune();
        Session.Touch();
        QueueRebuild();
    }

    private void ChangeKind(JsonObject condition, ScriptTerm from, ScriptTerm to)
    {
        Session.Checkpoint();
        foreach (string key in from.Keys) condition.Remove(key);
        Populate(condition, to);
        Session.Touch();
        QueueRebuild();
    }

    // The controls are made again after the event that asked for it ends (a control cannot dispose itself in its own event).
    private void QueueRebuild()
    {
        if (rebuildQueued) return;
        if (!IsHandleCreated)
        {
            Rebuild();
            Restructured?.Invoke();
            return;
        }
        rebuildQueued = true;
        BeginInvoke(new Action(() =>
        {
            rebuildQueued = false;
            if (IsDisposed) return;
            Rebuild();
            Restructured?.Invoke();
        }));
    }
}
