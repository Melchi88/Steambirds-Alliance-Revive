using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsShared;
using static SteambirdsLauncher.UI.NumberBoxes;

namespace SteambirdsLauncher.UI;

// Difficulty scaling of the enemies by the pilots near them (Shared\Maps\DifficultyRules.cs, a reconstruction: the game has the shape
// of the system but no numbers). One panel, two places: Server > Open world > Difficulty edits "difficulty" of world.json; Server >
// Maps and dungeons > Difficulty edits "difficulty" of dungeons.json, for all the dungeons or for one that has its own. It has its own
// Save, like the carriers panel. The server reads both files again by itself.
internal sealed class DifficultyPanel : UserControl
{
    internal enum Scope
    {
        World,
        Dungeons
    }

    // The numbers on screen (percent for the per-pilot parts, times for the caps).
    private sealed class Values
    {
        public bool Enabled;
        public decimal Radius = (decimal)DifficultyRules.RadiusDefault;
        public decimal Health = (decimal)DifficultyRules.HealthPerPlayerDefault * 100m;
        public decimal Fire = (decimal)DifficultyRules.FireRatePerPlayerDefault * 100m;
        public decimal Group = (decimal)DifficultyRules.GroupSizePerPlayerDefault * 100m;
        public decimal MaxHealth = (decimal)DifficultyRules.MaxHealthScaleDefault;
        public decimal MaxFire = (decimal)DifficultyRules.MaxFireRateScaleDefault;
        public decimal MaxGroup = (decimal)DifficultyRules.MaxGroupScaleDefault;

        public Values Copy() => (Values)MemberwiseClone();

        public bool SameAs(Values other) =>
            Enabled == other.Enabled && Radius == other.Radius && Health == other.Health && Fire == other.Fire && Group == other.Group &&
            MaxHealth == other.MaxHealth && MaxFire == other.MaxFire && MaxGroup == other.MaxGroup;
    }

    private readonly LauncherContext context;
    private readonly Scope scope;
    private readonly ThemedCheckBox enabledBox;
    private readonly NumberBox radius, health, fire, group, maxHealth, maxFire, maxGroup;
    private readonly ThemedComboBox? target;
    private readonly ThemedCheckBox? ownBox;
    private readonly Label preview;
    private readonly Label status;
    private readonly ThemedButton saveButton, undoButton, defaultsButton;
    private readonly List<string> targetTypes = new List<string>();
    private Values loaded = new Values();
    // The settings for all the dungeons, shown when one dungeon follows them (dungeons.json only).
    private Values globalValues = new Values();
    private int shownIndex;
    private bool loadedOwn;
    private bool loading;

    public DifficultyPanel(LauncherContext context, Scope scope)
    {
        this.context = context;
        this.scope = scope;
        ToolTip tip = context.ToolTip;

        enabledBox = new ThemedCheckBox
        {
            Text = L.T("Scale the enemies to the pilots near them"),
            OffText = L.T("Scale the enemies to the pilots near them"),
            Switch = true,
            Margin = new Padding(4, 4, 4, 8)
        };
        tip.SetToolTip(enabledBox, L.T("Off: an enemy is the same for one pilot or for many. On: every pilot beyond the first within the distance below makes the enemies near them tougher, as set here."));

        radius = Box(DifficultyRules.RadiusMin, DifficultyRules.RadiusMax, 0, 5);
        health = Box(0, DifficultyRules.PerPlayerMax * 100f, 0, 5);
        fire = Box(0, DifficultyRules.PerPlayerMax * 100f, 0, 5);
        group = Box(0, DifficultyRules.PerPlayerMax * 100f, 0, 5);
        maxHealth = Box(DifficultyRules.MaxScaleMin, DifficultyRules.MaxScaleMax, 1, 0.5f);
        maxFire = Box(DifficultyRules.MaxScaleMin, DifficultyRules.MaxScaleMax, 1, 0.5f);
        maxGroup = Box(DifficultyRules.MaxScaleMin, DifficultyRules.MaxScaleMax, 1, 0.5f);

        enabledBox.CheckedChanged += (_, _) => Changed();

        Card pilots = MapsPage.SettingsGroup(L.T("Pilots that count"),
            Block(L.T("Count pilots within (units):"), radius,
                L.T("Pilots within this distance of an enemy count for that enemy. Only pilots who are alive count. The first pilot changes nothing; each one more adds the parts below.")));
        Card stats = MapsPage.SettingsGroup(L.T("What each extra pilot adds"),
            Block(L.T("Enemy health (%):"), health,
                L.T("Extra health for each pilot beyond the first. 50 = +50%: with 3 pilots near, 2 extra pilots make an enemy 100% tougher (twice the health). It works as a thicker hull: each hit takes less off the enemy, so the health bar and each pilot's share of the damage still add up, and it follows the pilots as they come and go.")),
            Block(L.T("Rate of fire (%):"), fire,
                L.T("Extra rate of fire for each pilot beyond the first. 10 = +10%. It stands for the damage the enemies deal: the damage of a bullet is taken off the plane by each player's own game, so the server cannot change it, but it can make the enemies shoot more often.")),
            Block(scope == Scope.World ? L.T("Members of a group (%):") : L.T("Members of a group (open world only):"), group,
                scope == Scope.World
                    ? L.T("Extra enemies in a group for each pilot beyond the first, counted when the group appears (the pilots within the distance above of the pilot nearest to it). 50 = +50%: a group of 4 becomes 6 with two pilots. A group you gave exact counts for in the enemy lists is not changed.")
                    : L.T("The rooms of a dungeon have fixed enemies, so this does not apply here. It is the same setting in the open world, where groups are made as pilots come near.")));
        Card caps = MapsPage.SettingsGroup(L.T("Never more than"),
            Block(L.T("Enemy health (times):"), maxHealth, L.T("The most the health of an enemy can be multiplied to, however many pilots are near. 4 = four times the normal health.")),
            Block(L.T("Rate of fire (times):"), maxFire, L.T("The most the rate of fire of an enemy can be multiplied to.")),
            Block(L.T("Members of a group (times):"), maxGroup, L.T("The most the size of a group can be multiplied to (never more than 12 enemies).")));
        if (scope == Scope.Dungeons)
        {
            group.Enabled = false;
            maxGroup.Enabled = false;
        }

        preview = Ui.Wrapping("", 620, gray: false);
        Card previewCard = Ui.Group(L.T("What it does"), preview);
        previewCard.Dock = DockStyle.Top;
        previewCard.AutoSize = true;
        previewCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        previewCard.Margin = new Padding(0, 0, 0, 10);

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => ReadFiles());
        defaultsButton = Ui.Button(L.T("Defaults"), (_, _) => ResetToDefaults());
        tip.SetToolTip(defaultsButton, L.T("Puts the game-style starting numbers on the form (the switch off). Nothing changes until you save."));
        status = Ui.Wrapping("", 620, gray: true);
        FlowLayoutPanel buttons = Ui.WrapFlow(saveButton, undoButton, defaultsButton);
        buttons.Dock = DockStyle.Top;

        Label note = Ui.Wrapping(L.T("A reconstruction: the game has no numbers for this. It is off until you turn it on. The enemies of a boss fight scale the same way as any other enemy."), 620, gray: true);

        var stack = Ui.Table(1);
        stack.Dock = DockStyle.Top;
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        if (scope == Scope.Dungeons)
        {
            target = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
            ownBox = new ThemedCheckBox
            {
                Text = L.T("This dungeon has its own settings"),
                OffText = L.T("This dungeon has its own settings"),
                Switch = true,
                Margin = new Padding(12, 6, 4, 4)
            };
            tip.SetToolTip(target, L.T("Settings for all the dungeons, or for one dungeon that should differ. A dungeon is listed here once it is in dungeons.json (the Maps tab saves them all)."));
            tip.SetToolTip(ownBox, L.T("Off: the dungeon follows the settings for all the dungeons (shown below, not editable). On: this dungeon has the numbers below instead, and they replace the others completely."));
            target.SelectedIndexChanged += (_, _) =>
            {
                if (loading) return;
                // Changes not saved yet belong to the settings that were shown: ask before leaving them.
                if (HasUnsavedChanges && !Ui.Confirm(FindForm(), L.T("Leave these settings without saving? The changes you made will be lost.")))
                {
                    loading = true;
                    try
                    {
                        target.SelectedIndex = shownIndex;
                    }
                    finally
                    {
                        loading = false;
                    }
                    return;
                }
                ReadFiles();
            };
            ownBox.CheckedChanged += (_, _) =>
            {
                if (loading) return;
                // Own settings start from the ones for all the dungeons; giving them up shows those again.
                SetEditable(ownBox.Checked);
                if (!ownBox.Checked)
                {
                    loading = true;
                    try
                    {
                        Show(globalValues);
                    }
                    finally
                    {
                        loading = false;
                    }
                }
                Changed();
            };
            Ui.AddRow(stack, Ui.WrapFlow(Ui.Note(L.T("Settings for:")), target, ownBox));
        }

        Ui.AddRow(stack, enabledBox);
        Ui.AddRow(stack, pilots);
        Ui.AddRow(stack, stats);
        Ui.AddRow(stack, caps);
        Ui.AddRow(stack, previewCard);
        Ui.AddRow(stack, buttons);
        Ui.AddRow(stack, status);
        Ui.AddRow(stack, note);

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(2, 4, 8, 4) };
        scroller.Controls.Add(stack);
        Controls.Add(scroller);

        ReadFiles();
    }

    public bool HasUnsavedChanges => !loading && (!CurrentValues().SameAs(loaded) || OwnChecked != loadedOwn);

    // "All the dungeons" and the open world always edit their own numbers; one dungeon only when it has settings of its own.
    private bool OwnChecked => ownBox == null || TargetType.Length == 0 || ownBox.Checked;

    private string FilePath => scope == Scope.World ? LauncherPaths.ServerFile("world.json") : DungeonCatalogFile.FilePath;

    private string TargetType => target == null || target.SelectedIndex <= 0 || target.SelectedIndex - 1 >= targetTypes.Count ? "" : targetTypes[target.SelectedIndex - 1];

    // ------------------------------------------------------------------ controls

    // A setting is a small "name over field" block, like the ones of the dungeon settings.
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
        field.ValueChanged += (_, _) => Changed();
        return block;
    }

    private void Changed()
    {
        if (loading) return;
        UpdateButtons();
        UpdatePreview();
    }

    private void UpdateButtons()
    {
        bool dirty = HasUnsavedChanges;
        saveButton.Enabled = dirty;
        undoButton.Enabled = dirty;
    }

    private Values CurrentValues() => new Values
    {
        Enabled = enabledBox.Checked,
        Radius = radius.Value,
        Health = health.Value,
        Fire = fire.Value,
        Group = group.Value,
        MaxHealth = maxHealth.Value,
        MaxFire = maxFire.Value,
        MaxGroup = maxGroup.Value
    };

    private void Show(Values v)
    {
        enabledBox.Checked = v.Enabled;
        radius.Value = Clamp(radius, v.Radius);
        health.Value = Clamp(health, v.Health);
        fire.Value = Clamp(fire, v.Fire);
        group.Value = Clamp(group, v.Group);
        maxHealth.Value = Clamp(maxHealth, v.MaxHealth);
        maxFire.Value = Clamp(maxFire, v.MaxFire);
        maxGroup.Value = Clamp(maxGroup, v.MaxGroup);
    }

    // The editable part follows the "own settings" switch: a dungeon that follows the settings for all shows them, greyed.
    private void SetEditable(bool editable)
    {
        enabledBox.Enabled = editable;
        radius.Enabled = health.Enabled = fire.Enabled = maxHealth.Enabled = maxFire.Enabled = editable;
        group.Enabled = maxGroup.Enabled = editable && scope == Scope.World;
        defaultsButton.Enabled = editable;
    }

    private DifficultySettings ToSettings()
    {
        Values v = CurrentValues();
        return DifficultyRules.Fixed(new DifficultySettings
        {
            Enabled = v.Enabled,
            Radius = (float)v.Radius,
            HealthPerPlayer = (float)(v.Health / 100m),
            FireRatePerPlayer = (float)(v.Fire / 100m),
            GroupSizePerPlayer = (float)(v.Group / 100m),
            MaxHealthScale = (float)v.MaxHealth,
            MaxFireRateScale = (float)v.MaxFire,
            MaxGroupScale = (float)v.MaxGroup
        });
    }

    // The line of each pilot count says what an enemy becomes, from the same rules the server uses.
    private void UpdatePreview()
    {
        DifficultySettings d = ToSettings();
        if (d.HealthPerPlayer <= 0f && d.FireRatePerPlayer <= 0f && d.GroupSizePerPlayer <= 0f)
        {
            preview.Text = L.T("Every number is 0: nothing changes.");
            return;
        }

        var lines = new List<string>();
        // Off still shows what the numbers would do, so they can be set before the switch is turned on.
        if (!d.Enabled) lines.Add(L.T("Off now: the enemies are the same for one pilot or for many. With the switch on:"));
        foreach (int pilots in new[] { 1, 2, 4 })
        {
            string head = pilots == 1 ? L.T("1 pilot") : L.F("{0} pilots", pilots);
            string line = L.F("{0}: health x{1}, rate of fire x{2}", head, Times(DifficultyRules.HealthScale(d, pilots)), Times(DifficultyRules.FireRateScale(d, pilots)));
            if (scope == Scope.World) line += L.F(", a group of 4 becomes {0}", DifficultyRules.GroupSize(d, 4, pilots));
            lines.Add(line);
        }
        lines.Add(L.F("Pilots within {0} units of an enemy count for it.", d.Radius.ToString("0", CultureInfo.InvariantCulture)));
        preview.Text = string.Join("\n", lines);
    }

    private static string Times(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private void ResetToDefaults()
    {
        loading = true;
        try
        {
            Show(new Values());
        }
        finally
        {
            loading = false;
        }
        Changed();
    }

    // ------------------------------------------------------------------ files

    private JsonObject? ReadDungeonsRoot(out bool hasBom)
    {
        hasBom = false;
        if (!System.IO.File.Exists(FilePath)) return null;
        string text = TextFiles.ReadKeepingBom(FilePath, out hasBom);
        return JsonNode.Parse(text, new JsonNodeOptions { PropertyNameCaseInsensitive = true },
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
    }

    private static Values FromJson(JsonObject? o, Values fallback)
    {
        if (o == null) return fallback.Copy();
        Values v = fallback.Copy();
        v.Enabled = o["enabled"] is JsonValue e && e.TryGetValue(out bool on) ? on : v.Enabled;
        v.Radius = Num(o["radius"], v.Radius);
        v.Health = Num(o["healthPerPlayer"], v.Health / 100m) * 100m;
        v.Fire = Num(o["fireRatePerPlayer"], v.Fire / 100m) * 100m;
        v.Group = Num(o["groupSizePerPlayer"], v.Group / 100m) * 100m;
        v.MaxHealth = Num(o["maxHealthScale"], v.MaxHealth);
        v.MaxFire = Num(o["maxFireRateScale"], v.MaxFire);
        v.MaxGroup = Num(o["maxGroupScale"], v.MaxGroup);
        return v;
    }

    private static decimal Num(JsonNode? node, decimal fallback)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue(out double d)) return (decimal)d;
            if (value.TryGetValue(out string? s) && decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed)) return parsed;
        }
        return fallback;
    }

    private static JsonObject ToJson(DifficultySettings d) => new JsonObject
    {
        ["enabled"] = d.Enabled,
        ["radius"] = Math.Round(d.Radius, 2),
        ["healthPerPlayer"] = Math.Round(d.HealthPerPlayer, 3),
        ["fireRatePerPlayer"] = Math.Round(d.FireRatePerPlayer, 3),
        ["groupSizePerPlayer"] = Math.Round(d.GroupSizePerPlayer, 3),
        ["maxHealthScale"] = Math.Round(d.MaxHealthScale, 2),
        ["maxFireRateScale"] = Math.Round(d.MaxFireRateScale, 2),
        ["maxGroupScale"] = Math.Round(d.MaxGroupScale, 2)
    };

    private static JsonObject? EntryOf(JsonObject root, string type) =>
        (root["dungeons"] as JsonArray)?.OfType<JsonObject>()
            .FirstOrDefault(o => o["type"] is JsonValue t && t.TryGetValue(out string? name) && string.Equals(name, type, StringComparison.OrdinalIgnoreCase));

    private void FillTargets(JsonObject? root)
    {
        if (target == null) return;
        string keep = TargetType;
        loading = true;
        try
        {
            target.Items.Clear();
            targetTypes.Clear();
            target.Items.Add(L.T("All the dungeons"));
            if (root?["dungeons"] is JsonArray list)
            {
                foreach (JsonObject entry in list.OfType<JsonObject>())
                {
                    if (entry["type"] is not JsonValue t || !t.TryGetValue(out string? type) || string.IsNullOrWhiteSpace(type)) continue;
                    string name = entry["name"] is JsonValue n && n.TryGetValue(out string? label) && !string.IsNullOrWhiteSpace(label) ? label : type;
                    targetTypes.Add(type);
                    target.Items.Add(name == type ? type : name + " (" + type + ")");
                }
            }
            int at = keep.Length == 0 ? -1 : targetTypes.FindIndex(x => string.Equals(x, keep, StringComparison.OrdinalIgnoreCase));
            target.SelectedIndex = at < 0 ? 0 : at + 1;
        }
        finally
        {
            loading = false;
        }
    }

    private void ReadFiles()
    {
        string problem = "";
        Values values = new Values();
        bool own = true;
        try
        {
            if (scope == Scope.World)
            {
                if (!System.IO.File.Exists(FilePath))
                {
                    problem = L.T("world.json does not exist yet. Start the server once: it creates the file with these values.");
                }
                else
                {
                    string text = TextFiles.ReadKeepingBom(FilePath, out _);
                    JsoncProperty? parent = JsoncFile.ReadTopLevel(text)
                        .FirstOrDefault(p => p.Kind == JsoncKind.Object && p.Key.Equals("difficulty", StringComparison.OrdinalIgnoreCase));
                    if (parent != null) values = FromJson(JsonNode.Parse(parent.RawValue, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject, values);
                }
            }
            else
            {
                JsonObject? root = ReadDungeonsRoot(out _);
                if (root == null)
                {
                    problem = L.T("dungeons.json does not exist yet. Start the server once: it creates the file.");
                }
                else
                {
                    FillTargets(root);
                    globalValues = FromJson(root["difficulty"] as JsonObject, new Values());
                    values = globalValues.Copy();
                    string type = TargetType;
                    if (type.Length > 0)
                    {
                        JsonObject? mine = EntryOf(root, type)?["difficulty"] as JsonObject;
                        own = mine != null;
                        if (mine != null) values = FromJson(mine, new Values());
                    }
                }
            }
        }
        catch (Exception e)
        {
            problem = L.F("Could not read {0}: {1}", Path.GetFileName(FilePath), e.Message);
        }

        loading = true;
        try
        {
            Show(values);
            loaded = CurrentValues();
            loadedOwn = own;
            if (ownBox != null)
            {
                ownBox.Visible = TargetType.Length > 0;
                ownBox.Checked = own && TargetType.Length > 0;
            }
            bool fileThere = problem.Length == 0;
            SetEditable(fileThere && OwnChecked);
            saveButton.Enabled = false;
            if (target != null) shownIndex = target.SelectedIndex;
        }
        finally
        {
            loading = false;
        }
        UpdatePreview();
        UpdateButtons();
        if (problem.Length > 0) Ui.SetStatus(status, problem, TextRole.Warn);
        else Ui.SetStatus(status, L.T("The server reads the file again by itself: the new numbers apply to enemies as they are hit and as groups appear."), TextRole.Muted);
    }

    private void Save()
    {
        try
        {
            DifficultySettings d = ToSettings();
            if (scope == Scope.World)
            {
                string text = TextFiles.ReadKeepingBom(FilePath, out bool bom);
                var changes = new Dictionary<string, string>
                {
                    ["enabled"] = JsoncFile.FormatBool(d.Enabled),
                    ["radius"] = JsoncFile.FormatNumber((decimal)Math.Round(d.Radius, 2), false),
                    ["healthPerPlayer"] = JsoncFile.FormatNumber((decimal)Math.Round(d.HealthPerPlayer, 3), true),
                    ["fireRatePerPlayer"] = JsoncFile.FormatNumber((decimal)Math.Round(d.FireRatePerPlayer, 3), true),
                    ["groupSizePerPlayer"] = JsoncFile.FormatNumber((decimal)Math.Round(d.GroupSizePerPlayer, 3), true),
                    ["maxHealthScale"] = JsoncFile.FormatNumber((decimal)Math.Round(d.MaxHealthScale, 2), true),
                    ["maxFireRateScale"] = JsoncFile.FormatNumber((decimal)Math.Round(d.MaxFireRateScale, 2), true),
                    ["maxGroupScale"] = JsoncFile.FormatNumber((decimal)Math.Round(d.MaxGroupScale, 2), true)
                };
                string result = JsoncFile.ApplyChangesIn(text, "difficulty", changes, out List<string> missing);
                if (missing.Count > 0)
                {
                    Ui.ShowError(FindForm(), L.T("world.json has no \"difficulty\" section. Start the server once: it adds it."));
                    return;
                }
                TextFiles.WriteAtomic(FilePath, result, bom);
            }
            else
            {
                JsonObject? root = ReadDungeonsRoot(out bool bom);
                if (root == null)
                {
                    Ui.ShowError(FindForm(), L.T("dungeons.json does not exist yet. Start the server once: it creates the file."));
                    return;
                }
                string type = TargetType;
                if (type.Length == 0) root["difficulty"] = ToJson(d);
                else if (EntryOf(root, type) is JsonObject entry)
                {
                    if (ownBox!.Checked) entry["difficulty"] = ToJson(d);
                    else entry.Remove("difficulty");
                }
                TextFiles.WriteAtomic(FilePath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), bom);
            }
            ReadFiles();
            Ui.SetStatus(status, L.F("Saved at {0}. The server reads it again by itself.", DateTime.Now.ToString("HH:mm:ss")), TextRole.Good);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not change {0}:\n{1}", FilePath, e.Message));
        }
    }
}
