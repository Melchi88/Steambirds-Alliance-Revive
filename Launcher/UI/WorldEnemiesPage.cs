using System.Globalization;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.UI;

// How enemies spawn in the open world (Server > Open world > Map > Enemies): the numbers of world.json > enemies.
// Which enemies live in each biome is WorldBiomeEnemiesPage.
internal sealed class WorldEnemiesPage : UserControl
{
    // One number of world.json > enemies.
    private sealed class Field
    {
        public Field(string key, string label, string tip, decimal min, decimal max, int decimals, decimal increment, decimal fallback, string parent = "enemies")
        {
            Parent = parent;
            Key = key;
            Label = label;
            Tip = tip;
            Min = min;
            Max = max;
            Decimals = decimals;
            Increment = increment;
            Fallback = fallback;
        }

        // The object of world.json the key is in: "enemies" for most, "spawn" for the safe zone.
        public string Parent { get; }
        public string Key { get; }
        public string Label { get; }
        public string Tip { get; }
        public decimal Min { get; }
        public decimal Max { get; }
        public int Decimals { get; }
        public decimal Increment { get; }
        public decimal Fallback { get; }
        public NumberBox Box { get; set; } = null!;
        public decimal Loaded { get; set; }
    }

    private readonly LauncherContext context;
    private readonly List<Field> fields;
    private readonly ThemedCheckBox enabledBox;
    private readonly ThemedCheckBox readyBox;
    private readonly ThemedCheckBox pickBox;
    private readonly ThemedButton saveSettings;
    private readonly ThemedButton undoSettings;
    private readonly Label settingsStatus;
    private bool enabledLoaded = true;
    private bool readyLoaded;
    private bool pickLoaded = true;
    private bool loadingSettings;
    private readonly ThemedButton resetSettings;

    public WorldEnemiesPage(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;
        // The unit catalog and the pictures come from the editor's assets (normally loaded by the map editor tab).
        if (EditorAssets.Current.Folder.Length == 0) EditorAssets.Load(context.GameFolder);

        // ---------------------------------------------------------------- numbers
        fields = new List<Field>
        {
            new Field("density", L.T("Enemy density"),
                L.T("How full the world is around each player. 1 keeps the distance between spawn sites and gives each player the per-player count below. 2 (the default) places twice as many spawn sites and lets each player keep twice as many enemies alive nearby. 4 is the fullest. The old world shared one cap among everybody. Spawn sites change the next time the world is built; how many stay alive applies at once."),
                0.5m, 4m, 2, 0.25m, 2m),
            new Field("spawnRadius", L.T("A spawn site wakes up when a player is closer than"),
                L.T("Distance (units) from a player at which a spawn site creates its enemies. Farther away the land is empty."), 40, 400, 0, 10, 150),
            new Field("despawnRadius", L.T("Enemies are taken away when every player is farther than"),
                L.T("Distance (units) from every player beyond which an enemy group is removed. It stays at least 30 units above the spawn distance."), 70, 800, 0, 10, 260),
            new Field("wakeRadius", L.T("A sleeping enemy attacks when a player is closer than"),
                L.T("Enemies are created asleep. They wake up when a player comes this close (units) or when they are hit."), 10, 300, 0, 5, 75),
            new Field("freezeDistance", L.T("Enemies far from every player freeze when none is closer than (0 = never)"),
                L.T("An enemy whose whole family (what it summoned, what summoned it, its formation, its group) has no player within this distance (units) stands still and thinks and shoots nothing, until a player comes this close to any of them or something hits it (it stays awake 10 seconds after a hit). The game's own distance is 20. 0 = never freeze: enemies keep running wherever they are. Bosses and the other units the game never deactivates keep running. A sleeping enemy first wakes by the wake distance above; it freezes again when the players are beyond this one."),
                0, (decimal)SteambirdsShared.AiRoomRules.FreezeMax, 0, 5, (decimal)SteambirdsShared.AiRoomRules.WorldFreezeDefault),
            new Field("viewRadius", L.T("A player sees enemies within (0 = all)"),
                L.T("A client is only told about the enemies within this distance of its plane, so the radar does not fill with arrows. 0 tells every player about every enemy. Keep it above the wake distance."), 0, 800, 0, 10, 90),
            new Field("maxAlive", L.T("Enemies per player, before density"),
                L.T("How many enemies from spawn sites one player keeps alive, before Enemy density multiplies it. Each player has their own count, but players close together (within the spawn distance of each other) share one. 100 at density 2 keeps 200 near that player or that group."), 1, SteambirdsShared.WorldEnemyDensity.MaxAliveLimit, 0, 5, 100),
            new Field("maxAlivePerRegion", L.T("Enemies in one map region (0 = no limit)"),
                L.T("The most enemies from spawn sites one map region (a biome zone) keeps alive at once, however many players are in it. Players close together already share one count; this limit is for the whole region. 0 turns it off."), 0, SteambirdsShared.WorldEnemyDensity.RegionMax, 0, 25, SteambirdsShared.WorldEnemyDensity.RegionDefault),
            new Field("siteSpacingTiles", L.T("Distance between spawn sites (tiles)"),
                L.T("A tile is 12 units, before Enemy density. Smaller = more spawn sites. Density 2 places twice as many (the distance is divided by the square root of the density). Applies the next time the world is built."), 1.5m, 30, 1, 0.5m, 4),
            new Field("safeZoneRadius", L.T("No spawn site closer to the spawn point than (units)"),
                L.T("The safe zone around where players are born: no enemy spawn site is placed inside it. Keep it smaller than the starting beach (about 68 units at the default size): a zone that covers the whole beach leaves City Ruins without enemies. The map beside this form draws it, and it follows this number before you save."), 0, 300, 0, 5, 30, "spawn"),
            new Field("groupSizeMax", L.T("Most enemies in a group"),
                L.T("A group is a leader and its followers; a spawn site creates between 2 and this many."), 1, 8, 0, 1, 4),
            new Field("respawnScale", L.T("Respawn time multiplier"),
                L.T("A spawn site rests, after its enemies die, the biome's time (from the game) times the enemies it had times this. 0.5 = twice as fast, 2 = twice as slow."), 0.05m, 100, 2, 0.25m, 1),
            new Field("healthMultiplier", L.T("Health multiplier of the enemies"),
                L.T("Multiplies the health of every enemy and boss the open world creates."), 0.05m, 100, 2, 0.25m, 1),
            new Field("homeLeash", L.T("Home leash (x the game's distance)"),
                L.T("How far a player can pull the enemies the game gives a leash (90 units, 45 to 60 units out) from where they were born before they turn back: they show a !, fly home without shooting and get half their health back. 1 = the game's own distance, 2 = twice as far, 3 = three times, 0 = no leash. Applies at once."), 0, (decimal)SteambirdsShared.HomeLeashRules.Max, 2, 0.25m, (decimal)SteambirdsShared.HomeLeashRules.Default),
            new Field("minSpawnDistance", L.T("No new group closer to a player than (units)"),
                L.T("A spawn site waits while a player is closer than this, so nothing pops in beside the plane. The game's own value is 60. 0 = off. It never goes past 80% of the spawn distance."),
                0, (decimal)SteambirdsShared.WorldSpawnRules.MinSpawnDistanceMax, 0, 5, (decimal)SteambirdsShared.WorldSpawnRules.MinSpawnDistanceDefault),
            new Field("questSpawnMinDistance", L.T("A boss or leader the biome keeps comes no closer than (units)"),
                L.T("The units a biome keeps (its bosses, the Five Star, the trains) are placed at the nearest free spawn site that is at least this far from every player. The game's own value is 30. 0 = off."),
                0, (decimal)SteambirdsShared.WorldSpawnRules.QuestSpawnMinDistanceMax, 0, 5, (decimal)SteambirdsShared.WorldSpawnRules.QuestSpawnMinDistanceDefault),
            new Field("bossGapSeconds", L.T("Seconds between the units a biome keeps"),
                L.T("After one of the units a biome keeps (its bosses, the Five Star, the trains) comes in, the next one waits this long, so several bosses do not appear in one blow. The game's own value is 10. 0 = off."),
                0, (decimal)SteambirdsShared.WorldSpawnRules.BossGapSecondsMax, 0, 1, (decimal)SteambirdsShared.WorldSpawnRules.BossGapSecondsDefault),
            new Field("maxGroupsPerCheck", L.T("Most groups made at once (0 = no limit)"),
                L.T("The most enemy groups the spawn sites make in one check of the world (twice a second). A small number spreads the work out when a fast plane reaches many sites at once. 0 = no limit, like the game."),
                0, SteambirdsShared.WorldSpawnRules.GroupsPerCheckMax, 0, 1, SteambirdsShared.WorldSpawnRules.GroupsPerCheckDefault)
        };

        enabledBox = new ThemedCheckBox { Text = L.T("Enemies in the open world") };
        enabledBox.CheckedChanged += (_, _) => UpdateSettingsButtons();
        tip.SetToolTip(enabledBox, L.T("Off: the open world is just the map, with no enemies."));
        readyBox = new ThemedCheckBox { Text = L.T("Only spawn finished units") };
        readyBox.CheckedChanged += (_, _) => UpdateSettingsButtons();
        tip.SetToolTip(readyBox, L.T("On: only units with an AI or a formation of their own marked finished spawn (made by hand, with an AI assistant from a description, or converted from the original game). Units with only a generic AI, or with one generated in batch and not reviewed, stay out, bosses included. Units a tutorial mission asks for, and a boss you spawn yourself, come anyway. The server log lists what was left out."));

        pickBox = new ThemedCheckBox { Text = L.T("Units that choose their target do it") };
        pickBox.CheckedChanged += (_, _) => UpdateSettingsButtons();
        tip.SetToolTip(pickBox, L.T("On: a unit whose AI file says which pilot to go for does it when several pilots are near: the Meowza fights go for the pilot with the most supercharged items equipped, then the highest tiers. Off: every unit goes for the nearest pilot."));

        foreach (Field field in fields)
        {
            Field captured = field;
            captured.Box = new NumberBox
            {
                Minimum = field.Min,
                Maximum = field.Max,
                DecimalPlaces = field.Decimals,
                Increment = field.Increment,
                Value = field.Fallback,
                Width = 88,
                TextAlign = HorizontalAlignment.Right,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 4, 0, 0)
            };
            captured.Box.ValueChanged += (_, _) =>
            {
                if (!loadingSettings) UpdateSettingsButtons();
            };
            tip.SetToolTip(captured.Box, field.Tip);
        }

        // The switch sits above the groups: it turns every enemy in the open world off. The "?" beside it shows what the
        // distances below do around a plane.
        enabledBox.Margin = new Padding(4, 4, 4, 8);
        HelpButton radiiHelp = Ui.Help(L.T("The open world makes enemies around each pilot. These distances say when.\n{figure:world.radii}\n% Pin **Spawn sites** (the white dots of the map) each make a group when a pilot comes near.\n% Lightning **Density** places more sites and lets each pilot keep more enemies alive; **Per player or group** is the count before it.\n% Shield **Safe zone**: no site this close to where pilots are born.\n% Eye The colored line beside a field is its circle on the map.\n[The open world in the help](#world)"),
            L.T("Enemies around a plane"));
        radiiHelp.Margin = new Padding(2, 4, 4, 8);
        FlowLayoutPanel enabledRow = Ui.Flow(enabledBox, radiiHelp);
        enabledRow.Dock = DockStyle.Top;
        readyBox.Margin = new Padding(4, 0, 4, 8);
        readyBox.Dock = DockStyle.Top;
        pickBox.Margin = new Padding(4, 0, 4, 8);
        pickBox.Dock = DockStyle.Top;

        // Distances that draw a circle, then the dots, then the counts that do not draw.
        Card distances = FieldGroup(L.T("On the map"),
            FieldRow(Of("safeZoneRadius"), MapStroke.SafeZone(), L.T("Safe zone")),
            FieldRow(Of("spawnRadius"), MapStroke.Spawn(), L.T("Spawn")),
            FieldRow(Of("wakeRadius"), MapStroke.Wake(), L.T("Wake")),
            FieldRow(Of("freezeDistance"), MapStroke.Freeze(), L.T("Freeze")),
            FieldRow(Of("viewRadius"), MapStroke.View(), L.T("View")),
            FieldRow(Of("despawnRadius"), MapStroke.Despawn(), L.T("Despawn")));
        Card sites = FieldGroup(L.T("Spawn sites"),
            FieldRow(Of("density"), MapStroke.Sites(), L.T("Density")),
            FieldRow(Of("siteSpacingTiles"), MapStroke.Sites(), L.T("Spacing")));
        Card counts = FieldGroup(L.T("Counts"),
            FieldRow(Of("maxAlive"), null, L.T("Per player or group")),
            FieldRow(Of("maxAlivePerRegion"), null, L.T("Per region")),
            FieldRow(Of("groupSizeMax"), null, L.T("Group size")),
            FieldRow(Of("respawnScale"), null, L.T("Respawn")),
            FieldRow(Of("healthMultiplier"), null, L.T("Health")),
            FieldRow(Of("homeLeash"), null, L.T("Home leash (x the game's, 0 = off)")));
        Card pacing = FieldGroup(L.T("Spawn pacing"),
            FieldRow(Of("minSpawnDistance"), MapStroke.MinSpawn(), L.T("No spawn within (units)")),
            FieldRow(Of("questSpawnMinDistance"), MapStroke.QuestMin(), L.T("Boss no closer than (units)")),
            FieldRow(Of("bossGapSeconds"), null, L.T("Between bosses (seconds)")),
            FieldRow(Of("maxGroupsPerCheck"), null, L.T("Groups per check (0 = all)")));

        var groups = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 0, 8, 8)
        };
        // Last added is docked first, so Distances stays on top.
        groups.Controls.Add(counts);
        groups.Controls.Add(pacing);
        groups.Controls.Add(sites);
        groups.Controls.Add(distances);

        var settingsBody = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        settingsBody.Controls.Add(groups);
        settingsBody.Controls.Add(pickBox);
        settingsBody.Controls.Add(readyBox);
        settingsBody.Controls.Add(enabledRow);
        settingsBody.Resize += (_, _) =>
        {
            int width = Math.Max(180, settingsBody.ClientSize.Width - (settingsBody.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0) - 8);
            foreach (Control card in groups.Controls) card.Width = width;
        };

        saveSettings = Ui.Primary(L.T("Save"), (_, _) => SaveSettings());
        undoSettings = Ui.Button(L.T("Undo changes"), (_, _) => LoadSettings());
        resetSettings = Ui.Button(ServerDefaultsPrompt.ButtonText, (_, _) => ResetSettingsToDefaults());
        tip.SetToolTip(resetSettings, ServerDefaultsPrompt.ButtonTip(L.T("every number and the switch of this tab")));
        settingsStatus = Ui.Wrapping("", 420, gray: true);
        settingsStatus.Dock = DockStyle.Top;
        FlowLayoutPanel settingsButtons = Ui.WrapFlow(saveSettings, undoSettings, resetSettings);
        settingsButtons.Dock = DockStyle.Top;
        var settingsBar = new Panel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        settingsBar.Controls.Add(settingsStatus);
        settingsBar.Controls.Add(settingsButtons);

        var settingsCard = new Panel { Dock = DockStyle.Fill };
        settingsCard.Controls.Add(settingsBody);
        settingsCard.Controls.Add(settingsBar);

        Controls.Add(settingsCard);
        LoadSettings();
    }

    // ================================================================== numbers (world.json > enemies)

    private static string WorldFile => LauncherPaths.ServerFile("world.json");

    private void LoadSettings()
    {
        loadingSettings = true;
        try
        {
            Dictionary<string, JsoncProperty> values = ReadEnemiesObject("enemies", out string? problem);
            Dictionary<string, JsoncProperty> spawnValues = ReadEnemiesObject("spawn", out _);
            foreach (Field field in fields)
            {
                decimal value = field.Fallback;
                if ((field.Parent == "spawn" ? spawnValues : values).TryGetValue(field.Key, out JsoncProperty? property) &&
                    decimal.TryParse(property.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed))
                    value = parsed;
                value = Math.Min(field.Max, Math.Max(field.Min, value));
                field.Box.Value = value;
                field.Loaded = value;
            }
            enabledLoaded = !values.TryGetValue("enabled", out JsoncProperty? enabled) || enabled.RawValue != "false";
            enabledBox.Checked = enabledLoaded;
            readyLoaded = values.TryGetValue("readyOnly", out JsoncProperty? ready) && ready.RawValue == "true";
            readyBox.Checked = readyLoaded;
            pickLoaded = !values.TryGetValue("aiTargetPriority", out JsoncProperty? pick) || pick.RawValue != "false";
            pickBox.Checked = pickLoaded;
            if (problem != null) Ui.SetStatus(settingsStatus, problem, TextRole.Warn);
            else Ui.SetStatus(settingsStatus, L.T("The server reads world.json by itself. How many enemies each player keeps applies at once. The circles on the map follow these numbers before you save. Spawn sites change on the map when you save."), TextRole.Muted);
        }
        finally
        {
            loadingSettings = false;
        }
        UpdateSettingsButtons();
    }

    // The properties of one object of world.json ("enemies" or "spawn"). Only the "enemies" one reports a problem: the page works on the
    // defaults without the other.
    private Dictionary<string, JsoncProperty> ReadEnemiesObject(string parentKey, out string? problem)
    {
        problem = null;
        var result = new Dictionary<string, JsoncProperty>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(WorldFile))
            {
                problem = L.T("world.json does not exist yet. Start the server once: it creates the file with these values.");
                return result;
            }
            string text = TextFiles.ReadKeepingBom(WorldFile, out _);
            JsoncProperty? parent = JsoncFile.ReadTopLevel(text)
                .FirstOrDefault(p => p.Kind == JsoncKind.Object && p.Key.Equals(parentKey, StringComparison.OrdinalIgnoreCase));
            if (parent == null)
            {
                if (parentKey != "enemies") return result;
                problem = L.T("world.json has no \"enemies\" section: these are the defaults. Saving cannot change the file.");
                return result;
            }
            foreach (JsoncProperty property in JsoncFile.ReadTopLevel(parent.RawValue)) result[property.Key] = property;
        }
        catch (Exception e)
        {
            problem = L.F("Could not read world.json: {0}", e.Message);
        }
        return result;
    }

    // Puts the default value back on the numbers and the switch of the Enemies tab (the "enemies" object of world.json).
    private void ResetSettingsToDefaults()
    {
        var keys = new HashSet<string>(fields.Where(f => f.Parent == "enemies").Select(f => f.Key), StringComparer.OrdinalIgnoreCase) { "enabled", "readyOnly", "aiTargetPriority" };
        var spawnKeys = new HashSet<string>(fields.Where(f => f.Parent == "spawn").Select(f => f.Key), StringComparer.OrdinalIgnoreCase);
        string? status = ServerDefaultsPrompt.RunKeys(FindForm(), new[]
        {
            new ServerDefaultsPrompt.Target("world.json", keys.Contains, "enemies"),
            new ServerDefaultsPrompt.Target("world.json", spawnKeys.Contains, "spawn")
        }, SettingsChanged);
        if (status == null) return;
        LoadSettings();
        Ui.SetStatus(settingsStatus, status, TextRole.Good);
    }

    private bool SettingsChanged => enabledBox.Checked != enabledLoaded || readyBox.Checked != readyLoaded || pickBox.Checked != pickLoaded || fields.Any(f => f.Box.Value != f.Loaded);

    // The map draws these numbers as they are typed, before Save.
    public event Action? DrawnChanged;

    public bool EnemiesOn => enabledBox.Checked;

    public bool FieldDirty(string key)
    {
        if (key.Equals("enabled", StringComparison.OrdinalIgnoreCase)) return enabledBox.Checked != enabledLoaded;
        Field? field = fields.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return field != null && field.Box.Value != field.Loaded;
    }

    public float FieldValue(string key)
    {
        Field? field = fields.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return field == null ? 0f : (float)field.Box.Value;
    }

    private Field Of(string key) => fields.First(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    // One number, with the stroke of the circle it moves. The tip on the label is the long explanation.
    private Control FieldRow(Field field, MapStroke? stroke, string labelText)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 3,
            Height = 32,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 2)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, stroke == null ? 0f : 40f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96f));
        if (stroke != null)
        {
            stroke.Anchor = AnchorStyles.Left;
            stroke.Margin = new Padding(0, 8, 0, 0);
            row.Controls.Add(stroke, 0, 0);
            context.ToolTip.SetToolTip(stroke, field.Tip);
        }
        var label = new Label
        {
            Text = labelText,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(stroke == null ? 0 : 4, 0, 6, 0)
        };
        context.ToolTip.SetToolTip(label, field.Tip);
        row.Controls.Add(label, 1, 0);
        row.Controls.Add(field.Box, 2, 0);
        return row;
    }

    private static Card FieldGroup(string title, params Control[] rows)
    {
        var body = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < rows.Length; i++)
        {
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            body.Controls.Add(rows[i], 0, i);
        }
        body.RowCount = rows.Length;
        Card card = Ui.Group(title, body);
        card.Dock = DockStyle.Top;
        card.AutoSize = true;
        card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        card.Margin = new Padding(0, 0, 0, 8);
        return card;
    }

    private void UpdateSettingsButtons()
    {
        if (loadingSettings) return;
        saveSettings.Enabled = SettingsChanged;
        undoSettings.Enabled = SettingsChanged;
        DrawnChanged?.Invoke();
    }

    private void SaveSettings()
    {
        try
        {
            if (!File.Exists(WorldFile))
            {
                Ui.ShowInfo(FindForm(), L.T("world.json does not exist yet. Start the server once: it creates the file."));
                return;
            }
            var changes = new Dictionary<string, string>();
            var spawnChanges = new Dictionary<string, string>();
            foreach (Field field in fields)
            {
                if (field.Box.Value == field.Loaded) continue;
                (field.Parent == "spawn" ? spawnChanges : changes)[field.Key] = JsoncFile.FormatNumber(field.Box.Value, field.Decimals > 0);
            }
            if (enabledBox.Checked != enabledLoaded) changes["enabled"] = JsoncFile.FormatBool(enabledBox.Checked);
            if (readyBox.Checked != readyLoaded) changes["readyOnly"] = JsoncFile.FormatBool(readyBox.Checked);
            if (pickBox.Checked != pickLoaded) changes["aiTargetPriority"] = JsoncFile.FormatBool(pickBox.Checked);

            string text = TextFiles.ReadKeepingBom(WorldFile, out bool hasBom);
            string result = JsoncFile.ApplyChangesIn(text, "enemies", changes, out List<string> missing);
            if (spawnChanges.Count > 0)
            {
                result = JsoncFile.ApplyChangesIn(result, "spawn", spawnChanges, out List<string> spawnMissing);
                missing.AddRange(spawnMissing);
            }
            if (missing.Count > 0)
            {
                Ui.ShowError(FindForm(), L.T("world.json has no \"enemies\" section."));
                return;
            }
            TextFiles.WriteAtomic(WorldFile, result, hasBom);
            LoadSettings();
            Ui.SetStatus(settingsStatus, L.F("Saved at {0}. The server reads it again by itself.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not change {0}:\n{1}", WorldFile, e.Message));
        }
    }

    public bool HasUnsavedChanges => SettingsChanged;
}
