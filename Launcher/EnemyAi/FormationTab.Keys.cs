using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The menus of the Formation tab (File, Edit, Simulator, View, Help) and its shortcuts. A menu is filled when it opens, so its gray
// items and checks are those of that moment. Every item names its shortcut, and the buttons' tooltips do too.
internal sealed partial class FormationTab
{
    private static ToolStripMenuItem MenuItem(string text, Action action, string? shortcut = null, bool enabled = true, bool check = false)
    {
        var item = new ToolStripMenuItem(text) { Enabled = enabled, Checked = check };
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    // Delete, in red: the open formation goes to the backup folder.
    private ToolStripMenuItem DeleteItem()
    {
        ToolStripMenuItem delete = MenuItem(L.T("Delete"), Delete, null, current != null);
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
        help.DropDownItems.Add(MenuItem(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = FormationHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(MenuItem(L.T(topics[i].Title), () => ShowHelp(index)));
        }
        bar.Items.AddRange(new ToolStripItem[]
        {
            Menu(L.T("File"), FillFileMenu),
            Menu(L.T("Edit"), FillEditMenu),
            Menu(L.T("Simulator"), items => simBar.FillMenu(items)),
            Menu(L.T("View"), FillViewMenu),
            help
        });
        return bar;
    }

    private void FillFileMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(L.T("New formation"), NewFile, "Ctrl+N"));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Save"), Save, "Ctrl+S", current != null));
        items.Add(new ToolStripSeparator());
        items.Add(MenuItem(L.T("Open folder"), OpenFolder));
        ToolStripMenuItem reload = MenuItem(L.T("Reload"), ReloadFromDisk);
        reload.ToolTipText = L.T("Reads the formations folder again. Changes that were not saved are dropped (it asks first).");
        items.Add(reload);
    }

    private void FillEditMenu(ToolStripItemCollection items)
    {
        items.Clear();
        bool open = current != null;
        items.Add(MenuItem(L.T("Copy id"), CopyId, "Ctrl+Shift+C", open));
        items.Add(MenuItem(L.T("Duplicate"), Duplicate, null, open));
        items.Add(MenuItem(L.T("Rename..."), Rename, "F2", open));
        items.Add(new ToolStripSeparator());
        items.Add(DeleteItem());
    }

    private void FillViewMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(MenuItem(L.T("Formation list"), () => SetLeftOpen(outer.Panel1Collapsed), "Ctrl+B", true, !outer.Panel1Collapsed));
        items.Add(MenuItem(L.T("Problems"), () => bottom.Open = !bottom.Open, "Ctrl+J", true, bottom.Open));
        items.Add(new ToolStripSeparator());
        for (int i = 0; i < tabs.TabCount; i++)
        {
            int index = i;
            items.Add(MenuItem(tabs.TabPages[i].Text, () => tabs.SelectedIndex = index, null, true, tabs.SelectedIndex == i));
        }
        items.Add(new ToolStripSeparator());
        ToolStripMenuItem hide = MenuItem(L.T("Hide the fields a choice does not read"), () => EditorPrefs.HideUnreadFields = !EditorPrefs.HideUnreadFields,
            null, true, EditorPrefs.HideUnreadFields);
        hide.ToolTipText = L.T("Off, those fields stay in their place, gray. Also in Settings > General > Editors.");
        items.Add(hide);
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "formation", L.T("Help: Formation editor"), FormationHelp.Topics, topic);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S:
                Save();
                return true;
            case Keys.Control | Keys.N:
                NewFile();
                return true;
            case Keys.Control | Keys.Shift | Keys.C:
                CopyId();
                return true;
            case Keys.Control | Keys.B:
                SetLeftOpen(outer.Panel1Collapsed);
                return true;
            case Keys.Control | Keys.J:
                bottom.Open = !bottom.Open;
                return true;
            case Keys.F2:
                // F2 renames what has the focus: the member or the point of its list, else the open formation.
                if (members.Focused) RenameMember();
                else if (pointList.Focused) RenamePoint();
                else Rename();
                return true;
            case Keys.F1:
                ShowHelp(0);
                return true;
            case Keys.F8:
            case Keys.Shift | Keys.F8:
                bottom.ShowTab("problems");
                issueList.Step(keyData == Keys.F8);
                return true;
            case Keys.F5:
                simBar.TogglePlay();
                return true;
            case Keys.Control | Keys.R:
                simBar.Restart();
                return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }
}
