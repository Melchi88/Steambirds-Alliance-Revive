using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The Behavior section of a state (what it acts like: its own values, a behavior inside this AI, or a behavior file) and the
// Movement and Weapons sections, which edit the values that really run: the state's own, the embedded behavior's, or the file's.
internal sealed partial class AiBrainEditor
{
    private CollapsibleSection behaviorSection = null!;
    private CollapsibleSection movementSection = null!;
    private CollapsibleSection weaponsSection = null!;
    private ThemedComboBox behaviorBox = null!;
    private ThemedButton newBehaviorButton = null!;
    private ThemedButton moveBehaviorButton = null!;
    private ThemedButton openBehaviorButton = null!;
    private ThemedButton copyBehaviorButton = null!;
    private Label behaviorInfo = null!;
    private Label valuesNote = null!;
    private Label modeHelp = null!;
    private JsonForm movementForm = null!;
    private JsonForm weaponsForm = null!;
    private JsonObject? values;
    private AiDoc? valuesDoc;
    private bool valuesReadOnly;
    private bool fillingBehavior;

    private sealed class BehaviorPick
    {
        public BehaviorPick(string id, string text)
        {
            Id = id;
            Text = text;
        }

        public string Id { get; }
        public string Text { get; }
        public override string ToString() => Text;
    }

    private void BuildBehaviorSections()
    {
        behaviorSection = Section(sections, L.T("Behavior"), "ai.section.behavior");
        behaviorBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, DropDownWidth = 420, Margin = new Padding(3, 2, 3, 2) };
        behaviorBox.SelectedIndexChanged += (_, _) => BehaviorChosen();
        Label actsLike = Ui.Text(L.T("Acts like"));
        actsLike.MinimumSize = new Size(LogicalToDeviceUnits(LabelWidth), 0);
        actsLike.Anchor = AnchorStyles.Left;
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0), Padding = new Padding(2, 2, 6, 2) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.Controls.Add(actsLike, 0, 0);
        row.Controls.Add(behaviorBox, 1, 0);
        behaviorSection.Add(row);

        newBehaviorButton = Ui.Button(L.T("New behavior..."), (_, _) => ShowNewBehaviorMenu());
        newBehaviorButton.Tip = L.T("Makes a behavior and puts this state on it: inside this AI (it travels with the AI file), or a file of the behaviors folder that other AIs can use too.");
        moveBehaviorButton = Ui.Button(L.T("Move to the behaviors folder"), (_, _) => MoveBehaviorToFolder());
        moveBehaviorButton.Tip = L.T("Saves this behavior as a file of the behaviors folder, so other AIs can use it. Every state of this AI that used it uses the file.");
        openBehaviorButton = Ui.Button(L.T("Open the file"), (_, _) => OpenBehaviorFileOfState());
        openBehaviorButton.Tip = L.T("Opens the behavior file in this editor (with its author and description). The AI picker brings this AI back.");
        copyBehaviorButton = Ui.Button(L.T("Copy into this AI"), (_, _) => CopyBehaviorIntoAi());
        copyBehaviorButton.Tip = L.T("Puts a copy of the behavior file inside this AI and points this state at it, so you can change it without touching the file.");
        FlowLayoutPanel buttons = Ui.WrapFlow(newBehaviorButton, moveBehaviorButton, openBehaviorButton, copyBehaviorButton);
        buttons.Margin = new Padding(LogicalToDeviceUnits(LabelWidth), 0, 0, 2);
        behaviorSection.Add(buttons);
        behaviorInfo = Hint("");
        behaviorSection.Add(behaviorInfo);

        movementSection = Section(sections, L.T("Movement"), "ai.section.movement");
        valuesNote = Hint("");
        movementSection.Add(valuesNote);
        modeHelp = Hint("");
        movementSection.Add(modeHelp);
        movementForm = SectionForm(AiFields.Movement(), _ => ValuesEdited(), BeforeValuesEdited);
        movementForm.Locked = _ => valuesReadOnly;
        movementSection.Add(movementForm);

        weaponsSection = Section(sections, L.T("Weapons"), "ai.section.weapons");
        weaponsForm = SectionForm(AiFields.Weapons(), _ => ValuesEdited(), BeforeValuesEdited);
        weaponsForm.Locked = _ => valuesReadOnly;
        weaponsSection.Add(weaponsForm);
    }

    // ------------------------------------------------------------------ ids

    // An embedded behavior is named "<id of the AI>_<name>", so it can never have the id of a behavior file (the prefix goes away when
    // it is saved in the behaviors folder).
    private string EmbeddedPrefix => (doc == null ? "" : doc.Id) + "_";

    private string WithoutPrefix(string id)
    {
        return id.StartsWith(EmbeddedPrefix, StringComparison.OrdinalIgnoreCase) && id.Length > EmbeddedPrefix.Length ? id.Substring(EmbeddedPrefix.Length) : id;
    }

    private IEnumerable<string> EmbeddedIds()
    {
        return doc == null ? Enumerable.Empty<string>() : Json.Objects(Json.ArrOrNull(doc.Root, "behaviors")).Select(b => Json.Str(b, "id")).Where(i => i.Length > 0).ToList();
    }

    // The behavior of this AI with that id (null when the id is a file of the behaviors folder, or nothing).
    private JsonObject? EmbeddedOf(string id)
    {
        if (doc == null || id.Length == 0) return null;
        return Json.Objects(Json.ArrOrNull(doc.Root, "behaviors")).FirstOrDefault(b => string.Equals(Json.Str(b, "id"), id, StringComparison.OrdinalIgnoreCase));
    }

    private string UniqueBehaviorId(string wanted)
    {
        string name = AiCatalog.CleanId(wanted);
        if (name.Length == 0) name = "new_behavior";
        string id = EmbeddedPrefix + name;
        string candidate = id;
        for (int n = 2; EmbeddedOf(candidate) != null || store.Find(AiKind.Behavior, candidate) != null; n++) candidate = id + "_" + n;
        return candidate;
    }

    // ------------------------------------------------------------------ binding

    // The choice of the state and the values that run, shown in the three sections.
    private void BindBehavior()
    {
        fillingBehavior = true;
        try
        {
            behaviorBox.BeginUpdate();
            behaviorBox.Items.Clear();
            string current = Json.Str(state, "behavior");
            if (state != null)
            {
                behaviorBox.Items.Add(new BehaviorPick("", L.T("Its own values")));
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
                foreach (string id in EmbeddedIds())
                    if (seen.Add(id)) behaviorBox.Items.Add(new BehaviorPick(id, L.F("{0}  (inside this AI)", WithoutPrefix(id))));
                foreach (AiDoc file in store.Behaviors)
                    if (seen.Add(file.Id)) behaviorBox.Items.Add(new BehaviorPick(file.Id, L.F("{0}  (behavior file)", file.Id)));
                if (seen.Add(current)) behaviorBox.Items.Add(new BehaviorPick(current, L.F("{0}  (missing)", current)));
                behaviorBox.SelectedIndex = behaviorBox.Items.Cast<BehaviorPick>().ToList().FindIndex(p => p.Id.Equals(current, StringComparison.OrdinalIgnoreCase));
            }
            behaviorBox.EndUpdate();
            behaviorBox.Enabled = state != null;
        }
        finally
        {
            fillingBehavior = false;
        }
        BindValues();
        ShowBehaviorInfo();
    }

    // What the Movement and Weapons sections edit: the state's own values, the behavior of this AI it acts like, or the behavior file
    // (read only when a generic AI uses that file, as the generic AI itself).
    private void BindValues()
    {
        values = null;
        valuesDoc = null;
        valuesReadOnly = false;
        string note = "";
        TextRole role = TextRole.Muted;
        if (state != null)
        {
            string id = Json.Str(state, "behavior");
            JsonObject? embedded = EmbeddedOf(id);
            AiDoc? file = id.Length == 0 || embedded != null ? null : store.Find(AiKind.Behavior, id);
            if (id.Length == 0)
            {
                values = state;
            }
            else if (embedded != null)
            {
                values = embedded;
                note = L.F("These values are the behavior \"{0}\" of this AI: every state that acts like it changes with them.", WithoutPrefix(id));
            }
            else if (file != null && file.LoadError == null)
            {
                values = file.Root;
                valuesDoc = file;
                valuesReadOnly = store.IsProtected(file);
                note = valuesReadOnly
                    ? L.F("These values are the behavior file \"{0}\", which a generic AI uses, so it is never changed here. \"Copy into this AI\" (Behavior section) makes a copy you can change.", id)
                    : L.F("These values are the behavior file \"{0}\": what you change here changes that file (Save writes it).", id);
                role = valuesReadOnly ? TextRole.Warn : TextRole.Muted;
            }
            else
            {
                note = file?.LoadError != null
                    ? L.F("The behavior file \"{0}\" could not be read: {1}", id, file.LoadError)
                    : L.F("The behavior \"{0}\" does not exist in the behaviors folder.", id);
                role = TextRole.Bad;
            }
        }
        movementForm.Bind(values);
        weaponsForm.Bind(values);
        valuesNote.Text = note;
        valuesNote.Visible = note.Length > 0;
        Ui.SetRole(valuesNote, role);
        ShowModeHelp();
        UpdateBehaviorSummaries();
    }

    private void ShowModeHelp()
    {
        string mode = Json.Str(Json.ObjOrNull(values, "move"), "mode");
        if (values != null && mode.Length == 0) mode = "orbit";
        AiOption? option = AiCatalog.MoveModes.FirstOrDefault(o => o.Id == mode);
        modeHelp.Text = option == null ? "" : L.T(option.Label) + ": " + L.T(option.Help);
        modeHelp.Visible = modeHelp.Text.Length > 0;
    }

    private void UpdateBehaviorSummaries()
    {
        if (state == null) return;
        string id = Json.Str(state, "behavior");
        if (id.Length == 0)
        {
            behaviorSection.Summary = L.T("its own values");
            behaviorSection.SummaryRole = TextRole.Normal;
        }
        else if (EmbeddedOf(id) != null)
        {
            behaviorSection.Summary = L.F("behavior of this AI: {0}", WithoutPrefix(id));
            behaviorSection.SummaryRole = TextRole.Normal;
        }
        else if (valuesDoc != null)
        {
            behaviorSection.Summary = L.F("behavior file: {0}", id) + (valuesDoc.Dirty ? "  *" : "");
            behaviorSection.SummaryRole = TextRole.Normal;
        }
        else
        {
            behaviorSection.Summary = L.F("missing behavior: {0}", id);
            behaviorSection.SummaryRole = TextRole.Bad;
        }
        movementSection.Summary = AiFields.SummaryOfMovement(values);
        weaponsSection.Summary = AiFields.SummaryOfWeapons(values);
        UpdateOverview();
    }

    private void ShowBehaviorInfo()
    {
        string id = Json.Str(state, "behavior");
        JsonObject? embedded = EmbeddedOf(id);
        AiDoc? file = id.Length == 0 || embedded != null ? null : store.Find(AiKind.Behavior, id);
        newBehaviorButton.Enabled = state != null;
        moveBehaviorButton.Visible = embedded != null;
        openBehaviorButton.Visible = file != null && file.LoadError == null;
        copyBehaviorButton.Visible = file != null && file.LoadError == null;
        if (state == null || id.Length == 0)
        {
            behaviorInfo.Text = L.T("The state acts on its own values: Movement and Weapons below.");
            behaviorInfo.Visible = true;
            return;
        }
        var lines = new List<string>();
        string description = Json.Str(embedded ?? file?.Root, "description");
        if (description.Length > 0) lines.Add(description);
        List<string> sameStates = Json.Objects(Json.ArrOrNull(doc?.Root, "states"))
            .Where(s => !ReferenceEquals(s, state) && string.Equals(Json.Str(s, "behavior"), id, StringComparison.OrdinalIgnoreCase))
            .Select(s => Json.Str(s, "id")).ToList();
        if (sameStates.Count > 0) lines.Add(L.F("Also used by the states: {0}", string.Join(", ", sameStates)));
        if (file != null)
        {
            List<string> brains = store.UsedBy(file).Where(b => doc == null || !b.Equals(doc.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (brains.Count > 0) lines.Add(L.F("Also used by the AIs: {0}", string.Join(", ", brains)));
        }
        behaviorInfo.Text = string.Join("\n", lines);
        behaviorInfo.Visible = lines.Count > 0;
    }

    // ------------------------------------------------------------------ edits

    private void BehaviorChosen()
    {
        if (fillingBehavior || state == null || behaviorBox.SelectedItem is not BehaviorPick pick) return;
        if (string.Equals(Json.Str(state, "behavior"), pick.Id, StringComparison.Ordinal)) return;
        if (pick.Id.Length == 0) state.Remove("behavior");
        else state["behavior"] = pick.Id;
        AfterBehaviorChange();
    }

    // The values of a behavior file are about to change: the tab keeps the file as it is now.
    private void BeforeValuesEdited()
    {
        if (valuesDoc != null) BeforeValuesFileEdit?.Invoke(valuesDoc);
    }

    private void ValuesEdited()
    {
        ShowModeHelp();
        UpdateBehaviorSummaries();
        statesList.RefreshText();
        if (valuesDoc != null)
        {
            valuesDoc.Dirty = true;
            ValuesFileEdited?.Invoke(valuesDoc);
            graph.RedrawFromFile();
            return;
        }
        Changed();
    }

    private void AfterBehaviorChange()
    {
        BindBehavior();
        statesList.RefreshText();
        UpdateSummaries();
        Changed();
    }

    private void ShowNewBehaviorMenu()
    {
        if (doc == null || state == null) return;
        var menu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        menu.Items.Add(MenuItem(L.T("Inside this AI..."), () => NewBehavior(false)));
        menu.Items.Add(MenuItem(L.T("A file of the behaviors folder..."), () => NewBehavior(true)));
        menu.Show(newBehaviorButton, new Point(0, newBehaviorButton.Height));
    }

    // "New behavior": asks for a name and puts the state on a new behavior with the usual starting values, inside this AI or saved
    // in the behaviors folder. Its values are then edited in Movement and Weapons.
    private void NewBehavior(bool shared)
    {
        if (doc == null || state == null) return;
        // Inside the AI there is no file: the name is only the behavior's id in this AI.
        string? name = AiPrompt.Ask(FindForm() ?? (IWin32Window)this, L.T("New behavior"),
            shared ? L.T("Name (the file name is made from it):") : L.T("Name (the id of the behavior in this AI is made from it):"), L.T("My behavior"));
        if (string.IsNullOrWhiteSpace(name)) return;

        string id = UniqueBehaviorId(name);
        JsonObject root = AiFields.NewBehavior(name);
        root["format"] = AiCatalog.FormatVersion;
        root["id"] = id;
        try
        {
            if (shared)
            {
                // In the behaviors folder it is a behavior of everybody: it goes by its name, without the name of this AI.
                AiDoc saved = store.Add(AiKind.Behavior, WithoutPrefix(id), root, true);
                state["behavior"] = saved.Id;
            }
            else
            {
                Json.Arr(doc.Root, "behaviors").Add(root);
                state["behavior"] = id;
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
            return;
        }
        AfterBehaviorChange();
        movementSection.Reveal();
    }

    // A behavior of this AI becomes a file of the behaviors folder; every state of this AI that used it uses the file.
    private void MoveBehaviorToFolder()
    {
        if (doc == null || state == null) return;
        string id = Json.Str(state, "behavior");
        JsonObject? embedded = EmbeddedOf(id);
        if (embedded == null) return;
        try
        {
            Json.Arr(doc.Root, "behaviors").Remove(embedded);
            AiDoc saved = store.Add(AiKind.Behavior, WithoutPrefix(id), embedded, true);
            foreach (JsonObject other in Json.Objects(Json.ArrOrNull(doc.Root, "states")))
            {
                if (string.Equals(Json.Str(other, "behavior"), id, StringComparison.OrdinalIgnoreCase)) other["behavior"] = saved.Id;
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(this, L.F("Could not save the file: {0}", e.Message));
        }
        AfterBehaviorChange();
    }

    private void OpenBehaviorFileOfState()
    {
        string id = Json.Str(state, "behavior");
        AiDoc? file = id.Length == 0 || EmbeddedOf(id) != null ? null : store.Find(AiKind.Behavior, id);
        if (file != null) OpenBehaviorFile?.Invoke(file);
    }

    // A copy of the behavior file goes inside this AI, and the state acts like the copy.
    private void CopyBehaviorIntoAi()
    {
        if (doc == null || state == null) return;
        string id = Json.Str(state, "behavior");
        AiDoc? file = id.Length == 0 ? null : store.Find(AiKind.Behavior, id);
        if (file == null || file.LoadError != null) return;
        var copy = (JsonObject)file.Root.DeepClone();
        string copyId = UniqueBehaviorId(file.Id);
        copy["id"] = copyId;
        Json.Arr(doc.Root, "behaviors").Add(copy);
        state["behavior"] = copyId;
        AfterBehaviorChange();
    }
}
