using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// What the selected rule is made of, under its id: "Fires when" (the condition) and "Then it does" (the actions).
internal sealed class ScriptRuleBody : Panel
{
    private readonly ScriptBinder binder;

    public ScriptRuleBody(ScriptBinder binder)
    {
        this.binder = binder;
        AutoScroll = true;
        Dock = DockStyle.Fill;
        Bind(null);
    }

    public void Bind(JsonObject? rule)
    {
        SuspendLayout();
        try
        {
            foreach (Control old in Controls.Cast<Control>().ToList())
            {
                Controls.Remove(old);
                old.Dispose();
            }
            if (rule == null)
            {
                Label none = Ui.Note(L.T("Pick a rule above, or add one."));
                none.Dock = DockStyle.Top;
                Controls.Add(none);
                return;
            }

            var table = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Padding = new Padding(2, 2, 6, 6)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.Controls.Add(Heading("Fires when"));
            table.Controls.Add(Hint("A rule fires once, the first time its condition is true. It is checked every tenth of a second, in the order of the list."));
            table.Controls.Add(new ScriptConditionEditor(binder, new KeyedConditionHost(rule, "when"), "No condition: the rule fires on the first tick."));
            table.Controls.Add(Heading("Then it does"));
            table.Controls.Add(Hint("The actions run in this order. A wait delays one of them; \"only if\" checks a condition when it runs."));
            table.Controls.Add(new ScriptActionList(binder, rule));
            Controls.Add(table);
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    private static Label Heading(string english)
    {
        Label label = Ui.Bold(L.T(english));
        label.Margin = new Padding(3, 10, 3, 2);
        return label;
    }

    private static Label Hint(string english)
    {
        Label label = Ui.Wrapping(L.T(english), 440, true);
        label.Margin = new Padding(3, 0, 3, 4);
        return label;
    }
}

// The list of rules of the script, in the order the server checks them, with the form of the selected one.
internal sealed class ScriptRulesPanel : Panel
{
    private readonly EditorContext context;
    private readonly ScriptBinder binder;
    private readonly ScriptRuleBody body;

    public ScriptRulesPanel(EditorContext context, ScriptBinder binder, Action<CollectionPanel, int> move, Action listChanged)
    {
        this.context = context;
        this.binder = binder;
        Dock = DockStyle.Fill;
        body = new ScriptRuleBody(binder);

        var source = new ObjectArraySource(
            () => Json.ArrOrNull(Json.ObjOrNull(context.Root, "script"), "rules"),
            () => Json.Arr(Json.Obj(context.Root, "script"), "rules"),
            "id",
            id => new JsonObject { ["id"] = id, ["do"] = new JsonArray() });

        List = new CollectionPanel(context.Session, source, Fields(), "rule", listHeight: 130, extra: body, formHeight: 74);
        List.AddButton(Ui.Button(L.T("Move up"), (_, _) => move(List, -1)));
        List.AddButton(Ui.Button(L.T("Move down"), (_, _) => move(List, 1)));
        List.ItemSelected += item => body.Bind(item?.Data);
        List.FieldChanged += (spec, item) =>
        {
            // a rule renamed: the drop-downs of the rules below show the new id
            if (spec.Key == "id") body.Bind(item.Data);
        };
        List.ListChanged += listChanged;
        Controls.Add(List);
    }

    public CollectionPanel List { get; }

    private IEnumerable<FieldSpec> Fields()
    {
        yield return new FieldSpec("id", "Rule id", FieldKind.Text)
        {
            Help = "The name of the rule. Other rules, the steps and \"Done when\" point to it by this id; renaming it changes them too.",
            OnChanged = (_, oldId, newId) => ScriptRefactor.Rename(context.Root, ScriptName.Rule, oldId, newId)
        };
        yield return new FieldSpec("note", "Note", FieldKind.Text)
        {
            Help = "A reminder for whoever reads the file. The server ignores it."
        };
    }
}
