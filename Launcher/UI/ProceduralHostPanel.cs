using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// "Procedural" page of Server > Maps and dungeons: what the host decides about a procedural dungeon, in a tab (no window): the shape of the dungeon (the route,
// the side rooms, the corridors and loops), the gates, the AI and formation of every unit type and what a unit leaves when it dies or summons, and a preview of
// the layout those settings make. It reads and writes only the host's file (`_dungeonhost.json`, Shared\Procedural\DungeonFiles.cs); the creator's file
// (`_dungeonassets.json`: look, base unit types, limits) is edited in the Room editor, which the shortcut at the right opens once CREATE was loaded.
// Every value is optional: one the host does not change keeps its default and is not written.
internal sealed class ProceduralHostPanel : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedComboBox dungeonBox;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton restoreButton;
    private readonly ThemedButton roomEditorButton;
    private readonly Label status;
    private readonly ThemedTabControl tabs;
    private readonly DungeonUnitsPanel units;
    private readonly ProceduralPreviewPanel preview;
    private TabPage? previewPage;
    private string folder = "";
    private JsonObject? root;
    private bool dirty;
    private bool loading;
    private bool previewStale = true;

    // The row of the Maps table that opened the panel: its folder, its seed and where "Use this seed" writes (a dungeon picked in the box has no row).
    private string linkedFolder = "";
    private ulong linkedSeed;
    private Action<ulong>? linkedUse;

    public ProceduralHostPanel(LauncherContext context)
    {
        this.context = context;

        dungeonBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Margin = new Padding(3, 4, 3, 3) };
        dungeonBox.SelectedIndexChanged += (_, _) => { if (!loading) PickFromBox(); };
        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        restoreButton = Ui.Button(L.T("Restore defaults"), (_, _) => RestoreDefaults());
        ThemedButton reload = Ui.Button(L.T("Reload"), (_, _) => Reload(askFirst: true));
        roomEditorButton = Ui.Button(L.T("Open in the Room editor"), (_, _) => context.OpenRoomEditor?.Invoke(folder));
        context.ToolTip.SetToolTip(roomEditorButton, L.T("The rooms, the look and the base unit types of this dungeon are the creator's: they are edited in the Room editor tab."));
        status = Ui.Note("");

        var top = Ui.WrapFlow(Ui.Note(L.T("Procedural dungeon:")), dungeonBox, saveButton, restoreButton, reload, roomEditorButton, status,
            Ui.Help(L.T("% Folder The host's side of a procedural dungeon (`_dungeonhost.json`): the shape of the dungeon, the gates and what the units do.\n% Info The rooms, the look and the base unit types are the creator's: they are edited in the Room editor tab (under CREATE).\n% Check A value you do not change keeps its default and is not written.\n% Restart The preview draws from the files as saved: **Save** first to see a change."),
                L.T("Procedural dungeon settings")));
        top.Dock = DockStyle.Top;
        top.Padding = new Padding(0, 0, 0, 6);

        units = new DungeonUnitsPanel(hostSide: true, MarkDirty) { Dock = DockStyle.Fill };
        preview = new ProceduralPreviewPanel(context, withRoomEditorLink: false) { Dock = DockStyle.Fill };
        tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.SelectedIndexChanged += (_, _) => ShowPreviewIfNeeded();

        Controls.Add(tabs);
        Controls.Add(top);

        void ShowLink() => roomEditorButton.Visible = context.CreateLoaded;
        ShowLink();
        context.CreateLoadedChanged += ShowLink;
        Disposed += (_, _) => context.CreateLoadedChanged -= ShowLink;
        SetEnabled(false);
        FillDungeons("");
    }

    public bool Dirty => dirty;

    // The folder of the dungeon open in the panel ("" = none).
    public string CurrentFolder => folder;

    // ------------------------------------------------------------------ opening

    // The procedural dungeons of the server folder in the box; `select` is chosen when it is there.
    public void FillDungeons(string select)
    {
        loading = true;
        try
        {
            dungeonBox.Items.Clear();
            foreach (string name in ProceduralPreview.Folders()) dungeonBox.Items.Add(name);
            int index = dungeonBox.Items.Cast<string>().ToList().FindIndex(n => string.Equals(n, select, StringComparison.OrdinalIgnoreCase));
            dungeonBox.SelectedIndex = index;
        }
        finally
        {
            loading = false;
        }
    }

    // Opens the settings of a dungeon (the Maps table asks for the one of its row). `seed` and `useSeed` are the row's, for the preview. Asks first when the
    // dungeon open now has changes that were not saved. Returns false when the host decided to stay.
    public bool Open(string folderName, ulong seed, Action<ulong>? useSeed, bool showPreview)
    {
        linkedFolder = folderName;
        linkedSeed = seed;
        linkedUse = useSeed;
        if (!string.Equals(folder, folderName, StringComparison.OrdinalIgnoreCase))
        {
            if (!ConfirmLeave()) return false;
            FillDungeons(folderName);
            LoadDungeon(folderName);
        }
        else
        {
            previewStale = true;
        }
        if (showPreview && previewPage != null) tabs.SelectedTab = previewPage;
        ShowPreviewIfNeeded();
        return true;
    }

    private bool ConfirmLeave() => !dirty || Ui.Confirm(FindForm(), L.T("Close without saving the changes?"));

    private void PickFromBox()
    {
        string chosen = dungeonBox.SelectedItem as string ?? "";
        if (chosen.Length == 0 || string.Equals(chosen, folder, StringComparison.OrdinalIgnoreCase)) return;
        if (!ConfirmLeave())
        {
            FillDungeons(folder);
            return;
        }
        LoadDungeon(chosen);
        ShowPreviewIfNeeded();
    }

    private void Reload(bool askFirst)
    {
        if (folder.Length == 0 || (askFirst && !ConfirmLeave())) return;
        LoadDungeon(folder);
    }

    private void SetEnabled(bool on)
    {
        saveButton.Enabled = on && dirty;
        restoreButton.Enabled = on;
    }

    // ------------------------------------------------------------------ the settings

    private void LoadDungeon(string folderName)
    {
        folder = folderName;
        dirty = false;
        previewStale = true;
        try
        {
            root = DungeonSettingsFile.Read(folderName, out _);
            DungeonFields.NormalizeDirection(root);
        }
        catch (Exception e)
        {
            root = null;
            BuildTabs();
            SetEnabled(false);
            Ui.SetStatus(status, e.Message, TextRole.Bad);
            return;
        }
        BuildTabs();
        SetEnabled(true);
        roomEditorButton.Enabled = true;
        Ui.SetStatus(status, L.F("{0}: every value is optional; one you do not change keeps its default and is not written.", DungeonSettingsFile.HostFileName), TextRole.Muted);
    }

    private void BuildTabs()
    {
        int keep = Math.Max(0, tabs.SelectedIndex);
        tabs.TabPages.Clear();
        previewPage = null;
        if (root == null) return;
        tabs.TabPages.Add(FormPage(L.T("Route"), DungeonFields.HostRoute()));
        tabs.TabPages.Add(FormPage(L.T("Side rooms"), DungeonFields.HostSideRooms()));
        tabs.TabPages.Add(FormPage(L.T("Corridors and loops"), DungeonFields.HostCorridors()));
        tabs.TabPages.Add(FormPage(L.T("Gates"), DungeonFields.HostGates()));
        units.Bind(root, folder);
        var unitsPage = new TabPage(L.T("Units")) { Padding = Padding.Empty };
        unitsPage.Controls.Add(units);
        tabs.TabPages.Add(unitsPage);
        previewPage = new TabPage(L.T("Preview")) { Padding = new Padding(0, 6, 0, 0) };
        previewPage.Controls.Add(preview);
        tabs.TabPages.Add(previewPage);
        tabs.SelectedIndex = Math.Min(keep, tabs.TabPages.Count - 1);
    }

    private TabPage FormPage(string title, IEnumerable<FieldSpec> fields)
    {
        var form = new JsonForm(fields, () => { }, _ => MarkDirty());
        form.Bind(root!);
        var page = new TabPage(title) { Padding = new Padding(2, 12, 2, 4) };
        page.Controls.Add(form);
        return page;
    }

    private void MarkDirty()
    {
        if (root == null) return;
        dirty = true;
        saveButton.Enabled = true;
        Ui.SetStatus(status, L.T("Unsaved changes."), TextRole.Warn);
    }

    // The panel saves what the server would accept: the same check the server makes when it reads the folder.
    private void Save()
    {
        if (root == null) return;
        units.EndEdit();
        List<string> errors = DungeonSettingsFile.Check(root);
        if (errors.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("The server would not take these settings:") + "\n\n" + string.Join("\n", errors));
            return;
        }
        try
        {
            DungeonSettingsFile.WriteHost(folder, root);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save {0}:\n{1}", DungeonSettingsFile.HostFileName, e.Message));
            return;
        }
        dirty = false;
        saveButton.Enabled = false;
        previewStale = true;
        Ui.SetStatus(status, L.F("Saved at {0}. The server reads it when the next dungeon starts.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
        ShowPreviewIfNeeded();
    }

    // Puts the host's side back as the release ships it, or the gates and the shape of the dungeon to their defaults. Nothing is written until Save.
    private void RestoreDefaults()
    {
        if (root == null) return;
        string? shipped = DungeonSettingsFile.ShippedHostPath(folder);
        string question = shipped != null
            ? L.T("Put the host settings of this dungeon (the AI of the units, the gates and the shape of the dungeon) back as the release ships them? Nothing is saved until you press Save.")
            : L.T("Put the gates and the shape of the dungeon back to their defaults (the AI of the units stays)? Nothing is saved until you press Save.");
        if (!Ui.Confirm(FindForm(), question)) return;
        units.EndEdit();
        try
        {
            root = DungeonSettingsFile.RestoredHost(root, folder);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
            return;
        }
        DungeonFields.NormalizeDirection(root);
        BuildTabs();
        MarkDirty();
    }

    // ------------------------------------------------------------------ the preview

    private void ShowPreviewIfNeeded()
    {
        if (previewPage == null || tabs.SelectedTab != previewPage || !previewStale || folder.Length == 0) return;
        previewStale = false;
        bool linked = string.Equals(linkedFolder, folder, StringComparison.OrdinalIgnoreCase);
        preview.SetDungeon(folder, linked ? linkedSeed : 0, linked ? linkedUse : null);
    }
}
