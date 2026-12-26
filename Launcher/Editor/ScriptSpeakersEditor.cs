using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The speakers of a script: which portrait the client shows when a unit (or a group) says a line. One row for each: who, and the portrait.
internal sealed class ScriptSpeakersEditor : TableLayoutPanel
{
    private static readonly ToolTip Tip = Ui.StyledTip(new ToolTip { AutoPopDelay = 12000 });

    private readonly ScriptBinder binder;
    private bool rebuildQueued;

    public ScriptSpeakersEditor(ScriptBinder binder)
    {
        this.binder = binder;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Margin = new Padding(0);
        Rebuild();
    }

    private MapSession Session => binder.Session;

    private JsonObject? Speakers => Json.ObjOrNull(binder.Names.Script, "speakers");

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
            foreach (KeyValuePair<string, JsonNode?> pair in Speakers?.ToList() ?? new List<KeyValuePair<string, JsonNode?>>())
                Controls.Add(BuildRow(pair.Key, Json.AsString(pair.Value)));

            ThemedButton add = Ui.Quiet(L.T("+ Add a speaker"), (_, _) => Add());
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

    private Control BuildRow(string key, string portrait)
    {
        string current = key;
        FlowLayoutPanel row = ScriptBinder.NewFlow();
        row.WrapContents = false;

        var who = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 160, Margin = new Padding(2, 2, 2, 2), Placeholder = L.T("(type or pick)") };
        foreach (string name in binder.Names.AliasesAndGroups()) who.Items.Add(name);
        who.Text = key;
        void CommitKey()
        {
            string wanted = who.Text.Trim();
            JsonObject? speakers = Speakers;
            if (speakers == null || wanted == current) return;
            if (wanted.Length == 0 || speakers.ContainsKey(wanted))
            {
                who.Text = current;
                return;
            }
            Session.Checkpoint();
            Json.RenameProperty(speakers, current, wanted);
            current = wanted;
            Session.Touch();
        }
        who.SelectionChangeCommitted += (_, _) =>
        {
            if (who.SelectedItem is string chosen) who.Text = chosen;
            CommitKey();
        };
        who.Validated += (_, _) => CommitKey();
        who.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            CommitKey();
        };
        Tip.SetToolTip(who, L.T("The id of a unit or a group of the Spawns list."));
        row.Controls.Add(who);

        Label arrow = Ui.Text("→");
        arrow.Margin = new Padding(2, 5, 2, 0);
        row.Controls.Add(arrow);

        var box = new ThemedTextBox { Width = 150, Margin = new Padding(2, 2, 2, 2), Text = portrait };
        void CommitPortrait()
        {
            JsonObject? speakers = Speakers;
            string text = box.Text.Trim();
            if (speakers == null || !speakers.ContainsKey(current) || Json.AsString(speakers[current]) == text) return;
            Session.Checkpoint();
            speakers[current] = text;
            Session.Touch();
        }
        box.Validated += (_, _) => CommitPortrait();
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            CommitPortrait();
        };
        Tip.SetToolTip(box, L.T("The portrait the client shows (for example sergeant or bosscat)."));
        row.Controls.Add(box);

        ThemedButton remove = Ui.Quiet("x", (_, _) =>
        {
            Session.Checkpoint();
            Speakers?.Remove(current);
            Session.Touch();
            QueueRebuild();
        });
        remove.AutoSize = false;
        remove.Size = new Size(26, 26);
        remove.Margin = new Padding(2, 2, 0, 0);
        Tip.SetToolTip(remove, L.T("Remove this speaker."));
        row.Controls.Add(remove);
        return row;
    }

    private void Add()
    {
        Session.Checkpoint();
        JsonObject speakers = Json.Obj(Json.Obj(binder.Names.Root, "script"), "speakers");
        string name = Json.UniqueName(speakers.Select(p => p.Key), binder.Names.AliasesAndGroups().FirstOrDefault(n => !speakers.ContainsKey(n)) ?? "speaker");
        speakers[name] = "";
        Session.Touch();
        QueueRebuild();
    }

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
