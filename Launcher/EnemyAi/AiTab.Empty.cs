using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// What the middle of the Enemy AI tab shows when there is nothing to edit: no unit yet, a unit without an AI (the AIs that fit it,
// "New AI for <unit>", "Load another AI..."), or a file that cannot be read (Reload, Open folder). Each case says the next step and
// has its buttons.
internal sealed partial class AiTab
{
    private Panel emptyPage = null!;
    private Label emptyTitle = null!;
    private Label emptyText = null!;
    private Label fitCaption = null!;
    private FlowLayoutPanel fitList = null!;
    private ThemedButton newAiButton = null!;
    private ThemedButton loadOtherButton = null!;
    private ThemedButton reloadButton = null!;
    private ThemedButton openFolderButton = null!;
    private ThemedButton emptyBackButton = null!;
    private Label emptyIntro = null!;
    private string fitKey = "";

    private Control BuildEmpty()
    {
        emptyTitle = Ui.Heading("");
        emptyTitle.Margin = new Padding(3, 4, 3, 6);
        emptyText = Paragraph("", false);
        fitCaption = Ui.Bold("");
        fitCaption.Margin = new Padding(3, 10, 3, 2);
        fitList = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 0, 8) };

        newAiButton = Ui.Primary("", (_, _) => NewDoc(AiKind.Brain));
        newAiButton.Tip = L.T("A new AI made for this unit, in its folder (Ctrl+N).");
        loadOtherButton = Ui.Button(L.T("Load another AI..."), (_, _) => ShowAiPicker(loadOtherButton));
        loadOtherButton.Tip = L.T("Loads an AI that is not made for this unit, a behavior file, or a file from anywhere on this computer, on the unit.");
        reloadButton = Ui.Button(L.T("Reload"), (_, _) => ReloadFromDisk());
        reloadButton.Tip = L.T("Reads the ai folder again.");
        openFolderButton = Ui.Button(L.T("Open folder"), (_, _) => OpenFolder());
        emptyBackButton = Ui.Button(L.T("Back to the unit's AI"), (_, _) => BackToOwn());
        FlowLayoutPanel actions = Ui.WrapFlow(newAiButton, loadOtherButton, reloadButton, openFolderButton, emptyBackButton);
        actions.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        actions.Margin = new Padding(0, 4, 0, 4);

        emptyIntro = Paragraph(L.T("An AI is a set of states (for example: wait, chase, retreat). Each state acts like a behavior and has transitions that say when to change to another state. A behavior is one way of acting: how to move and shoot.\n\nThe simulator on the right shows what you build, with the art and the guns of any game unit."), true);
        emptyIntro.Margin = new Padding(3, 12, 3, 3);

        var stack = new StackPanel
        {
            Dock = DockStyle.Top,
            Padding = new Padding(LogicalToDeviceUnits(16), LogicalToDeviceUnits(12), LogicalToDeviceUnits(16), LogicalToDeviceUnits(12)),
            Controls = { emptyTitle, emptyText, actions, fitCaption, fitList, emptyIntro }
        };
        emptyPage = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        emptyPage.Controls.Add(stack);
        return emptyPage;
    }

    // A text as wide as the page, wrapping.
    private static Label Paragraph(string text, bool gray)
    {
        Label label = Ui.Wrapping(text, 400, gray);
        label.MaximumSize = Size.Empty;
        label.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        return label;
    }

    private void UpdateEmpty(AiDoc? own, string sentence)
    {
        bool editable = current != null && current.LoadError == null;
        emptyPage.Visible = !editable;
        if (editable) return;

        string unit = choice == null ? "" : UnitCatalog.LabelOf(choice);
        bool unreadable = current != null && current.LoadError != null;
        string title;
        string text;
        if (choice == null)
        {
            title = L.T("Pick a unit");
            text = L.T("Pick a unit on the left (Units or Enemy types). Its AI opens here, and the AI picker above lists the AIs that fit it.");
        }
        else if (unreadable)
        {
            title = L.T("This file could not be read");
            text = L.F("This file could not be read, so it cannot be edited here:\n\n{0}\n\nFix it with a text editor (the file is in the ai folder) and press Reload.", current!.LoadError!);
        }
        else if (own == null && choice.IsType && choice.OwnAi.Length > 0)
        {
            title = L.T("The AI file is missing");
            text = sentence;
        }
        else if (choice.IsType && choice.BuiltInBehavior.Length > 0)
        {
            title = L.T("A built-in behavior");
            text = sentence;
        }
        else
        {
            title = L.F("{0} has no AI of its own", unit);
            text = sentence;
        }
        SetText(emptyTitle, title);
        SetText(emptyText, text);

        bool offer = choice != null && !unreadable;
        fitCaption.Visible = offer;
        fitList.Visible = offer;
        newAiButton.Visible = offer;
        loadOtherButton.Visible = offer;
        reloadButton.Visible = unreadable;
        openFolderButton.Visible = unreadable;
        emptyBackButton.Visible = unreadable && loaded != null;
        emptyIntro.Visible = !unreadable;
        if (!offer) return;

        SetText(fitCaption, L.F("AIs that fit {0}", unit));
        SetText(newAiButton, L.F("New AI for {0}", unit));
        List<(string Id, string Note)> fit = FittingAis();
        string key = unit + "|" + string.Join("|", fit.Select(f => f.Id + ":" + f.Note));
        if (key == fitKey) return;
        fitKey = key;
        fitList.SuspendLayout();
        foreach (Control old in fitList.Controls.Cast<Control>().ToList()) old.Dispose();
        foreach ((string id, string note) in fit)
        {
            string captured = id;
            ThemedButton button = Ui.Quiet(id + "   (" + note + ")", (_, _) => PickAi(captured));
            button.Margin = new Padding(3, 1, 3, 1);
            button.Tip = L.T("Loads this AI on the unit to edit and test it.");
            fitList.Controls.Add(button);
        }
        if (fit.Count == 0)
        {
            Label none = Ui.Text(L.T("No AI is made for this unit yet, and there is no generic AI."));
            Ui.SetRole(none, TextRole.Muted);
            fitList.Controls.Add(none);
        }
        fitList.ResumeLayout(true);
    }
}
