using System.Text;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// The full preview of a procedural dungeon (Server > Maps and dungeons, "Preview..."): a layout made by the same generator the server
// runs, with the seed in a box. At the left the list of rooms in checkpoint order (number, type, where it hangs, the room file, size,
// gate); in the middle the layout drawn tile by tile (rooms by type, the numbers of the checkpoints, corridors and loops highlighted,
// the gates, the main route) or, in the other tab, the real map as the editor draws it; below, the numbers of the generation and its
// warnings. "Play test this layout" saves the map in server\maptest\layouts and opens the game on it (the same test server as the map
// editor's Play test), "Use this seed" gives the seed to the row of the table and "Generator settings..." edits the _dungeon.json.
internal sealed class ProceduralPreviewForm : Form
{
    private readonly LauncherContext context;
    private readonly string folder;
    private readonly Action<ulong>? useSeed;
    private readonly ThemedTextBox seedBox;
    private readonly ThemedButton useButton;
    private readonly ThemedButton playButton;
    private readonly ProceduralLayoutView view;
    private readonly DataGridView roomGrid;
    private readonly ZoomPictureBox mapPicture;
    private readonly ThemedTabControl tabs;
    private readonly Label stats;
    private ProceduralPreview.Result? current;
    private Bitmap? mapBitmap;
    private bool mapStale = true;
    private bool selecting;
    private bool testing;

    public ProceduralPreviewForm(LauncherContext context, string folder, ulong seed, Action<ulong>? useSeed)
    {
        this.context = context;
        this.folder = folder;
        this.useSeed = useSeed;

        Text = L.F("Preview of the procedural dungeon: {0}", folder);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(1000, 640);
        ClientSize = new Size(1280, 820);
        ShowInTaskbar = false;

        // ---------------------------------------------------------------- toolbar
        seedBox = new ThemedTextBox { Width = 130, Text = seed.ToString() };
        seedBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            GenerateFromBox();
        };
        useButton = Ui.Button(L.T("Use this seed"), (_, _) => UseThisSeed());
        useButton.Enabled = useSeed != null;
        playButton = Ui.Primary(L.T("Play test this layout"), (_, _) => PlayTest());
        ThemedButton settings = Ui.Button(L.T("Generator settings..."), (_, _) => OpenSettings());
        ThemedButton rooms = Ui.Button(L.T("Rooms..."), (_, _) => OpenRooms());
        ThemedButton fit = Ui.Button(L.T("Fit"), (_, _) => { view!.ResetView(); mapPicture!.ResetView(); });
        var seedLabel = Ui.Note(L.T("Seed:"));
        seedLabel.Margin = new Padding(3, 8, 3, 3);
        FlowLayoutPanel toolbar = Ui.WrapFlow(seedLabel, seedBox, Ui.Button(L.T("Generate"), (_, _) => GenerateFromBox()),
            Ui.Button(L.T("Reroll"), (_, _) => Generate(0)), useButton, playButton, settings, rooms, fit,
            Ui.Help(L.T("Seed 0 makes a random layout. The same seed, rooms and settings always make the same layout, here and in the game. Click a room, in the list or in the drawing, to see it in both. The mouse wheel zooms, dragging moves the drawing (or the map) and a double-click fits it to the window again. The Map tab shows the real map as the editor draws it. Play test this layout saves it in server\\maptest\\layouts and opens the game on it: when you are done, the dungeon plays whatever the Seed of the table says."),
                L.T("Preview of a procedural dungeon")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(4, 4, 4, 4);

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
        Theme.AttachWindow(this);
        Shown += (_, _) => Generate(seed);
        FormClosed += (_, _) =>
        {
            mapPicture.Image = null;
            mapBitmap?.Dispose();
            mapBitmap = null;
        };
    }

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

    // The rooms of the dungeon (the list and the room editor); the layout is made again when one changed.
    private void OpenRooms()
    {
        using var form = new RoomSheetForm(folder, context);
        form.ShowDialog(this);
        if (form.Changed && ulong.TryParse(seedBox.Text, out ulong seed)) Generate(seed);
    }

    private void OpenSettings()
    {
        try
        {
            using var form = new DungeonSettingsForm(folder);
            if (form.ShowDialog(this) != DialogResult.OK) return;
        }
        catch (Exception e)
        {
            Ui.ShowError(this, e.Message);
            return;
        }
        if (ulong.TryParse(seedBox.Text, out ulong seed)) Generate(seed);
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
            bool opened = await MapTestRunner.RunAsync(context, this, path);
            Ui.SetStatus(stats, opened
                ? L.F("The game is on this layout (seed {0}). Type /restart in the game's chat to play it again.", current.Seed)
                : L.T("The test did not start."), opened ? TextRole.Good : TextRole.Warn);
        }
        catch (Exception e)
        {
            Ui.ShowError(this, L.F("Could not start the test: {0}", e.Message));
        }
        finally
        {
            testing = false;
        }
    }
}
