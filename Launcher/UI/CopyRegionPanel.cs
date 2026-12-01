using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// "Copy from a map..." of the Room editor, inside the Rooms tab (no window): pick a map of a fixed dungeon and one of its areas (a room), the type the new room
// will have, and the room is made from it (MapRegionCopier): the shape and the enemies of the area, with the unit types the dungeon lacks copied into its
// settings (_dungeonassets.json) after a question. The Rooms tab opens the result for the details.
internal sealed class CopyRegionPanel : UserControl
{
    private string dungeon = "";
    private RoomLimits limits = new RoomLimits();
    private readonly ThemedComboBox mapBox;
    private readonly DataGridView grid;
    private readonly ThemedComboBox typeBox;
    private readonly Label message;
    private readonly List<ProceduralDungeonMaker.Look> maps;
    private List<MapArea> areas = new List<MapArea>();

    // The room that was copied (the caller opens it) and the cancel button.
    public event Action<RoomModel>? Copied;
    public event Action? Cancelled;

    public CopyRegionPanel()
    {
        maps = ProceduralDungeonMaker.Looks();
        mapBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
        foreach (ProceduralDungeonMaker.Look map in maps) mapBox.Items.Add(map.Name + "  (" + map.Map + ")");
        typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeBox.Items.Add(ProceduralRules.FolderName(type));
        typeBox.SelectedIndex = (int)RoomType.Common;
        message = Ui.Wrapping(L.T("An area of the map becomes a room: the tiles of the floor inside it are the shape (a room is at most 6 x 6 tiles), the enemies inside it are placed, and a door goes in the middle of each side. Open the room afterwards to move the doors and fix the rest."), 900, gray: true);

        grid = new DataGridView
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
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "area", HeaderText = L.T("Area"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "size", HeaderText = L.T("Tiles"), Width = 80 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "enemies", HeaderText = L.T("Enemies"), Width = 80 });
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Make(); };
        mapBox.SelectedIndexChanged += (_, _) => FillAreas();

        ThemedButton ok = Ui.Primary(L.T("Copy"), (_, _) => Make());
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => Cancelled?.Invoke());
        var top = Ui.WrapFlow(Ui.Text(L.T("Map:")), mapBox, Ui.Text(L.T("Type of the new room:")), typeBox, ok, cancel);
        top.Dock = DockStyle.Top;
        message.Dock = DockStyle.Bottom;
        message.Height = 48;
        var framed = Ui.Framed(grid);
        framed.Dock = DockStyle.Fill;

        var card = new Card { Title = L.T("Copy a room from a map"), Dock = DockStyle.Fill, Margin = Padding.Empty };
        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(framed);
        body.Controls.Add(message);
        body.Controls.Add(top);
        card.Controls.Add(body);
        Controls.Add(card);
        Height = 320;
        if (mapBox.Items.Count > 0) mapBox.SelectedIndex = 0;
    }

    // Starts a copy into this dungeon.
    public void Begin(string dungeonFolder, RoomLimits roomLimits)
    {
        dungeon = dungeonFolder;
        limits = roomLimits;
        FillAreas();
        Ui.SetStatus(message, L.T("An area of the map becomes a room: the tiles of the floor inside it are the shape (a room is at most 6 x 6 tiles), the enemies inside it are placed, and a door goes in the middle of each side. Open the room afterwards to move the doors and fix the rest."), TextRole.Muted);
    }

    private void FillAreas()
    {
        grid.Rows.Clear();
        areas = mapBox.SelectedIndex >= 0 ? MapRegionCopier.Areas(maps[mapBox.SelectedIndex].Map) : new List<MapArea>();
        foreach (MapArea area in areas)
        {
            int wide = (int)Math.Max(1, Math.Round((area.MaxU - area.MinU) / 12.0)), tall = (int)Math.Max(1, Math.Round((area.MaxV - area.MinV) / 12.0));
            int index = grid.Rows.Add(area.Name, wide + " x " + tall, area.Enemies);
            if (wide > limits.MaxRoomTiles || tall > limits.MaxRoomTiles) grid.Rows[index].DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Muted);
        }
    }

    private void Make()
    {
        if (dungeon.Length == 0 || grid.CurrentRow == null || grid.CurrentRow.Index >= areas.Count || mapBox.SelectedIndex < 0) return;
        MapArea area = areas[grid.CurrentRow.Index];
        string map = maps[mapBox.SelectedIndex].Map;
        if (!ProceduralRules.TryParseType(typeBox.SelectedItem as string, out RoomType type)) return;

        JsonObject settings;
        bool bom;
        try
        {
            settings = DungeonSettingsFile.Read(dungeon, out bom);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
            return;
        }
        JsonObject known = settings["types"] as JsonObject ?? new JsonObject();
        string directory = Path.Combine(LauncherPaths.ProceduralFolder, dungeon, ProceduralRules.FolderName(type));
        string id = ProceduralRules.FolderName(type) + "_" + Slug(area.Name);
        for (int n = 2; File.Exists(Path.Combine(directory, id + ".json")); n++) id = ProceduralRules.FolderName(type) + "_" + Slug(area.Name) + n;

        RoomModel? model = MapRegionCopier.Copy(map, area, type, id, known, limits, out JsonObject missing, out string error);
        if (model == null)
        {
            Ui.SetStatus(message, error, TextRole.Bad);
            return;
        }
        if (missing.Count > 0)
        {
            string names = string.Join(", ", missing.Select(p => p.Key));
            if (!Ui.Confirm(FindForm(), L.F("The enemies of this area use {0} unit type(s) the dungeon does not have yet: {1}.\n\nCopy them from the map into the settings of the dungeon (_dungeonassets.json)?", missing.Count, names))) return;
            foreach ((string name, JsonNode? type_) in missing) known[name] = type_?.DeepClone();
            settings["types"] = known;
            try
            {
                // only the creator's file: a type that came from a map has its AI of the game's, and the host's file is the host's
                DungeonSettingsFile.WriteAssets(dungeon, settings, bom);
            }
            catch (Exception e)
            {
                Ui.ShowError(FindForm(), L.F("Could not save {0}:\n{1}", DungeonSettingsFile.AssetsFileName, e.Message));
                return;
            }
        }
        Copied?.Invoke(model);
    }

    private static string Slug(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in name.ToLowerInvariant()) text.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');
        string slug = text.ToString().Trim('_');
        return slug.Length > 0 ? slug : "room";
    }
}
