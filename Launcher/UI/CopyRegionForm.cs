using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.UI;

// "Copy from a map...": pick a map of a fixed dungeon and one of its areas (a room), the type the new room will have, and the room is made from it
// (MapRegionCopier): the shape and the enemies of the area, with the unit types the dungeon lacks copied into its settings after a question.
// The caller opens the room editor on the result.
internal sealed class CopyRegionForm : Form
{
    private readonly string dungeon;
    private readonly RoomLimits limits;
    private readonly ThemedComboBox mapBox;
    private readonly DataGridView grid;
    private readonly ThemedComboBox typeBox;
    private readonly Label message;
    private readonly List<ProceduralDungeonMaker.Look> maps;
    private List<MapArea> areas = new List<MapArea>();

    public RoomModel? Result { get; private set; }

    public CopyRegionForm(string dungeon, RoomLimits limits)
    {
        this.dungeon = dungeon;
        this.limits = limits;
        Text = L.T("Copy a room from a map");
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(640, 460);
        ClientSize = new Size(720, 520);
        ShowInTaskbar = false;

        maps = ProceduralDungeonMaker.Looks();
        mapBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
        foreach (ProceduralDungeonMaker.Look map in maps) mapBox.Items.Add(map.Name + "  (" + map.Map + ")");
        typeBox = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        foreach (RoomType type in Enum.GetValues(typeof(RoomType))) typeBox.Items.Add(ProceduralRules.FolderName(type));
        typeBox.SelectedIndex = 1;
        message = Ui.Wrapping(L.T("An area of the map becomes a room: the tiles of the floor inside it are the shape (a room is at most 6 x 6 tiles), the enemies inside it are placed, and a door goes in the middle of each side. The room editor opens on it to move the doors and fix the rest."), 660, gray: true);
        message.Dock = DockStyle.Bottom;
        message.Height = 70;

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
        ThemedButton cancel = Ui.Button(L.T("Cancel"), (_, _) => DialogResult = DialogResult.Cancel);
        var top = Ui.WrapFlow(Ui.Text(L.T("Map:")), mapBox, Ui.Text(L.T("Type of the new room:")), typeBox);
        top.Dock = DockStyle.Top;
        top.Padding = new Padding(4);
        var buttons = Ui.Flow(ok, cancel);
        buttons.Dock = DockStyle.Bottom;
        buttons.FlowDirection = FlowDirection.RightToLeft;
        buttons.Height = 46;

        Controls.Add(Ui.Framed(grid));
        Controls.Add(message);
        Controls.Add(buttons);
        Controls.Add(top);
        CancelButton = cancel;
        Theme.AttachWindow(this);
        if (mapBox.Items.Count > 0) mapBox.SelectedIndex = 0;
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
        if (grid.CurrentRow == null || grid.CurrentRow.Index >= areas.Count || mapBox.SelectedIndex < 0) return;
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
            Ui.ShowError(this, e.Message);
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
            if (!Ui.Confirm(this, L.F("The enemies of this area use {0} unit type(s) the dungeon does not have yet: {1}.\n\nCopy them from the map into the settings of the dungeon (_dungeon.json)?", missing.Count, names))) return;
            foreach ((string name, JsonNode? type_) in missing) known[name] = type_?.DeepClone();
            settings["types"] = known;
            try
            {
                DungeonSettingsFile.Write(dungeon, settings, bom);
            }
            catch (Exception e)
            {
                Ui.ShowError(this, L.F("Could not save {0}:\n{1}", DungeonSettingsFile.FileName, e.Message));
                return;
            }
        }
        Result = model;
        DialogResult = DialogResult.OK;
    }

    private static string Slug(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in name.ToLowerInvariant()) text.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');
        string slug = text.ToString().Trim('_');
        return slug.Length > 0 ? slug : "room";
    }
}
