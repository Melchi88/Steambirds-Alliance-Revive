using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// Map editor tab: what happens when the canvas, the session or the game data change.
internal sealed partial class MapEditorTab
{
    // ------------------------------------------------------------------ canvas and session events

    private void OnCommand(string command)
    {
        switch (command)
        {
            case "undo":
                session.Undo();
                break;
            case "redo":
                session.Redo();
                break;
            case "save":
                Save(false);
                break;
        }
    }

    // The object picked on the canvas is shown in the tabs that have its fields and the first of them is selected. The fixed
    // tabs always stay; the Selection tab is there only while units are selected.
    private void OnCanvasSelection()
    {
        UpdateOptions();
        SyncSelectionTab();
        MapObject? item = canvas.Selected;
        if (item == null)
        {
            ShowTabs(allTabs, null);
            return;
        }

        // While the Enemy tool places units the panel stays on the tab the user chose.
        bool stay = item.Kind == ObjectKind.Unit && canvas.Tool != EditorTool.Select;
        TabPage? first = null;
        foreach (EditorPage page in pageList)
        {
            // A page that was not on screen yet has no lists: load it before asking it to show the object.
            if (stalePages.Remove(page)) page.Reload();
            if (!page.ShowObject(item)) continue;
            first ??= TabOf(page);
        }
        ShowTabs(allTabs, stay ? null : first);
    }

    // The Selection tab is at the end of the strip while units are selected, with how many when more than one. Taking it away
    // brings back the tab that was shown before it.
    private void SyncSelectionTab()
    {
        if (pages == null || selectionTab == null) return;
        int count = canvas.SelectedUnits().Count;
        bool shown = pages.TabPages.Contains(selectionTab);
        if (count > 0)
        {
            // The titles first, with this tab counted, so the strip never overflows on the way.
            UpdateTabTitles(count);
            if (!shown && allTabs.Count > 0) pages.TabPages.Add(selectionTab);
        }
        else if (shown)
        {
            if (ReferenceEquals(pages.SelectedTab, selectionTab))
                pages.SelectedTab = tabBeforeSelection != null && pages.TabPages.Contains(tabBeforeSelection) ? tabBeforeSelection : pages.TabPages[0];
            pages.TabPages.Remove(selectionTab);
            UpdateTabTitles(0);
        }
    }

    // "Edit type" of the Selection tab: the Units tab with that type picked.
    private void ShowUnitType(string name)
    {
        pages.SelectedTab = unitsTab;
        ReloadVisiblePage();
        typesPage.SelectType(name);
    }

    private TabPage? TabOf(EditorPage? page)
    {
        if (page == null) return null;
        return allTabs.Append(selectionTab).FirstOrDefault(tab => tab.Controls.Contains(page));
    }

    // Puts exactly these tabs in the tab control (in their usual order) and selects one.
    private void ShowTabs(IReadOnlyList<TabPage> wanted, TabPage? select)
    {
        List<TabPage> fixedTabs = pages.TabPages.Cast<TabPage>().Where(tab => !ReferenceEquals(tab, selectionTab)).ToList();
        bool same = fixedTabs.Count == wanted.Count && wanted.Select((tab, i) => ReferenceEquals(fixedTabs[i], tab)).All(x => x);
        if (!same)
        {
            TabPage? keep = pages.SelectedTab;
            pages.SuspendLayout();
            try
            {
                pages.TabPages.Clear();
                pages.TabPages.AddRange(wanted.ToArray());
                if (select == null && keep != null && wanted.Contains(keep)) select = keep;
            }
            finally
            {
                pages.ResumeLayout(true);
            }
        }
        SyncSelectionTab();
        if (select != null && pages.TabPages.Contains(select) && !ReferenceEquals(pages.SelectedTab, select)) pages.SelectedTab = select;
        ReloadVisiblePage();
    }

    // The canvas added, removed or moved objects (the end of a drag or of a paint stroke): the lists of the visible page are
    // read again, and the refresh that was waiting for the edit to finish is not needed any more.
    private void OnStructureChanged()
    {
        settled.Cancel();
        canvasEditedForms = false;
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ReloadVisiblePage();
        RefreshChoices();
    }

    // A drag, a paint stroke or a held spin button changes the map on every step: here only the cheap part runs (the file name
    // gets its *). The forms of the pages and the lists of the palette wait until the edit is finished (OnEditSettled):
    // rereading the forms of the pages took ~60 ms, which held the map back while an object was dragged.
    private void OnSessionChanged()
    {
        UpdateFileLabel();
        // The other pages are read again when they are shown: a change on one page can show on another (the dungeon's tier is
        // in the Map page and among the variables of the Script page). Only marking them: nothing is read here.
        EditorPage? shown = PageOf(pages.SelectedTab);
        foreach (EditorPage page in pageList)
        {
            if (!ReferenceEquals(page, shown)) stalePages.Add(page);
        }
        // A change made on the canvas changes numbers the pages show (a change made in a form already shows in that form).
        if (canvas.Focused || canvas.Capture) canvasEditedForms = true;
        settled.Request();
    }

    // The edit is finished: types, rooms and areas made in the pages feed the palette, and the page on screen shows the numbers
    // the canvas changed. The other pages are read again when they are shown.
    private void OnEditSettled()
    {
        RefreshChoices();
        if (!canvasEditedForms) return;
        canvasEditedForms = false;
        EditorPage? visible = PageOf(pages.SelectedTab);
        foreach (EditorPage page in pageList)
        {
            if (!ReferenceEquals(page, visible)) stalePages.Add(page);
        }
        if (visible == null) return;
        if (stalePages.Remove(visible)) visible.Reload();
        else RefreshForms(visible);
    }

    private void OnSessionReplaced()
    {
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ApplyMode();
        ReloadVisiblePage();
        RefreshChoices();
        UpdateFileLabel();
    }

    // The references to an AI or a formation inside the open map (see AiReferences). apply false only counts them.
    private int ReplaceReferencesInMap(JsonRefReplacer replacer, bool apply)
    {
        if (!apply) return JsonStringRefs.Replace(session.Document.Root.DeepClone(), replacer);
        session.Checkpoint();
        int count = JsonStringRefs.Replace(session.Document.Root, replacer);
        if (count == 0) return 0;
        session.Touch();
        foreach (EditorPage page in pageList) stalePages.Add(page);
        ReloadVisiblePage();
        return count;
    }

    // The game data was read again (in the background, after the game folder changed).
    private void OnGameDataChanged() => canvas.Invalidate();

    private void OnGameFolderChanged()
    {
        EditorAssets.Load(context.GameFolder);
        canvas.Invalidate();
    }

    private void ReloadVisiblePage()
    {
        EditorPage? page = PageOf(pages.SelectedTab);
        if (page == null) return;
        if (stalePages.Remove(page)) page.Reload();
    }

    private void ReloadStalePage() => ReloadVisiblePage();

    private EditorPage? PageOf(TabPage? tab)
    {
        if (tab == null) return null;
        foreach (Control control in tab.Controls)
        {
            if (control is EditorPage page) return page;
        }
        return null;
    }

    private static void RefreshForms(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is JsonForm form) form.RefreshValues();
            else
            {
                // the rows of a list show positions and numbers of the map too
                if (child is ListBox) child.Invalidate();
                RefreshForms(child);
            }
        }
    }
}
