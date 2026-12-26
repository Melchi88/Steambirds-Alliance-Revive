using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// Map editor tab: the menu bar.
internal sealed partial class MapEditorTab
{
    // ------------------------------------------------------------------ menu

    private ToolStripMenuItem Item(string text, Action action, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
        item.Click += (_, _) => action();
        return item;
    }

    private ToolStripMenuItem Toggle(string text, bool initial, Action<bool> apply)
    {
        var item = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = initial };
        item.CheckedChanged += (_, _) =>
        {
            apply(item.Checked);
            canvas.Invalidate();
        };
        return item;
    }

    // View > Floor and wall look: the sliders of the look (a fog tint on the floor, wall contrast, shadow, outline and light edge) sit in
    // the drop-down itself, so the map behind it changes while a slider moves.
    private ToolStripMenuItem BuildLookMenu()
    {
        var item = new ToolStripMenuItem(L.T("Floor and wall look"));
        var panel = new MapLookPanel(canvas.Look, context.ToolTip);
        panel.Changed += () => canvas.Invalidate();
        panel.Committed += () => canvas.Look.Save();
        if (item.DropDown is ToolStripDropDownMenu dropDown)
        {
            dropDown.ShowImageMargin = false;
            dropDown.ShowCheckMargin = false;
        }
        item.DropDownItems.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size, Margin = Padding.Empty, Padding = Padding.Empty });
        item.DropDownOpening += (_, _) => panel.Reload();
        return item;
    }

    private void BuildMenu()
    {
        var file = new ToolStripMenuItem(L.T("File"));
        file.DropDownItems.Add(Item(L.T("New map..."), () => NewMap(false), "Ctrl+N"));
        file.DropDownItems.Add(Item(L.T("New empty dungeon..."), () => NewMap(true)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Open..."), OpenMap, "Ctrl+O"));
        openServerMenu.DropDownOpening += (_, _) => FillServerMaps();
        openServerMenu.DropDownItems.Add(new ToolStripMenuItem("...") { Enabled = false });
        file.DropDownItems.Add(openServerMenu);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Save"), () => Save(false), "Ctrl+S"));
        saveAsItem = Item(L.T("Save as..."), () => Save(true));
        file.DropDownItems.Add(saveAsItem);
        backToRoomsItem = Item(L.T("Back to the Room editor"), () => context.OpenRoomEditor?.Invoke(session.Document.Room?.Dungeon ?? ""));
        backToRoomsItem.Visible = false;
        file.DropDownItems.Add(backToRoomsItem);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item(L.T("Show the maps folder"), () => Ui.OpenFolder(this, LauncherPaths.MapsFolder)));

        var edit = new ToolStripMenuItem(L.T("Edit"));
        edit.DropDownOpening += (_, _) =>
        {
            undoItem.Enabled = session.CanUndo;
            redoItem.Enabled = session.CanRedo;
        };
        edit.DropDownItems.Add(undoItem);
        edit.DropDownItems.Add(redoItem);
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(Item(L.T("Duplicate"), () => canvas.DuplicateSelected(), "Ctrl+D"));
        edit.DropDownItems.Add(Item(L.T("Delete"), () => canvas.DeleteSelected(), "Del"));

        var view = new ToolStripMenuItem(L.T("View"));
        view.DropDownItems.Add(Toggle(L.T("Floor"), canvas.ShowFloor, on => canvas.ShowFloor = on));
        view.DropDownItems.Add(Toggle(L.T("Walls"), canvas.ShowWalls, on => canvas.ShowWalls = on));
        view.DropDownItems.Add(Toggle(L.T("Areas and lines"), canvas.ShowAreas, on => canvas.ShowAreas = on));
        view.DropDownItems.Add(Toggle(L.T("Invisible walls"), canvas.ShowCollisions, on => canvas.ShowCollisions = on));
        view.DropDownItems.Add(Toggle(L.T("Gates"), canvas.ShowGates, on => canvas.ShowGates = on));
        view.DropDownItems.Add(Toggle(L.T("Points"), canvas.ShowPoints, on => canvas.ShowPoints = on));
        view.DropDownItems.Add(Toggle(L.T("Enemies"), canvas.ShowUnits, on => canvas.ShowUnits = on));
        view.DropDownItems.Add(Toggle(L.T("Decoration"), canvas.ShowDecor, on => canvas.ShowDecor = on));
        view.DropDownItems.Add(Toggle(L.T("Names"), canvas.ShowLabels, on => canvas.ShowLabels = on));
        ToolStripMenuItem pictures = Toggle(L.T("Game pictures"), canvas.UsePictures && EditorAssets.Current.HasPictures, on => canvas.UsePictures = on);
        pictures.Enabled = EditorAssets.Current.HasPictures;
        if (!pictures.Enabled) pictures.ToolTipText = L.T("The editor-assets folder was not found next to the launcher: shapes and colors are drawn instead of pictures of the game.");
        view.DropDownItems.Add(pictures);
        view.DropDownItems.Add(BuildLookMenu());
        AddAidsMenu(view);
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add(Item(L.T("Fit the map in the window"), () => canvas.FitToMap(), "F"));
        view.DropDownItems.Add(Item(L.T("Zoom in"), () => canvas.ZoomBy(1.25)));
        view.DropDownItems.Add(Item(L.T("Zoom out"), () => canvas.ZoomBy(0.8)));

        var tools = new ToolStripMenuItem(L.T("Tools"));
        checkItem = Item(L.T("Check map..."), CheckMap);
        tools.DropDownItems.Add(checkItem);
        autoRoomsItem = Item(L.T("Set the rooms of the enemies by position..."), AutoSetRooms);
        tools.DropDownItems.Add(autoRoomsItem);
        centerItem = Item(L.T("Center the map on the grid"), CenterMap);
        tools.DropDownItems.Add(centerItem);
        tools.DropDownItems.Add(Item(L.T("Edit the file text..."), EditText));
        tools.DropDownItems.Add(new ToolStripSeparator());
        exportFieldsItem = Item(L.T("Export fields to the clipboard"), ExportFields);
        exportFieldsItem.ToolTipText = L.T("Copies every list of the right side of the editor (unit types, rooms, gates, points, the script and the rest) to the clipboard, to paste into another map with Import fields.");
        tools.DropDownItems.Add(exportFieldsItem);
        importFieldsItem = Item(L.T("Import fields from the clipboard..."), ImportFields);
        importFieldsItem.ToolTipText = L.T("Brings into this map the lists that Export fields copied from another map. You choose which lists, and whether they are added to what this map has or replace it.");
        tools.DropDownItems.Add(importFieldsItem);
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.Add(Item(L.T("Test loadout..."), EditTestLoadout));
        tools.DropDownItems.Add(Item(L.T("Play test"), PlayTest, "F5"));
        tools.DropDownItems.Add(Item(L.T("Stop the test server"), () => MapTestRunner.Stop(context)));
        tools.DropDownItems.Add(new ToolStripSeparator());
        var ai = new ToolStripMenuItem(L.T("Enemy AI editor...")) { Enabled = EnemyAiEditors.Available };
        if (!ai.Enabled) ai.ToolTipText = L.T("The Enemy AI tab of the launcher is not available.");
        ai.Click += (_, _) => EnemyAiEditors.Current?.Edit(this, "", new System.Text.Json.Nodes.JsonObject(), () => { }, () => { });
        tools.DropDownItems.Add(ai);

        var help = new ToolStripMenuItem(L.T("Help"));
        help.DropDownItems.Add(Item(L.T("Help topics..."), () => ShowHelp(0), "F1"));
        help.DropDownItems.Add(new ToolStripSeparator());
        IReadOnlyList<HelpTopic> topics = MapEditorHelp.Topics;
        for (int i = 0; i < topics.Count; i++)
        {
            int index = i;
            help.DropDownItems.Add(Item(L.T(topics[i].Title), () => ShowHelp(index)));
        }

        // The button of the test: saves the map, starts a server that has only this map and opens the game on it.
        var play = new ToolStripMenuItem("\u25B6  " + L.T("Play test") + " (F5)")
        {
            Alignment = ToolStripItemAlignment.Right,
            Tag = EditorRenderer.MainAction,
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 0, 6, 0),
            ShortcutKeys = Keys.F5,
            ShowShortcutKeys = false,
            ToolTipText = L.T("Saves the map, starts a server that has only this map (this PC only, no accounts to make) and opens the game straight on it. After changing the map, save it and type /restart in the game's chat.")
        };
        play.Font = new Font(play.Font, FontStyle.Bold);
        play.Click += (_, _) => PlayTest();
        menu.ShowItemToolTips = true;
        // The names the help finds them by (MapEditorTab.Help.cs).
        file.Name = "file";
        view.Name = "view";
        tools.Name = "tools";
        play.Name = "playtest";

        menu.Items.AddRange(new ToolStripItem[] { file, edit, view, tools, help, play });
    }

    private void ShowHelp(int topic)
    {
        HelpWindow.ShowFor(FindForm() ?? (IWin32Window)this, "map", L.T("Help: Map editor"), MapEditorHelp.Topics, topic);
    }

    private void FillServerMaps()
    {
        openServerMenu.DropDownItems.Clear();
        List<string> maps = DungeonCatalogFile.AvailableMaps();
        if (maps.Count == 0)
        {
            openServerMenu.DropDownItems.Add(new ToolStripMenuItem(L.T("(no maps found)")) { Enabled = false });
            return;
        }
        foreach (string map in maps)
        {
            string path = Path.Combine(LauncherPaths.MapsFolder, map + ".json");
            openServerMenu.DropDownItems.Add(Item(map, () => OpenPath(path)));
        }
    }
}
