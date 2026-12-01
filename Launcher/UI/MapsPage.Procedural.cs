using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// Procedural dungeons on the "Maps and dungeons" page (docs/procedural-dungeons.md).
//  - Four columns in the table: Procedural (a switch per dungeon), Rooms folder (server\procedural_dungeons\<folder>), Seed and
//    Reroll (a button in the row: a new seed that generates, written into the Seed cell).
//    A dungeon that is procedural still keeps its Map file (the server plays it when the folder cannot generate), but the cell
//    goes gray: it is not the map of the dungeon any more. Folder, Seed and Reroll are gray while the dungeon is not procedural.
//  - The preview card of a procedural row draws a layout made by the same generator as the server (Core\ProceduralPreview.cs).
//    With seed 0 the layout shown stays the same while the host looks around; "Use this seed" writes its seed into the table.
internal sealed partial class MapsPage
{
    private DataGridViewComboBoxColumn folderColumn = null!;
    private Button useSeedButton = null!;
    private Button fullPreviewButton = null!;
    private Button generatorButton = null!;
    private Button roomsButton = null!;
    private Button newDungeonButton = null!;
    // The preview in the card is a layout, not a map file: the dungeon (terrain type) it is for.
    private string? previewProceduralType;
    private ulong shownSeed;                  // seed of the layout in the card, 0 = none
    private Bitmap? proceduralPicture;
    // The last random seed shown for each dungeon, so moving through the rows does not make a different layout every time.
    private readonly Dictionary<string, ulong> randomSeeds = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
    private bool applyingProcedural;

    // The columns, right after "Map file".
    private void AddProceduralColumns()
    {
        grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "procedural",
            HeaderText = L.T("Procedural"),
            Width = 75,
            ToolTipText = L.T("Procedural: every time the dungeon starts, the server builds a new layout from the rooms of the folder at the right, instead of playing the Map file. The Map file stays as the fallback if the folder cannot generate.")
        });
        folderColumn = new DataGridViewComboBoxColumn
        {
            Name = "folder",
            HeaderText = L.T("Rooms folder"),
            Width = 130,
            FlatStyle = FlatStyle.Flat,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            ToolTipText = L.T("A folder of server\\procedural_dungeons: its _dungeon.json and the rooms of the dungeon (start, common, loot, miniboss, boss, trophy).")
        };
        grid.Columns.Add(folderColumn);
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "seed",
            HeaderText = L.T("Seed"),
            Width = 85,
            ToolTipText = L.T("0 = a new layout for every dungeon that starts. Another number = always that layout (the preview shows the number of the layout it draws; \"Use this seed\" copies it here).")
        });
        var reroll = new DataGridViewButtonColumn
        {
            Name = "reroll",
            HeaderText = "",
            Text = L.T("Reroll"),
            UseColumnTextForButtonValue = true,
            FlatStyle = FlatStyle.Flat,
            Width = 70,
            ToolTipText = L.T("Reroll: picks another layout (a seed that generates) and writes its seed into this row, so the dungeon always plays it. Type 0 in Seed to get a new layout every time again.")
        };
        grid.Columns.Add(reroll);
        grid.CellContentClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == reroll.Index) RerollRow(e.RowIndex);
        };
    }

    // The button of the toolbar that works on the layout in the preview.
    private void AddProceduralButtons(FlowLayoutPanel toolbar)
    {
        useSeedButton = Ui.Button(L.T("Use this seed"), (_, _) => UseShownSeed());
        useSeedButton.Enabled = false;
        context.ToolTip.SetToolTip(useSeedButton, L.T("Writes the seed of the layout in the preview into the Seed of the selected dungeon, so the dungeon always plays that layout. Save afterwards."));
        fullPreviewButton = Ui.Button(L.T("Full preview..."), (_, _) => OpenFullPreview());
        generatorButton = Ui.Button(L.T("Generator settings..."), (_, _) => OpenGeneratorSettings());
        fullPreviewButton.Enabled = false;
        generatorButton.Enabled = false;
        roomsButton = Ui.Button(L.T("Rooms..."), (_, _) => OpenRooms());
        roomsButton.Enabled = false;
        context.ToolTip.SetToolTip(roomsButton, L.T("The rooms of the selected procedural dungeon: the list with what the check says about each, and the room editor (shape, doors, enemies)."));
        context.ToolTip.SetToolTip(fullPreviewButton, L.T("Opens the full preview of the selected procedural dungeon: the list of rooms, the layout with the numbers of the checkpoints, the corridors, loops and gates, and Play test."));
        context.ToolTip.SetToolTip(generatorButton, L.T("Edits the _dungeon.json of the selected procedural dungeon: the direction of the route, the generator, the gates and the unit types."));
        newDungeonButton = Ui.Button(L.T("New dungeon..."), (_, _) => NewProceduralDungeon());
        context.ToolTip.SetToolTip(newDungeonButton, L.T("Makes the folder of a new procedural dungeon (its _dungeon.json and one room of each type, or a copy of another dungeon's rooms). Then switch a dungeon of the table to Procedural and pick the folder."));
        // Before the status text, which takes what is left of the row.
        int at = toolbar.Controls.IndexOf(statusLabel);
        toolbar.Controls.Add(newDungeonButton);
        toolbar.Controls.SetChildIndex(newDungeonButton, at);
        at++;
        toolbar.Controls.Add(useSeedButton);
        toolbar.Controls.Add(fullPreviewButton);
        toolbar.Controls.Add(generatorButton);
        toolbar.Controls.Add(roomsButton);
        toolbar.Controls.SetChildIndex(roomsButton, at);
        toolbar.Controls.SetChildIndex(useSeedButton, at);
        toolbar.Controls.SetChildIndex(fullPreviewButton, at + 1);
        toolbar.Controls.SetChildIndex(generatorButton, at + 2);
    }

    // The window with the whole preview of the selected procedural dungeon (rooms, numbered checkpoints, corridors and loops, Play test).
    private void OpenFullPreview()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null) return;
        string folderName = (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();
        if (folderName.Length == 0)
        {
            Ui.ShowError(FindForm(), L.T("Choose a rooms folder for this dungeon (column Rooms folder)."));
            return;
        }
        TryParseSeed((Convert.ToString(row.Cells["seed"].Value) ?? "").Trim(), out ulong seed);
        using var form = new ProceduralPreviewForm(context, folderName, seed, chosen =>
        {
            grid.EndEdit();
            row.Cells["seed"].Value = chosen.ToString(CultureInfo.InvariantCulture);
        });
        form.ShowDialog(FindForm());
    }

    // A new folder of rooms: the window makes it; the folders of the table are offered again with it.
    private void NewProceduralDungeon()
    {
        using var form = new NewDungeonForm();
        if (form.ShowDialog(FindForm()) != DialogResult.OK || form.Created == null) return;
        var used = new List<string>();
        foreach (DataGridViewRow row in grid.Rows) used.Add(Convert.ToString(row.Cells["folder"].Value) ?? "");
        used.Add(form.Created);
        FillFolderChoice(used);
        Ui.ShowInfo(FindForm(), L.F("The folder procedural_dungeons\\{0} is ready, with its settings and one room of each type. Switch a dungeon of the table to Procedural, pick {0} in Rooms folder, then open Rooms... to make the rooms and Generator settings... for the rest.", form.Created));
    }

    // The rooms of the folder: the list and the room editor. The preview of the card is drawn again when a room changed.
    private void OpenRooms()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null) return;
        string folderName = (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();
        if (folderName.Length == 0 || ProceduralPreview.PathOf(folderName) == null)
        {
            Ui.ShowError(FindForm(), L.T("Choose a rooms folder for this dungeon (column Rooms folder)."));
            return;
        }
        using var form = new RoomSheetForm(folderName, context);
        form.ShowDialog(FindForm());
        if (form.Changed) RequestRowPreview(row.Index);
    }

    // The settings of the folder (_dungeon.json) in their own window; the preview of the card is drawn again afterwards.
    private void OpenGeneratorSettings()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null) return;
        string folderName = (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();
        if (folderName.Length == 0)
        {
            Ui.ShowError(FindForm(), L.T("Choose a rooms folder for this dungeon (column Rooms folder)."));
            return;
        }
        try
        {
            using var form = new DungeonSettingsForm(folderName);
            if (form.ShowDialog(FindForm()) == DialogResult.OK) RequestRowPreview(row.Index);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), e.Message);
        }
    }

    // The folders offered, plus the ones named in dungeons.json that do not exist (shown in red).
    private void FillFolderChoice(IEnumerable<string> used)
    {
        List<string> folders = ProceduralPreview.Folders();
        foreach (string name in used.Where(n => n.Length > 0))
        {
            if (!folders.Contains(name, StringComparer.OrdinalIgnoreCase)) folders.Add(name);
        }
        folderColumn.Items.Clear();
        folderColumn.Items.Add("");
        foreach (string folder in folders) folderColumn.Items.Add(folder);
    }

    private static bool IsProcedural(DataGridViewRow row) => row.Cells["procedural"].Value is bool on && on;

    // Gray where a cell does not count: the Map file of a procedural dungeon; the folder and the seed of one that is not.
    private void ApplyProceduralState(DataGridViewRow row)
    {
        bool procedural = IsProcedural(row);
        Color muted = Theme.ColorOf(TextRole.Muted);
        Color bad = Theme.ColorOf(TextRole.Bad);
        // A name without a file is red (the Map file of a dungeon that is not procedural, the folder of one that is).
        string map = Convert.ToString(row.Cells["map"].Value) ?? "";
        string folder = Convert.ToString(row.Cells["folder"].Value) ?? "";
        SetAvailable(row.Cells["map"], !procedural, muted, map.Length > 0 && !DungeonMapExists(map) ? bad : Color.Empty);
        SetAvailable(row.Cells["folder"], procedural, muted, folder.Length > 0 && ProceduralPreview.PathOf(folder) == null ? bad : Color.Empty);
        SetAvailable(row.Cells["seed"], procedural, muted, Color.Empty);
        row.Cells["reroll"].Style.ForeColor = procedural ? Theme.P.AccentText : muted;
    }

    private static void SetAvailable(DataGridViewCell cell, bool available, Color mutedColor, Color usualColor)
    {
        cell.ReadOnly = !available;
        cell.Style.ForeColor = available ? usualColor : mutedColor;
    }

    // A cell of the table changed: the switch gives the row its folder and grays the cells; any change redraws the preview.
    private void ProceduralCellChanged(int rowIndex, int columnIndex)
    {
        if (loading || applyingProcedural || rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
        DataGridViewRow row = grid.Rows[rowIndex];
        string column = grid.Columns[columnIndex].Name;
        if (column == "procedural")
        {
            applyingProcedural = true;
            try
            {
                if (IsProcedural(row) && (Convert.ToString(row.Cells["folder"].Value) ?? "").Length == 0)
                {
                    string suggested = ProceduralPreview.SuggestFolder(Convert.ToString(row.Cells["map"].Value) ?? "");
                    if (suggested.Length > 0)
                    {
                        if (!folderColumn.Items.Contains(suggested)) folderColumn.Items.Add(suggested);
                        row.Cells["folder"].Value = suggested;
                    }
                }
                // A folder that cannot make a layout (no boss room, a wrong _dungeon.json...) cannot be switched on: the server would close the
                // dungeon (no carrier in the Nexus) and the host would wonder why.
                if (IsProcedural(row))
                {
                    string chosen = Convert.ToString(row.Cells["folder"].Value) ?? "";
                    string? problem = ProceduralPreview.ProblemOf(chosen);
                    if (problem != null)
                    {
                        row.Cells["procedural"].Value = false;
                        Ui.ShowError(FindForm(), L.F("This dungeon cannot be procedural yet: {0}\n\nOpen Rooms... to see the rooms of the folder, or pick another folder.", problem));
                    }
                }
                ApplyProceduralState(row);
            }
            finally
            {
                applyingProcedural = false;
            }
        }
        else if (column is "folder" or "map")
        {
            ApplyProceduralState(row);
        }
        // A procedural row only redraws for what changes its layout; a map file row redraws for anything, as before.
        bool relevant = !IsProcedural(row) || column is "procedural" or "folder" or "seed";
        if (relevant && rowIndex == grid.CurrentCell?.RowIndex) RequestRowPreview(rowIndex);
        UpdateProceduralButtons();
    }

    // The preview of a row: its layout when it is procedural, else its map file.
    private void RequestRowPreview(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
        DataGridViewRow row = grid.Rows[rowIndex];
        if (IsProcedural(row) && row.Tag is string type)
        {
            previewProceduralType = type;
            previewTimer.Stop();
            previewTimer.Start();
        }
        else
        {
            RequestPreview(MapOfRow(rowIndex));
        }
        UpdateProceduralButtons();
    }

    // The row the buttons and the preview work on: the one with the current cell, when it is procedural.
    private DataGridViewRow? SelectedProceduralRow()
    {
        DataGridViewRow? row = grid.CurrentRow;
        return row != null && IsProcedural(row) ? row : null;
    }

    private void UpdateProceduralButtons()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        fullPreviewButton.Enabled = row != null;
        generatorButton.Enabled = row != null;
        roomsButton.Enabled = row != null;
        useSeedButton.Enabled = row != null && shownSeed != 0 && previewProceduralType != null &&
            string.Equals(previewProceduralType, row.Tag as string, StringComparison.OrdinalIgnoreCase);
    }

    // The Reroll button of a row: another layout that really generates, and its seed goes into the Seed cell (so the dungeon always
    // plays it). When the folder cannot generate, the row is selected and the preview says why.
    private void RerollRow(int rowIndex)
    {
        DataGridViewRow row = grid.Rows[rowIndex];
        if (!IsProcedural(row)) return;
        grid.EndEdit();
        grid.CurrentCell = row.Cells["reroll"];   // the row becomes the current one (the preview follows it); the button cell does not start an edit
        string folder = (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();
        ProceduralPreview.Result result = folder.Length > 0 ? ProceduralPreview.Generate(folder, 0) : new ProceduralPreview.Result();
        if (!result.Ok || folder.Length == 0)
        {
            RequestRowPreview(rowIndex);
            return;
        }
        row.Cells["seed"].Value = result.Seed.ToString(CultureInfo.InvariantCulture);
    }

    private void UseShownSeed()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null || shownSeed == 0) return;
        grid.EndEdit();
        row.Cells["seed"].Value = shownSeed.ToString(CultureInfo.InvariantCulture);
    }

    // Draws the layout of the dungeon asked for (previewProceduralType) in the preview card.
    private void ShowProceduralPreview()
    {
        string? type = previewProceduralType;
        DataGridViewRow? row = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => string.Equals(r.Tag as string, type, StringComparison.OrdinalIgnoreCase));
        if (type == null || row == null || !IsProcedural(row)) return;

        string folder = Convert.ToString(row.Cells["folder"].Value) ?? "";
        string seedText = (Convert.ToString(row.Cells["seed"].Value) ?? "").Trim();

        // Nothing to draw: no picture, and the card says why.
        void NoPicture(string text, TextRole role)
        {
            ClearProceduralPicture();
            previewPicture.Image = null;
            Ui.SetStatus(previewCaption, text, role);
        }

        if (folder.Length == 0)
        {
            NoPicture(L.T("Choose a rooms folder for this dungeon (column Rooms folder)."), TextRole.Warn);
            return;
        }
        if (!TryParseSeed(seedText, out ulong tableSeed))
        {
            NoPicture(L.T("The seed must be a whole number, 0 or more."), TextRole.Bad);
            return;
        }

        // A seed in the table is the layout; with 0 the layout stays the same while the host looks around.
        ulong seed = tableSeed;
        if (seed == 0 && randomSeeds.TryGetValue(type, out ulong kept)) seed = kept;

        ProceduralPreview.Result result = ProceduralPreview.Generate(folder, seed);
        if (!result.Ok)
        {
            NoPicture(folder + ": " + result.Error + " " + L.T("The server would play the Map file of this dungeon."), TextRole.Bad);
            return;
        }

        try
        {
            MapThumbnail.Result drawn = MapThumbnail.Render(MapDocument.Parse(result.Text), 1280, 960);
            ClearProceduralPicture();
            proceduralPicture = drawn.Picture;
            previewPicture.Image = drawn.Picture;
        }
        catch (Exception e)
        {
            NoPicture(L.F("{0}: the layout could not be drawn ({1}).", folder, e.Message), TextRole.Bad);
            return;
        }

        shownSeed = result.Seed;
        randomSeeds[type] = result.Seed;
        previewShown = "";
        string note = tableSeed != 0
            ? L.T("This is the layout of the seed in the table: the dungeon always plays it.")
            : L.T("Seed 0 in the table: every dungeon that starts gets a layout of its own.");
        string warnings = result.Warnings.Count > 0 ? "\n" + L.F("{0} warning(s), the first: {1}", result.Warnings.Count, result.Warnings[0]) : "";
        Ui.SetStatus(previewCaption, result.Summary + "\n" + note + warnings, result.Warnings.Count > 0 ? TextRole.Warn : TextRole.Muted);
        UpdateProceduralButtons();
    }

    // Lets go of the picture of the last layout (the card shows it until something else is set).
    private void ClearProceduralPicture()
    {
        shownSeed = 0;
        if (proceduralPicture != null)
        {
            if (ReferenceEquals(previewPicture.Image, proceduralPicture)) previewPicture.Image = null;
            proceduralPicture.Dispose();
            proceduralPicture = null;
        }
        UpdateProceduralButtons();
    }

    // Empty counts as 0. The server reads the seed as a whole number of 63 bits.
    private static bool TryParseSeed(string text, out ulong seed)
    {
        seed = 0;
        if (text.Length == 0) return true;
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number) || number < 0) return false;
        seed = (ulong)number;
        return true;
    }

    // Reads the three cells of a row for the catalog; adds a reason to `errors` when they cannot be saved.
    private void ReadProceduralCells(DataGridViewRow row, string label, DungeonCatalogFile.Dungeon dungeon, List<string> errors)
    {
        bool procedural = IsProcedural(row);
        string folder = (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();
        string seedText = (Convert.ToString(row.Cells["seed"].Value) ?? "").Trim();
        if (!TryParseSeed(seedText, out ulong seed))
        {
            errors.Add(L.F("{0}: \"Seed\" must be a whole number, 0 or more (0 = a new layout every time).", label));
            return;
        }
        if (procedural && folder.Length == 0)
        {
            errors.Add(L.F("{0}: choose a \"Rooms folder\" for the procedural dungeon (or untick Procedural).", label));
            return;
        }
        dungeon.Procedural = procedural;
        dungeon.ProceduralFolder = folder;
        dungeon.Seed = (long)seed;
    }
}
