using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// Procedural dungeons on the "Maps and dungeons" page (docs/procedural-dungeons.md). The page only USES procedural dungeons: nothing here makes a room or a
// folder (that is the Room editor tab, CREATE) and the settings the host decides are in the Procedural tab of this page (ProceduralHostPanel).
//  - The table: after "In the Nexus" and "Health ×" come Procedural (a switch per dungeon) and ONE cell, "Map file / Rooms folder", that is the map file of a
//    fixed dungeon or the folder of rooms (server\procedural_dungeons\<folder>) of a procedural one: the cell, its choices and the columns Seed and
//    Reroll show only what the kind of the row uses. The other kind's value is kept in hidden cells, so switching Procedural back and forth loses
//    nothing, and the server still plays the Map file when the folder cannot generate.
//  - The preview card of a procedural row draws a layout made by the same generator as the server (Core\ProceduralPreview.cs).
//    With seed 0 the layout shown stays the same while the host looks around; "Use this seed" writes its seed into the table.
internal sealed partial class MapsPage
{
    private Button useSeedButton = null!;
    private Button proceduralButton = null!;
    private Button roomEditorButton = null!;
    private DataGridViewButtonColumn rerollColumn = null!;
    // The choices of the cell "Map file / Rooms folder" of a row: the map files of the server, or the folders of rooms.
    private List<string> mapChoices = new List<string>();
    private List<string> folderChoices = new List<string>();
    // The preview in the card is a layout, not a map file: the dungeon (terrain type) it is for.
    private string? previewProceduralType;
    private ulong shownSeed;                  // seed of the layout in the card, 0 = none
    private Bitmap? proceduralPicture;
    // The last random seed shown for each dungeon, so moving through the rows does not make a different layout every time.
    private readonly Dictionary<string, ulong> randomSeeds = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
    private bool applyingProcedural;

    // The columns after "Health ×": the switch, the one cell for the map file or the folder, the seed and its button. The two hidden ones keep the
    // values of both kinds.
    private void AddProceduralColumns()
    {
        grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "procedural",
            HeaderText = L.T("Procedural"),
            Width = 75,
            ToolTipText = L.T("Procedural: every time the dungeon starts, the server builds a new layout from the rooms of the folder chosen at the right, instead of playing a map file. The map file of the dungeon stays as the fallback if the folder cannot generate.")
        });
        grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "source",
            HeaderText = L.T("Map file / Rooms folder"),
            Width = 190,
            FlatStyle = FlatStyle.Flat,
            DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
            ToolTipText = L.T("A dungeon that is not procedural plays a map file (any .json of the server\\maps folder). A procedural one builds its layout from a folder of server\\procedural_dungeons: its two settings files (_dungeonassets.json, _dungeonhost.json) and the rooms of the dungeon.")
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "seed",
            HeaderText = L.T("Seed"),
            Width = 85,
            ToolTipText = L.T("Only for a procedural dungeon. 0 = a new layout for every dungeon that starts. Another number = always that layout (the preview shows the number of the layout it draws; \"Use this seed\" copies it here).")
        });
        rerollColumn = new DataGridViewButtonColumn
        {
            Name = "reroll",
            HeaderText = "",
            Text = L.T("Reroll"),
            UseColumnTextForButtonValue = true,
            FlatStyle = FlatStyle.Flat,
            Width = 70,
            ToolTipText = L.T("Reroll: picks another layout (a seed that generates) and writes its seed into this row, so the dungeon always plays it. Type 0 in Seed to get a new layout every time again.")
        };
        grid.Columns.Add(rerollColumn);
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "map", Visible = false });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "folder", Visible = false });
        grid.CellContentClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == rerollColumn.Index) RerollRow(e.RowIndex);
        };
    }

    // The buttons of the toolbar that work on the procedural dungeon of the selected row.
    private void AddProceduralButtons(FlowLayoutPanel toolbar)
    {
        useSeedButton = Ui.Button(L.T("Use this seed"), (_, _) => UseShownSeed());
        useSeedButton.Enabled = false;
        context.ToolTip.SetToolTip(useSeedButton, L.T("Writes the seed of the layout in the preview into the Seed of the selected dungeon, so the dungeon always plays that layout. Save afterwards."));
        proceduralButton = Ui.Button(L.T("Procedural settings..."), (_, _) => OpenProceduralTab(showPreview: false));
        proceduralButton.Enabled = false;
        context.ToolTip.SetToolTip(proceduralButton, L.T("Goes to the Procedural tab on the selected dungeon: the shape of the dungeon, the gates, the AI of the units and a full preview of a layout."));
        roomEditorButton = Ui.Button(L.T("Open in the Room editor"), (_, _) => OpenInRoomEditor());
        roomEditorButton.Enabled = false;
        context.ToolTip.SetToolTip(roomEditorButton, L.T("The rooms and the look of this dungeon are made in the Room editor tab."));
        editorLinks.Add(roomEditorButton);
        tableActions.Add(useSeedButton);
        tableActions.Add(proceduralButton);
        ShowEditorLinks();      // the link exists only once CREATE was opened, and these buttons only show on the Maps tab
        // Before the status text, which takes what is left of the row.
        int at = toolbar.Controls.IndexOf(statusLabel);
        foreach (Button button in new[] { useSeedButton, proceduralButton, roomEditorButton })
        {
            toolbar.Controls.Add(button);
            toolbar.Controls.SetChildIndex(button, at++);
        }
    }

    // The Procedural tab, on the dungeon of the selected row, with the seed of the row (so "Use this seed" of its preview writes into the table).
    private void OpenProceduralTab(bool showPreview)
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null) return;
        string folderName = FolderOf(row);
        if (folderName.Length == 0)
        {
            Ui.ShowError(FindForm(), L.T("Choose a rooms folder for this dungeon (column Map file / Rooms folder)."));
            return;
        }
        grid.EndEdit();
        TryParseSeed(SeedText(row), out ulong seed);
        string type = row.Tag as string ?? "";
        bool opened = proceduralPanel.Open(folderName, seed, chosen =>
        {
            grid.EndEdit();
            DataGridViewRow? target = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => string.Equals(r.Tag as string, type, StringComparison.OrdinalIgnoreCase));
            if (target != null && IsProcedural(target)) target.Cells["seed"].Value = chosen.ToString(CultureInfo.InvariantCulture);
        }, showPreview);
        if (opened) tabs.SelectedTab = proceduralTab;
    }

    // "Open in the Room editor": the Room editor tab on the folder of the selected row (only there once CREATE was opened).
    private void OpenInRoomEditor()
    {
        DataGridViewRow? row = SelectedProceduralRow();
        if (row == null) return;
        string folderName = FolderOf(row);
        if (folderName.Length == 0 || ProceduralPreview.PathOf(folderName) == null)
        {
            Ui.ShowError(FindForm(), L.T("Choose a rooms folder for this dungeon (column Map file / Rooms folder)."));
            return;
        }
        if (context.OpenRoomEditor == null)
        {
            Ui.ShowError(FindForm(), L.T("The Room editor tab is not available."));
            return;
        }
        context.OpenRoomEditor(folderName);
    }

    // The folders offered, plus the ones named in dungeons.json that do not exist (shown in red).
    private void FillFolderChoice(IEnumerable<string> used)
    {
        List<string> folders = ProceduralPreview.Folders();
        foreach (string name in used.Where(n => n.Length > 0))
        {
            if (!folders.Contains(name, StringComparer.OrdinalIgnoreCase)) folders.Add(name);
        }
        folderChoices = folders;
    }

    // A dungeon made in the Room editor shows up in the choices of the table without reading dungeons.json again.
    private void RefreshFolderChoices()
    {
        if (loading || grid.Rows.Count == 0) return;
        FillFolderChoice(grid.Rows.Cast<DataGridViewRow>().Select(FolderOf));
        proceduralPanel.FillDungeons(proceduralPanel.CurrentFolder);
        applyingProcedural = true;
        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!IsProcedural(row) || row.Cells["source"] is not DataGridViewComboBoxCell cell) continue;
                foreach (string name in folderChoices)
                {
                    if (!cell.Items.Contains(name)) cell.Items.Add(name);
                }
            }
        }
        finally
        {
            applyingProcedural = false;
        }
    }

    private static bool IsProcedural(DataGridViewRow row) => row.Cells["procedural"].Value is bool on && on;

    private static string FolderOf(DataGridViewRow row) => (Convert.ToString(row.Cells["folder"].Value) ?? "").Trim();

    // The seed of a row: the cell while the dungeon is procedural; a fixed dungeon keeps it aside (the cell is empty), so it is not lost.
    private static string SeedText(DataGridViewRow row) =>
        ((IsProcedural(row) ? Convert.ToString(row.Cells["seed"].Value) : row.Cells["seed"].Tag as string) ?? "").Trim();

    // Builds what depends on the kind of the row: the cell "Map file / Rooms folder" (its choices and its value), and the seed and Reroll cells (only a
    // procedural row has them). Called when a row is loaded and when its Procedural switch changes.
    private void BuildKindCells(DataGridViewRow row)
    {
        // An arena, a boss-only dungeon, or The Dig (the drill follows one route) has no Procedural switch: an empty read-only cell, and it stays a fixed dungeon.
        string block = SteambirdsProcedural.ProceduralRules.ProceduralBlock(row.Tag as string ?? "") ?? "";
        if (block.Length > 0)
        {
            row.Cells["procedural"].Value = false;
            string tip = block == "dig"
                ? L.T("The Dig is a fixed map: the drill follows one route through it, so it cannot be procedural.")
                : L.T("This dungeon is an arena or only boss fights: it has no rooms to build, so it cannot be procedural.");
            var none = new DataGridViewTextBoxCell { ToolTipText = tip };
            row.Cells["procedural"] = none;
            none.Value = "";
            none.ReadOnly = true;
        }
        bool procedural = IsProcedural(row);

        string value = Convert.ToString(row.Cells[procedural ? "folder" : "map"].Value) ?? "";
        var source = new DataGridViewComboBoxCell { FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton };
        if (procedural) source.Items.Add("");
        foreach (string choice in procedural ? folderChoices : mapChoices) source.Items.Add(choice);
        if (value.Length > 0 && !source.Items.Contains(value)) source.Items.Add(value);
        row.Cells["source"] = source;
        source.Value = value;

        DataGridViewCell seed = row.Cells["seed"];
        if (procedural)
        {
            if (seed.Value is null or "" && seed.Tag is string kept) seed.Value = kept;
            seed.Tag = null;
            seed.ReadOnly = false;
            var button = new DataGridViewButtonCell { FlatStyle = FlatStyle.Flat };
            row.Cells["reroll"] = button;
            button.Value = L.T("Reroll");
        }
        else
        {
            string text = Convert.ToString(seed.Value) ?? "";
            if (text.Length > 0) seed.Tag = text;
            seed.Value = "";
            seed.ReadOnly = true;
            // nothing to press on a fixed dungeon: an empty read-only cell (ReadOnly can only be set once the cell is in its row)
            var blank = new DataGridViewTextBoxCell();
            row.Cells["reroll"] = blank;
            blank.Value = "";
            blank.ReadOnly = true;
        }
        ApplyProceduralState(row);
    }

    // Red for a map or a folder that is not there.
    private void ApplyProceduralState(DataGridViewRow row)
    {
        bool procedural = IsProcedural(row);
        Color bad = Theme.ColorOf(TextRole.Bad);
        string map = Convert.ToString(row.Cells["map"].Value) ?? "";
        string folder = FolderOf(row);
        bool missing = procedural ? folder.Length > 0 && ProceduralPreview.PathOf(folder) == null : map.Length > 0 && !DungeonMapExists(map);
        row.Cells["source"].Style.ForeColor = missing ? bad : Color.Empty;
        if (procedural) row.Cells["reroll"].Style.ForeColor = Theme.P.AccentText;
    }

    // A cell of the table changed: the switch gives the row its folder and rebuilds its cells; the cell "Map file / Rooms folder" writes into the value
    // of its kind; any change that counts redraws the preview.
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
                if (IsProcedural(row) && FolderOf(row).Length == 0)
                {
                    string suggested = ProceduralPreview.SuggestFolder(Convert.ToString(row.Cells["map"].Value) ?? "");
                    if (suggested.Length > 0)
                    {
                        if (!folderChoices.Contains(suggested)) folderChoices.Add(suggested);
                        row.Cells["folder"].Value = suggested;
                    }
                }
                // A folder that cannot make a layout (no boss room, wrong settings files...) cannot be switched on: the server would close the
                // dungeon (no carrier in the Nexus) and the host would wonder why.
                if (IsProcedural(row))
                {
                    string? problem = ProceduralPreview.ProblemOf(FolderOf(row));
                    if (problem != null)
                    {
                        row.Cells["procedural"].Value = false;
                        Ui.ShowError(FindForm(), L.F("This dungeon cannot be procedural yet: {0}\n\nPick another folder, or make its rooms in the Room editor tab.", problem));
                    }
                }
                BuildKindCells(row);
            }
            finally
            {
                applyingProcedural = false;
            }
        }
        else if (column == "source")
        {
            applyingProcedural = true;
            try
            {
                row.Cells[IsProcedural(row) ? "folder" : "map"].Value = Convert.ToString(row.Cells["source"].Value) ?? "";
                ApplyProceduralState(row);
            }
            finally
            {
                applyingProcedural = false;
            }
        }
        // A procedural row only redraws for what changes its layout; a map file row redraws for anything, as before.
        bool relevant = !IsProcedural(row) || column is "procedural" or "source" or "seed";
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
        proceduralButton.Enabled = row != null;
        roomEditorButton.Enabled = row != null;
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
        string folder = FolderOf(row);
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

        string folder = FolderOf(row);
        string seedText = SeedText(row);

        // Nothing to draw: no picture, and the card says why.
        void NoPicture(string text, TextRole role)
        {
            ClearProceduralPicture();
            previewPicture.Image = null;
            Ui.SetStatus(previewCaption, text, role);
        }

        if (folder.Length == 0)
        {
            NoPicture(L.T("Choose a rooms folder for this dungeon (column Map file / Rooms folder)."), TextRole.Warn);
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

    // Reads the cells of a row for the catalog; adds a reason to `errors` when they cannot be saved.
    private void ReadProceduralCells(DataGridViewRow row, string label, DungeonCatalogFile.Dungeon dungeon, List<string> errors)
    {
        bool procedural = IsProcedural(row);
        string folder = FolderOf(row);
        if (!TryParseSeed(SeedText(row), out ulong seed))
        {
            errors.Add(L.F("{0}: \"Seed\" must be a whole number, 0 or more (0 = a new layout every time).", label));
            return;
        }
        if (procedural && folder.Length == 0)
        {
            errors.Add(L.F("{0}: choose a rooms folder for the procedural dungeon (or untick Procedural).", label));
            return;
        }
        dungeon.Procedural = procedural;
        dungeon.ProceduralFolder = folder;
        dungeon.Seed = (long)seed;
    }
}
