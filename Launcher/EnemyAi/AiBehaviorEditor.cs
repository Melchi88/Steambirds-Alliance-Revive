using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// Editor of one behavior file (a way of acting: how to move, how to shoot, what happens on contact), on two pages: Behavior (the
// Movement and Weapons sections, as in a state of an AI) and About (author, description, the AIs that use it). Opened from a
// state that acts like the file ("Open the file"), from the AI picker, or by File > New behavior.
internal sealed class AiBehaviorEditor : Panel
{
    private readonly AiStore store;
    private readonly SegmentedSwitch pageSwitch;
    private readonly SectionStack behaviorPage;
    private readonly SectionStack aboutPage;
    private readonly CollapsibleSection movementSection;
    private readonly CollapsibleSection weaponsSection;
    private readonly JsonForm info;
    private readonly JsonForm movement;
    private readonly JsonForm weapons;
    private readonly Label modeHelp;
    private readonly Label readOnlyNote;
    private readonly Label usedBy;
    private AiDoc? doc;
    private bool readOnly;

    public AiBehaviorEditor(AiStore store)
    {
        this.store = store;
        Dock = DockStyle.Fill;

        pageSwitch = new SegmentedSwitch(L.T("Behavior"), L.T("About"));
        pageSwitch.SelectedIndexChanged += ShowPage;
        var header = Ui.Flow(pageSwitch);
        header.Dock = DockStyle.Top;
        header.Padding = new Padding(LogicalToDeviceUnits(4), LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(2));

        behaviorPage = new SectionStack();
        readOnlyNote = Note("");
        behaviorPage.Add(readOnlyNote);
        movementSection = new CollapsibleSection(L.T("Movement")) { MemoryKey = "ai.section.movement" };
        modeHelp = Note("");
        movementSection.Add(modeHelp);
        movement = Form(AiFields.Movement());
        movementSection.Add(movement);
        behaviorPage.Add(movementSection);
        weaponsSection = new CollapsibleSection(L.T("Weapons")) { MemoryKey = "ai.section.weapons" };
        weapons = Form(AiFields.Weapons());
        weaponsSection.Add(weapons);
        behaviorPage.Add(weaponsSection);

        aboutPage = new SectionStack { Visible = false };
        info = Form(AiFields.Info());
        aboutPage.Add(info);
        usedBy = Note("");
        aboutPage.Add(usedBy);

        Controls.Add(behaviorPage);
        Controls.Add(aboutPage);
        Controls.Add(header);
        EditorPrefs.HideUnreadFieldsChanged += ApplyHideUnread;
        ApplyHideUnread();
    }

    public event Action? Edited;

    protected override void Dispose(bool disposing)
    {
        if (disposing) EditorPrefs.HideUnreadFieldsChanged -= ApplyHideUnread;
        base.Dispose(disposing);
    }

    private JsonForm Form(IEnumerable<FieldSpec> fields)
    {
        var form = new JsonForm(fields, () => { }, _ => Changed());
        form.FitToContent();
        form.MinimumLabelWidth = AiBrainEditor.LabelWidth;
        form.Locked = _ => readOnly;
        return form;
    }

    private static Label Note(string text)
    {
        Label label = Ui.Wrapping(text, 420, true);
        label.MaximumSize = Size.Empty;
        label.Margin = new Padding(3, 4, 3, 6);
        return label;
    }

    private void ApplyHideUnread() => movement.HideUnread = EditorPrefs.HideUnreadFields;

    private void ShowPage()
    {
        behaviorPage.Visible = pageSwitch.SelectedIndex == 0;
        aboutPage.Visible = pageSwitch.SelectedIndex == 1;
    }

    public void Bind(AiDoc document)
    {
        doc = document;
        // A behavior file a generic AI uses is never changed here (like the generic AI itself).
        readOnly = store.IsProtected(document);
        readOnlyNote.Text = readOnly ? L.T("A generic AI uses this behavior file, so it is never changed here. In a state of your AI, \"Copy into this AI\" makes a copy you can change.") : "";
        readOnlyNote.Visible = readOnly;
        Ui.SetRole(readOnlyNote, TextRole.Warn);
        info.Bind(document.Root);
        movement.Bind(document.Root);
        weapons.Bind(document.Root);
        ShowHelp();
    }

    private void Changed()
    {
        ShowHelp();
        Edited?.Invoke();
    }

    private void ShowHelp()
    {
        if (doc == null) return;
        string mode = Json.Str(Json.ObjOrNull(doc.Root, "move"), "mode");
        if (mode.Length == 0) mode = "orbit";
        AiOption? option = AiCatalog.MoveModes.FirstOrDefault(o => o.Id == mode);
        modeHelp.Text = option == null ? "" : L.T(option.Label) + ": " + L.T(option.Help);
        movementSection.Summary = AiFields.SummaryOfMovement(doc.Root);
        weaponsSection.Summary = AiFields.SummaryOfWeapons(doc.Root);
        List<string> brains = store.UsedBy(doc).ToList();
        usedBy.Text = brains.Count == 0
            ? L.T("No AI uses this behavior yet.")
            : L.F("Used by: {0}", string.Join(", ", brains));
    }
}
