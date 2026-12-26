using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// What one event of the client is made of: when it happens (the trigger), how often it may run, the conditions that must be true and the
// reactions it runs, in order. Everything is picked from the client's own lists (Shared\Maps\ClientInfoCatalog.cs); nothing has to be
// typed from memory. Conditions are shown as the flat "all of these" list that covers nearly every hint; a nested one (Or, an And inside
// an And) is kept as it is and edited in the JSON box of the editor.
internal sealed class ClientEventBody : TableLayoutPanel
{
    private static readonly string[] TimerExamples = { "repeatEvery_5", "repeatEvery_30", "repeatEvery_60", "onceAfter_60", "onceAfter_300" };

    private readonly ClientInfoFields fields;
    private readonly JsonObject ev;
    private readonly Action changed;
    private bool rebuildQueued;

    public ClientEventBody(ClientInfoFields fields, JsonObject ev, Action changed)
    {
        this.fields = fields;
        this.ev = ev;
        this.changed = changed;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new Padding(0);
        Rebuild();
    }

    private string Trigger => Json.Str(ev, "trigger").Trim();

    private bool OnTimer => ClientInfoCatalog.IsTimerTrigger(Trigger);

    private void QueueRebuild()
    {
        if (rebuildQueued || IsDisposed) return;
        rebuildQueued = true;
        BeginInvoke(new Action(() =>
        {
            rebuildQueued = false;
            if (!IsDisposed) Rebuild();
        }));
    }

    private void Rebuild()
    {
        SuspendLayout();
        try
        {
            foreach (Control old in Controls.Cast<Control>().ToList())
            {
                Controls.Remove(old);
                old.Dispose();
            }
            AddRow(TopForm());
            AddRow(Section("Only if all of these are true", "Leave it empty to run every time the trigger happens.", ConditionsView()));
            AddRow(Section("Then it does", "The reactions run in this order.", ReactionsView()));
        }
        finally
        {
            RowStyles.Clear();
            RowCount = Controls.Count;
            for (int i = 0; i < Controls.Count; i++) RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ResumeLayout(true);
        }
    }

    private void AddRow(Control control)
    {
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        Controls.Add(control);
    }

    private static Control Section(string title, string note, Control content)
    {
        var body = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Label hint = Ui.Wrapping(L.T(note), 420, true);
        hint.Margin = new Padding(3, 0, 3, 4);
        body.Controls.Add(hint);
        body.Controls.Add(content);
        Card card = Ui.Group(L.T(title), body);
        card.Dock = DockStyle.Top;
        card.ContentPadding = new Padding(8, 6, 8, 6);
        card.Margin = new Padding(0, 6, 0, 0);
        return card;
    }

    // ------------------------------------------------------------------ name, trigger, how often

    private Control TopForm()
    {
        var table = new FormTable();
        table.Add("Name", fields.TextBox(ev, "note", 280, "A note for people. The game never sees it.", changed), "A note for people. The game never sees it.");

        IEnumerable<string> names = ClientInfoCatalog.Triggers.Select(t => t.Name).Concat(TimerExamples);
        ThemedComboBox trigger = fields.Combo(ev, "trigger", names, 280, false,
            "The moment the client announces. A timer is repeatEvery_N (every N seconds) or onceAfter_N (once, N seconds after the place loads). territory_tile_<kind> and maneuver_<name> take a name.",
            () =>
            {
                changed();
                QueueRebuild();
            });
        table.Add("Happens when", trigger, "The moment the game's client announces: a pilot joins, a unit dies, a pickup, a timer...");
        Label about = Ui.Wrapping(DescriptionOfTrigger(), 430, true);
        about.Margin = new Padding(6, 0, 3, 4);
        table.AddNote(about);

        ThemedTextBox once = fields.TextBox(ev, "onceKey", 130, "A name of your choice. The event runs once for this key; other events can test it with a condition.", changed);
        var keep = new ThemedCheckBox
        {
            Text = "",
            AutoSize = true,
            Margin = new Padding(8, 4, 2, 0),
            Checked = KeptKeys().Contains(Json.Str(ev, "onceKey"))
        };
        keep.CheckedChanged += (_, _) => SetKept(Json.Str(ev, "onceKey"), keep.Checked);
        ClientInfoFields.Tip.SetToolTip(keep, L.T("The client keeps the key per player name, so the event does not run again the next time the pilot plays."));
        table.Add("Only once", once, "The event runs once per session for this key. Leave it empty to let it run every time.");
        table.Add("Remember between sessions", keep, "The client keeps the key per player name, so the event does not run again the next time the pilot plays.");

        NumberBox seconds = fields.Number(ev, "waitSeconds", 0, 31536000, 0, 0, false, "Seconds to wait before the event may run again. 0 = no wait.", changed, 80);
        ThemedTextBox waitKey = fields.TextBox(ev, "waitKey", 130, "A name of your choice for the wait. Events with the same wait key share it.", changed);
        table.Add("Wait between runs (seconds)", ClientInfoFields.Row(seconds),
            "The event does not run again until this many seconds passed since an event with the same wait key ran (kept between sessions). 0 = no wait.");
        table.Add("Wait key", waitKey, "A name of your choice for the wait: events with the same wait key share it. It only counts when the seconds above are more than 0.");
        return table;
    }

    private string DescriptionOfTrigger()
    {
        string trigger = Trigger;
        if (trigger.Length == 0) return L.T("Pick a trigger: what has to happen for the event to run.");
        if (ClientInfoCatalog.IsKnown(trigger, out ClientTriggerInfo? info) && info != null)
        {
            // a speech bubble goes over the unit the trigger comes with
            bool bubble = Json.Objects(ev["do"] as JsonArray).Any(r => Json.Str(r, "type") == "dialog_hint");
            string extra = bubble && !ClientInfoTriggerFacts.Of(trigger).HasUnit ? " " + L.T("It has no unit, so the speech bubble does not show.") : "";
            return L.T(info.Description) + extra;
        }
        return L.T("The client never raises this trigger as far as we know, so the event may never run.");
    }

    private List<string> KeptKeys() => Json.Strings(fields.Host.Section?["persistentKeys"]);

    private void SetKept(string key, bool on)
    {
        if (key.Length == 0) return;
        List<string> keys = KeptKeys();
        if (on == keys.Contains(key)) return;
        fields.Host.Checkpoint();
        if (on) keys.Add(key);
        else keys.RemoveAll(k => k == key);
        JsonObject section = fields.EnsureSection();
        section["persistentKeys"] = Json.StringArray(keys);
        fields.Host.Touch();
        changed();
    }

    // ------------------------------------------------------------------ conditions

    private sealed class Item
    {
        public JsonObject Node = new JsonObject();
        // The Not around the node, when the item is "not <node>".
        public JsonObject? Not;
        // Something the flat list cannot show (Or, a nested And): kept as it is.
        public bool Complex;
    }

    private static bool IsCode(JsonObject? c, string name) =>
        c != null && string.Equals(Json.AsString(c["code"]), name, StringComparison.OrdinalIgnoreCase);

    private static bool Composite(JsonObject c) => ClientInfoCatalog.ConditionOf(Json.AsString(c["code"]))?.Composite == true;

    private List<Item> ReadItems()
    {
        var items = new List<Item>();
        if (ev["when"] is not JsonObject when) return items;
        IEnumerable<JsonObject> subs = IsCode(when, "And") ? Json.Objects(when["sub"] as JsonArray).ToList() : new[] { when };
        foreach (JsonObject c in subs)
        {
            if (IsCode(c, "Not") && c["sub"] is JsonArray inside && inside.Count == 1 && inside[0] is JsonObject inner && !Composite(inner))
                items.Add(new Item { Node = inner, Not = c });
            else
                items.Add(new Item { Node = c, Complex = Composite(c) });
        }
        return items;
    }

    // The items back as one And (a clone: the old nodes stay where they were until the editor is built again).
    private void WriteItems(List<Item> items)
    {
        fields.Host.Checkpoint();
        if (items.Count == 0) ev.Remove("when");
        else
        {
            var sub = new JsonArray();
            foreach (Item item in items) sub.Add((item.Not ?? item.Node).DeepClone());
            ev["when"] = new JsonObject { ["code"] = "And", ["sub"] = sub };
        }
        fields.Host.Touch();
        changed();
        QueueRebuild();
    }

    private Control ConditionsView()
    {
        var table = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        List<Item> items = ReadItems();
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            int index = i;
            table.Controls.Add(item.Complex ? ComplexRow(item, () => RemoveItem(items, index)) : ConditionRow(items, item, index));
        }
        ThemedButton add = Ui.Quiet(L.T("+ Add a condition"), (_, _) => ShowConditionMenu(items));
        add.AutoSize = false;
        add.Width = 160;
        add.Margin = new Padding(0, 3, 0, 3);
        add.Anchor = AnchorStyles.Left;
        table.Controls.Add(add);
        if (ev["when"] is JsonObject)
        {
            Label how = Ui.Wrapping(L.T("All of them must be true. For \"any of\" or nested conditions use the JSON box below."), 420, true);
            how.Margin = new Padding(3, 0, 3, 2);
            table.Controls.Add(how);
        }
        return table;
    }

    private Control ComplexRow(Item item, Action remove)
    {
        FlowLayoutPanel flow = ClientInfoFields.NewFlow();
        flow.Controls.Add(Ui.Wrapping(L.F("A combined condition ({0}) is kept as it is: edit it in the JSON box below.", Json.AsString(item.Node["code"])), 330, true));
        flow.Controls.Add(SmallButton("x", "Remove this condition.", true, remove));
        return flow;
    }

    private Control ConditionRow(List<Item> items, Item item, int index)
    {
        var rows = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 4) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        FlowLayoutPanel flow = ClientInfoFields.NewFlow();
        rows.Controls.Add(flow);
        var more = new FormTable { Margin = new Padding(24, 0, 0, 0) };
        var not = new ThemedCheckBox { Text = L.T("not"), AutoSize = true, Margin = new Padding(2, 4, 2, 0), Checked = item.Not != null };
        ClientInfoFields.Tip.SetToolTip(not, L.T("Turns the condition around: true when it is NOT the case."));
        not.CheckedChanged += (_, _) =>
        {
            item.Not = not.Checked ? new JsonObject { ["code"] = "Not", ["sub"] = new JsonArray(item.Node.DeepClone()) } : null;
            WriteItems(items);
        };
        flow.Controls.Add(not);

        // the kind
        ClientConditionInfo? kind = ClientInfoCatalog.ConditionOf(Json.AsString(item.Node["code"]));
        var kinds = ClientInfoCatalog.Conditions.Where(c => !c.Composite && c.Code != 0).ToList();
        if (kind != null && !kinds.Contains(kind)) kinds.Add(kind);
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250, DropDownWidth = 360, Margin = new Padding(2) };
        foreach (ClientConditionInfo k in kinds) box.Items.Add(L.T(k.Label));
        box.SelectedIndex = kind == null ? -1 : kinds.IndexOf(kind);
        if (kind != null && kind.Description.Length > 0) ClientInfoFields.Tip.SetToolTip(box, L.T(kind.Description));
        box.SelectionChangeCommitted += (_, _) =>
        {
            if (box.SelectedIndex < 0 || kinds[box.SelectedIndex] == kind) return;
            JsonObject fresh = ClientInfoTemplates.NewCondition(kinds[box.SelectedIndex].Name);
            if (item.Not != null) item.Not = new JsonObject { ["code"] = "Not", ["sub"] = new JsonArray(fresh.DeepClone()) };
            item.Node = fresh;
            WriteItems(items);
        };
        flow.Controls.Add(box);
        flow.Controls.Add(SmallButton("x", "Remove this condition.", true, () => RemoveItem(items, index)));

        // what the kind needs
        if (kind != null)
        {
            JsonObject target = item.Node;
            foreach (ClientField field in kind.Fields) fields.AddField(more, target, field, changed);
            if (kind.Code == MapInfoPlayerNear) fields.AddSpot(more, target, changed);
            if (more.Controls.Count > 0) rows.Controls.Add(more);
        }
        return rows;
    }

    private const int MapInfoPlayerNear = 31;

    private void RemoveItem(List<Item> items, int index)
    {
        items.RemoveAt(index);
        WriteItems(items);
    }

    private void ShowConditionMenu(List<Item> items)
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer(), ShowItemToolTips = true };
        foreach (IGrouping<string, ClientConditionInfo> group in ClientInfoCatalog.Conditions.Where(c => !c.Composite && c.Code != 0).GroupBy(c => c.Group))
        {
            var sub = new ToolStripMenuItem(L.T(group.Key));
            foreach (ClientConditionInfo kind in group)
            {
                ClientConditionInfo chosen = kind;
                ToolStripItem entry = sub.DropDownItems.Add(L.T(kind.Label), null, (_, _) =>
                {
                    items.Add(new Item { Node = ClientInfoTemplates.NewCondition(chosen.Name) });
                    WriteItems(items);
                });
                entry.ToolTipText = L.T(kind.Description);
            }
            menu.Items.Add(sub);
        }
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(Cursor.Position);
    }

    // ------------------------------------------------------------------ reactions

    private Control ReactionsView()
    {
        var table = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        JsonArray list = ev["do"] as JsonArray ?? new JsonArray();
        int index = 0;
        foreach (JsonObject reaction in Json.Objects(list).ToList())
            table.Controls.Add(ReactionCard(list, reaction, index++));
        if (index == 0)
        {
            Label none = Ui.Wrapping(L.T("This event does nothing yet: add a reaction."), 400, true);
            none.Margin = new Padding(3);
            table.Controls.Add(none);
        }
        ThemedButton add = Ui.Quiet(L.T("+ Add a reaction"), (_, _) => ShowReactionMenu());
        add.AutoSize = false;
        add.Width = 160;
        add.Margin = new Padding(0, 3, 0, 3);
        add.Anchor = AnchorStyles.Left;
        table.Controls.Add(add);
        return table;
    }

    private Control ReactionCard(JsonArray list, JsonObject reaction, int index)
    {
        string type = Json.Str(reaction, "type");
        ClientReactionInfo? info = ClientInfoCatalog.ReactionByType(type);
        var body = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        FlowLayoutPanel head = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        var kinds = ClientInfoCatalog.Reactions.ToList();
        var box = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, DropDownWidth = 380, Margin = new Padding(2) };
        foreach (ClientReactionInfo k in kinds) box.Items.Add(L.T(k.Label));
        if (info == null && type.Length > 0) box.Items.Add(type);
        box.SelectedIndex = info != null ? kinds.IndexOf(info) : type.Length > 0 ? kinds.Count : -1;
        box.SelectionChangeCommitted += (_, _) =>
        {
            if (box.SelectedIndex < 0 || box.SelectedIndex >= kinds.Count || kinds[box.SelectedIndex] == info) return;
            ReplaceReaction(list, reaction, ClientInfoTemplates.NewReaction(kinds[box.SelectedIndex].Type));
        };
        head.Controls.Add(box);
        head.Controls.Add(SmallButton("↑", "Run this reaction earlier.", index > 0, () => MoveReaction(list, reaction, -1)));
        head.Controls.Add(SmallButton("↓", "Run this reaction later.", index < list.Count - 1, () => MoveReaction(list, reaction, 1)));
        head.Controls.Add(SmallButton("x", "Remove this reaction.", true, () =>
        {
            fields.Host.Checkpoint();
            list.Remove(reaction);
            fields.Host.Touch();
            changed();
            QueueRebuild();
        }));
        body.Controls.Add(head);

        if (info != null)
        {
            if (info.Description.Length > 0)
            {
                Label about = Ui.Wrapping(L.T(info.Description), 400, true);
                about.Margin = new Padding(4, 0, 3, 2);
                body.Controls.Add(about);
            }
            var flow = new FormTable { Margin = new Padding(4, 0, 0, 0) };
            bool absolute = OnTimer && type == "lore_text_relative_pos";
            foreach (ClientField field in info.Fields)
            {
                // on a timer the offsets are replaced by a spot of the map
                if (absolute && (field.Slot == "f0" || field.Slot == "f1")) continue;
                fields.AddField(flow, reaction, field, changed);
            }
            if (absolute) fields.AddSpot(flow, reaction, changed);
            body.Controls.Add(flow);
        }
        else if (type.Length > 0)
        {
            body.Controls.Add(Ui.Wrapping(L.F("The client has no reaction called '{0}'; it is ignored.", type), 400, true));
        }

        Card card = Ui.Group((index + 1).ToString() + ". " + (info != null ? L.T(info.Label) : L.T("(choose what it does)")), body);
        card.Dock = DockStyle.Top;
        card.ContentPadding = new Padding(8, 6, 8, 6);
        card.Margin = new Padding(0, 0, 0, 6);
        return card;
    }

    private void ReplaceReaction(JsonArray list, JsonObject old, JsonObject fresh)
    {
        fields.Host.Checkpoint();
        int at = list.IndexOf(old);
        if (at < 0) return;
        list[at] = fresh;
        fields.Host.Touch();
        changed();
        QueueRebuild();
    }

    private void MoveReaction(JsonArray list, JsonObject reaction, int step)
    {
        int at = list.IndexOf(reaction);
        int to = at + step;
        if (at < 0 || to < 0 || to >= list.Count) return;
        fields.Host.Checkpoint();
        list.RemoveAt(at);
        list.Insert(to, reaction);
        fields.Host.Touch();
        changed();
        QueueRebuild();
    }

    private void ShowReactionMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer(), ShowItemToolTips = true };
        foreach (IGrouping<string, ClientReactionInfo> group in ClientInfoCatalog.Reactions.GroupBy(r => r.Group))
        {
            var sub = new ToolStripMenuItem(L.T(group.Key));
            foreach (ClientReactionInfo kind in group)
            {
                ClientReactionInfo chosen = kind;
                ToolStripItem entry = sub.DropDownItems.Add(L.T(kind.Label), null, (_, _) =>
                {
                    fields.Host.Checkpoint();
                    if (ev["do"] is not JsonArray list) ev["do"] = list = new JsonArray();
                    list.Add(ClientInfoTemplates.NewReaction(chosen.Type));
                    fields.Host.Touch();
                    changed();
                    QueueRebuild();
                });
                entry.ToolTipText = L.T(kind.Description);
            }
            menu.Items.Add(sub);
        }
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(Cursor.Position);
    }

    private static ThemedButton SmallButton(string text, string help, bool enabled, Action click)
    {
        ThemedButton button = Ui.Quiet(text, (_, _) => click());
        button.AutoSize = false;
        button.Size = new Size(30, 26);
        button.Margin = new Padding(2, 2, 0, 0);
        button.Enabled = enabled;
        ClientInfoFields.Tip.SetToolTip(button, L.T(help));
        return button;
    }
}
