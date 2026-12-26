using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// "Map" page, in sections that open and close with a line that says what each holds: name, terrain (AppearanceBox), floor
// pieces, spawn, floor edge, the dungeon settings (key, tier, exit) and notes. The floor's size is always under them.
internal sealed class MapSettingsPage : EditorPage
{
    private readonly SectionStack stack = new SectionStack();
    private readonly AppearanceBox appearance = new AppearanceBox();
    private readonly List<JsonForm> forms = new List<JsonForm>();
    private readonly List<CollapsibleSection> dungeonSections = new List<CollapsibleSection>();
    private readonly CollapsibleSection mapSection;
    private readonly CollapsibleSection appearanceSection;
    private readonly CollapsibleSection piecesSection;
    private readonly CollapsibleSection entranceSection;
    private readonly CollapsibleSection edgeSection;
    private readonly CollapsibleSection dungeonSection;
    private readonly CollapsibleSection exitSection;
    private readonly CollapsibleSection notesSection;
    private readonly CollapsibleSection aboutSection;
    private readonly Label floorSize;

    public MapSettingsPage(EditorContext context) : base(context)
    {
        floorSize = Ui.Wrapping("", 420, true);
        Button centerButton = Ui.Button(L.T("Center map on the grid"), (_, _) => CenterMap());
        Context.Tip.SetToolTip(centerButton, L.T("Moves the whole map (floor and everything on it) so it is centered on the client's grid."));

        appearance.Changing += Session.Checkpoint;
        appearance.Changed += () =>
        {
            Session.Touch();
            UpdateSummaries();
        };

        mapSection = Section("Map", "map.section.map", true);
        Form(mapSection, MapFields());
        // who made it, as asked on the first save (what it was made from is Notes > Source)
        aboutSection = Section("About", "map.section.about", false);
        Form(aboutSection, EnemyAi.AiFields.Info().Where(field => field.Key != "basedOn"));
        appearanceSection = Section("Appearance", "map.section.appearance", true);
        appearanceSection.Add(appearance);
        piecesSection = Section("Floor pieces", "map.section.pieces", false);
        piecesSection.Add(appearance.FloorPart);
        edgeSection = Section("Floor edge", "map.section.edge", false);
        Form(edgeSection, EdgeFields());
        dungeonSection = Section("Dungeon", "map.section.dungeon", true);
        Form(dungeonSection, DungeonFields());
        // the two ends of the map together, named as the tools that set them
        entranceSection = Section("Entrance", "map.section.spawn", true);
        Form(entranceSection, SpawnFields());
        exitSection = Section("Exit and ending", "map.section.exit", true);
        Form(exitSection, ExitFields());
        CollapsibleSection next = Section("Next dungeon", "map.section.next", false);
        Form(next, NextFields());
        dungeonSections.AddRange(new[] { dungeonSection, exitSection, next });
        notesSection = Section("Notes", "map.section.notes", false);
        Form(notesSection, NoteFields());

        FlowLayoutPanel buttons = Ui.WrapFlow(centerButton);
        buttons.MaximumSize = new Size(430, 0);
        Controls.Add(Stack((stack, true), (floorSize, false), (buttons, false)));
        Reload();
    }

    // The entrance (spawn) is edited in this page.
    public override bool ShowObject(MapObject item)
    {
        if (item.Kind != ObjectKind.Entrance) return false;
        entranceSection.Reveal();
        return true;
    }

    public override void Reload()
    {
        stack.BeginUpdate();
        bool dungeon = Document.IsDungeon;
        foreach (CollapsibleSection section in dungeonSections) section.Visible = dungeon;
        foreach (JsonForm form in forms) form.Bind(Document.Root);
        appearance.Show(Document);
        stack.EndUpdate();
        UpdateSummaries();
    }

    private CollapsibleSection Section(string title, string memoryKey, bool open)
    {
        var section = new CollapsibleSection(L.T(title)) { Expanded = open };
        section.MemoryKey = memoryKey;
        return stack.Add(section);
    }

    private void Form(CollapsibleSection section, IEnumerable<FieldSpec> fields)
    {
        var form = new JsonForm(fields, Session.Checkpoint, FieldChanged) { MinimumLabelWidth = 130 };
        form.FitToContent();
        forms.Add(form);
        section.Add(form);
    }

    private static IEnumerable<FieldSpec> MapFields()
    {
        yield return new FieldSpec("id", "Id (file name)", FieldKind.Text)
        {
            ReadOnly = true,
            Help = "The id is the name of the file. It is set when the map is saved."
        };
        yield return new FieldSpec("name", "Name", FieldKind.Text) { Help = "Shown in the server log and in messages." };
    }

    private static IEnumerable<FieldSpec> SpawnFields()
    {
        yield return new FieldSpec("spawn.u", "u", FieldKind.OptionalNumber)
        {
            Help = "Where the plane appears. In dungeons the last checkpoint is used when the map has any."
        };
        yield return new FieldSpec("spawn.v", "v", FieldKind.OptionalNumber) { Help = "Where the plane appears (v axis)." };
        yield return new FieldSpec("spawn.rot", "Rotation", FieldKind.OptionalNumber) { Help = "Direction the plane faces when it appears, in degrees clockwise from +y. 315 faces +v (the back of the dungeon)." };
    }

    private static IEnumerable<FieldSpec> EdgeFields()
    {
        yield return new FieldSpec("floor.wallsOnEdges", "Automatic walls on the edges", FieldKind.Bool)
        {
            DefaultBool = true,
            Help = "A wall is added on the edge of a tile with floor when the tile next to it has no floor."
        };
        yield return new FieldSpec("floor.voidMargin", "Void ring (tiles)", FieldKind.Int)
        {
            Min = 0,
            Max = 20,
            Default = 4,
            Help = "Ring of tiles without floor (dark abyss) around the floor. 0 = none."
        };
        yield return new FieldSpec("floor.voidTerritory", "Void territory", FieldKind.Int)
        {
            Min = 0,
            Max = 255,
            Default = 74,
            Help = "Only picks the \"floor\" of the abyss (74 = dungeonsky, no floor)."
        };
    }

    private static IEnumerable<FieldSpec> DungeonFields()
    {
        yield return new FieldSpec("key", "Key item", FieldKind.Text) { Help = "Item that opens the dungeon." };
        yield return new FieldSpec("portalItem", "Portal item", FieldKind.Text) { Help = "Id in Items/Consumables/dungeon." };
        yield return new FieldSpec("quest", "Quest", FieldKind.Text) { Help = "Quest of the dungeon." };
        yield return new FieldSpec("values.tier", "Tier", FieldKind.Int) { Min = 1, Max = 10, Default = 5, DefaultBool = false, Help = "Difficulty tier of the dungeon (1 to 10). It sets the level of the loot and of the enemies the dungeon uses." };
        yield return new FieldSpec("values.bossTerritory", "Boss room territory", FieldKind.OptionalNumber)
        {
            Help = "Only when the boss room used another territory in the original dungeon."
        };
    }

    private IEnumerable<FieldSpec> ExitFields()
    {
        yield return new FieldSpec("exit.point", "Exit point", FieldKind.EditableChoice)
        {
            Placeholder = "(the point named portal)",
            Choices = Context.PointNames,
            Help = "Point where the exit carrier appears. Default: the point named \"portal\"."
        };
        yield return new FieldSpec("exit.when", "Exit opens when", FieldKind.Condition)
        {
            Condition = Context.EndConditions,
            Help = "What opens the exit portal: a room is cleared, a unit type dies or a quest is done. With several conditions all of them must be true. Empty = every boss room cleared."
        };
    }

    private IEnumerable<FieldSpec> NextFields()
    {
        yield return new FieldSpec("nextDungeon.map", "Next map", FieldKind.EditableChoice)
        {
            Choices = Context.MapIds,
            Help = "Map the players go on to when this dungeon is done (Meowza's Throne, then The Three Brothers, then the Inner Sanctum). A dungeon of the server's list has to play that map and be open. The host can turn the carrier off (Server > Maps and dungeons)."
        };
        yield return new FieldSpec("nextDungeon.point", "Carrier point", FieldKind.EditableChoice)
        {
            Placeholder = "(the exit point)",
            Choices = Context.PointNames,
            Help = "Point of THIS map where the carrier to the next dungeon appears, beside the exit carrier. Default: the exit point, with the carrier a tile and a half aside."
        };
        yield return new FieldSpec("nextDungeon.when", "Carrier opens when", FieldKind.Condition)
        {
            Condition = Context.EndConditions,
            Help = "What opens the carrier to the next dungeon: a room is cleared, a unit type dies or a quest is done. With several conditions all of them must be true. Empty = when the exit opens."
        };
    }

    private static IEnumerable<FieldSpec> NoteFields()
    {
        yield return new FieldSpec("source", "Source", FieldKind.MultiText) { Help = "Where the map comes from (free text)." };
        yield return new FieldSpec("note", "Note", FieldKind.MultiText) { Help = "Free text. The server ignores it." };
    }

    private void FieldChanged(FieldSpec spec)
    {
        if (spec.Key == "floor.wallsOnEdges") Document.Floor.AutoBorders = Json.Bool(Document.FloorJson, "wallsOnEdges", true);
        Session.Touch();
        UpdateSummaries();
    }

    private void CenterMap()
    {
        Session.Checkpoint();
        if (!MapTransforms.CenterOnGrid(Document))
        {
            Ui.ShowInfo(this, L.T("The map has no floor yet, or it is already centered."));
            return;
        }
        Session.Touch();
        Canvas.FitToMap();
    }

    // The line after each title, so a closed section still says what it holds; and the floor's size under the sections.
    private void UpdateSummaries()
    {
        JsonObject root = Document.Root;
        mapSection.Summary = Json.Str(root, "name");
        aboutSection.Summary = Json.Str(root, "author");
        appearanceSection.Summary = appearance.TerrainSummary;
        piecesSection.Summary = appearance.PiecesSummary;

        var spawn = Json.ObjOrNull(root, "spawn");
        bool missing = spawn == null || spawn["u"] == null;
        entranceSection.Summary = missing ? L.T("not set: use the Entrance tool")
            : "u " + Number(spawn!["u"]) + " · v " + Number(spawn["v"]) + (spawn["rot"] != null ? " · " + Number(spawn["rot"]) + "°" : "");
        entranceSection.SummaryRole = missing ? TextRole.Warn : TextRole.Normal;

        JsonObject floorJson = Json.ObjOrNull(root, "floor") ?? new JsonObject();
        edgeSection.Summary = Json.Bool(floorJson, "wallsOnEdges", true) ? L.T("automatic walls") : L.T("walls drawn by hand");

        var values = Json.ObjOrNull(root, "values");
        string key = Json.Str(root, "key");
        dungeonSection.Summary = L.F("tier {0}", values?["tier"] != null ? Number(values["tier"]) : "5") + (key.Length > 0 ? " · " + key : "");

        var exit = Json.ObjOrNull(root, "exit");
        string point = Json.Str(exit, "point");
        exitSection.Summary = L.F("at {0}", point.Length > 0 ? point : "portal") +
                              (exit?["when"] == null ? " · " + L.T("opens when every boss room is cleared") : "");

        string note = Json.Str(root, "note").Trim();
        int cut = note.IndexOfAny(new[] { '\r', '\n' });
        notesSection.Summary = cut >= 0 ? note.Substring(0, cut) : note;

        FloorGrid floor = Document.Floor;
        if (floor.GetBounds(out int minA, out int maxA, out int minB, out int maxB))
        {
            floorSize.Text = L.F("Floor: {0} tiles ({1} x {2}), {3} extra wall cells. Tiles from {4} to {5} (a) and {6} to {7} (b); the client keeps {8} to {9}.",
                floor.TileCount, maxA - minA + 1, maxB - minB + 1, floor.WallCount, minA, maxA, minB, maxB, MapCoords.MinTile, MapCoords.MaxTile);
        }
        else
        {
            floorSize.Text = L.T("Floor: empty. Pick the Floor tool and paint on the map.");
        }

        static string Number(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue(out double number) ? number.ToString("0.##") : node?.ToString() ?? "0";
    }
}
