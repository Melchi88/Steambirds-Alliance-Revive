using System.Text;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The full preview of a procedural dungeon, as a panel inside a tab (Server > Procedural and Room editor > Preview): a layout made by the same generator the
// server runs, with the seed in a box. At the left the list of rooms in checkpoint order (number, type, where it hangs, the room file, size, gate); in the
// middle the layout drawn tile by tile (rooms by type, the numbers of the checkpoints, corridors and loops highlighted, the gates, the main route) or, in the
// other tab, the real map as the editor draws it; below, the numbers of the generation and its warnings. "Play test this layout" saves the map in
// server\maptest\layouts and opens the game on it (the same test server as the map editor's Play test); "Use this seed" gives the seed to the row of the
// Server table that opened the preview (only there).
internal sealed class ProceduralPreviewPanel : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedTextBox seedBox;
    private readonly ThemedButton useButton;
    private readonly ThemedButton playButton;
    private readonly ThemedButton roomEditorButton;
    private readonly ProceduralLayoutView view;
    private readonly DataGridView roomGrid;
    private readonly ZoomPictureBox mapPicture;
    private readonly ThemedTabControl tabs;
    private readonly Label stats;
    private string folder = "";
    private Action<ulong>? useSeed;
    private ProceduralPreview.Result? current;
    private Bitmap? mapBitmap;
    private bool mapStale = true;
    private bool selecting;
    private bool testing;

    public ProceduralPreviewPanel(LauncherContext context, bool withRoomEditorLink)
    {
        this.context = context;

        // ---------------------------------------------------------------- toolbar
        seedBox = new ThemedTextBox { Width = 130, Text = "0" };
        seedBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            GenerateFromBox();
        };
        useButton = Ui.Button(L.T("Use this seed"), (_, _) => UseThisSeed());
        useButton.Enabled = false;
        context.ToolTip.SetToolTip(useButton, L.T("Writes this seed into the table of Maps and dungeons, on the dungeon this preview was opened from, so it always plays this layout. Save there to keep it."));
        playButton = Ui.Primary(L.T("Play test this layout"), (_, _) => PlayTest());
        ThemedButton fit = Ui.Button(L.T("Fit"), (_, _) => { view!.ResetView(); mapPicture!.ResetView(); });
        var seedLabel = Ui.Note(L.T("Seed:"));
        seedLabel.Margin = new Padding(3, 8, 3, 3);
        roomEditorButton = Ui.Button(L.T("Open in the Room editor"), (_, _) => context.OpenRoomEditor?.Invoke(folder));
        roomEditorButton.Visible = false;
        FlowLayoutPanel toolbar = Ui.WrapFlow(seedLabel, seedBox, Ui.Button(L.T("Generate"), (_, _) => GenerateFromBox()),
            Ui.Button(L.T("Reroll"), (_, _) => Generate(0)), useButton, playButton, fit, roomEditorButton,
            Ui.Help(L.T("% Restart **Seed 0** makes a random layout. The same seed, rooms and settings always make the same layout, here and in the game.\n% Eye Click a room, in the list or in the drawing, to see it in both.\n% Info The mouse wheel zooms, dragging moves the drawing (or the map), a double-click fits it again. The **Map** tab shows the real map as the editor draws it.\n% Play **Play test this layout** saves it in `server\\maptest\\layouts` and opens the game on it; afterwards the dungeon plays whatever the Seed of the table says."),
                L.T("Preview of a procedural dungeon")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(4, 4, 4, 4);
        if (withRoomEditorLink)
        {
            // The link exists only once CREATE has been opened (the Room editor is not built before).
            void Show() => roomEditorButton.Visible = context.CreateLoaded;
            Show();
            context.CreateLoadedChanged += Show;
            Disposed += (_, _) => context.CreateLoadedChanged -= Show;
        }

        // ---------------------------------------------------------------- rooms
        roomGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "label", HeaderText = L.T("Room"), Width = 50 });
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "type", HeaderText = L.T("Type"), Width = 66 });
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "role", HeaderText = L.T("Where"), Width = 108 });
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "file", HeaderText = L.T("Room file"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 70 });
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "tiles", HeaderText = L.T("Tiles"), Width = 48 });
        roomGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "gate", HeaderText = L.T("Gate"), Width = 44 });
        roomGrid.SelectionChanged += (_, _) =>
        {
            if (selecting || roomGrid.CurrentRow?.Tag is not int index) return;
            selecting = true;
            view!.Selected = index;
            selecting = false;
        };

        // ---------------------------------------------------------------- views
        view = new ProceduralLayoutView { Dock = DockStyle.Fill };
        view.Describe = DescribeRoom;
        view.RoomClicked += index =>
        {
            if (selecting) return;
            selecting = true;
            foreach (DataGridViewRow row in roomGrid.Rows)
            {
                if (row.Tag is not int i || i != index) continue;
                roomGrid.CurrentCell = row.Cells["label"];
                break;
            }
            selecting = false;
        };
        mapPicture = new ZoomPictureBox { Dock = DockStyle.Fill };
        var layoutPage = new TabPage(L.T("Layout")) { Padding = new Padding(0, 8, 0, 0) };
        layoutPage.Controls.Add(view);
        var mapPage = new TabPage(L.T("Map")) { Padding = new Padding(0, 8, 0, 0) };
        mapPage.Controls.Add(mapPicture);
        tabs = new ThemedTabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(layoutPage);
        tabs.TabPages.Add(mapPage);
        tabs.SelectedIndexChanged += (_, _) => ShowMapIfNeeded();
        mapPicture.SizeChanged += (_, _) => mapStale = true;

        // ---------------------------------------------------------------- stats
        stats = Ui.Wrapping("", 1200, gray: true);
        stats.Dock = DockStyle.Bottom;
        stats.Padding = new Padding(6, 4, 6, 6);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 430f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        content.Controls.Add(Ui.Framed(roomGrid), 0, 0);
        content.Controls.Add(tabs, 1, 0);

        Controls.Add(content);
        Controls.Add(stats);
        Controls.Add(toolbar);
        Disposed += (_, _) =>
        {
            mapPicture.Image = null;
            mapBitmap?.Dispose();
            mapBitmap = null;
        };
    }

    // The dungeon to draw. `seed` starts the box; `onUseSeed` (null: no "Use this seed") gives a seed back to the table that opened the preview.
    public void SetDungeon(string folderName, ulong seed, Action<ulong>? onUseSeed)
    {
        folder = folderName;
        useSeed = onUseSeed;
        useButton.Visible = onUseSeed != null;
        current = null;
        Generate(seed);
    }

    // The same dungeon and seed again (a room or a setting changed).
    public void Redraw()
    {
        if (folder.Length == 0) return;
        ulong.TryParse(seedBox.Text, out ulong seed);
        Generate(seed);
    }

    public string Folder => folder;

    // ------------------------------------------------------------------ generation

    private void GenerateFromBox()
    {
        string text = seedBox.Text.Trim();
        if (text.Length == 0) text = "0";
        if (!long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long number) || number < 0)
        {
            Ui.SetStatus(stats, L.T("The seed must be a whole number, 0 or more."), TextRole.Bad);
            return;
        }
        Generate((ulong)number);
    }

    private void Generate(ulong seed)
    {
        if (folder.Length == 0) return;
        UseWaitCursor = true;
        try
        {
            current = ProceduralPreview.Generate(folder, seed);
        }
        finally
        {
            UseWaitCursor = false;
        }

        mapStale = true;
        if (!current.Ok || current.Layout == null)
        {
            view.SetLayout(null);
            roomGrid.Rows.Clear();
            mapPicture.Image = null;
            seedBox.Text = seed.ToString();
            Ui.SetStatus(stats, folder + ": " + current.Error, TextRole.Bad);
            useButton.Enabled = false;
            playButton.Enabled = false;
            return;
        }

        seedBox.Text = current.Seed.ToString();
        useButton.Enabled = useSeed != null;
        playButton.Enabled = true;
        view.SetLayout(current.Layout);
        FillRooms(current.Layout);
        ShowStats(current);
        ShowMapIfNeeded();
    }

    private void FillRooms(GeneratedLayout layout)
    {
        selecting = true;
        roomGrid.Rows.Clear();
        foreach (int index in layout.Labels.Order)
        {
            RoomRole role = layout.Roles[index];
            PlacedRoom placed = layout.Builder.Rooms[index];
            string where = role.RouteIndex >= 0
                ? (role.RouteIndex == 0 ? L.T("start") : role.RouteIndex == layout.RouteLength - 1 ? L.T("end of the route") : L.T("route"))
                : L.F("branch of {0}, {1}", role.BranchAt, SideText(layout.Labels.Side[index]));
            int row = roomGrid.Rows.Add(layout.Labels.Label[index], TypeName(role.Type), where, placed.Room.Name.Length > 0 ? placed.Room.Name : placed.Room.Id,
                placed.Room.TilesA + " x " + placed.Room.TilesB, index < layout.Gated.Count && layout.Gated[index] ? "#" : "");
            roomGrid.Rows[row].Tag = index;
        }
        roomGrid.ClearSelection();
        selecting = false;
    }

    private static string TypeName(RoomType type) => type switch
    {
        RoomType.Start => L.T("Start"),
        RoomType.Common => L.T("Common"),
        RoomType.Loot => L.T("Loot"),
        RoomType.Miniboss => L.T("Miniboss"),
        RoomType.Boss => L.T("Boss"),
        _ => L.T("Trophy")
    };

    private static string SideText(string side) => side switch
    {
        "left" => L.T("left"),
        "right" => L.T("right"),
        "behind" => L.T("behind"),
        _ => L.T("ahead")
    };

    private string DescribeRoom(int index)
    {
        if (current?.Layout is not GeneratedLayout layout || index < 0 || index >= layout.Builder.Rooms.Count) return "";
        PlacedRoom placed = layout.Builder.Rooms[index];
        RoomRole role = layout.Roles[index];
        string text = L.F("Room {0}: {1}", layout.Labels.Label[index], TypeName(role.Type)) + "\n" + (placed.Room.Name.Length > 0 ? placed.Room.Name : placed.Room.Id) +
            " (" + placed.Room.TilesA + " x " + placed.Room.TilesB + ")";
        if (index < layout.Gated.Count && layout.Gated[index]) text += "\n" + L.T("Its entrance has a gate.");
        return text;
    }

    private void ShowStats(ProceduralPreview.Result result)
    {
        GeneratedLayout layout = result.Layout!;
        var text = new StringBuilder(result.Summary);
        int gated = layout.Gated.Count(g => g);
        text.Append('\n').Append(L.F("{0} checkpoints (one per room), {1} gated entrance(s), the route is {2} room(s) long, the map file is {3} KB.",
            layout.Builder.Rooms.Count, gated, layout.RouteLength, Math.Max(1, result.Text.Length / 1024)));
        foreach (string warning in result.Warnings.Take(6)) text.Append('\n').Append(L.T("Warning:")).Append(' ').Append(warning);
        if (result.Warnings.Count > 6) text.Append('\n').Append(L.F("... and {0} more warning(s).", result.Warnings.Count - 6));
        Ui.SetStatus(stats, text.ToString(), result.Warnings.Count > 0 ? TextRole.Warn : TextRole.Muted);
    }

    // The real map, drawn like the Maps page and the editor do, only when its tab is open.
    private void ShowMapIfNeeded()
    {
        if (tabs.SelectedIndex != 1 || !mapStale || current?.Ok != true) return;
        // drawn twice as big as the tab, so zooming in stays sharp
        int width = Math.Min(3200, Math.Max(640, mapPicture.Width * 2)), height = Math.Min(2400, Math.Max(480, mapPicture.Height * 2));
        try
        {
            MapThumbnail.Result drawn = MapThumbnail.Render(MapDocument.Parse(current.Text), width, height);
            mapPicture.Image = null;
            mapBitmap?.Dispose();
            mapBitmap = drawn.Picture;
            mapPicture.Image = mapBitmap;
            mapStale = false;
        }
        catch (Exception e)
        {
            mapPicture.Image = null;
            Ui.SetStatus(stats, L.F("The map could not be drawn ({0}).", e.Message), TextRole.Bad);
        }
    }

    // ------------------------------------------------------------------ buttons

    private void UseThisSeed()
    {
        if (current?.Ok != true || useSeed == null) return;
        useSeed(current.Seed);
        Ui.SetStatus(stats, L.F("Seed {0} is in the table of the Maps page. Save there to keep it.", current.Seed), TextRole.Good);
    }

    // The map is saved in the private folder of tests and the game is opened on it: the same test server as the editor's Play test.
    private async void PlayTest()
    {
        if (testing || current?.Ok != true) return;
        testing = true;
        try
        {
            string directory = Path.Combine(LauncherPaths.ServerFolder, "maptest", "layouts");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, folder + "_" + current.Seed + ".json");
            File.WriteAllText(path, current.Text, new UTF8Encoding(false));
            Ui.SetStatus(stats, L.T("Starting the test server and the game..."), TextRole.Muted);
            bool opened = await MapTestRunner.RunAsync(context, FindForm() ?? (IWin32Window)this, path);
            Ui.SetStatus(stats, opened
                ? L.F("The game is on this layout (seed {0}). Type /restart in the game's chat to play it again.", current.Seed)
                : L.T("The test did not start."), opened ? TextRole.Good : TextRole.Warn);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }
}
