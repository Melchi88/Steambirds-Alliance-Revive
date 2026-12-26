using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsShared;
using static SteambirdsLauncher.UI.NumberBoxes;

namespace SteambirdsLauncher.UI;

// Server > Maps and dungeons > Joining: who can be in a dungeon run and how items open portals (dungeons.json, read again by the server by
// itself). Whether the dungeons are open at all, the pilots per run and the join window of every dungeon, with a table to give one dungeon
// its own numbers (an empty cell follows the numbers of all the dungeons and shows them in gray), and the carriers an item opens inside a
// dungeon. It has its own Save, like the difficulty panel. The rules and their limits: Shared\Maps\DungeonEntryRules.cs; how the server
// uses them: docs/dungeon-server.md, "Entering and joining a dungeon".
internal sealed class DungeonRulesPanel : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedCheckBox openBox;
    private readonly NumberBox players, window, friendExtra, portalOpen, duplicateRadius, duplicateSeconds;
    private readonly DataGridView grid;
    private readonly Control gridFrame;
    private readonly Label status;
    private readonly ThemedButton saveButton, undoButton, defaultsButton;
    private DungeonRulesFile.Rules loaded = new DungeonRulesFile.Rules();
    private DateTime loadedStamp = DateTime.MinValue;
    private bool loading;
    private Font? italicFont;

    public DungeonRulesPanel(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;

        openBox = new ThemedCheckBox
        {
            Text = L.T("Dungeons are open"),
            OffText = L.T("Dungeons are closed"),
            Switch = true,
            Margin = new Padding(4, 4, 4, 8)
        };
        tip.SetToolTip(openBox, L.T("Off closes every dungeon at once, the dungeons of the tutorial missions included: no carrier, no mission, no key and no /dungeon works, and the pilots already inside stay. It is the game's own switch for \"no dungeons spawn\". To close only some of them, turn them off in the Maps tab."));

        players = Box(DungeonEntryRules.PlayersMin, DungeonEntryRules.PlayersMax, 0, 1);
        window = Box(0, DungeonEntryRules.JoinWindowMax, 0, 10);
        friendExtra = Box(-1, DungeonEntryRules.FriendJoinExtraMax, 0, 1);
        portalOpen = Box(0, DungeonEntryRules.PortalOpenMax, 0, 5);
        duplicateRadius = Box(0, DungeonEntryRules.DuplicateRadiusMax, 0, 1);
        duplicateSeconds = Box(0, DungeonEntryRules.DuplicateSecondsMax, 0, 1);

        Card dungeonsCard = MapsPage.SettingsGroup(L.T("Dungeons"), openBox);
        Card joinCard = MapsPage.SettingsGroup(L.T("Joining a run (all the dungeons)"),
            Block(L.T("Pilots in one run:"), players,
                L.T("How many pilots one run of a dungeon holds. A run that is full takes nobody more: the next pilot starts another run of the same dungeon. The number on a portal is the pilots of the run a newcomer would join. The game's own missions hold 20 pilots (60 for the Three Brothers, the two Meowza fights and the Urchin's Sea).")),
            Block(L.T("Others can join for (seconds, 0 = until the run ends):"), window,
                L.T("How long after a run starts other pilots can still join it. After that the next pilot starts another run. 0 keeps a run open to joiners until it ends (the shared dungeons of this project). The game's own missions close their squads 120 seconds after they form (its dungeon portals, 30), the number a new server starts with. The Mission Transport shows the pilots in the run and the time that is left.")),
            Block(L.T("Friends can come in over the limit by (pilots, -1 = always):"), friendExtra,
                L.T("How many pilots over the limit of a run (and past its join window) may still come in by using Join Server on a friend or a flockmate who is in it. -1 = always: the game's own rule (its territories say a friend can always join). 0 = the limit and the window are firm for everybody. A number = that many over. A dungeon of the table below can have its own number. The dungeons of the tutorial missions are never joined this way.")));
        Card portalCard = MapsPage.SettingsGroup(L.T("Carriers opened by items"),
            Block(L.T("Stays open for (seconds, 0 = until the automatic exit):"), portalOpen,
                L.T("How long the carrier that an item opens inside a dungeon (the Pain Idol, next to the Mysterious Spiky Box) stays open. The game's own number is 30 seconds. It never stays past the dungeon's automatic exit. The carriers of the open world have their own times (Open world carriers tab) and the doors in Rebel City stay.")),
            Block(L.T("No second carrier within (units):"), duplicateRadius,
                L.T("A second carrier to the same dungeon is not opened within this many units of one opened a moment ago; the item stays with its owner. The game's number is 10 units. 0 turns the check off.")),
            Block(L.T("for (seconds):"), duplicateSeconds,
                L.T("How long the carrier opened a moment ago counts for the check on the left. The game's number is 10 seconds. 0 turns the check off.")));

        grid = new DataGridView
        {
            Dock = DockStyle.Top,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            ScrollBars = ScrollBars.None,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "dungeon", HeaderText = L.T("Dungeon"), Width = 210, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "players", HeaderText = L.T("Pilots in a run"), Width = 150 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "window", HeaderText = L.T("Join window (s)"), Width = 130 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "friends", HeaderText = L.T("Friends over"), Width = 110 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "game", HeaderText = L.T("The game's own"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 160, ReadOnly = true });
        grid.Columns["players"]!.ToolTipText = L.T("Empty = the number of all the dungeons (shown in gray).");
        grid.Columns["window"]!.ToolTipText = L.T("Empty = the number of all the dungeons (shown in gray). 0 = this dungeon's runs take joiners until they end.");
        grid.Columns["friends"]!.ToolTipText = L.T("Empty = the number of all the dungeons (shown in gray). -1 = a friend can always join, 0 = the limit is firm, a number = that many pilots over.");
        grid.CellValueChanged += (_, _) => Changed();
        grid.CellPainting += PaintInherited;
        grid.DataError += (_, e) => e.ThrowException = false;
        Label tableNote = Ui.Wrapping(L.T("A dungeon can have its own numbers: type them in its row. An empty cell follows the numbers above and shows them in gray."), 620, gray: true);
        gridFrame = Ui.Framed(grid);
        var tableStack = Ui.Table(1);
        tableStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(tableStack, tableNote);
        Ui.AddRow(tableStack, gridFrame);
        Card tableCard = Ui.Group(L.T("Per dungeon"), tableStack);
        tableCard.Dock = DockStyle.Top;
        tableCard.AutoSize = true;
        tableCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        tableCard.Margin = new Padding(0, 0, 0, 10);

        openBox.CheckedChanged += (_, _) => Changed();

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => ReadFile());
        defaultsButton = Ui.Button(L.T("Defaults"), (_, _) => ResetToDefaults());
        tip.SetToolTip(defaultsButton, L.T("Puts the starting numbers on the form (dungeons open, 20 pilots, 120 seconds to join, friends always, 30 seconds, 10 units and 10 seconds) and empties the table. Nothing changes until you save."));
        status = Ui.Wrapping("", 620, gray: true);
        FlowLayoutPanel buttons = Ui.WrapFlow(saveButton, undoButton, defaultsButton);
        buttons.Dock = DockStyle.Top;

        Label clientNote = Ui.Wrapping(L.T("Not here: the idle kick (back to Rebel City after 90 seconds without a key or the mouse in a dungeon or the open world, after 30 minutes in Rebel City or the tutorial) and the safe seconds after a teleport are rules of the game's own program, which reads its own files, so a server cannot change them. A teleport the server makes already gets the game's own safe time."), 620, gray: true);

        var stack = Ui.Table(1);
        stack.Dock = DockStyle.Top;
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        Ui.AddRow(stack, dungeonsCard);
        Ui.AddRow(stack, joinCard);
        Ui.AddRow(stack, tableCard);
        Ui.AddRow(stack, portalCard);
        Ui.AddRow(stack, buttons);
        Ui.AddRow(stack, status);
        Ui.AddRow(stack, clientNote);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(2, 4, 8, 4) };
        scroller.Controls.Add(stack);
        Controls.Add(scroller);

        ReadFile();
    }

    // ------------------------------------------------------------------ controls

    // A setting is a small "name over field" block, like the ones of the dungeon settings; the help is the tooltip of both.
    private Control Block(string label, NumberBox field, string help)
    {
        var block = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 18, 8)
        };
        var text = new Label { Text = label, AutoSize = true, Margin = new Padding(0, 0, 0, 3) };
        block.Controls.Add(text);
        block.Controls.Add(field);
        context.ToolTip.SetToolTip(text, help);
        context.ToolTip.SetToolTip(field, help);
        field.ValueChanged += (_, _) =>
        {
            grid.Invalidate();      // the gray numbers of the empty cells follow the ones above
            Changed();
        };
        return block;
    }

    // An empty cell of the table shows the number of all the dungeons in gray; while it is edited it is empty, so typing starts from nothing.
    private void PaintInherited(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.Graphics == null || (e.ColumnIndex != grid.Columns["players"]!.Index && e.ColumnIndex != grid.Columns["window"]!.Index &&
                                                       e.ColumnIndex != grid.Columns["friends"]!.Index)) return;
        if (!string.IsNullOrWhiteSpace(Convert.ToString(e.Value))) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
        bool editing = grid.IsCurrentCellInEditMode && grid.CurrentCell?.RowIndex == e.RowIndex && grid.CurrentCell.ColumnIndex == e.ColumnIndex;
        if (!editing)
        {
            string text = e.ColumnIndex == grid.Columns["players"]!.Index
                ? players.Value.ToString("0", CultureInfo.InvariantCulture)
                : e.ColumnIndex == grid.Columns["friends"]!.Index
                    ? friendExtra.Value.ToString("0", CultureInfo.InvariantCulture)
                    : window.Value.ToString("0", CultureInfo.InvariantCulture);
            Rectangle area = Rectangle.Inflate(e.CellBounds, -4, 0);
            italicFont ??= new Font(e.CellStyle?.Font ?? Font, FontStyle.Italic);   // gray and italic: the number is not this dungeon's own
            TextRenderer.DrawText(e.Graphics, text, italicFont, area, Theme.P.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ the file

    private bool HasUnsavedChanges => !loading && !SameAs(Read(out _), loaded);

    private static bool SameAs(DungeonRulesFile.Rules a, DungeonRulesFile.Rules b)
    {
        if (a.DungeonsOpen != b.DungeonsOpen || a.MaxPlayers != b.MaxPlayers || a.JoinWindow != b.JoinWindow || a.FriendJoinExtra != b.FriendJoinExtra || a.PortalOpen != b.PortalOpen ||
            a.DuplicateRadius != b.DuplicateRadius || a.DuplicateSeconds != b.DuplicateSeconds || a.Rows.Count != b.Rows.Count) return false;
        for (int i = 0; i < a.Rows.Count; i++)
        {
            if (a.Rows[i].Type != b.Rows[i].Type || a.Rows[i].MaxPlayers != b.Rows[i].MaxPlayers || a.Rows[i].JoinWindow != b.Rows[i].JoinWindow ||
                a.Rows[i].FriendJoinExtra != b.Rows[i].FriendJoinExtra) return false;
        }
        return true;
    }

    // Reads the file again when it changed outside this panel and nothing here is waiting to be saved (the tab was selected).
    public void ShowAgain()
    {
        DateTime stamp = DungeonRulesFile.Exists ? File.GetLastWriteTimeUtc(DungeonRulesFile.FilePath) : DateTime.MinValue;
        if (stamp != loadedStamp && !HasUnsavedChanges) ReadFile();
    }

    private void ReadFile()
    {
        loading = true;
        try
        {
            grid.Rows.Clear();
            if (!DungeonRulesFile.Exists)
            {
                loadedStamp = DateTime.MinValue;
                loaded = new DungeonRulesFile.Rules();
                Show(loaded);
                Ui.SetStatus(status, L.F("dungeons.json not found in {0} (without it the server uses the numbers shown).", DungeonRulesFile.FilePath), TextRole.Warn);
                return;
            }
            loadedStamp = File.GetLastWriteTimeUtc(DungeonRulesFile.FilePath);
            loaded = DungeonRulesFile.Load();
            Show(loaded);
            Ui.SetStatus(status, "", TextRole.Muted);
        }
        catch (Exception e)
        {
            Ui.SetStatus(status, L.F("Could not read dungeons.json: {0}", e.Message), TextRole.Bad);
        }
        finally
        {
            loading = false;
            UpdateButtons();
        }
    }

    // Puts the rules on the form (the table included).
    private void Show(DungeonRulesFile.Rules rules)
    {
        openBox.Checked = rules.DungeonsOpen;
        players.Value = Clamp(players, rules.MaxPlayers);
        window.Value = Clamp(window, (decimal)rules.JoinWindow);
        friendExtra.Value = Clamp(friendExtra, rules.FriendJoinExtra);
        portalOpen.Value = Clamp(portalOpen, (decimal)rules.PortalOpen);
        duplicateRadius.Value = Clamp(duplicateRadius, (decimal)rules.DuplicateRadius);
        duplicateSeconds.Value = Clamp(duplicateSeconds, (decimal)rules.DuplicateSeconds);
        grid.Rows.Clear();
        foreach (DungeonRulesFile.Row row in rules.Rows)
        {
            int index = grid.Rows.Add();
            DataGridViewRow r = grid.Rows[index];
            r.Tag = row.Type;
            r.Cells["dungeon"].Value = row.Label;
            r.Cells["players"].Value = row.MaxPlayers.HasValue ? row.MaxPlayers.Value.ToString(CultureInfo.InvariantCulture) : "";
            r.Cells["window"].Value = row.JoinWindow.HasValue ? row.JoinWindow.Value.ToString("0.##", CultureInfo.InvariantCulture) : "";
            r.Cells["friends"].Value = row.FriendJoinExtra.HasValue ? row.FriendJoinExtra.Value.ToString(CultureInfo.InvariantCulture) : "";
            float game = DungeonEntryRules.GameJoinSeconds(row.Type);
            r.Cells["game"].Value = DungeonEntryRules.GamePlayers(row.Type) + " " + L.T("pilots") + ", " +
                (game > 0f ? game.ToString("0", CultureInfo.InvariantCulture) + " s" : L.T("no join time"));
        }
        // The table is as tall as its rows: the page scrolls, not the table.
        gridFrame.MinimumSize = new Size(0, grid.ColumnHeadersHeight + grid.Rows.Count * grid.RowTemplate.Height + LogicalToDeviceUnits(18));   // the frame is as tall as the rows; a table row sizes itself by the minimum
        grid.Invalidate();
    }

    // The rules as the form says them. errors: what is wrong in the table (the form itself cannot be wrong: the boxes have limits).
    private DungeonRulesFile.Rules Read(out List<string> errors)
    {
        errors = new List<string>();
        grid.EndEdit();
        var rules = new DungeonRulesFile.Rules
        {
            DungeonsOpen = openBox.Checked,
            MaxPlayers = (int)players.Value,
            JoinWindow = (double)window.Value,
            FriendJoinExtra = (int)friendExtra.Value,
            PortalOpen = (double)portalOpen.Value,
            DuplicateRadius = (double)duplicateRadius.Value,
            DuplicateSeconds = (double)duplicateSeconds.Value
        };
        foreach (DataGridViewRow r in grid.Rows)
        {
            string type = r.Tag as string ?? "";
            string label = Convert.ToString(r.Cells["dungeon"].Value) ?? type;
            string playersText = (Convert.ToString(r.Cells["players"].Value) ?? "").Trim();
            string windowText = (Convert.ToString(r.Cells["window"].Value) ?? "").Trim().Replace(',', '.');
            string friendsText = (Convert.ToString(r.Cells["friends"].Value) ?? "").Trim();
            var row = new DungeonRulesFile.Row { Type = type, Label = label };
            if (playersText.Length > 0)
            {
                if (int.TryParse(playersText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= DungeonEntryRules.PlayersMin && n <= DungeonEntryRules.PlayersMax)
                    row.MaxPlayers = n;
                else
                    errors.Add(L.F("{0}: \"Pilots in a run\" must be a whole number from {1} to {2}, or empty.", label, DungeonEntryRules.PlayersMin, DungeonEntryRules.PlayersMax));
            }
            if (windowText.Length > 0)
            {
                if (double.TryParse(windowText, NumberStyles.Float, CultureInfo.InvariantCulture, out double w) && w >= 0 && w <= DungeonEntryRules.JoinWindowMax)
                    row.JoinWindow = w;
                else
                    errors.Add(L.F("{0}: \"Join window (s)\" must be a number of seconds from 0 to {1}, or empty.", label, DungeonEntryRules.JoinWindowMax.ToString("0", CultureInfo.InvariantCulture)));
            }
            if (friendsText.Length > 0)
            {
                if (int.TryParse(friendsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int f) && f >= -1 && f <= DungeonEntryRules.FriendJoinExtraMax)
                    row.FriendJoinExtra = f;
                else
                    errors.Add(L.F("{0}: \"Friends over\" must be a whole number from -1 to {1}, or empty.", label, DungeonEntryRules.FriendJoinExtraMax));
            }
            rules.Rows.Add(row);
        }
        return rules;
    }

    private void Save()
    {
        DungeonRulesFile.Rules rules = Read(out List<string> errors);
        if (errors.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("Fix these before saving:") + "\n\n" + string.Join("\n", errors));
            return;
        }
        try
        {
            DungeonRulesFile.Save(rules);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save dungeons.json:\n{0}", e.Message));
            return;
        }
        ReadFile();
        Ui.SetStatus(status, L.F("Saved at {0}. The server uses the new numbers for the next entries.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
    }

    private void ResetToDefaults()
    {
        loading = true;
        try
        {
            var rules = new DungeonRulesFile.Rules();
            foreach (DataGridViewRow r in grid.Rows)
                rules.Rows.Add(new DungeonRulesFile.Row { Type = r.Tag as string ?? "", Label = Convert.ToString(r.Cells["dungeon"].Value) ?? "" });
            Show(rules);
        }
        finally
        {
            loading = false;
        }
        Changed();
        Ui.SetStatus(status, L.T("Starting numbers are on the form. Save to keep them."), TextRole.Warn);
    }

    private void Changed()
    {
        if (loading) return;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool dirty = HasUnsavedChanges;
        saveButton.Enabled = dirty;
        undoButton.Enabled = dirty;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) italicFont?.Dispose();
        base.Dispose(disposing);
    }
}
