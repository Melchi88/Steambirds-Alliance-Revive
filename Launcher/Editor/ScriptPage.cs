using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Script" page: what happens in the map. A script is a list of rules (a condition and the actions that run once when it is true) and
// the spawns (the units that appear). Everything is picked from lists of what the map has, so a name is never typed wrong; "Check script"
// says what the server would refuse. Format and verbs: docs/map-script.md.
internal sealed class ScriptPage : EditorPage
{
    private sealed class Section
    {
        public string Id = "";
        public string Title = "";
        public Control Panel = null!;
        public string About = "";
    }

    private readonly ScriptBinder binder;
    private readonly ScriptRulesPanel rulesPanel;
    private readonly ScriptSpawnsPanel spawnsPanel;
    private readonly ScriptStepsPanel stepsPanel;
    private readonly JsonForm generalForm;
    private readonly ScriptSpeakersEditor speakersEditor;
    private readonly List<Section> sections = new List<Section>();
    private readonly ThemedComboBox picker;
    private readonly Label aboutLabel;
    private readonly Label summaryLabel;
    private readonly Panel host;
    // The summary checks the whole script: it waits until an edit of the map is finished.
    private readonly SettledRefresh summarySettle;

    // The form of the General list edits the object "script" even when the map has none yet: it is a loose object that goes into the map
    // with the first change (after the undo point), so a map without a script stays without one until the author writes something.
    private JsonObject loose = new JsonObject();

    public ScriptPage(EditorContext context) : base(context)
    {
        binder = new ScriptBinder(context);
        rulesPanel = new ScriptRulesPanel(context, binder, MoveItem, ListChanged);
        spawnsPanel = new ScriptSpawnsPanel(context, binder, MoveItem, ListChanged);
        stepsPanel = new ScriptStepsPanel(context, binder, ListChanged);

        generalForm = new JsonForm(GeneralFields(), BeforeGeneralChange, _ => Session.Touch()) { Dock = DockStyle.Fill };
        generalForm.Locked = spec => binder.Names.RoomMode && spec.Key != "note";
        speakersEditor = new ScriptSpeakersEditor(binder);

        Add("rules", "Rules", rulesPanel,
            "What happens: each rule has a condition and a list of actions. It fires once, the first time its condition is true. The order of the list is the order they are checked.");
        Add("spawns", "Spawns", spawnsPanel,
            "The units that appear in the map: where, which group and id the rules know them by, and whether they start asleep.");
        Add("general", "General", BuildGeneral(),
            "The names of the stages, the rule that means the objective is done, and the portrait each speaker shows.");
        Add("steps", "Steps", stepsPanel,
            "Jumps for the /step command of the tutorial: what is skipped, by number.");

        picker = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Margin = new Padding(3, 3, 3, 6) };
        picker.SelectedIndexChanged += (_, _) => ShowSection(picker.SelectedIndex);
        ThemedButton check = Ui.Button(L.T("Check script"), (_, _) => ShowCheck());
        Context.Tip.SetToolTip(check, L.T("Looks for what the server would refuse (a name that does not exist, two rules with the same id...) and for what is probably not wanted."));
        summaryLabel = Ui.Wrapping("", 340, true);
        aboutLabel = Ui.Wrapping("", 340, true);

        host = new Panel { Dock = DockStyle.Fill };
        foreach (Section section in sections)
        {
            section.Panel.Visible = false;
            host.Controls.Add(section.Panel);
        }

        Controls.Add(Stack((Ui.Flow(Ui.Text(L.T("Show")), picker, check), false), (summaryLabel, false), (aboutLabel, false), (host, true)));
        SetRoomMode(false);
        summarySettle = new SettledRefresh(() =>
        {
            if (Visible && IsHandleCreated) RefreshSummary();
        });
        Session.Changed += OnSessionChanged;
        Reload();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Session.Changed -= OnSessionChanged;
            summarySettle.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Add(string id, string title, Control panel, string about)
    {
        sections.Add(new Section { Id = id, Title = L.T(title), Panel = panel, About = L.T(about) });
    }

    // ------------------------------------------------------------------ sections

    // A room of a procedural dungeon has no steps (the dungeon decides them) and keeps only its note and its speakers in General.
    public void SetRoomMode(bool on)
    {
        string keep = (picker.SelectedIndex >= 0 && picker.SelectedIndex < visible.Count) ? visible[picker.SelectedIndex].Id : "";
        visible = sections.Where(s => !(on && s.Id == "steps")).ToList();
        picker.Items.Clear();
        foreach (Section section in visible) picker.Items.Add(section.Title);
        int index = visible.FindIndex(s => s.Id == keep);
        picker.SelectedIndex = index >= 0 ? index : 0;
        generalForm.RefreshValues();
    }

    private List<Section> visible = new List<Section>();

    private void ShowSection(int index)
    {
        Section? chosen = index >= 0 && index < visible.Count ? visible[index] : null;
        aboutLabel.Text = chosen?.About ?? "";
        foreach (Section section in sections) section.Panel.Visible = ReferenceEquals(section, chosen);
    }

    private Control BuildGeneral()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowCount = 3;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.Controls.Add(generalForm, 0, 0);

        var speakersHead = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
        Label title = Ui.Bold(L.T("Speakers"));
        title.Margin = new Padding(5, 8, 3, 0);
        speakersHead.Controls.Add(title);
        speakersHead.Controls.Add(Ui.Wrapping(L.T("The portrait the client shows when a unit, or a group, says a line."), 400, true));
        table.Controls.Add(speakersHead, 0, 1);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(speakersEditor);
        table.Controls.Add(scroll, 0, 2);
        return table;
    }

    private IEnumerable<FieldSpec> GeneralFields()
    {
        yield return new FieldSpec("completeWhen", "Done when", FieldKind.Choice)
        {
            Choices = binder.Names.Rules,
            Help = "The rule that means the objective is done: the tutorial lets the player leave once it has fired."
        };
        yield return new FieldSpec("stages", "Stages", FieldKind.StringList)
        {
            Help = "The names of the stages, separated by commas, in order. The \"mark a stage\" action picks one by its number (the first is 0); the server log and /step use them."
        };
        yield return new FieldSpec("note", "Note", FieldKind.MultiText)
        {
            Help = "A reminder for whoever reads the file. The server ignores it."
        };
    }

    // The map had no script when the form was bound: it gets this one now, after the undo point.
    private void BeforeGeneralChange()
    {
        Session.Checkpoint();
        if (binder.Names.Script == null && loose.Parent == null) Document.Root["script"] = loose;
    }

    // ------------------------------------------------------------------ page

    public override void Reload()
    {
        if (binder.Names.Script == null) loose = new JsonObject();
        rulesPanel.List.Reload();
        spawnsPanel.List.Reload();
        stepsPanel.List.Reload();
        generalForm.Bind(binder.Names.Script ?? loose);
        speakersEditor.Rebuild();
        RefreshSummary();
    }

    private void OnSessionChanged()
    {
        if (Visible && IsHandleCreated) summarySettle.Request();
    }

    // A list changed (something added or deleted): the script may be empty now, and the lists of names the other sections offer changed.
    private void ListChanged()
    {
        if (ScriptJson.Prune(Document.Root)) Session.Touch();
        generalForm.Bind(binder.Names.Script ?? loose);
        speakersEditor.Rebuild();
        RefreshSummary();
    }

    private void MoveItem(CollectionPanel panel, int step)
    {
        ListItem? item = panel.Current;
        JsonArray? array = item?.Container;
        if (item == null || array == null) return;
        int at = array.IndexOf(item.Data);
        int to = at + step;
        if (at < 0 || to < 0 || to >= array.Count) return;
        Session.Checkpoint();
        array.RemoveAt(at);
        array.Insert(to, item.Data);
        Session.Touch();
        panel.Reload(item.Data);
    }

    // ------------------------------------------------------------------ check

    private List<MapIssue> Issues()
    {
        if (Document.Room == null) return ScriptValidator.Check(Document);
        // A room's script is checked with the room (RoomScript); only its lines are shown here.
        return RoomDocument.Issues(Document).Where(i => i.Message.StartsWith("script:", StringComparison.Ordinal)).ToList();
    }

    private void RefreshSummary()
    {
        JsonObject? script = binder.Names.Script;
        int rules = Json.ArrOrNull(script, "rules")?.Count ?? 0;
        int spawns = Json.ArrOrNull(script, "spawns")?.Count ?? 0;
        List<MapIssue> issues = Issues();
        int errors = issues.Count(i => i.Level == IssueLevel.Error);
        int warnings = issues.Count - errors;
        string counts = L.F("{0} rule(s), {1} spawn(s).", rules, spawns);
        string result = script == null ? L.T("This map has no script yet.")
            : issues.Count == 0 ? L.T("No problems found.")
            : L.F("{0} error(s), {1} warning(s): press Check script.", errors, warnings);
        summaryLabel.Text = script == null ? result : counts + " " + result;
        Ui.SetRole(summaryLabel, errors > 0 ? TextRole.Bad : TextRole.Muted);
    }

    private void ShowCheck()
    {
        List<MapIssue> issues = Issues();
        using var dialog = new ValidationDialog(issues, Document.Room != null ? CheckMode.ReportRoom : CheckMode.Report);
        dialog.ShowDialog(FindForm());
    }
}
