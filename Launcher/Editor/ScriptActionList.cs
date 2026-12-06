using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The actions of a rule ("do"): one card per action, in the order they run. A card has the verb (say, wake, unlock...), the fields of that
// verb, how long to wait before it runs and, when wanted, a condition that must be true at that moment.
internal sealed class ScriptActionList : TableLayoutPanel
{
    private static readonly ToolTip Tip = new ToolTip { AutoPopDelay = 12000 };

    private static readonly ScriptArg Delay = ScriptArg.Number("delay", "wait (seconds)", 0, 3600, 0, 2, false, "Wait this long before the action runs. 0 = at once.");
    private static readonly ScriptArg Unless = ScriptArg.Name("unless", "unless rule", n => n.Rules(), "Skip the action when that rule has fired.", 130);

    private readonly ScriptBinder binder;
    private readonly JsonObject rule;
    private bool rebuildQueued;

    public ScriptActionList(ScriptBinder binder, JsonObject rule)
    {
        this.binder = binder;
        this.rule = rule;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new Padding(0);
        Rebuild();
    }

    private ScriptNames Names => binder.Names;
    private MapSession Session => binder.Session;

    private IEnumerable<ScriptVerb> Verbs => ScriptVerb.All.Where(v => !(v.NotInRoom && Names.RoomMode));

    // The verb an action has: the first one the server would find.
    private static ScriptVerb? VerbOf(JsonObject action) => ScriptVerb.All.FirstOrDefault(v => action.ContainsKey(v.Key));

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
            var actions = rule["do"] as JsonArray;
            int index = 0;
            foreach (JsonObject action in Json.Objects(actions).ToList())
            {
                Controls.Add(BuildCard(actions!, action, index));
                index++;
            }
            if (index == 0)
            {
                Label none = Ui.Note(L.T("This rule does nothing yet: add an action."));
                none.Margin = new Padding(3, 3, 3, 3);
                Controls.Add(none);
            }
            ThemedButton add = Ui.Quiet(L.T("+ Add an action"), (_, _) => ShowMenu());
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

    private Control BuildCard(JsonArray actions, JsonObject action, int index)
    {
        ScriptVerb? verb = VerbOf(action);
        var body = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // the verb and the buttons that move and remove the action
        var head = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        head.Controls.Add(VerbBox(action, verb));
        head.Controls.Add(SmallButton("↑", "Run this action earlier.", index > 0, () => MoveAction(actions, action, -1)));
        head.Controls.Add(SmallButton("↓", "Run this action later.", index < actions.Count - 1, () => MoveAction(actions, action, 1)));
        head.Controls.Add(SmallButton("x", "Remove this action.", true, () => Remove(actions, action)));
        body.Controls.Add(head);

        if (verb != null)
        {
            // the fields of the verb
            FlowLayoutPanel fields = ScriptBinder.NewFlow();
            binder.AddArg(fields, action, verb.Main);
            foreach (ScriptArg extra in verb.Extra) binder.AddArg(fields, action, extra);
            body.Controls.Add(fields);

            // what every action has
            FlowLayoutPanel common = ScriptBinder.NewFlow();
            binder.AddArg(common, action, Delay);
            binder.AddArg(common, action, Unless);
            var only = new ThemedCheckBox { Text = L.T("only if…"), AutoSize = true, Margin = new Padding(10, 4, 2, 0), Checked = action["if"] is JsonObject };
            Tip.SetToolTip(only, L.T("Run the action only when a condition is true at that moment (after the wait)."));
            only.CheckedChanged += (_, _) => SetIf(action, only.Checked);
            common.Controls.Add(only);
            body.Controls.Add(common);

            if (action["if"] is JsonObject)
            {
                var condition = new ScriptConditionEditor(binder, new KeyedConditionHost(action, "if"), "Always: add a condition.");
                condition.Margin = new Padding(14, 0, 0, 0);
                condition.Restructured += () =>
                {
                    // the last test was removed: "if" went away with it
                    if (action["if"] == null) QueueRebuild();
                };
                body.Controls.Add(condition);
            }
        }

        string title = (index + 1).ToString() + ". " + (verb != null ? L.T(verb.Label) : L.T("(choose what it does)"));
        Card card = Ui.Group(title, body);
        card.Dock = DockStyle.Top;
        card.ContentPadding = new Padding(8, 6, 8, 6);
        card.Margin = new Padding(0, 0, 0, 6);
        return card;
    }

    private ThemedComboBox VerbBox(JsonObject action, ScriptVerb? current)
    {
        var verbs = Verbs.ToList();
        if (current != null && !verbs.Contains(current)) verbs.Add(current);
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250, Margin = new Padding(2, 2, 2, 2), DropDownWidth = 320 };
        foreach (ScriptVerb verb in verbs) box.Items.Add(L.T(verb.Label));
        box.SelectedIndex = current == null ? -1 : verbs.IndexOf(current);
        if (current != null) Tip.SetToolTip(box, L.T(current.Help));
        box.SelectedIndexChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0 || verbs[box.SelectedIndex] == current) return;
            ChangeVerb(action, verbs[box.SelectedIndex]);
        };
        return box;
    }

    private static ThemedButton SmallButton(string text, string help, bool enabled, Action click)
    {
        ThemedButton button = Ui.Quiet(text, (_, _) => click());
        button.AutoSize = false;
        button.Size = new Size(30, 26);
        button.Margin = new Padding(2, 2, 0, 0);
        button.Enabled = enabled;
        Tip.SetToolTip(button, L.T(help));
        return button;
    }

    private void ShowMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer(), ShowItemToolTips = true };
        foreach (ScriptVerb verb in Verbs)
        {
            ScriptVerb chosen = verb;
            ToolStripItem item = menu.Items.Add(L.T(verb.Label), null, (_, _) => Add(chosen));
            item.ToolTipText = L.T(verb.Help);
        }
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        Control? button = Controls.OfType<ThemedButton>().LastOrDefault();
        if (button != null) menu.Show(button, new Point(0, button.Height));
    }

    // ------------------------------------------------------------------ changes

    private void Add(ScriptVerb verb)
    {
        Session.Checkpoint();
        JsonArray actions = Json.Arr(rule, "do");
        var action = new JsonObject();
        ScriptJson.Set(action, verb.Main.Path, verb.Main.NewValue(Names)!);
        actions.Add(action);
        Session.Touch();
        QueueRebuild();
    }

    private void Remove(JsonArray actions, JsonObject action)
    {
        Session.Checkpoint();
        actions.Remove(action);
        Session.Touch();
        QueueRebuild();
    }

    private void MoveAction(JsonArray actions, JsonObject action, int step)
    {
        int at = actions.IndexOf(action);
        int to = at + step;
        if (at < 0 || to < 0 || to >= actions.Count) return;
        Session.Checkpoint();
        actions.RemoveAt(at);
        actions.Insert(to, action);
        Session.Touch();
        QueueRebuild();
    }

    // A new verb takes the place of the old one: its fields go, the wait, the "unless" and the "only if" stay.
    private void ChangeVerb(JsonObject action, ScriptVerb verb)
    {
        Session.Checkpoint();
        foreach (string key in ScriptVerb.VerbKeys) action.Remove(key);
        ScriptJson.Set(action, verb.Main.Path, verb.Main.NewValue(Names)!);
        Session.Touch();
        QueueRebuild();
    }

    private void SetIf(JsonObject action, bool on)
    {
        if (on == (action["if"] is JsonObject)) return;
        Session.Checkpoint();
        if (on) action["if"] = new JsonObject();
        else action.Remove("if");
        Session.Touch();
        QueueRebuild();
    }

    // The cards are made again after the event that asked for it ends (a control cannot dispose itself in its own event).
    private void QueueRebuild()
    {
        if (rebuildQueued) return;
        if (!IsHandleCreated)
        {
            Rebuild();
            return;
        }
        rebuildQueued = true;
        BeginInvoke(new Action(() =>
        {
            rebuildQueued = false;
            if (!IsDisposed) Rebuild();
        }));
    }
}
