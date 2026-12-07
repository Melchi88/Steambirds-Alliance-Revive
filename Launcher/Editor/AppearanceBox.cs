using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The Appearance part of the Map tab. One decision and one list:
//
//   - the terrain (a card; click it to pick another in a table): it gives the map its color palette, its walls, its light and fog and
//     the floor pieces of its ground at once. Palette and walls are only shown here, because the terrain decides them;
//   - the floor pieces: which pieces the floor is drawn with and how often each one comes up, to keep the busy pieces from showing
//     everywhere.
//
// Picking a terrain is one undo step (Ctrl+Z gives the map its old terrain back).
internal sealed class AppearanceBox : Panel
{
    private readonly TerrainCard card;
    private readonly NumberBox territoryBox;
    private readonly Label territoryCaption;
    private readonly Label worldNotice;
    private readonly ThemedButton worldButton;
    private readonly Label wallNotice;
    private readonly ThemedComboBox clientTerrain;
    private readonly List<string> clientNames = new List<string>();
    private readonly FloorPieceList list;
    private readonly Label listHint;
    private readonly ThemedButton choosePieces;
    private readonly ThemedButton gameWeights;
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
    private MapDocument? document;
    private bool loading;

    public AppearanceBox()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(300, 0);

        card = new TerrainCard { Dock = DockStyle.Top };
        card.Activated += PickTerrain;

        territoryCaption = Ui.Text(L.T("Territory"));
        territoryBox = new NumberBox { Minimum = 0, Maximum = 255, DecimalPlaces = 0, Width = 110, Margin = new Padding(3, 2, 3, 2) };
        territoryBox.ValueChanged += (_, _) => CommitTerritoryNumber();

        worldNotice = Ui.Wrapping("", 400, true);
        worldButton = Ui.Button(L.T("Use the list below instead"), (_, _) => DropWorldFloor());
        wallNotice = Ui.Wrapping("", 400, true);

        clientTerrain = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(3, 2, 3, 2), DropDownWidth = 420 };
        clientTerrain.SelectionChangeCommitted += (_, _) => CommitClientTerrain();

        list = new FloorPieceList { Dock = DockStyle.Top };
        list.EditStarted += () => Changing?.Invoke();
        list.Edited += FrequencyEdited;

        listHint = Ui.Wrapping("", 400, true);
        choosePieces = Ui.Button(L.T("Add or remove pieces..."), (_, _) => ChoosePieces());
        gameWeights = Ui.Button(L.T("Game frequencies"), (_, _) => UseGameWeights());

        tip.SetToolTip(card, L.T("The terrain of the map: its color palette, its walls, its light and fog, and the ground of its floor. Click to pick another one: the map takes it at once, and Ctrl+Z gives the old one back."));
        tip.SetToolTip(clientTerrain, L.T("The terrain of the client (ClientMapInfo): the music and the sky of the map. Picking a terrain above sets it when that terrain belongs to one place of the game."));
        tip.SetToolTip(choosePieces, L.T("Pick floor pieces from any ground of the game: the ones ticked are used, the others are switched off."));
        tip.SetToolTip(gameWeights, L.T("Puts the pieces and their frequencies back to what the game gives the ground of this terrain (the open world uses the same)."));
        tip.SetToolTip(worldButton, L.T("Removes the open-world ground from the file, so the pieces below are the ones the floor uses."));

        var layout = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void Full(Control control, Padding margin)
        {
            control.Margin = margin;
            control.Dock = DockStyle.Fill;
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        void Pair(Label caption, Control field)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            caption.Anchor = AnchorStyles.Left;
            caption.Margin = new Padding(3, 3, 8, 3);
            layout.Controls.Add(caption, 0, row);
            layout.Controls.Add(field, 1, row);
        }

        Full(card, new Padding(3, 3, 3, 4));
        Pair(territoryCaption, territoryBox);
        Full(worldNotice, new Padding(3, 2, 3, 0));
        Full(worldButton, new Padding(3, 2, 3, 4));
        worldButton.Dock = DockStyle.None;
        worldButton.Anchor = AnchorStyles.Left;
        Full(wallNotice, new Padding(3, 0, 3, 4));
        Pair(Ui.Text(L.T("Music and sky")), clientTerrain);

        Label floorTitle = Ui.Bold(L.T("Floor pieces"));
        Full(floorTitle, new Padding(3, 12, 3, 0));
        Full(listHint, new Padding(3, 0, 3, 2));
        Full(list, new Padding(3, 0, 3, 0));
        FlowLayoutPanel buttons = Ui.WrapFlow(choosePieces, gameWeights);
        Full(buttons, new Padding(0, 2, 3, 2));

        Controls.Add(layout);
    }

    // The user is about to change the map: make the undo point.
    public event Action? Changing;

    // The map changed (the document is already written): redraw and mark it as not saved.
    public event Action? Changed;

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ showing the map's values

    public void Show(MapDocument? current)
    {
        document = current;
        loading = true;
        try
        {
            bool has = current != null;
            card.Enabled = has && TerrainCatalog.HasGameData;
            if (current == null)
            {
                card.Show(null, 0, Array.Empty<string>());
                list.SetRows(new List<FloorPieceRow>());
                return;
            }

            bool game = TerrainCatalog.HasGameData;
            card.Visible = game;
            territoryCaption.Visible = !game;
            territoryBox.Visible = !game;
            territoryBox.Value = Math.Clamp(current.Territory, 0, 255);

            int territory = current.Territory;
            string[] custom = CustomWalls(current);
            card.Show(TerrainCatalog.RowOf(territory), territory, custom);

            // A world floor in the file (an older map) wins over the pieces on the server: say so, and offer to drop it.
            string world = Json.Str(current.FloorJson, "worldTile").Trim();
            worldNotice.Visible = worldButton.Visible = world.Length > 0;
            if (world.Length > 0)
                worldNotice.Text = L.F("This map still uses the open-world ground '{0}': the game picks its pieces by its own frequencies and scatters rocks and trees over it, and the list below is not used.", world);

            wallNotice.Visible = custom.Length > 0;
            if (custom.Length > 0)
                wallNotice.Text = L.F("The file mixes in the walls of other terrains ({0}). Picking a terrain puts its own walls back.", string.Join(", ", custom));

            FillClientTerrains(current.Terrain);
            FillPieces(current);
        }
        finally
        {
            loading = false;
        }
    }

    private static string[] CustomWalls(MapDocument current)
    {
        var tags = new List<string>();
        foreach (int id in Json.Ints(current.FloorJson["wallSets"]))
        {
            string tag = WorldFloors.ForTerritory(id)?.WallTag ?? "";
            if (tag.Length > 0 && !tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) tags.Add(tag);
        }
        return tags.ToArray();
    }

    private void FillClientTerrains(string current)
    {
        clientNames.Clear();
        clientTerrain.BeginUpdate();
        clientTerrain.Items.Clear();
        foreach (string name in TerrainCatalog.ClientTerrainNames())
        {
            clientNames.Add(name);
            clientTerrain.Items.Add(TerrainCatalog.ClientTerrainLabel(name));
        }
        // A terrain the game does not list still shows, so the file's value is not lost.
        if (current.Length > 0 && !clientNames.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            clientNames.Add(current);
            clientTerrain.Items.Add(current);
        }
        clientTerrain.EndUpdate();
        int at = clientNames.FindIndex(n => n.Equals(current, StringComparison.OrdinalIgnoreCase));
        clientTerrain.SelectedIndex = at;
    }

    private void FillPieces(MapDocument current)
    {
        bool weights = FloorPieceSettings.HasWeights(current.Root);
        List<FloorPieceRow> rows = FloorPieceSettings.Read(current.Root);
        list.PatternOnly = !weights;
        list.SetRows(rows);
        UpdateHint(weights, rows);

        GameConfigHasFloor(current, out bool ownFloor);
        gameWeights.Enabled = ownFloor;
    }

    private static void GameConfigHasFloor(MapDocument current, out bool ownFloor) =>
        ownFloor = FloorPieceSettings.OwnPieces(current.Territory).Count > 0;

    private void UpdateHint(bool weights, List<FloorPieceRow> rows)
    {
        if (rows.Count == 0)
            listHint.Text = L.T("The map draws no floor pieces: it is drawn with flat colors.");
        else if (!weights)
            listHint.Text = L.T("Drag a bar to set how often a piece comes up. Until you do, the pieces repeat in a fixed pattern and each one gets the same share of the floor.");
        else
            listHint.Text = L.T("Drag a bar to set how often a piece comes up; the share is out of all the pieces that are on. Click a picture to switch the piece off or on.");
    }

    // ------------------------------------------------------------------ the terrain

    private void PickTerrain()
    {
        if (document == null || !TerrainCatalog.HasGameData) return;
        using var picker = new TerrainPickerForm(document.Territory);
        if (picker.ShowDialog(FindForm()) != DialogResult.OK || picker.Chosen == null) return;

        Changing?.Invoke();
        TerrainCatalog.Apply(document, picker.Chosen);
        Show(document);
        Changed?.Invoke();
    }

    private void CommitTerritoryNumber()
    {
        if (loading || document == null) return;
        int number = (int)territoryBox.Value;
        if (number == document.Territory) return;
        Changing?.Invoke();
        document.Territory = number;
        Changed?.Invoke();
    }

    private void CommitClientTerrain()
    {
        if (loading || document == null) return;
        int index = clientTerrain.SelectedIndex;
        if (index < 0 || index >= clientNames.Count) return;
        string name = clientNames[index];
        if (name.Equals(document.Terrain, StringComparison.OrdinalIgnoreCase)) return;
        Changing?.Invoke();
        document.Terrain = name;
        Changed?.Invoke();
    }

    private void DropWorldFloor()
    {
        if (document == null) return;
        Changing?.Invoke();
        JsonObject floor = document.FloorJson;
        floor.Remove("worldTile");
        floor.Remove("scatterChance");
        floor.Remove("scatterSeed");
        Show(document);
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ the floor pieces

    private void FrequencyEdited()
    {
        if (document == null || loading) return;
        FloorPieceSettings.Write(document.Root, list.Rows);
        UpdateHint(true, list.Rows.ToList());
        Changed?.Invoke();
    }

    private void UseGameWeights()
    {
        if (document == null) return;
        Changing?.Invoke();
        FloorPieceSettings.UseGameWeights(document.Root);
        Show(document);
        Changed?.Invoke();
    }

    // The old picker of the floor field: tick the pieces the floor uses (from any ground), untick the ones it does not.
    private void ChoosePieces()
    {
        if (document == null) return;
        List<FloorPieceRow> rows = list.Rows.Select(r => new FloorPieceRow { Id = r.Id, Name = r.Name, Weight = r.Weight }).ToList();
        List<string> on = rows.Where(r => r.Weight > 0f).Select(r => r.Name).ToList();

        using var picker = new AssetPickerForm(AssetCatalog.Floors, on);
        picker.PlaceUnder(choosePieces);
        if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;

        List<string> chosen = picker.ChosenList;
        if (chosen.Count == 0) return;
        if (chosen.Count == on.Count && chosen.All(n => on.Contains(n, StringComparer.OrdinalIgnoreCase))) return;

        foreach (FloorPieceRow row in rows)
        {
            bool wanted = chosen.Contains(row.Name, StringComparer.OrdinalIgnoreCase);
            if (wanted && row.Weight <= 0f) row.Weight = FloorPieceSettings.NormalWeight;
            else if (!wanted) row.Weight = 0f;
        }
        foreach (string name in chosen)
        {
            if (rows.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (!TryIdOf(name, out int id)) continue;
            rows.Add(new FloorPieceRow { Id = id, Name = name, Weight = FloorPieceSettings.NormalWeight });
        }

        Changing?.Invoke();
        FloorPieceSettings.Write(document.Root, rows);
        Show(document);
        Changed?.Invoke();
    }

    private static bool TryIdOf(string name, out int id)
    {
        foreach (KeyValuePair<int, string> pair in EditorAssets.Current.GroundNames)
        {
            if (!pair.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            id = pair.Key;
            return true;
        }
        id = 0;
        return false;
    }
}
