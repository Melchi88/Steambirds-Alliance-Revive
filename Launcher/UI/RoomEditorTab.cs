using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The "Room editor" tab of CREATE: the assets of a procedural dungeon, apart from the Server tab (which only USES dungeons to host a server). A drop-down picks
// the dungeon (a folder of server\procedural_dungeons); the pages work on it:
//   Rooms        the sheet of rooms, New room, Copy from a map, Edit, Duplicate, Delete
//   Dungeon      the creator's settings file (_dungeonassets.json): the look, the limits and the base unit types
//   Check        the server's own check of the whole dungeon
//   Preview      a layout made by the generator, with Play test
//   New dungeon  the folder of a new dungeon
// Everything is a page of this tab (the project's rule: workflows are tabs, sub-tabs and drop-downs, not windows). The details of a room are edited in the Map editor tab,
// in room mode (Editor/RoomDocument.cs); "Back to the Room editor" in its File menu comes back here.
internal sealed partial class RoomEditorTab : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedComboBox dungeonBox;
    private readonly ThemedTabControl tabs;
    private readonly TabPage roomsPage;
    private readonly TabPage dungeonPage;
    private readonly TabPage checkPage;
    private readonly TabPage previewPage;
    private readonly TabPage newPage;
    private readonly RoomSheetPanel rooms;
    private readonly DungeonAssetsPanel assets;
    private readonly DungeonCheckPanel check;
    private readonly ProceduralPreviewPanel preview;
    private readonly NewDungeonPanel newDungeon;
    private readonly Label status;
    private string folder = "";
    private bool loading;
    private bool previewStale = true;
    private bool checkStale = true;

    public RoomEditorTab(LauncherContext context)
    {
        this.context = context;

        dungeonBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, Margin = new Padding(3, 4, 3, 3) };
        dungeonBox.SelectedIndexChanged += (_, _) => { if (!loading) PickFromBox(); };
        status = Ui.Note("");
        ThemedButton helpButton = Ui.Button(L.T("Help"), (_, _) => ShowHelp(0));
        helpButton.Tip = L.T("Opens the help of this tab (F1).");
        var top = Ui.WrapFlow(Ui.Note(L.T("Procedural dungeon:")), dungeonBox, helpButton,
            Ui.Help(L.T("Where the assets of a procedural dungeon are made: its rooms, its look and its base unit types. The Server tab only uses them to host a server (which dungeon is on, its seed, the gates, the AI of the units). A dungeon is a folder of server\\procedural_dungeons: copy it to share it."),
                L.T("Room editor")), status);
        top.Dock = DockStyle.Top;
        top.Padding = new Padding(12, 10, 12, 4);

        rooms = new RoomSheetPanel(context) { Dock = DockStyle.Fill };
        rooms.Changed += () => previewStale = checkStale = true;
        assets = new DungeonAssetsPanel { Dock = DockStyle.Fill };
        assets.Saved += () =>
        {
            rooms.Reload();
            previewStale = checkStale = true;
        };
        check = new DungeonCheckPanel { Dock = DockStyle.Fill };
        preview = new ProceduralPreviewPanel(context, withRoomEditorLink: false) { Dock = DockStyle.Fill };
        newDungeon = new NewDungeonPanel { Dock = DockStyle.Fill };
        newDungeon.DungeonCreated += created =>
        {
            FillDungeons(created);
            tabs!.SelectedTab = roomsPage;
        };

        roomsPage = Page(L.T("Rooms"), rooms);
        dungeonPage = Page(L.T("Dungeon"), assets);
        checkPage = Page(L.T("Check"), check);
        previewPage = Page(L.T("Preview"), preview);
        newPage = Page(L.T("+ New dungeon"), newDungeon);
        tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange(new[] { roomsPage, dungeonPage, checkPage, previewPage, newPage });
        tabs.SelectedIndexChanged += (_, _) => ShowPage();

        Controls.Add(tabs);
        Controls.Add(top);
        Padding = new Padding(0, 0, 0, 4);
        FillDungeons("");
        SetUpHelp();
        // Back from the Map editor (a room was saved there) or from the Server tab: the folders and the rooms are read again.
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            FillDungeons(folder);
            if (folder.Length > 0)
            {
                rooms.Reload();
                previewStale = checkStale = true;
            }
        };
    }

    private static TabPage Page(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(6, 8, 6, 4) };
        page.Controls.Add(content);
        return page;
    }

    // Selects a dungeon of the server (the "Open in the Room editor" links of the Server tab and of the previews).
    public void OpenDungeon(string folderName)
    {
        FillDungeons(folderName);
        tabs.SelectedTab = roomsPage;
    }

    // The folders of server\procedural_dungeons in the box. `select` is chosen when it is there (else the one that was open, else the first).
    private void FillDungeons(string select)
    {
        List<string> folders = ProceduralPreview.Folders();
        string wanted = folders.FirstOrDefault(f => string.Equals(f, select, StringComparison.OrdinalIgnoreCase))
            ?? folders.FirstOrDefault(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))
            ?? folders.FirstOrDefault() ?? "";
        bool sameList = dungeonBox.Items.Count == folders.Count && folders.Select((f, i) => string.Equals(f, dungeonBox.Items[i] as string, StringComparison.Ordinal)).All(same => same);
        loading = true;
        try
        {
            if (!sameList)
            {
                dungeonBox.Items.Clear();
                foreach (string name in folders) dungeonBox.Items.Add(name);
            }
            dungeonBox.SelectedIndex = wanted.Length > 0 ? folders.IndexOf(wanted) : -1;
        }
        finally
        {
            loading = false;
        }
        if (!string.Equals(wanted, folder, StringComparison.Ordinal)) Use(wanted);
        newDungeon.RefreshCopies();
    }

    private void PickFromBox()
    {
        string chosen = dungeonBox.SelectedItem as string ?? "";
        if (string.Equals(chosen, folder, StringComparison.Ordinal)) return;
        if (!assets.ConfirmLeave())
        {
            FillDungeons(folder);
            return;
        }
        Use(chosen);
    }

    // The dungeon every page works on.
    private void Use(string name)
    {
        folder = name;
        previewStale = checkStale = true;
        bool has = name.Length > 0;
        rooms.SetDungeon(name);
        assets.SetDungeon(name);
        foreach (TabPage page in new[] { roomsPage, dungeonPage, checkPage, previewPage }) page.Enabled = has;
        if (!has)
        {
            tabs.SelectedTab = newPage;
            Ui.SetStatus(status, L.T("There is no procedural dungeon yet: make one in the New dungeon page."), TextRole.Warn);
        }
        else
        {
            Ui.SetStatus(status, "", TextRole.Muted);
        }
        ShowPage();
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "rooms", L.T("Help: Room editor"), RoomEditorHelp.Topics, topic);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.F1)
        {
            ShowHelp(0);
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // The pages that cost something (the check, the layout) are made when they are opened.
    private void ShowPage()
    {
        if (folder.Length == 0) return;
        if (tabs.SelectedTab == previewPage && previewStale)
        {
            previewStale = false;
            preview.SetDungeon(folder, 0, null);
        }
        else if (tabs.SelectedTab == checkPage && checkStale)
        {
            checkStale = false;
            check.SetDungeon(folder, runNow: false);
        }
    }
}
