using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "Open world carriers" tab of the "Maps and dungeons" page (world.json: carriers and carrierDrops): how dungeon carriers come to
// the open world (on a timer, dropped by enemies, or both), how likely they are, and which dungeon comes from which biome.
// It has its own Save: the toolbar of the page saves dungeons.json.
internal sealed class CarrierSettingsPanel : UserControl
{
    private static readonly (string Value, string Label)[] Modes =
    {
        (CarrierDropRules.ModeTimer, L.T("On a timer, at random places")),
        (CarrierDropRules.ModeKills, L.T("Dropped by the enemies the players shoot down")),
        (CarrierDropRules.ModeBoth, L.T("Both"))
    };

    private readonly LauncherContext context;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly Label status;

    private readonly CheckBox enabled;
    private readonly ThemedComboBox mode;
    private readonly NumberBox everySeconds;
    private readonly NumberBox maxAtOnce;
    private readonly NumberBox lifetime;
    private readonly NumberBox minDistance;
    private readonly NumberBox maxDistance;
    private readonly NumberBox chance;
    private readonly NumberBox bossChance;
    private readonly NumberBox tierRange;
    private readonly NumberBox dropMaxAtOnce;
    private readonly NumberBox cooldown;
    private readonly NumberBox dropLifetime;
    private readonly CheckBox nearEnemy;
    private readonly NumberBox distance;
    private readonly CheckBox countSummoned;
    private readonly CheckBox announce;
    private readonly NumberBox tutorialBoost;
    private readonly CheckBox takeTutorialMission;
    private readonly DataGridView grid;

    private readonly Card timerCard;
    private readonly Card dropsCard;
    private readonly Card tutorialCard;
    private readonly Card dungeonsCard;
    private readonly Label dungeonsNote;

    // The zones of the open world with their tiers (world-enemy-defaults.json); empty until the server has written it.
    private List<WorldEnemyRegion> regions = new List<WorldEnemyRegion>();
    private CarrierSettingsFile loaded = new CarrierSettingsFile();
    private DateTime stamp = DateTime.MinValue;
    private bool loading;
    private bool dirty;

    public CarrierSettingsPanel(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => Reload());
        status = Ui.Note("");
        FlowLayoutPanel toolbar = Ui.WrapFlow(saveButton, undoButton, status,
            Ui.Help(L.T("A carrier is a dungeon portal that appears in the open world (world.json, read again by itself).\n% Clock **On a timer**: every few minutes, a carrier of a random open dungeon.\n% Star **Dropped by enemies**: each enemy a player shoots down has a small chance to open one, for a dungeon whose tier is near the tier of the biome where it fell.\n% Info The same dungeon never has two carriers. Pilots who have not finished the tutorial missions also roll, with a higher chance, for the dungeons of the missions they miss.\n> Which dungeons exist and are on: [the table of maps](show:server/maps.list)."),
                L.T("Open world carriers")));
        toolbar.Dock = DockStyle.Top;
        toolbar.Padding = new Padding(0, 0, 0, 6);

        // ------------------------------------------------------------ when
        enabled = Switch(L.T("Dungeon carriers in the open world"));
        mode = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
        foreach ((_, string label) in Modes) mode.Items.Add(label);
        mode.SelectedIndex = 0;
        mode.SelectedIndexChanged += (_, _) => Changed();
        Card whenCard = MapsPage.SettingsGroup(L.T("When carriers appear"),
            MapsPage.Field("", enabled),
            MapsPage.Field(L.T("How they appear:"), mode));

        // ------------------------------------------------------------ timer
        everySeconds = Box(10, 86400, 0, 30);
        maxAtOnce = Box(0, 12, 0, 1);
        lifetime = Box(30, 86400, 0, 30);
        minDistance = Box(0, 2000, 0, 10);
        maxDistance = Box(0, 2000, 0, 10);
        tip.SetToolTip(maxAtOnce, L.T("Most carriers from the timer in the world at the same time."));
        tip.SetToolTip(minDistance, L.T("Distance from the spawn point where carriers from the timer may appear."));
        tip.SetToolTip(maxDistance, L.T("Distance from the spawn point where carriers from the timer may appear."));
        timerCard = MapsPage.SettingsGroup(L.T("Timed carriers"),
            MapsPage.Field(L.T("One every (seconds):"), everySeconds),
            MapsPage.Field(L.T("At most at once:"), maxAtOnce),
            MapsPage.Field(L.T("Stays (seconds):"), lifetime),
            MapsPage.Field(L.T("Nearest to the spawn:"), minDistance),
            MapsPage.Field(L.T("Farthest from the spawn:"), maxDistance));

        // ------------------------------------------------------------ drops
        chance = Box(0, 100, 2, 0.5m);
        bossChance = Box(0, 100, 2, 1m);
        tierRange = Box(0, CarrierDropRules.MaxTier, 0, 1);
        dropMaxAtOnce = Box(0, 12, 0, 1);
        cooldown = Box(0, 86400, 0, 30);
        dropLifetime = Box(30, 86400, 0, 30);
        nearEnemy = Switch(L.T("Appears near the enemy that fell"));
        distance = Box(20, 300, 0, 10);
        countSummoned = Switch(L.T("Summoned units count too"));
        announce = Switch(L.T("Tell everyone in the chat"));
        tip.SetToolTip(chance, L.T("Chance, in percent, that shooting down an ordinary enemy opens a carrier. Keep it small: players shoot down many enemies a minute."));
        tip.SetToolTip(bossChance, L.T("Chance, in percent, for a boss."));
        tip.SetToolTip(tierRange, L.T("A dungeon can drop when its tier is at most this far from the tier of the biome. The closer the tier, the likelier. 0 = only the same tier."));
        tip.SetToolTip(cooldown, L.T("After a carrier drops, no other one drops for this long."));
        tip.SetToolTip(dropMaxAtOnce, L.T("Most carriers dropped by enemies in the world at the same time."));
        tip.SetToolTip(nearEnemy, L.T("On: the carrier appears a little way from where the enemy fell. Off: at a random place, between the distances of the timer."));
        tip.SetToolTip(countSummoned, L.T("Off: units another unit called (a boss's minions, missiles) never drop a carrier, so they cannot be farmed."));
        dropsCard = MapsPage.SettingsGroup(L.T("Dropped by enemies"),
            MapsPage.Field(L.T("Chance per enemy (%):"), chance),
            MapsPage.Field(L.T("Chance per boss (%):"), bossChance),
            MapsPage.Field(L.T("Tier range (±):"), tierRange),
            MapsPage.Field(L.T("At most at once:"), dropMaxAtOnce),
            MapsPage.Field(L.T("Wait between drops (seconds):"), cooldown),
            MapsPage.Field(L.T("Stays (seconds):"), dropLifetime),
            MapsPage.Field("", nearEnemy),
            MapsPage.Field(L.T("How far from it:"), distance),
            MapsPage.Field("", countSummoned),
            MapsPage.Field("", announce));

        // ------------------------------------------------------------ tutorial
        tutorialBoost = Box(0, 100, 1, 1m);
        takeTutorialMission = Switch(L.T("Flying into its carrier takes the tutorial mission"));
        tip.SetToolTip(tutorialBoost, L.T("The chances above are multiplied by this for the tutorial mission dungeons of a pilot who has not finished them. 1 = no extra chance, 0 = they never drop."));
        tip.SetToolTip(takeTutorialMission, L.T("On: a pilot whose next mission is that dungeon gets the mission when they fly into the carrier, so the run counts. Off: only the Mission Transport gives it."));
        tutorialCard = MapsPage.SettingsGroup(L.T("Tutorial missions (the Forward Base and the Catipede Nest)"),
            MapsPage.Field(L.T("Chance for pilots who miss them ×:"), tutorialBoost),
            MapsPage.Field("", takeTutorialMission));

        // ------------------------------------------------------------ dungeons
        grid = new DataGridView
        {
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            EditMode = DataGridViewEditMode.EditOnEnter,
            Height = 260
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = L.T("Dungeon"), Width = 210, ReadOnly = true });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "drops", HeaderText = L.T("Drops"), Width = 60 });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "gameTier",
            HeaderText = L.T("Game tier"),
            Width = 80,
            ReadOnly = true,
            ToolTipText = L.T("The tier the game shows on the carrier of the dungeon.")
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "tier",
            HeaderText = L.T("Drop tier"),
            Width = 105,
            ToolTipText = L.T("The tier that decides which biomes open the dungeon. Empty = the game's tier. The carrier still shows the game's tier.")
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "biomes",
            HeaderText = L.T("Biomes whose enemies can drop it"),
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 200
        });
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) =>
        {
            if (loading || e.RowIndex < 0) return;
            FillBiomes(grid.Rows[e.RowIndex]);
            Changed();
        };
        grid.DataError += (_, e) => e.ThrowException = false;
        dungeonsNote = Ui.Note("");
        dungeonsNote.Dock = DockStyle.Top;
        var framed = Ui.Framed(grid);
        framed.Dock = DockStyle.Top;
        framed.Height = 270;
        dungeonsCard = new Card
        {
            Title = L.T("Which dungeons drop, and where"),
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 10)
        };
        dungeonsCard.Controls.Add(framed);
        dungeonsCard.Controls.Add(dungeonsNote);

        enabled.CheckedChanged += (_, _) => Changed();
        nearEnemy.CheckedChanged += (_, _) => Changed();
        countSummoned.CheckedChanged += (_, _) => Changed();
        announce.CheckedChanged += (_, _) => Changed();
        takeTutorialMission.CheckedChanged += (_, _) => Changed();
        tierRange.ValueChanged += (_, _) =>
        {
            if (!loading) FillAllBiomes();
        };

        var stack = Ui.Table(1);
        stack.Dock = DockStyle.Top;
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        foreach (Card card in new[] { whenCard, timerCard, dropsCard, tutorialCard, dungeonsCard })
        {
            card.Dock = DockStyle.Fill;
            Ui.AddRow(stack, card);
        }
        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(stack);

        Controls.Add(scroller);
        Controls.Add(toolbar);

        context.GameDataChanged += OnGameData;
        Disposed += (_, _) => context.GameDataChanged -= OnGameData;
        Reload();
    }

    // The tab is shown again: what changed on disk meanwhile is read, unless there are unsaved changes.
    public void ShowAgain()
    {
        if (!dirty) Reload();
    }

    private void OnGameData()
    {
        if (!dirty) Reload();
    }

    private NumberBox Box(decimal min, decimal max, int decimals, decimal step)
    {
        var box = new NumberBox { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = step, Width = 90, TextAlign = HorizontalAlignment.Right };
        box.ValueChanged += (_, _) => Changed();
        return box;
    }

    private static CheckBox Switch(string text) => new ThemedCheckBox { Text = text, OffText = text, Switch = true };

    private static void Set(NumberBox box, double value) => box.Value = (decimal)Math.Clamp(value, (double)box.Minimum, (double)box.Maximum);

    private void Reload()
    {
        loading = true;
        try
        {
            grid.Rows.Clear();
            regions = WorldEnemyFiles.LoadDefaults(out _) ?? new List<WorldEnemyRegion>();
            stamp = CarrierSettingsFile.Stamp();
            dirty = false;
            if (!CarrierSettingsFile.Exists)
            {
                Ui.SetStatus(status, L.T("world.json does not exist yet: start the server once."), TextRole.Warn);
                loaded = new CarrierSettingsFile();
                return;
            }

            loaded = CarrierSettingsFile.Load();
            stamp = CarrierSettingsFile.Stamp();
            enabled.Checked = loaded.Enabled;
            int index = Array.FindIndex(Modes, m => m.Value == loaded.Mode);
            mode.SelectedIndex = index >= 0 ? index : 0;
            Set(everySeconds, loaded.EverySeconds);
            Set(maxAtOnce, loaded.MaxAtOnce);
            Set(lifetime, loaded.LifetimeSeconds);
            Set(minDistance, loaded.MinDistance);
            Set(maxDistance, loaded.MaxDistance);
            Set(chance, loaded.Chance);
            Set(bossChance, loaded.BossChance);
            Set(tierRange, loaded.TierRange);
            Set(dropMaxAtOnce, loaded.DropMaxAtOnce);
            Set(cooldown, loaded.CooldownSeconds);
            Set(dropLifetime, loaded.DropLifetimeSeconds);
            nearEnemy.Checked = loaded.NearEnemy;
            Set(distance, loaded.Distance);
            countSummoned.Checked = loaded.CountSummoned;
            announce.Checked = loaded.Announce;
            Set(tutorialBoost, loaded.TutorialBoost);
            takeTutorialMission.Checked = loaded.TakeTutorialMission;
            FillDungeons();
            Ui.SetStatus(status, "", TextRole.Muted);
        }
        catch (Exception e)
        {
            Ui.SetStatus(status, L.F("Could not read world.json: {0}", e.Message), TextRole.Bad);
        }
        finally
        {
            loading = false;
            UpdateState();
        }
    }

    // The dungeons of dungeons.json (the tutorial's included), with what carrierDrops says of each one.
    private void FillDungeons()
    {
        if (!DungeonCatalogFile.Exists) return;
        List<DungeonCatalogFile.Dungeon> dungeons;
        try
        {
            dungeons = DungeonCatalogFile.Load().Dungeons;
        }
        catch (Exception e)
        {
            Ui.SetStatus(status, L.F("Could not read dungeons.json: {0}", e.Message), TextRole.Bad);
            return;
        }

        foreach (DungeonCatalogFile.Dungeon dungeon in dungeons)
        {
            loaded.Dungeons.TryGetValue(dungeon.Type, out CarrierSettingsFile.Dungeon? own);
            GameConfig.Terrain? terrain = context.GameData.Terrains.FirstOrDefault(t => string.Equals(t.Name, dungeon.Type, StringComparison.OrdinalIgnoreCase));
            string name = dungeon.Name.Length > 0 ? dungeon.Name : terrain?.DisplayName is { Length: > 0 } shown ? shown : dungeon.Type;
            if (!dungeon.Active) name = L.F("{0} (off in the Maps tab)", name);

            int row = grid.Rows.Add();
            DataGridViewRow cells = grid.Rows[row];
            cells.Tag = dungeon.Type;
            cells.Cells["name"].Value = name;
            cells.Cells["drops"].Value = own?.Enabled ?? true;
            cells.Cells["gameTier"].Value = terrain != null ? terrain.Tier.ToString(CultureInfo.InvariantCulture) : "?";
            cells.Cells["tier"].Value = own?.Tier?.ToString(CultureInfo.InvariantCulture) ?? "";
            if (!dungeon.Active) cells.DefaultCellStyle.ForeColor = Theme.ColorOf(TextRole.Muted);
            FillBiomes(cells);
        }
        int height = grid.ColumnHeadersHeight + grid.Rows.Cast<DataGridViewRow>().Sum(r => r.Height) + 4;
        if (grid.Parent is Card framed) framed.Height = Math.Clamp(height + 10, 110, 640);
    }

    private void FillAllBiomes()
    {
        foreach (DataGridViewRow row in grid.Rows) FillBiomes(row);
    }

    // The zones of the open world whose enemies can drop the dungeon of the row, with the tiers in the form now.
    private void FillBiomes(DataGridViewRow row)
    {
        string type = row.Tag as string ?? "";
        string own = (Convert.ToString(row.Cells["tier"].Value) ?? "").Trim();
        string game = Convert.ToString(row.Cells["gameTier"].Value) ?? "";
        string text = own.Length > 0 ? own : game;
        string biomes;
        if (row.Cells["drops"].Value is not true)
        {
            biomes = "-";
        }
        else if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tier))
        {
            biomes = L.T("Unknown: the tier of the dungeon is not known.");
        }
        else
        {
            int range = (int)tierRange.Value;
            if (regions.Count == 0)
            {
                biomes = L.F("Zones of tier {0} to {1}", Math.Max(0, tier - range), Math.Min(CarrierDropRules.MaxTier, tier + range));
            }
            else
            {
                List<string> zones = regions.Where(r => CarrierDropRules.Similar(r.Tier, tier, range))
                    .OrderBy(r => r.Tier).Select(r => (r.Zone.Length > 0 ? r.Zone : r.Key) + " (" + r.Tier.ToString(CultureInfo.InvariantCulture) + ")").ToList();
                biomes = zones.Count > 0 ? string.Join(", ", zones) : L.T("None: raise the tier range or change the drop tier.");
            }
            if (CampaignDungeons.IsCampaign(type)) biomes = L.F("Only for pilots who miss the mission: {0}", biomes);
        }
        row.Cells["biomes"].Value = biomes;
        row.Cells["biomes"].ToolTipText = biomes;
    }

    private void Changed()
    {
        if (loading) return;
        dirty = true;
        Ui.SetStatus(status, L.T("Unsaved changes."), TextRole.Warn);
        UpdateState();
    }

    // What the chosen mode does not use is grayed out.
    private void UpdateState()
    {
        string chosen = Modes[Math.Max(0, mode.SelectedIndex)].Value;
        bool timer = enabled.Checked && CarrierDropRules.UsesTimer(chosen);
        bool kills = enabled.Checked && CarrierDropRules.UsesKills(chosen);
        mode.Enabled = enabled.Checked;
        timerCard.Enabled = timer;
        dropsCard.Enabled = kills;
        tutorialCard.Enabled = kills;
        grid.Enabled = kills;
        distance.Enabled = nearEnemy.Checked;
        dungeonsNote.Text = kills ? "" : L.T("Used when carriers are dropped by enemies.");
        dungeonsNote.Visible = !kills;
        saveButton.Enabled = dirty && CarrierSettingsFile.Exists;
        undoButton.Enabled = dirty;
    }

    private void Save()
    {
        grid.EndEdit();
        ValidateChildren();

        var file = new CarrierSettingsFile
        {
            Enabled = enabled.Checked,
            Mode = Modes[Math.Max(0, mode.SelectedIndex)].Value,
            EverySeconds = (double)everySeconds.Value,
            MaxAtOnce = (int)maxAtOnce.Value,
            LifetimeSeconds = (double)lifetime.Value,
            MinDistance = (double)minDistance.Value,
            MaxDistance = (double)maxDistance.Value,
            Chance = (double)chance.Value,
            BossChance = (double)bossChance.Value,
            TierRange = (int)tierRange.Value,
            TutorialBoost = (double)tutorialBoost.Value,
            TakeTutorialMission = takeTutorialMission.Checked,
            DropMaxAtOnce = (int)dropMaxAtOnce.Value,
            CooldownSeconds = (double)cooldown.Value,
            DropLifetimeSeconds = (double)dropLifetime.Value,
            NearEnemy = nearEnemy.Checked,
            Distance = (double)distance.Value,
            CountSummoned = countSummoned.Checked,
            Announce = announce.Checked
        };
        // What was set for a dungeon that is not in the list now is kept.
        foreach (KeyValuePair<string, CarrierSettingsFile.Dungeon> pair in loaded.Dungeons) file.Dungeons[pair.Key] = pair.Value;

        var errors = new List<string>();
        foreach (DataGridViewRow row in grid.Rows)
        {
            string type = row.Tag as string ?? "";
            var own = new CarrierSettingsFile.Dungeon { Enabled = row.Cells["drops"].Value is true };
            string text = (Convert.ToString(row.Cells["tier"].Value) ?? "").Trim();
            if (text.Length > 0)
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tier) && tier >= 0 && tier <= CarrierDropRules.MaxTier)
                    own.Tier = tier;
                else
                    errors.Add(L.F("{0}: \"Drop tier\" must be a whole number from 0 to 10, or empty.", Convert.ToString(row.Cells["name"].Value)));
            }
            file.Dungeons[type] = own;
        }
        if (errors.Count > 0)
        {
            Ui.ShowError(FindForm(), L.T("Fix these before saving:") + "\n\n" + string.Join("\n", errors));
            return;
        }

        try
        {
            file.Save();
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save world.json:\n{0}", e.Message));
            return;
        }
        Reload();
        Ui.SetStatus(status, L.F("Saved at {0}. The server reads world.json again by itself.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
    }
}
