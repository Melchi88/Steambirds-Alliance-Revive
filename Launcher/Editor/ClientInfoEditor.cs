using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// "Hints and events": what the game's client is told about a place, so a hint, a line of dialogue, fireworks or a teleport lock can be
// authored without touching the game (the "clientInfo" section of a map file, or of world.json; docs/map-format.md). The same editor sits
// in the map editor (ClientInfoPage) and in Server > Open world: it only needs an IClientInfoHost to find and save the JSON.
//
// From the top: a line that says what the section holds and what is wrong with it (the same checks the server makes: ClientInfoRules),
// the flags (teleport locks, the plane the pilot gets, the key screen), the list of events with the editor of the selected one
// (ClientEventBody) and, folded, the whole section as JSON for what the forms do not cover.
internal sealed class ClientInfoEditor : Panel
{
    private readonly IClientInfoHost host;
    private readonly ClientInfoFields fields;
    private readonly TableLayoutPanel stack;
    private readonly Label summary;
    private readonly FlowLayoutPanel problems;
    private readonly Panel flagsHost;
    private readonly ListBox eventList;
    private readonly Panel bodyHost;
    private readonly ThemedButton duplicateButton;
    private readonly ThemedButton deleteButton;
    private readonly ThemedButton upButton;
    private readonly ThemedButton downButton;
    private readonly ThemedButton undoButton;
    private readonly ThemedTextBox jsonBox;
    private readonly Label jsonNote;
    private List<JsonObject> events = new List<JsonObject>();
    private bool loading;


    public ClientInfoEditor(IClientInfoHost host)
    {
        this.host = host;
        fields = new ClientInfoFields(host);
        Dock = DockStyle.Fill;
        AutoScroll = true;

        stack = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0), Padding = new Padding(2, 2, 6, 6) };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        summary = Ui.Wrapping("", 430, true);
        summary.Margin = new Padding(3, 3, 3, 0);
        problems = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left | AnchorStyles.Right };
        AddRow(summary);
        AddRow(problems);

        flagsHost = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        AddRow(Titled("Flags and keys", flagsHost));

        // the events
        eventList = new ListBox { Dock = DockStyle.Top, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, Height = LogicalToDeviceUnits(110), Margin = new Padding(3, 3, 3, 0), HorizontalScrollbar = true };
        eventList.SelectedIndexChanged += (_, _) =>
        {
            if (!loading) ShowSelected();
        };
        var add = Ui.Button(L.T("Add"), (_, _) => ShowAddMenu());
        duplicateButton = Ui.Button(L.T("Duplicate"), (_, _) => DuplicateSelected());
        deleteButton = Ui.Button(L.T("Delete"), (_, _) => DeleteSelected());
        upButton = Ui.Quiet("↑", (_, _) => MoveSelected(-1));
        downButton = Ui.Quiet("↓", (_, _) => MoveSelected(1));
        undoButton = Ui.Quiet(L.T("Undo"), (_, _) =>
        {
            host.Undo();
            Reload();
        });
        foreach (ThemedButton small in new[] { upButton, downButton })
        {
            small.AutoSize = false;
            small.Size = new Size(32, 28);
        }
        ClientInfoFields.Tip.SetToolTip(upButton, L.T("Move the event up: events are checked in the order of the list."));
        ClientInfoFields.Tip.SetToolTip(downButton, L.T("Move the event down: events are checked in the order of the list."));
        ClientInfoFields.Tip.SetToolTip(add, L.T("Add an event from a template, or a blank one."));
        undoButton.Visible = host.OwnUndo;
        FlowLayoutPanel buttons = Ui.Flow(add, duplicateButton, deleteButton, upButton, downButton, undoButton);
        bodyHost = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        var eventsTable = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        eventsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        eventsTable.Controls.Add(eventList);
        eventsTable.Controls.Add(buttons);
        eventsTable.Controls.Add(bodyHost);
        AddRow(Titled("Events", eventsTable));

        // the section as JSON
        jsonBox = new ThemedTextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Height = LogicalToDeviceUnits(180), Dock = DockStyle.Top, Font = new Font(FontFamily.GenericMonospace, 9f) };
        jsonNote = Ui.Wrapping("", 420, true);
        ThemedButton apply = Ui.Button(L.T("Apply JSON"), (_, _) => ApplyJson());
        ThemedButton revert = Ui.Quiet(L.T("Revert"), (_, _) => ShowJson());
        var jsonBody = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0) };
        jsonBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        jsonBody.Controls.Add(Ui.Wrapping(L.T("The whole section as JSON, for what the forms do not cover (an \"any of\" condition, a number as text). Apply checks it with the same rules as the server."), 420, true));
        jsonBody.Controls.Add(jsonBox);
        jsonBody.Controls.Add(Ui.Flow(apply, revert));
        jsonBody.Controls.Add(jsonNote);
        var advanced = new CollapsibleSection(L.T("Advanced: the section as JSON")) { Expanded = false };
        advanced.Add(jsonBody);
        advanced.ExpandedChanged += () =>
        {
            if (advanced.Expanded) ShowJson();
        };
        AddRow(advanced);

        Controls.Add(stack);
        Reload();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        BeginInvoke(new Action(Refit));
    }

    // Makes every card measure itself again now that the editor has its width.
    private void Refit()
    {
        if (IsDisposed) return;
        foreach (Control control in stack.Controls)
        {
            if (control is not Card card) continue;
            card.AutoSize = false;
            card.AutoSize = true;
        }
        stack.PerformLayout();
    }

    private void AddRow(Control control)
    {
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        stack.Controls.Add(control);
    }

    private static Control Titled(string title, Control content)
    {
        Card card = Ui.Group(L.T(title), content);
        card.Dock = DockStyle.Top;
        card.ContentPadding = new Padding(8, 6, 8, 6);
        card.Margin = new Padding(0, 6, 0, 0);
        return card;
    }

    // A section with nothing worth keeping is taken out of the file (a map that never had hints stays without the key).
    public static bool IsBlank(JsonObject section)
    {
        foreach (KeyValuePair<string, JsonNode?> pair in section)
        {
            switch (pair.Key.ToLowerInvariant())
            {
                case "mode":
                    if (!string.IsNullOrEmpty(Json.AsString(pair.Value)) && !string.Equals(Json.AsString(pair.Value), "add", StringComparison.OrdinalIgnoreCase)) return false;
                    break;
                case "events":
                case "persistentkeys":
                    if (pair.Value is JsonArray list && list.Count > 0) return false;
                    break;
                default:
                    return false;
            }
        }
        return true;
    }

    // ------------------------------------------------------------------ reading the file

    public void Reload()
    {
        fields.Loose = new JsonObject();
        BuildFlags();
        LoadEvents(null);
        RefreshSummary();
        if (jsonBox.Visible && jsonBox.Parent != null) ShowJson();
        if (IsHandleCreated) BeginInvoke(new Action(Refit));
    }

    private JsonObject Bound => host.Section ?? fields.Loose!;

    private void BuildFlags()
    {
        foreach (Control old in flagsHost.Controls.Cast<Control>().ToList())
        {
            flagsHost.Controls.Remove(old);
            old.Dispose();
        }
        JsonObject target = Bound;
        var table = new FormTable();
        Action changed = OnChanged;

        table.Add("With the game's own hints", fields.Choice(target, "mode", new (string, string)[] { ("", "Keep them and add mine"), ("replace", "Leave them out, only mine") }, 250,
            "Add: your events go after the game's own. Replace: the game's own hints of this place are not sent.", changed),
            "The game's client has hints of its own for some places (the Nexus, the open world, the tutorial). \"Keep them\" adds yours after them; \"leave them out\" sends only yours.");
        table.Add("Teleport to the Nexus", fields.TriState(target, "homeTeleportOff", "Turned off here", "Allowed here", "Whether the pilot can use the return-home teleport here.", changed),
            "The client's teleport back to the Nexus (return-home key).");
        table.Add("Teleport to a player", fields.TriState(target, "localTeleportOff", "Turned off here", "Allowed here", "Whether the pilot can teleport to another player here.", changed),
            "The client's teleport to another player of the same server (radar, friend list).");
        table.Add("Waits for a key press", fields.TriState(target, "startsAtKeyScreen", "Yes", "No", "Whether the pilot waits at an \"any key\" screen before the plane picker.", changed),
            "The pilot sees an \"any key\" screen before choosing a plane (the tutorial does).");
        table.Add("Starting plane", fields.Combo(target, "respawnWithClass", ClientInfoCatalog.PlaneClasses, 190, false,
            "A class id of the game. Empty keeps the game's own for the place.", changed),
            "A plane class the pilot gets by itself when joining or after a crash (walker, olfaithful...). Empty = the pilot picks.");
        flagsHost.Controls.Add(table);
    }

    // ------------------------------------------------------------------ events

    private void LoadEvents(JsonObject? keep)
    {
        loading = true;
        try
        {
            events = Json.Objects(Json.ArrOrNull(host.Section, "events")).ToList();
            int selected = keep != null ? events.IndexOf(keep) : eventList.SelectedIndex;
            eventList.BeginUpdate();
            eventList.Items.Clear();
            foreach (JsonObject e in events) eventList.Items.Add(TextOf(e));
            eventList.EndUpdate();
            if (events.Count > 0) eventList.SelectedIndex = Math.Clamp(selected, 0, events.Count - 1);
        }
        finally
        {
            loading = false;
        }
        ShowSelected();
    }

    private static string TextOf(JsonObject e)
    {
        string note = Json.Str(e, "note");
        string trigger = Json.Str(e, "trigger");
        if (note.Length == 0 && trigger.Length == 0) return "(" + L.T("new event") + ")";
        return note.Length == 0 ? trigger : trigger.Length == 0 ? note : note + "  -  " + trigger;
    }

    private JsonObject? Selected => eventList.SelectedIndex >= 0 && eventList.SelectedIndex < events.Count ? events[eventList.SelectedIndex] : null;

    private void ShowSelected()
    {
        foreach (Control old in bodyHost.Controls.Cast<Control>().ToList())
        {
            bodyHost.Controls.Remove(old);
            old.Dispose();
        }
        JsonObject? selected = Selected;
        if (selected == null)
        {
            Label none = Ui.Wrapping(L.T("No events yet. Add one from a template, or a blank one: what happens when, and what the game's client does about it."), 420, true);
            none.Dock = DockStyle.Top;
            none.Margin = new Padding(3, 8, 3, 3);
            bodyHost.Controls.Add(none);
        }
        else
        {
            bodyHost.Controls.Add(new ClientEventBody(fields, selected, OnEventChanged));
        }
        duplicateButton.Enabled = deleteButton.Enabled = selected != null;
        upButton.Enabled = eventList.SelectedIndex > 0;
        downButton.Enabled = eventList.SelectedIndex >= 0 && eventList.SelectedIndex < events.Count - 1;
    }

    private void OnChanged() => RefreshSummary();

    // The name or the trigger changed: the list row says so.
    private void OnEventChanged()
    {
        int at = eventList.SelectedIndex;
        if (at >= 0 && at < events.Count && !loading)
        {
            loading = true;
            eventList.Items[at] = TextOf(events[at]);
            loading = false;
        }
        RefreshSummary();
    }

    private JsonArray EventsArray()
    {
        JsonObject section = fields.EnsureSection();
        if (section["events"] is JsonArray list) return list;
        list = new JsonArray();
        section["events"] = list;
        return list;
    }

    private void ShowAddMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer(), ShowItemToolTips = true };
        foreach (ClientTemplate template in ClientInfoTemplates.All)
        {
            ClientTemplate chosen = template;
            ToolStripItem item = menu.Items.Add(L.T(template.Title), null, (_, _) => AddTemplate(chosen));
            item.ToolTipText = L.T(template.Description) + (template.NeedsSpot && host.HasPoints ? " " + L.T("A new point is made on the map for the spot: drag it where it should happen.") : "");
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("A blank event"), null, (_, _) => AddEvent(ClientInfoTemplates.Blank(NewName("event"))));
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(Cursor.Position);
    }

    private string NewName(string stem) => Json.UniqueName(events.Select(e => Json.Str(e, "note")), stem);

    private void AddTemplate(ClientTemplate template)
    {
        string name = NewName(template.Title.Split(' ')[0].ToLowerInvariant() + " " + (events.Count + 1));
        string? point = null;
        if (template.NeedsSpot && host.HasPoints)
        {
            host.Checkpoint();
            point = host.CreatePoint("hint spot");
        }
        AddEvent(ClientInfoTemplates.Create(template.Id, name, point, 0f, 0f), point != null);
    }

    private void AddEvent(JsonObject created, bool checkpointDone = false)
    {
        if (!checkpointDone) host.Checkpoint();
        EventsArray().Add(created);
        host.Touch();
        LoadEvents(created);
        RefreshSummary();
    }

    private void DuplicateSelected()
    {
        JsonObject? selected = Selected;
        if (selected == null || selected.DeepClone() is not JsonObject clone) return;
        clone["note"] = NewName(Json.Str(selected, "note").Length > 0 ? Json.Str(selected, "note") : "event");
        AddEvent(clone);
    }

    private void DeleteSelected()
    {
        JsonObject? selected = Selected;
        if (selected == null) return;
        host.Checkpoint();
        EventsArray().Remove(selected);
        host.DropSectionIfBlank();
        host.Touch();
        LoadEvents(null);
        BuildFlags();
        RefreshSummary();
    }

    private void MoveSelected(int step)
    {
        JsonObject? selected = Selected;
        if (selected == null) return;
        JsonArray list = EventsArray();
        int at = list.IndexOf(selected), to = at + step;
        if (at < 0 || to < 0 || to >= list.Count) return;
        host.Checkpoint();
        list.RemoveAt(at);
        list.Insert(to, selected);
        host.Touch();
        LoadEvents(selected);
    }

    // ------------------------------------------------------------------ what is wrong

    // The checks of the server on what the forms hold, written under the title: errors first (the server would leave the section out),
    // then what probably is not meant.
    private void RefreshSummary()
    {
        if (IsDisposed) return;
        int count = events.Count;
        List<ClientInfoProblem> found;
        string? unreadable = null;
        try
        {
            ClientInfoFile? file = host.Section == null ? null : ClientInfoFile.Parse(host.Section.ToJsonString());
            HashSet<string> points = host.PointNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            found = ClientInfoRules.Check(file, host.HasPoints ? name => points.Contains(name) : null);
        }
        catch (JsonException e)
        {
            found = new List<ClientInfoProblem>();
            unreadable = e.Message;
        }
        undoButton.Enabled = host.CanUndo;
        int errors = found.Count(p => p.IsError);
        summary.Text = unreadable != null ? L.F("The section cannot be read: {0}", unreadable)
            : count == 0 ? L.T("No hints or events yet. The game's own hints for this place are used as they are.")
            : errors > 0 ? L.F("{0} event(s), {1} error(s): the server leaves all of it out until they are fixed.", count, errors)
            : found.Count > 0 ? L.F("{0} event(s), {1} warning(s).", count, found.Count)
            : L.F("{0} event(s). No problems found.", count);
        Ui.SetRole(summary, unreadable != null || errors > 0 ? TextRole.Bad : found.Count > 0 ? TextRole.Warn : TextRole.Muted);

        problems.SuspendLayout();
        foreach (Control old in problems.Controls.Cast<Control>().ToList())
        {
            problems.Controls.Remove(old);
            old.Dispose();
        }
        foreach (ClientInfoProblem problem in found.OrderByDescending(p => p.IsError).Take(8))
        {
            Label line = Ui.Wrapping((problem.IsError ? L.T("Error") + ": " : L.T("Warning") + ": ") + Translate(problem), 420, true);
            line.Margin = new Padding(12, 0, 3, 1);
            Ui.SetRole(line, problem.IsError ? TextRole.Bad : TextRole.Warn);
            problems.Controls.Add(line);
        }
        if (found.Count > 8) problems.Controls.Add(Ui.Wrapping(L.F("...and {0} more.", found.Count - 8), 420, true));
        problems.ResumeLayout(true);
    }

    // The checks are written in English by the code they share with the server.
    private static string Translate(ClientInfoProblem problem) => problem.ToString();

    // ------------------------------------------------------------------ the section as JSON

    private void ShowJson()
    {
        jsonBox.Text = (host.Section ?? new JsonObject()).ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        jsonNote.Text = "";
    }

    private void ApplyJson()
    {
        JsonObject? parsed;
        try
        {
            parsed = JsonNode.Parse(jsonBox.Text, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        }
        catch (JsonException e)
        {
            Say(L.F("Not valid JSON: {0}", e.Message), true);
            return;
        }
        if (parsed == null)
        {
            Say(L.T("The section has to be a JSON object: { ... }."), true);
            return;
        }
        string? error;
        try
        {
            HashSet<string> points = host.PointNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            error = ClientInfoRules.FirstError(ClientInfoFile.Parse(parsed.ToJsonString()), host.HasPoints ? name => points.Contains(name) : null);
        }
        catch (JsonException e)
        {
            error = e.Message;
        }
        if (error != null)
        {
            Say(L.F("Not applied: {0}", error), true);
            return;
        }
        host.Checkpoint();
        host.Attach(parsed);
        host.DropSectionIfBlank();
        host.Touch();
        Reload();
        Say(L.T("Applied."), false);
    }

    private void Say(string text, bool bad)
    {
        jsonNote.Text = text;
        Ui.SetRole(jsonNote, bad ? TextRole.Bad : TextRole.Good);
    }
}
