using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The menus of the Enemy AI tab (File, Edit, Unit, State, Simulator, View, Help) and its shortcuts. A menu is filled when it opens,
// so its gray items and checks are those of that moment. Every item names its shortcut, and the buttons' tooltips do too.
internal sealed partial class AiTab
{
    private static ToolStripMenuItem Item(string text, Action action, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    private static ToolStripMenuItem MenuItem(string text, Action action, string? shortcut = null, bool enabled = true, bool check = false)
    {
        ToolStripMenuItem item = Item(text, action, shortcut);
        item.Enabled = enabled;
        item.Checked = check;
        return item;
    }

    // Delete, in red: the open file goes to server\_backup.
    private ToolStripMenuItem DeleteItem()
    {
        ToolStripMenuItem delete = MenuItem(L.T("Delete"), DeleteCurrent, null, HasPicked && !PickedLocked);
        delete.Tag = TextRole.Bad;
        return delete;
    }

    // A menu of the bar, filled each time it opens.
    private static ToolStripMenuItem Menu(string text, Action<ToolStripItemCollection> fill)
    {
        var menu = new ToolStripMenuItem(text);
        menu.DropDownItems.Add(new ToolStripMenuItem(text));
        menu.DropDownOpening += (_, _) => fill(menu.DropDownItems);
        return menu;
    }

    private MenuStrip BuildMenu()
    {
        var bar = new MenuStrip { Renderer = new EditorRenderer(), Dock = DockStyle.Top };

        var help = new ToolStripMenuItem(L.T("Help"));
        help.DropDownItems.Add(Item(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = AiHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(Item(L.T(topics[i].Title), () => ShowHelp(index)));
        }

        bar.Items.AddRange(new ToolStripItem[]
        {
            Menu(L.T("File"), FillFileMenu),
            Menu(L.T("Edit"), FillEditMenu),
            Menu(L.T("Unit"), FillUnitMenu),
            Menu(L.T("State"), FillStateMenu),
            Menu(L.T("Simulator"), items => simView.Toolbar.FillMenu(items)),
            Menu(L.T("View"), FillViewMenu),
            help
        });
        return bar;
    }

    private void FillFileMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(Item(L.T("New AI"), () => NewDoc(AiKind.Brain), "Ctrl+N"));
        items.Add(Item(L.T("New behavior file..."), () => NewDoc(AiKind.Behavior)));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Save"), SaveCurrent, "Ctrl+S", CanSave));
        ToolStripMenuItem saveAs = MenuItem(L.T("Save as..."), SaveAs, null, CanEdit);
        saveAs.ToolTipText = L.T("Saves what is open under a new name. A generic AI is never overwritten: it is saved as a new AI made for the unit.");
        items.Add(saveAs);
        items.Add(MenuItem(L.T("Save all"), SaveAll, "Ctrl+Shift+S", store.AnyDirty));
        items.Add(MenuItem(L.T("Revert"), Revert, null, CanRevert));
        items.Add(new ToolStripSeparator());
        items.Add(Item(L.T("Import..."), ImportFile));
        ToolStripMenuItem export = MenuItem(L.T("Export..."), ExportCurrent, null, PickedReadable);
        export.ToolTipText = L.T("Writes one file with this AI and the behaviors it uses, to send to someone else (Import... reads it).");
        items.Add(export);
        items.Add(new ToolStripSeparator());
        items.Add(Item(L.T("Open folder"), OpenFolder));
        items.Add(Item(L.T("Reload"), ReloadFromDisk));
    }

    private void FillEditMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(L.T("Undo"), () => StepHistory(true), "Ctrl+Z", CanUndo));
        items.Add(MenuItem(L.T("Redo"), () => StepHistory(false), "Ctrl+Y", CanRedo));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Copy id"), CopyId, "Ctrl+Shift+C", HasPicked));
        items.Add(MenuItem(L.T("Duplicate"), DuplicateCurrent, null, PickedReadable));
        items.Add(MenuItem(L.T("Rename..."), RenameCurrent, "F2", HasPicked && !PickedLocked));
        items.Add(MenuItem(L.T("Move to folder..."), MoveCurrent, null, CanMove));
        items.Add(new ToolStripSeparator());
        items.Add(DeleteItem());
    }

    private void FillUnitMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(L.T("Load another AI..."), () => ShowAiPicker(aiPicker), null, choice != null));
        items.Add(MenuItem(L.T("Back to the unit's AI"), BackToOwn, null, loaded != null));
        ToolStripMenuItem setDefault = MenuItem(L.T("Set as the default AI for this unit"), SetAsDefault, null, CanSetDefault);
        setDefault.ToolTipText = SetDefaultTip;
        items.Add(setDefault);
        items.Add(new ToolStripSeparator());
        items.Add(Item(L.T("Enemy types"), ShowEnemyTypes));
    }

    private void FillStateMenu(ToolStripItemCollection items)
    {
        items.Clear();
        bool ai = brainEditor.Visible;
        bool any = ai && brainEditor.HasState;
        items.Add(MenuItem(L.T("New state"), () => OnStates(brainEditor.NewState), "Ctrl+Shift+N", ai));
        items.Add(MenuItem(L.T("Duplicate"), () => OnStates(brainEditor.DuplicateState), "Ctrl+D", any));
        items.Add(MenuItem(L.T("Rename state..."), () => OnStates(brainEditor.RenameSelectedState), "F2", any));
        items.Add(MenuItem(L.T("Set as first state"), () => OnStates(brainEditor.SetFirstState), null, any));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Move up"), () => OnStates(() => brainEditor.MoveState(-1)), "Alt+Up", any));
        items.Add(MenuItem(L.T("Move down"), () => OnStates(() => brainEditor.MoveState(1)), "Alt+Down", any));
        items.Add(new ToolStripSeparator());
        ToolStripMenuItem delete = MenuItem(L.T("Delete"), () => OnStates(brainEditor.DeleteState), "Delete", any);
        delete.Tag = TextRole.Bad;
        items.Add(delete);
    }

    // A command of the State menu: the States page is shown, so what it did is in sight.
    private void OnStates(Action action)
    {
        if (!brainEditor.Visible) return;
        brainEditor.Page = 0;
        action();
    }

    private void FillViewMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(L.T("Left panel"), () => SetLeftOpen(outer.Panel1Collapsed), "Ctrl+B", true, !outer.Panel1Collapsed));
        items.Add(MenuItem(L.T("Bottom panel"), () => bottom.Open = !bottom.Open, "Ctrl+J", true, bottom.Open));
        items.Add(new ToolStripSeparator());
        bool ai = brainEditor.Visible;
        items.Add(MenuItem(L.T("States"), () => brainEditor.Page = 0, null, ai, ai && brainEditor.Page == 0));
        items.Add(MenuItem(L.T("Whole AI"), () => brainEditor.Page = 1, null, ai, ai && brainEditor.Page == 1));
        items.Add(MenuItem(L.T("States as a list"), () => ShowStatesView(0), "Ctrl+G", ai, ai && brainEditor.View == 0));
        items.Add(MenuItem(L.T("States as a graph"), () => ShowStatesView(1), "Ctrl+G", ai, ai && brainEditor.View == 1));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Problems"), () => bottom.ShowTab("problems"), "F8", true, bottom.Open && bottom.SelectedKey == "problems"));
        items.Add(MenuItem(L.T("Log"), () => bottom.ShowTab("log"), null, true, bottom.Open && bottom.SelectedKey == "log"));
        items.Add(MenuItem(L.T("Routes"), () => bottom.ShowTab("routes"), null, true, bottom.Open && bottom.SelectedKey == "routes"));
        items.Add(new ToolStripSeparator());
        ToolStripMenuItem hide = MenuItem(L.T("Hide the fields a choice does not read"), () => EditorPrefs.HideUnreadFields = !EditorPrefs.HideUnreadFields,
            null, true, EditorPrefs.HideUnreadFields);
        hide.ToolTipText = L.T("Off, those fields stay in their place, gray. Also in Settings > General > Editors.");
        items.Add(hide);
    }

    private void ShowStatesView(int view)
    {
        if (!brainEditor.Visible) return;
        brainEditor.Page = 0;
        brainEditor.View = view;
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "ai", L.T("Help: Enemy AI editor"), AiHelp.Topics, topic);
    }

    // The focus is in a text box that is not one of the fields of the editors: Ctrl+Z is its own.
    private bool TextBoxKeepsUndo()
    {
        Control? focused = FindForm()?.ActiveControl;
        while (focused is ContainerControl container && container.ActiveControl != null) focused = container.ActiveControl;
        if (focused is not TextBoxBase && focused is not ComboBox) return false;
        return !brainEditor.Contains(focused) && !behaviorEditor.Contains(focused);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S:
                if (CanSave) SaveCurrent();
                return true;
            case Keys.Control | Keys.Shift | Keys.S:
                SaveAll();
                return true;
            case Keys.Control | Keys.N:
                NewDoc(AiKind.Brain);
                return true;
            case Keys.Control | Keys.Shift | Keys.N:
                OnStates(brainEditor.NewState);
                return true;
            case Keys.Control | Keys.Shift | Keys.C:
                CopyId();
                return true;
            case Keys.Control | Keys.G:
                if (brainEditor.Visible) ShowStatesView(brainEditor.Page == 0 ? 1 - brainEditor.View : brainEditor.View);
                return true;
            case Keys.Control | Keys.B:
                SetLeftOpen(outer.Panel1Collapsed);
                return true;
            case Keys.Control | Keys.J:
                bottom.Open = !bottom.Open;
                return true;
            case Keys.Control | Keys.Z:
                // A text box outside the editors (the search of the units) keeps its own undo; everywhere else it is the file's.
                if (TextBoxKeepsUndo()) break;
                StepHistory(true);
                return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                if (TextBoxKeepsUndo()) break;
                StepHistory(false);
                return true;
            case Keys.F2:
                // F2 renames what has the focus: the state in the list or the graph, else the open file.
                if (brainEditor.Visible && brainEditor.StatesFocused) brainEditor.RenameSelectedState();
                else if (picked != null) RenameCurrent();
                return true;
            case Keys.F1:
                ShowHelp(0);
                return true;
            case Keys.F8:
            case Keys.Shift | Keys.F8:
                // The next (Shift: the previous) problem: the panel opens on Problems and the editor goes to its place.
                bottom.ShowTab("problems");
                issueList.Step(keyData == Keys.F8);
                return true;
            case Keys.F5:
                simView.TogglePlay();
                return true;
            case Keys.Control | Keys.R:
                simView.RestartTest();
                return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }
}
