using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Unit types" page: the enemies of the map ("types"). A type is a game unit (template) plus the changes this map makes:
// behavior, health, weapons, AI, what it summons, what it leaves when it dies... (Boss phases, shields and summons by
// health are states of an AI file now: the Enemy AI tab.)
internal sealed class UnitTypesPage : EditorPage
{
    private readonly CollectionPanel types;
    private readonly JsonForm combatForm;
    private readonly JsonForm deathForm;
    private readonly JsonForm aiForm;
    private readonly Button aiButton;
    private readonly Button formationButton;
    private readonly Label aiState;
    private readonly ThemedTabControl inner;

    public UnitTypesPage(EditorContext context) : base(context)
    {
        combatForm = new JsonForm(CombatFields(), Session.Checkpoint, TabFieldChanged);
        deathForm = new JsonForm(DeathFields(), Session.Checkpoint, TabFieldChanged);

        aiState = Ui.Wrapping("", 400, true);
        aiButton = Ui.Primary(L.T("Load unit in the AI editor"), (_, _) => EditAi());
        Context.Tip.SetToolTip(aiButton, L.T("Goes to the Enemy AI tab with this unit type loaded in the simulator (its game unit, speed, fire rate and AI), ready to edit."));
        formationButton = Ui.Button(L.T("Open formation"), (_, _) => OpenFormationEditor());
        Context.Tip.SetToolTip(formationButton, L.T("Opens this formation in the Formation tab."));
        aiForm = new JsonForm(AiFieldSpecs(), Session.Checkpoint, TabFieldChanged);
        // One field in a row of its own: a scroll bar here would only be in the way.
        aiForm.AutoScroll = false;
        TabPage aiPage = BuildAiPage();

        TabPage combatPage = new TabPage(L.T("Combat")) { Padding = new Padding(2) };
        combatPage.Controls.Add(combatForm);
        TabPage deathPage = new TabPage(L.T("Death and summons")) { Padding = new Padding(2) };
        deathPage.Controls.Add(deathForm);

        inner = new ThemedTabControl { Dock = DockStyle.Fill, Padding = new Point(8, 3) };
        inner.TabPages.AddRange(new[] { combatPage, aiPage, deathPage });

        types = new CollectionPanel(Session,
            new ObjectDictionarySource(
                () => Json.ObjOrNull(Document.Root, "types"),
                () => Json.Obj(Document.Root, "types"),
                NewType,
                (oldName, newName) => MapRefactor.Rename(Document, NameKind.UnitType, oldName, newName)),
            GeneralFields(), "unit", listHeight: 110, extra: inner, formHeight: 150,
            picture: item => Context.PictureOfType(item.Key));

        types.ItemSelected += item =>
        {
            // A formation already stored with an AI wins: drop the AI so the two fields are not both set.
            if (item?.Data != null
                && Json.Str(item.Data, "formation").Trim().Length > 0
                && Json.Str(item.Data, EnemyAiEditors.AiField).Trim().Length > 0)
            {
                Session.Checkpoint();
                item.Data.Remove(EnemyAiEditors.AiField);
                Session.Touch();
            }
            combatForm.Bind(item?.Data);
            deathForm.Bind(item?.Data);
            aiForm.Bind(item?.Data);
            UpdateAiState();
        };
        types.ListChanged += () => Canvas.Invalidate();

        Controls.Add(types);
        Reload();
    }

    private JsonObject? CurrentType => types?.Current?.Data;

    public override void Reload()
    {
        types.Reload();
    }

    public override bool ShowObject(MapObject item)
    {
        if (item.Kind != ObjectKind.Unit) return false;
        return types.SelectKey(item.Name);
    }

    // Selects a type by name (used by the palette of the editor).
    public bool SelectType(string name) => types.SelectKey(name);

    private void TabFieldChanged(FieldSpec spec)
    {
        Session.Touch();
        UpdateAiState();
    }

    // ------------------------------------------------------------------ AI slot

    private TabPage BuildAiPage()
    {
        var page = new TabPage(L.T("Enemy AI")) { Padding = new Padding(6) };
        Label title = Ui.Bold(L.T("Enemy AI"));
        Label text = Ui.Wrapping(
            L.T("Pick a formation or an AI, not both. Formation is first. Choosing one turns the AI field off: it overrides an AI picked here or anywhere else, and the leader runs the AI saved on the formation. Clear the formation to pick an AI; picking an AI turns the formation field off. An AI lives in its own file (server\\ai\\brains), not in the map."),
            400, true);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(title, 0, 0);
        table.Controls.Add(text, 0, 1);
        table.Controls.Add(aiForm, 0, 2);
        table.Controls.Add(Ui.Flow(aiButton, formationButton), 0, 3);
        table.Controls.Add(aiState, 0, 4);
        page.Controls.Add(table);
        return page;
    }

    private IEnumerable<FieldSpec> AiFieldSpecs()
    {
        // Formation first. The two fields cannot both be set: a formation overrides any AI chosen here or elsewhere.
        yield return new FieldSpec("formation", "Formation", FieldKind.EditableChoice)
        {
            Choices = FormationIds,
            OnChanged = FormationChosen,
            EnabledWhen = type => Json.Str(type, "formation").Trim().Length > 0
                || Json.Str(type, EnemyAiEditors.AiField).Trim().Length == 0,
            Help = "Id of a formation file in server\\ai\\formations. The unit is born with every piece of that formation, and this choice overrides any AI selected here or elsewhere. The AI field turns off. Empty this to choose an AI instead."
        };
        yield return new FieldSpec(EnemyAiEditors.AiField, "AI (file)", FieldKind.EditableChoice)
        {
            Choices = () => EnemyAiEditors.Current?.ApplicableBrainIds(EnemyAiEditors.UnitNamesOf(CurrentType)) ?? Enumerable.Empty<string>(),
            ChoiceLabel = id => UnitLists.AiText(string.Join("|", EnemyAiEditors.UnitNamesOf(CurrentType)), id),
            OnChanged = AiChosen,
            EnabledWhen = type => Json.Str(type, "formation").Trim().Length == 0,
            Help = "Id of an AI file of the server's ai\\brains folder. The list shows the AIs made for this unit first, then the generic ones. Empty = the unit gets the generic chase AI. This field turns off while a formation is chosen. Clear the formation to pick an AI; picking an AI turns the formation field off."
        };
    }

    private static IEnumerable<string> FormationIds()
    {
        try
        {
            return FormationLibrary.Load(LauncherPaths.AiFolder).ById.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
    }

    // Picking a formation fills an empty game unit from that formation's leader, and drops any AI on this type.
    // The formation's own leader AI is what runs; the two fields are not kept together.
    private void FormationChosen(JsonObject type, string oldId, string newId)
    {
        if (newId.Length > 0 && !newId.Equals(oldId, StringComparison.OrdinalIgnoreCase))
        {
            FormationFile? file = null;
            try { file = FormationLibrary.Load(LauncherPaths.AiFolder).Get(newId); }
            catch (IOException) { file = null; }
            if (file != null)
            {
                string leaderUnit = file.Leader?.Unit ?? "";
                if (Json.Str(type, "template").Length == 0 && leaderUnit.Length > 0)
                {
                    type["template"] = leaderUnit;
                    FollowTemplate(type, "", leaderUnit);
                    types.PropertyForm.RefreshValues();
                }
            }
        }
        if (newId.Length > 0) type.Remove(EnemyAiEditors.AiField);
        UpdateAiState();
    }

    // An AI on this type means no formation picked here. A formation the AI file names still applies on its own.
    private void AiChosen(JsonObject type, string oldId, string newId)
    {
        if (newId.Length > 0) type.Remove("formation");
        UpdateAiState();
    }

    private bool roomMode;

    // Room mode (the document is a room of a procedural dungeon): the types are the dungeon's and the room only changes some of their fields. Nothing is added,
    // copied, deleted or renamed; the game unit and what the host decides (the AI, the formation, what the unit leaves when it dies, what it summons) are locked.
    public void SetRoomMode(bool on)
    {
        roomMode = on;
        Func<FieldSpec, bool>? locked = on
            ? spec =>
            {
                string top = spec.Key.Split('.')[0];
                return top == "template" || SteambirdsProcedural.DungeonFiles.IsHostTypeKey(top);
            }
            : null;
        foreach (JsonForm form in new[] { types.PropertyForm, combatForm, deathForm, aiForm })
        {
            form.Locked = locked;
            form.RefreshValues();
        }
        types.ListLocked = on;
        UpdateAiState();
    }

    private void UpdateAiState()
    {
        if (roomMode)
        {
            aiButton.Enabled = false;
            formationButton.Enabled = false;
            aiState.Text = L.T("The AI of a unit is chosen once per dungeon, by the host (Server > Maps and dungeons > Procedural). A room changes the rest of the type.");
            return;
        }
        JsonObject? type = CurrentType;
        string formation = type == null ? "" : Json.Str(type, "formation").Trim();
        // With a formation the button opens the AI of the formation's leader (when it names one).
        aiButton.Enabled = EnemyAiEditors.Available && type != null && (formation.Length == 0 || LeaderAiOf(formation).Length > 0);
        if (type == null)
        {
            aiState.Text = "";
            formationButton.Enabled = false;
            return;
        }
        int members = FormationMembers(type);
        if (formation.Length > 0)
        {
            aiState.Text = L.F("This type brings the formation \"{0}\" ({1} piece(s)).", formation, members);
            string leaderAi = LeaderAiOf(formation);
            string kept = Json.Str(type, EnemyAiEditors.AiField).Trim();
            if (leaderAi.Length > 0)
                aiState.Text += " " + L.F("The AI field is off. This formation overrides it, and the leader runs \"{0}\".", leaderAi);
            else if (kept.Length > 0)
                aiState.Text += " " + L.F("The AI field is off. This formation names no leader AI, so the unit keeps \"{0}\".", kept);
            else
                aiState.Text += " " + L.T("The AI field is off. This formation overrides it. The formation names no leader AI, so the unit keeps the generic chase AI.");
        }
        else
        {
            string behavior = Json.Str(type, "behavior");
            aiState.Text = EnemyAiEditors.HasAi(type)
                ? L.F("This type uses the AI \"{0}\".", Json.Str(type, EnemyAiEditors.AiField))
                : behavior.Length > 0
                    ? L.F("This type has no AI. It keeps the built-in behavior \"{0}\" of the map (not edited here). Pick an AI above, or open the AI editor, to control how it moves and shoots.", behavior)
                    : L.T("This type has no AI. Pick one above, or open the AI editor, to control how it moves and shoots.");
            if (members > 0)
                aiState.Text += " " + L.F("This AI brings {0} formation member(s).", members);
            if (EnemyAiEditors.HasAi(type))
                aiState.Text += " " + L.T("The formation field is off. Clear the AI to choose a formation instead.");
        }
        formationButton.Enabled = Context.OpenFormation != null && FormationIdOf(type).Length > 0;
    }

    private static int FormationMembers(JsonObject type)
    {
        try
        {
            FormationLibrary library = FormationLibrary.Load(LauncherPaths.AiFolder);
            string named = Json.Str(type, "formation");
            FormationFile? file = named.Length > 0 ? library.Get(named) : null;
            string ai = Json.Str(type, EnemyAiEditors.AiField);
            file ??= library.ForAi(ai);
            bool generic = ai.Length == 0 || ai.StartsWith("generic_", StringComparison.OrdinalIgnoreCase);
            if (file == null && generic) file = library.ForUnit(Json.Str(type, "template"));
            return file?.Expand().Count ?? 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static string LeaderAiOf(string formationId)
    {
        try
        {
            return FormationLibrary.Load(LauncherPaths.AiFolder).Get(formationId)?.LeaderAi ?? "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    private static string FormationIdOf(JsonObject? type)
    {
        if (type == null) return "";
        string named = Json.Str(type, "formation");
        if (named.Length > 0) return named;
        try
        {
            FormationLibrary library = FormationLibrary.Load(LauncherPaths.AiFolder);
            string ai = Json.Str(type, EnemyAiEditors.AiField);
            FormationFile? file = library.ForAi(ai);
            bool generic = ai.Length == 0 || ai.StartsWith("generic_", StringComparison.OrdinalIgnoreCase);
            if (file == null && generic) file = library.ForUnit(Json.Str(type, "template"));
            return file?.Id ?? "";
        }
        catch (IOException)
        {
            return "";
        }
    }

    private void OpenFormationEditor()
    {
        string id = FormationIdOf(CurrentType);
        if (id.Length == 0) return;
        Context.OpenFormation?.Invoke(id);
    }

    private void EditAi()
    {
        IEnemyAiEditor? editor = EnemyAiEditors.Current;
        ListItem? item = types.Current;
        if (editor == null || item == null) return;
        JsonObject real = item.Data;

        // A type that brings a formation runs the AI saved on that formation (its leader's): that is the AI to open. The tab gets a copy
        // of the type with that AI, and what it picks there is copied back (an AI and a formation are not both set, so a pick drops the formation).
        string leaderAi = Json.Str(real, "formation").Trim().Length > 0 ? LeaderAiOf(Json.Str(real, "formation").Trim()) : "";
        if (leaderAi.Length > 0)
        {
            var copy = (JsonObject)real.DeepClone();
            copy[EnemyAiEditors.AiField] = leaderAi;
            editor.Edit(this, item.Key, copy, Session.Checkpoint, () =>
            {
                real[EnemyAiEditors.AiField] = Json.Str(copy, EnemyAiEditors.AiField);
                if (Json.Str(copy, "formation").Trim().Length == 0) real.Remove("formation");
                Session.Touch();
                types.PropertyForm.RefreshValues();
                UpdateAiState();
            });
            return;
        }

        editor.Edit(this, item.Key, real, Session.Checkpoint, () =>
        {
            // The AI tab can pick another AI for this type: the form shows the new value when the tab is back.
            Session.Touch();
            types.PropertyForm.RefreshValues();
            UpdateAiState();
        });
    }

    // ------------------------------------------------------------------ fields

    // A new type: when its name is a unit of the game it is made from that unit and takes the name the game shows.
    private static JsonObject NewType(string name)
    {
        bool known = EditorAssets.Current.FindUnit(name) != null;
        string shown = known ? EditorAssets.UnitDisplayName(name) : "";
        return new JsonObject
        {
            ["name"] = shown.Length > 0 ? shown : name,
            ["template"] = known ? name : "",
            [EnemyAiEditors.AiField] = EnemyAiEditors.DefaultAi
        };
    }

    // The game unit changed: the display name follows it, unless the user wrote a name of their own (a name is
    // "not their own" when it is empty, the key of the type, or what the game called the old unit).
    private void FollowTemplate(JsonObject type, string oldTemplate, string newTemplate)
    {
        string shown = EditorAssets.UnitDisplayName(newTemplate);
        if (shown.Length == 0) return;
        string current = Json.Str(type, "name");
        string key = Json.ObjectProperties(Json.ObjOrNull(Document.Root, "types")).FirstOrDefault(p => ReferenceEquals(p.Value, type)).Key ?? "";
        bool ownName = current.Length > 0 && current != key && current != oldTemplate && current != EditorAssets.UnitDisplayName(oldTemplate);
        if (!ownName) type["name"] = shown;
        NameKeyAfterUnit(type, newTemplate);
    }

    // A type still called "unit" (or "unit 2"...) takes the name of its game unit, plus the name the game shows when that is another word:
    // spotter + Klaxon = spotter_klaxon. A key the user changed is never touched.
    private void NameKeyAfterUnit(JsonObject type, string template)
    {
        string key = Json.ObjectProperties(Json.ObjOrNull(Document.Root, "types")).FirstOrDefault(p => ReferenceEquals(p.Value, type)).Key ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^unit( \d+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return;
        string wanted = EditorAssets.UnitKeyName(template);
        if (wanted.Length == 0) return;
        // After the form finished: renaming reloads the list and binds the forms again.
        BeginInvoke(new Action(() =>
        {
            IEnumerable<string> others = Json.ObjectProperties(Json.ObjOrNull(Document.Root, "types")).Select(p => p.Key).Where(k => k != key);
            types.RenameData(type, Json.UniqueName(others, wanted));
        }));
    }

    private IEnumerable<FieldSpec> GeneralFields()
    {
        yield return new FieldSpec("name", "Display name", FieldKind.Text) { Help = "Name shown in the log and in messages." };
        yield return new FieldSpec("template", "Game unit (template)", FieldKind.UnitTree)
        {
            PickGameUnit = true,
            OnChanged = FollowTemplate,
            Help = "The unit of the game this type is made from. The list is the same as the Enemy AI unit picker (dungeons, biomes, generic types, units with no origin). You can still type a|b or auto:<name>."
        };
        yield return new FieldSpec("team", "Team (1 ally, 2 enemy)", FieldKind.OptionalNumber) { Help = "Side of the unit: 1 = ally of the player, 2 = enemy. Empty = the team of the game unit." };
        yield return new FieldSpec("note", "Note", FieldKind.MultiText) { Help = "Free text for you. The server ignores it." };
    }

    private IEnumerable<FieldSpec> CombatFields()
    {
        yield return FieldSpec.Header("Role");
        yield return new FieldSpec("boss", "Boss", FieldKind.Bool) { Help = "Marks a boss: it gets a boss health bar and counts as a boss kill for the pilot." };
        yield return new FieldSpec("miniboss", "Mini-boss", FieldKind.Bool) { Help = "Marks a mini-boss: stronger than a normal enemy, with its own health bar." };
        yield return new FieldSpec("invulnerable", "Invulnerable", FieldKind.Bool) { Help = "The unit takes no damage (walls, decorations, scenery)." };
        yield return new FieldSpec("opensAfterHitSeconds", "Wakes up when hit", FieldKind.Bool) { Help = "The unit stays idle until a shot hits it, then it wakes up and fights." };
        yield return new FieldSpec("freeRoam", "Free (no room)", FieldKind.Bool) { Help = "The unit does not belong to a room: it is born at the start and the room logic (waking up, clearing) ignores it." };
        yield return new FieldSpec("excludeFromRoomClear", "Does not count to clear the room", FieldKind.Bool)
        {
            Help = "The unit is never needed to clear the room, even when it has weapons."
        };

        // How the unit moves, when it shoots, which guns and when it blows up are made in the Enemy AI editor (the "Enemy AI"
        // tab of this page opens it). What stays here is what an AI file does not say.
        yield return FieldSpec.Header("Shooting");
        yield return Number("firstShotDelay", "Delay of the first shot (s)", "Seconds the unit waits before its first shot after it wakes up.");
        yield return new FieldSpec("freeAim", "Free aim", FieldKind.Bool) { Help = "The guns aim at the player on their own instead of pointing where the unit faces." };
        yield return new FieldSpec("homingBullets", "Homing bullets", FieldKind.Bool) { Help = "The bullets steer toward the player after they are fired." };

        yield return FieldSpec.Header("Escort and patrol (built-in behaviors)");
        yield return new FieldSpec("route", "Route", FieldKind.EditableChoice) { Choices = Context.RouteNames, Help = "The route is not used by the server yet." };
        yield return new FieldSpec("target", "Target", FieldKind.Text) { Help = "Name of a point, group or unit type the unit goes for (the built-in escort and patrol behaviors of the map; an AI has no escort or patrol mode)." };

        yield return FieldSpec.Header("Health and speed");
        yield return Number("health", "Health", "Starting health. Empty = the health of the game unit.");
        yield return Number("maxHealth", "Maximum health", "Health cap. Empty = the starting health.");
        yield return Number("healthMultiplier", "Health multiplier", "Multiplies the health of the game unit (2 = double).");
        yield return Number("speedMultiplier", "Speed multiplier", "Multiplies the speed of the unit (2 = twice as fast).");
        yield return Number("turnMultiplier", "Turn multiplier", "Multiplies how fast the unit turns.");
        yield return Number("fireRateMultiplier", "Fire rate multiplier", "Multiplies how often the unit shoots (2 = twice as often).");
        yield return Number("damageMultiple", "Damage multiplier", "Multiplies the damage of its bullets.");
    }

    private static FieldSpec Number(string key, string label, string help = "")
    {
        return new FieldSpec(key, label, FieldKind.OptionalNumber) { Help = help };
    }

    private IEnumerable<FieldSpec> DeathFields()
    {
        yield return FieldSpec.Header("When it dies");
        yield return new FieldSpec("onDeath", "Leaves", FieldKind.Asset)
        {
            Catalog = Context.TypeCatalog,
            Help = "Unit type that appears where this one died (wreckage, reward chest, ring of bullets). Click to pick it from pictures."
        };
        yield return new FieldSpec("sequence", "Then comes (sequence)", FieldKind.StringList)
        {
            Help = "Types that are born one after the other when the one before dies, separated by commas."
        };
        yield return Number("durationSeconds", "Lives only (s)", "The unit explodes by itself after this time.");
        yield return new FieldSpec("visualEffect", "Visual effect", FieldKind.Effect)
        {
            Help = "Effect of the client the unit shows from the start (a shield, a detection ring around a mine...). Click it to see a picture of each one. Empty = none."
        };

        yield return FieldSpec.Header("Summons");
        yield return new FieldSpec("periodicSummon.type", "Summons", FieldKind.Asset) { Catalog = Context.TypeCatalog, Help = "Unit type this unit keeps summoning while it is alive. Click to pick it from pictures." };
        yield return new FieldSpec("periodicSummon.seconds", "Every (s)", FieldKind.OptionalNumber) { Help = "Seconds between two summons." };
        yield return new FieldSpec("periodicSummon.count", "Amount each time", FieldKind.OptionalNumber) { Help = "How many units appear at each summon." };
        yield return new FieldSpec("periodicSummon.max", "At most alive", FieldKind.OptionalNumber) { Help = "It stops summoning while this many of its summons are alive." };
        yield return new FieldSpec("periodicSummon.belowHealth", "Only below health (0-1)", FieldKind.OptionalNumber) { Help = "It only summons while its health is under this fraction (0.5 = half of the health)." };
        yield return new FieldSpec("periodicSummon.countsForRoomClear", "Summoned units count for the room", FieldKind.Bool) { DefaultBool = true, Help = "On: the room is only cleared when the summoned units are dead too." };

        yield return FieldSpec.Header("Damage chest (Big Treasure)");
        yield return new FieldSpec("dpsChest.seconds", "Seconds to open it", FieldKind.OptionalNumber) { Help = "The chest opens if the players do enough damage to it within this time." };
        yield return new FieldSpec("dpsChest.reward", "Reward", FieldKind.Asset) { Catalog = Context.TypeCatalog, Help = "Unit type that appears (the loot chest) when the chest is beaten in time. Click to pick it from pictures." };
        yield return new FieldSpec("dpsChest.fail", "If it fails", FieldKind.Asset) { Catalog = Context.TypeCatalog, Help = "Unit type that appears when the time runs out. Click to pick it from pictures." };

        yield return FieldSpec.Header("Speech (client bark keys)");
        yield return new FieldSpec("barks.onWake", "When it wakes up", FieldKind.Text) { Help = "Key of the speech line (client bark table) the unit says when it wakes up." };
        yield return new FieldSpec("barks.onDeath", "When it dies", FieldKind.Text) { Help = "Key of the speech line the unit says when it dies." };
    }
}
