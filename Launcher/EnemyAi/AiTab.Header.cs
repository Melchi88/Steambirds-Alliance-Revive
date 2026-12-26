using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The context bar of the Enemy AI tab (the unit, the AI on it and its status, the file, Unsaved, the problems, Save) and the notice
// under it (edits of a generic AI that went to a new AI, a formation a pick turned off).
internal sealed partial class AiTab
{
    private ContextBar contextBar = null!;
    private Label unitPicture = null!;
    private Label unitName = null!;
    private Label gameName = null!;
    private Label originLabel = null!;
    private Label smokeLabel = null!;
    private ThemedButton aiPicker = null!;
    private StatusPill statusPill = null!;
    private ThemedButton backLink = null!;
    private FlowLayoutPanel fileGroup = null!;
    private Label fileLabel = null!;
    private ThemedButton renameButton = null!;
    private Label unsavedLabel = null!;
    private StatusPill problemsPill = null!;
    private ThemedButton saveButton = null!;
    private NoticeStrip notice = null!;
    // What the game's own data says about the unit (spawn protection, regeneration...): read only, under the context bar.
    private UnitInfoStrip unitInfo = null!;

    private void BuildHeader()
    {
        contextBar = new ContextBar();
        var tip = context.ToolTip;

        // The unit: picture, name, name in the game, where it is listed (and where the tab was opened from).
        unitPicture = new Label { AutoSize = false, Size = new Size(LogicalToDeviceUnits(30), LogicalToDeviceUnits(30)), ImageAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 2, 2, 0) };
        unitName = ContextBar.Item("", true);
        gameName = ContextBar.Item("");
        gameName.Margin = new Padding(0, gameName.Margin.Top, 6, 3);
        originLabel = ContextBar.Item("", false, true);
        tip.SetToolTip(originLabel, L.T("Where the unit is listed on the left (a unit can be in several places)."));
        smokeLabel = ContextBar.Item("", false, true);
        smokeLabel.Margin = new Padding(8, smokeLabel.Margin.Top, 0, 3);
        tip.SetToolTip(smokeLabel, L.T("The engine plume the game hangs on this unit (darkSmoke or darkSmokeSlow). A state plays one of them with Engine trail, on this unit or on any other."));

        // The AI on it, and what that AI is to the unit.
        Label aiCaption = ContextBar.Item(L.T("AI"), true);
        aiCaption.Margin = new Padding(14, aiCaption.Margin.Top, 0, 3);
        aiPicker = new ThemedButton
        {
            Compact = true,
            Margin = new Padding(3, 4, 3, 3),
            Tip = L.T("The AI on this unit. The list has the AIs that fit it (the ones made for it first, then the generic ones), every other AI, the behavior files and a file of this computer. Picking one loads it on the unit to edit and test; \"Back to the unit's AI\" returns to the AI the unit really runs.")
        };
        aiPicker.Click += (_, _) => ShowAiPicker(aiPicker);
        statusPill = new StatusPill { Margin = new Padding(4, LogicalToDeviceUnits(6), 3, 3) };
        backLink = Ui.Quiet(L.T("Back to the unit's AI"), (_, _) => BackToOwn());
        backLink.Compact = true;
        backLink.Margin = new Padding(3, 4, 3, 3);
        backLink.Tip = L.T("Stops testing the loaded file on this unit and goes back to the AI the unit really uses.");

        // The file: its path, the pencil (Rename, F2) and a right-click menu with the rest.
        fileLabel = ContextBar.Item("", false, true);
        fileLabel.Margin = new Padding(14, fileLabel.Margin.Top, 0, 3);
        tip.SetToolTip(fileLabel, L.T("The file that is open, inside the ai folder of the server. Right click: copy its id, rename, duplicate, move, save as, revert, export, delete."));
        renameButton = new ThemedButton
        {
            Glyph = "",
            Compact = true,
            Kind = ButtonKind.Quiet,
            Margin = new Padding(0, 4, 3, 3),
            Tip = L.T("Gives the open file another name (F2). The name of an AI is its file name, and everything that points to the old name is updated: unit types, maps, formations, the open world and other AIs.")
        };
        renameButton.Click += (_, _) => RenameCurrent();
        var fileMenu = new ContextMenuStrip { Renderer = new EditorRenderer() };
        fileMenu.Opening += (_, e) =>
        {
            FillFileChipMenu(fileMenu.Items);
            e.Cancel = fileMenu.Items.Count == 0;
        };
        fileLabel.ContextMenuStrip = fileMenu;
        renameButton.ContextMenuStrip = fileMenu;
        unsavedLabel = ContextBar.Item(L.T("Unsaved"));
        Ui.SetRole(unsavedLabel, TextRole.Warn);
        tip.SetToolTip(unsavedLabel, L.T("The open file (or a behavior file it edits) has changes that are not saved (Ctrl+S)."));
        problemsPill = new StatusPill { Cursor = Cursors.Hand, Margin = new Padding(8, LogicalToDeviceUnits(6), 3, 3) };
        problemsPill.Click += (_, _) => bottom.ShowTab("problems");
        tip.SetToolTip(problemsPill, L.T("The problems of the open file. Click to see them; F8 goes to the next one."));

        fileGroup = Group(fileLabel, renameButton, unsavedLabel, problemsPill);
        contextBar.Start.Controls.Add(Group(unitPicture, unitName, gameName, originLabel, smokeLabel));
        contextBar.Start.Controls.Add(Group(aiCaption, aiPicker, statusPill, backLink));
        contextBar.Start.Controls.Add(fileGroup);

        saveButton = Ui.Primary(L.T("Save"), (_, _) => SaveCurrent());
        saveButton.Tip = L.T("Saves the open file, and the behavior files it changed (Ctrl+S).");
        saveButton.Margin = new Padding(3, 2, 0, 2);
        contextBar.End.Controls.Add(saveButton);

        notice = new NoticeStrip();
        notice.LinkClicked += SaveCurrent;
        unitInfo = new UnitInfoStrip(context.ToolTip);
    }

    // A part of the bar that does not break when the bar wraps.
    private static FlowLayoutPanel Group(params Control[] controls)
    {
        FlowLayoutPanel group = Ui.Flow(controls);
        group.WrapContents = false;
        group.Margin = new Padding(0, 0, 4, 0);
        return group;
    }

    // The bar, the notice and the empty page follow the unit, what is open on it and its state.
    private void UpdateHeader()
    {
        AiDoc? own = OwnDoc();

        AssetPicture? picture = UnitCatalog.PictureOf(choice);
        unitPicture.Image = picture?.Thumb(LogicalToDeviceUnits(28));
        unitPicture.Visible = picture != null;
        string name = choice == null ? L.T("No unit") : UnitCatalog.LabelOf(choice);
        string game = UnitCatalog.GameName(choice);
        SetText(unitName, name);
        SetText(gameName, game.Length == 0 || game.Equals(name, StringComparison.OrdinalIgnoreCase) ? "" : "· " + game);
        gameName.Visible = gameName.Text.Length > 0;
        // The unit the map editor or the open world sent here sits in a folder of its own: where it came from says more.
        string origin = IsMapChoice()
            ? IsWorldEnemy ? L.T("From the open world") : L.T("From the map editor")
            : string.Join(" > ", unitList.PathOf(choice));
        SetText(originLabel, origin);
        originLabel.Visible = originLabel.Text.Length > 0;
        string smoke = EngineSmokeOf(choice);
        SetText(smokeLabel, smoke);
        smokeLabel.Visible = smoke.Length > 0;

        unitInfo.SetUnit(choice?.UnitName, choice?.Rules, choice?.SpawnProtectSeconds);
        aiPicker.Enabled = choice != null;
        SetText(aiPicker, (current != null ? current.Id : L.T("(none)")) + "  ▾");
        (string status, TextRole role, string sentence) = UnitStatus(own);
        statusPill.Set(status, role);
        statusPill.Visible = status.Length > 0;
        context.ToolTip.SetToolTip(statusPill, sentence);
        backLink.Visible = loaded != null;

        fileGroup.Visible = picked != null;
        SetText(fileLabel, picked == null ? "" : System.IO.Path.GetRelativePath(store.Folder, store.FileOf(picked)));
        renameButton.Enabled = picked != null;
        bool unsaved = CanSave;
        unsavedLabel.Visible = unsaved;
        saveButton.Enabled = unsaved;

        bool diverted = loaded != null && ReferenceEquals(loaded, divertedTo) && loaded.IsNew;
        if (diverted) notice.Set(sentence, TextRole.Warn, L.T("Save (Ctrl+S)"));
        else if (IsMapChoice() && followNote.Length > 0) notice.Set(followNote, TextRole.Warn);
        else notice.Clear();

        UpdateEmpty(own, sentence);
    }

    // What the bar says about this unit's engine plume. Empty until the game's config has been read.
    private static string EngineSmokeOf(AiUnitChoice? unit)
    {
        if (unit == null || unit.UnitName.Length == 0 || !EditorAssets.EngineParticlesKnown) return "";
        IReadOnlyList<string> particles = EditorAssets.EngineParticlesOf(unit.UnitName);
        if (particles.Count == 0) return L.T("No engine smoke");
        return L.F("Engine smoke: {0}", string.Join(", ", particles));
    }

    private static void SetText(Control control, string text)
    {
        if (control.Text != text) control.Text = text;
    }

    // One or two words on what the open AI is to the unit, their color, and the whole sentence (the tooltip of the status).
    private (string Status, TextRole Role, string Sentence) UnitStatus(AiDoc? own)
    {
        if (choice == null) return ("", TextRole.Muted, "");
        string unit = choice.IsType ? choice.TypeName + " (" + choice.TypeId + ")" : choice.Label;
        if (loaded != null && ReferenceEquals(loaded, divertedTo) && loaded.IsNew)
        {
            return (L.T("Copy of a generic AI"), TextRole.Warn,
                L.F("\"{0}\" is a generic AI and is never overwritten, so your changes went to a new AI, \"{1}\", made for {2}. Save it (Ctrl+S) to keep it; the generic AI is as it was.", divertedFrom, loaded.Id, unit));
        }
        if (loaded != null)
        {
            string ownText = own != null ? L.F("The unit's own AI is \"{0}\".", own.Id) : L.T("This unit has no AI file of its own.");
            string text = L.F("Testing {0} \"{1}\" on {2}. {3} What you edit here is this file, not the unit's AI.", loaded.Kind == AiKind.Brain ? L.T("the AI") : L.T("the behavior"), loaded.Id, unit, ownText);
            return (loaded.Kind == AiKind.Brain ? L.T("Loaded to test") : L.T("Behavior file"), TextRole.Warn, text);
        }
        if (own != null)
        {
            bool inWorldList = choice.IsType && choice.Label.StartsWith(L.T("world") + " ", StringComparison.Ordinal);
            string text = IsMapChoice()
                ? L.F("{0} runs the AI \"{1}\" in {2}. What you edit here is this AI. Picking another AI in the AI picker sets it on this unit there.", unit, own.Id,
                    IsWorldEnemy ? L.T("the open world") : L.T("the map you are editing"))
                : inWorldList
                    ? L.F("{0} runs the AI \"{1}\" in this biome of the open world (the AI picked in Server > Open world > Enemies of each biome, else the default). What you edit here is this AI.", unit, own.Id)
                    : L.F("{0} runs the AI \"{1}\" (the \"ai\" of the type in enemies.json). What you edit here is this AI.", unit, own.Id);
            return (L.T("Unit's own AI"), TextRole.Good, text);
        }
        if (choice.IsType && choice.OwnAi.Length > 0)
            return (L.T("Missing file"), TextRole.Bad,
                L.F("{0} uses the AI \"{1}\", but there is no such file in the ai folder (the server falls back to its normal behavior).", unit, choice.OwnAi));
        if (choice.IsType && choice.BuiltInBehavior.Length > 0)
            return (L.T("Built-in behavior"), TextRole.Muted,
                L.F("{0} uses the built-in behavior \"{1}\", which is not an AI file, so there is nothing to edit. Pick an AI in the AI picker to see it act on this unit.", unit, choice.BuiltInBehavior));
        if (choice.IsType)
            return (L.T("No AI"), TextRole.Muted, L.F("{0} has no AI file. Pick an AI in the AI picker to see it act on this unit.", unit));
        return (L.T("No AI"), TextRole.Muted,
            L.F("{0} is a plain game unit: it has no AI of its own. Pick an AI in the AI picker to edit it and try it on this unit.", unit));
    }

    // The right-click menu of the file in the context bar: what can be done to the open file.
    private void FillFileChipMenu(ToolStripItemCollection items)
    {
        items.Clear();
        if (picked == null) return;
        items.Add(MenuItem(L.T("Copy id"), CopyId, "Ctrl+Shift+C"));
        items.Add(MenuItem(L.T("Rename..."), RenameCurrent, "F2", !PickedLocked));
        items.Add(MenuItem(L.T("Duplicate"), DuplicateCurrent, null, PickedReadable));
        items.Add(MenuItem(L.T("Move to folder..."), MoveCurrent, null, CanMove));
        items.Add(MenuItem(L.T("Save as..."), SaveAs, null, CanEdit));
        items.Add(MenuItem(L.T("Revert"), Revert, null, CanRevert));
        items.Add(MenuItem(L.T("Export..."), ExportCurrent, null, PickedReadable));
        items.Add(MenuItem(L.T("Open folder"), OpenFolder));
        items.Add(new ToolStripSeparator());
        items.Add(DeleteItem());
    }
}
