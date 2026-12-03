using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;
using SteambirdsShared;

namespace SteambirdsLauncher.Editor;

// "Points" page: everything that has a place on the map and a name the script or the server looks up: points, groups of
// points, areas, lines, values, routes, checkpoints, signs, decoration, buildings and single floor pieces.
internal sealed class PointsPage : EditorPage
{
    private sealed class Section
    {
        public string Title = "";
        public CollectionPanel Panel = null!;
        public string About = "";
    }

    private readonly List<Section> sections = new List<Section>();
    private readonly ComboBox picker;
    private readonly Label aboutLabel;
    private readonly Panel host;
    private readonly CollectionPanel pointsPanel;
    private readonly CollectionPanel groupsPanel;
    private readonly CollectionPanel areasPanel;
    private readonly CollectionPanel collisionsPanel;
    private readonly CollectionPanel linesPanel;
    private readonly CollectionPanel valuesPanel;
    private readonly CollectionPanel routesPanel;
    private readonly CollectionPanel checkpointsPanel;
    private readonly CollectionPanel signsPanel;
    private readonly CollectionPanel decorPanel;
    private readonly CollectionPanel buildingsPanel;
    private readonly CollectionPanel piecesPanel;

    public PointsPage(EditorContext context) : base(context)
    {
        JsonObject Root() => Document.Root;

        pointsPanel = new CollectionPanel(Session,
            new ObjectDictionarySource(
                () => Json.ObjOrNull(Root(), "points"),
                () => Json.Obj(Root(), "points"),
                name => Json.NewPoint(0, 0, MapCoords.FaceMinusV),
                (oldName, newName) => MapRefactor.Rename(Document, NameKind.Point, oldName, newName)),
            PointFields(), "point", listHeight: 150);

        groupsPanel = new CollectionPanel(Session,
            new PointListDictionarySource(() => Json.ObjOrNull(Root(), "groups"), () => Json.Obj(Root(), "groups")),
            new[] { PositionsField("pos", "Positions (u, v, rotation)", false) }, "group", listHeight: 150);

        areasPanel = new CollectionPanel(Session,
            new ObjectDictionarySource(
                () => Json.ObjOrNull(Root(), "areas"),
                () => Json.Obj(Root(), "areas"),
                name => new JsonObject { ["minU"] = -6, ["maxU"] = 6, ["minV"] = -6, ["maxV"] = 6 },
                (oldName, newName) => MapRefactor.Rename(Document, NameKind.Area, oldName, newName)),
            AreaFields(), "area", listHeight: 150);

        collisionsPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Root(), "collisions"),
                () => Json.Arr(Root(), "collisions"),
                "name",
                name => new JsonObject { ["name"] = name, ["minU"] = 0, ["maxU"] = 3, ["minV"] = 0, ["maxV"] = 3 }),
            CollisionFields(), "invisible wall", listHeight: 150);

        linesPanel = new CollectionPanel(Session,
            new NumberDictionarySource(
                () => Json.ObjOrNull(Root(), "lines"),
                () => Json.Obj(Root(), "lines"),
                (oldName, newName) => MapRefactor.Rename(Document, NameKind.Line, oldName, newName)),
            new[] { Coordinate("value", "v of the line") }, "line", listHeight: 150);

        valuesPanel = new CollectionPanel(Session,
            new NumberDictionarySource(() => Json.ObjOrNull(Root(), "values"), () => Json.Obj(Root(), "values")),
            new[] { Coordinate("value", "Value") }, "value", listHeight: 150);

        routesPanel = new CollectionPanel(Session,
            new PointListDictionarySource(() => Json.ObjOrNull(Root(), "routes"), () => Json.Obj(Root(), "routes")),
            new[] { PositionsField("pos", "Points (u, v)", true) }, "route", listHeight: 150);

        checkpointsPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Root(), "checkpoints"),
                () => Json.Arr(Root(), "checkpoints"),
                "name",
                name => new JsonObject { ["name"] = name, ["activeAtV"] = 0, ["u"] = 0, ["v"] = 0, ["rot"] = MapCoords.FacePlusV }),
            CheckpointFields(), "checkpoint", listHeight: 150);

        signsPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Root(), "signs"),
                () => Json.Arr(Root(), "signs"),
                "key",
                _ => new JsonObject { ["key"] = "", ["u"] = 0, ["v"] = 0, ["radius"] = 14, ["rot"] = 0 },
                uniqueNames: false),
            SignFields(), "sign", listHeight: 150);

        decorPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Root(), "decor"),
                () => Json.Arr(Root(), "decor"),
                "name",
                name => new JsonObject { ["id"] = 0, ["name"] = "", ["u"] = 0, ["v"] = 0, ["z"] = 0.5, ["rot"] = 45 },
                uniqueNames: false),
            DecorFields(), "", listHeight: 150, picture: GroundPicture);

        buildingsPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Root(), "buildings"),
                () => Json.Arr(Root(), "buildings"),
                "name",
                name => new JsonObject { ["prefab"] = 24, ["name"] = "", ["u"] = 0, ["v"] = 0, ["rot"] = MapCoords.FacePlusV },
                uniqueNames: false),
            BuildingFields(), "", listHeight: 150);

        piecesPanel = new CollectionPanel(Session,
            new ObjectArraySource(
                () => Json.ArrOrNull(Document.FloorJson, "pieces"),
                () => Json.Arr(Document.FloorJson, "pieces"),
                "name",
                name => new JsonObject { ["p"] = 0, ["q"] = 0, ["id"] = 0, ["name"] = "" },
                uniqueNames: false),
            PieceFields(), "", listHeight: 150, picture: GroundPicture);

        Add("Points", pointsPanel);
        Add("Groups of points", groupsPanel);
        Add("Areas", areasPanel);
        Add("Invisible walls", collisionsPanel);
        Add("Lines (v)", linesPanel);
        Add("Values", valuesPanel);
        Add("Routes", routesPanel);
        Add("Checkpoints", checkpointsPanel);
        Add("Signs", signsPanel);
        Add("Decoration", decorPanel);
        Add("Buildings", buildingsPanel);
        Add("Floor pieces", piecesPanel);

        picker = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, Margin = new Padding(3, 3, 3, 6) };
        foreach (Section section in sections) picker.Items.Add(section.Title);
        picker.SelectedIndexChanged += (_, _) => ShowSection(picker.SelectedItem as string);

        host = new Panel { Dock = DockStyle.Fill };
        foreach (Section section in sections)
        {
            section.Panel.Visible = false;
            host.Controls.Add(section.Panel);
        }

        aboutLabel = Ui.Wrapping("", 340, gray: true);
        Controls.Add(Stack((Ui.Flow(Ui.Text(L.T("Show")), picker), false), (aboutLabel, false), (host, true)));
        WireSelection();
        picker.SelectedIndex = 0;
        Reload();
    }

    private void Add(string title, CollectionPanel panel)
    {
        sections.Add(new Section { Title = L.T(title), Panel = panel, About = L.T(Abouts.TryGetValue(title, out string? about) ? about : "") });
        panel.ListChanged += () => Canvas.Invalidate();
    }

    // What each kind of data is for, shown under the list that picks it.
    private static readonly Dictionary<string, string> Abouts = new Dictionary<string, string>
    {
        ["Points"] = "A named place on the map that other parts look up (the exit point, where a unit appears...).",
        ["Groups of points"] = "Several places under one name: a script or a spawn picks one of them.",
        ["Areas"] = "A rectangle. A room uses an area as the place where its enemies stay and fight.",
        ["Invisible walls"] = "Solid rectangular scenery. These walls are invisible in the game and can also block planes where the map has no floor, such as the Nexus.",
        ["Lines (v)"] = "A height (v) on the map. A room can wake up when the plane crosses its line.",
        ["Values"] = "Named numbers that scripts and rules can read.",
        ["Routes"] = "A path of points that units of a group follow.",
        ["Checkpoints"] = "Where the plane comes back after it falls. A checkpoint works once the plane crosses its line, a height (v) or a column (u); select one to see its line on the map.",
        ["Signs"] = "A text written on the floor, shown when a plane comes near.",
        ["Decoration"] = "Pictures of the game placed on the map for looks only. They do not change the floor or the walls.",
        ["Buildings"] = "The buildings of Rebel City, the Nexus: hangar, storage, tavern, store, crafter, pilot school, flock hall, combat sim. A plane flies into one to use it. Prefab says which building it is; Store id says which shelves (stores.json) a store building sells. In a dungeon only the storage carrier (prefab 21, placed with the Storage carrier tool) works: the players dock to open their storage; it can leave after some seconds or when a condition is true.",
        ["Floor pieces"] = "Single pieces of floor placed one by one, with their own picture and rotation. They are drawn over the floor you paint with the Floor tool.",
    };

    private void ShowSection(string? title)
    {
        Section? chosen = sections.FirstOrDefault(s => s.Title == title);
        aboutLabel.Text = chosen?.About ?? "";
        foreach (Section section in sections) section.Panel.Visible = ReferenceEquals(section, chosen);
    }

    // The kinds of data a room file does not have: the dungeon decides the lines, the values and the checkpoints, and a room has no signs.
    private static readonly string[] NotInARoom = { "Invisible walls", "Lines (v)", "Values", "Checkpoints", "Signs" };

    // Room mode: the list leaves out what a room does not have.
    public void SetRoomMode(bool on)
    {
        string keep = picker.SelectedItem as string ?? "";
        picker.Items.Clear();
        foreach (Section section in sections)
        {
            if (!on || !NotInARoom.Select(L.T).Contains(section.Title)) picker.Items.Add(section.Title);
        }
        int index = picker.Items.IndexOf(keep);
        picker.SelectedIndex = index >= 0 ? index : 0;
    }

    public override void Reload()
    {
        foreach (Section section in sections) section.Panel.Reload();
    }

    // ------------------------------------------------------------------ list <-> canvas

    private void WireSelection()
    {
        pointsPanel.UserSelected += item => ToCanvas(item, item?.Key);
        areasPanel.UserSelected += item => ToCanvas(item, item?.Key);
        collisionsPanel.UserSelected += item => ToCanvas(item, null);
        checkpointsPanel.UserSelected += item => ToCanvas(item, null);
        signsPanel.UserSelected += item => ToCanvas(item, null);
        decorPanel.UserSelected += item => ToCanvas(item, null);
        buildingsPanel.UserSelected += item => ToCanvas(item, null);
        linesPanel.UserSelected += item =>
        {
            if (item != null) Canvas.SelectData(Json.ObjOrNull(Document.Root, "lines"), item.Key);
        };

        decorPanel.FieldChanged += (spec, item) => KeepIdAndNameTogether(decorPanel, spec, item);
        piecesPanel.FieldChanged += (spec, item) => KeepIdAndNameTogether(piecesPanel, spec, item);
    }

    private void ToCanvas(ListItem? item, string? name)
    {
        if (item != null) Canvas.SelectData(item.Data, name);
    }

    // A ground asset has an id and a name: picking one fills the other.
    private void KeepIdAndNameTogether(CollectionPanel panel, FieldSpec spec, ListItem item)
    {
        EditorAssets assets = EditorAssets.Current;
        if (spec.Key == "name")
        {
            string name = Json.Str(item.Data, "name");
            foreach (KeyValuePair<int, string> pair in assets.GroundNames)
            {
                if (pair.Value != name) continue;
                item.Data["id"] = pair.Key;
                break;
            }
        }
        else if (spec.Key == "id")
        {
            string name = assets.GroundName(Json.Int(item.Data, "id"));
            if (name.Length > 0) item.Data["name"] = name;
        }
        else
        {
            return;
        }
        panel.PropertyForm.RefreshValues();
        Session.Touch();
    }

    public override bool ShowObject(MapObject item)
    {
        switch (item.Kind)
        {
            case ObjectKind.Point:
                return Show(pointsPanel, p => p.SelectKey(item.Name));
            case ObjectKind.Area:
                return Show(areasPanel, p => p.SelectKey(item.Name));
            case ObjectKind.Collision:
                return Show(collisionsPanel, p => p.SelectData(item.Data));
            case ObjectKind.Line:
                return Show(linesPanel, p => p.SelectKey(item.Name));
            case ObjectKind.GroupPoint:
                return Show(groupsPanel, p => p.SelectKey(item.Owner));
            case ObjectKind.Route:
                return Show(routesPanel, p => p.SelectKey(item.Owner));
            case ObjectKind.Checkpoint:
                return Show(checkpointsPanel, p => p.SelectData(item.Data));
            case ObjectKind.Sign:
                return Show(signsPanel, p => p.SelectData(item.Data));
            case ObjectKind.Decor:
                return Show(Json.Has(item.Data, "prefab") ? buildingsPanel : decorPanel, p => p.SelectData(item.Data));
            default:
                return false;
        }
    }

    private bool Show(CollectionPanel panel, Func<CollectionPanel, bool> select)
    {
        int index = sections.FindIndex(s => ReferenceEquals(s.Panel, panel));
        if (index < 0) return false;
        int shownIndex = picker.Items.IndexOf(sections[index].Title);
        if (shownIndex < 0) return false;                  // a section room mode does not show
        if (picker.SelectedIndex != shownIndex) picker.SelectedIndex = shownIndex;
        select(panel);
        return true;
    }

    // ------------------------------------------------------------------ fields

    private static string CoordinateHelp(string key) => key switch
    {
        "u" => "Position along the u axis (to the right on the map). A tile is 12 u.",
        "v" => "Position along the v axis (up on the map, toward the back of the dungeon). A tile is 12 u.",
        "minU" => "Left edge of the rectangle (u).",
        "maxU" => "Right edge of the rectangle (u).",
        "minV" => "Bottom edge of the rectangle (v).",
        "maxV" => "Top edge of the rectangle (v).",
        "activeAtV" => "The checkpoint starts to work once a plane has passed this v.",
        "activeAtU" => "The checkpoint starts to work once a plane has passed this u.",
        _ => ""
    };

    private static FieldSpec Coordinate(string key, string label)
    {
        return new FieldSpec(key, label, FieldKind.Number) { Min = -3000, Max = 3000, Increment = 0.5, Help = CoordinateHelp(key) };
    }

    private static FieldSpec Rotation(string key = "rot", double fallback = 0)
    {
        return new FieldSpec(key, "Rotation", FieldKind.Number)
        {
            Min = 0,
            Max = 360,
            Increment = 15,
            Default = fallback,
            Help = "Degrees clockwise from +y. 315 faces +v (the back of the dungeon), 135 faces -v (the entrance)."
        };
    }

    private static FieldSpec PositionsField(string key, string label, bool noRotation)
    {
        return new FieldSpec(key, label, FieldKind.Positions)
        {
            NoRotation = noRotation,
            Help = "One point per line: u, v" + (noRotation ? "" : ", rotation")
        };
    }

    private static IEnumerable<FieldSpec> PointFields()
    {
        yield return Coordinate("u", "u");
        yield return Coordinate("v", "v");
        yield return Rotation("rot", MapCoords.FaceMinusV);
        yield return new FieldSpec("note", "Note", FieldKind.Text) { Help = "Free text for you. The server ignores it." };
    }

    private static IEnumerable<FieldSpec> AreaFields()
    {
        yield return Coordinate("minU", "Min u");
        yield return Coordinate("maxU", "Max u");
        yield return Coordinate("minV", "Min v");
        yield return Coordinate("maxV", "Max v");
    }

    private static IEnumerable<FieldSpec> CollisionFields()
    {
        yield return new FieldSpec("name", "Name", FieldKind.Text) { Help = "A label to identify this invisible wall in the editor." };
        yield return Coordinate("minU", "Min u");
        yield return Coordinate("maxU", "Max u");
        yield return Coordinate("minV", "Min v");
        yield return Coordinate("maxV", "Max v");
        yield return new FieldSpec("note", "Note", FieldKind.Text) { Help = "Free text for you. The server ignores it." };
    }

    private const string ActivateByV = "A line at v (a height)";
    private const string ActivateByU = "A line at u (a column)";

    // Switches the line of a checkpoint between v and u. The other line is removed; the new one starts 4 u behind the checkpoint.
    private static void SetActivation(JsonObject data, string choice)
    {
        if (choice == ActivateByU)
        {
            data.Remove("activeAtV");
            if (!Json.Has(data, "activeAtU")) data["activeAtU"] = Json.Round(Json.Num(data, "u") - 4);
        }
        else
        {
            data.Remove("activeAtU");
            if (!Json.Has(data, "activeAtV")) data["activeAtV"] = Json.Round(Json.Num(data, "v") - 4);
        }
    }

    private static IEnumerable<FieldSpec> CheckpointFields()
    {
        yield return new FieldSpec("name", "Checkpoint", FieldKind.Text) { Help = "Name of the checkpoint (the respawn point), only to tell it apart." };
        yield return new FieldSpec("activeAxis", "Works when the plane passes", FieldKind.Choice)
        {
            Choices = () => new[] { ActivateByV, ActivateByU },
            AllowEmpty = false,
            Reader = data => Json.Has(data, "activeAtU") ? ActivateByU : ActivateByV,
            Writer = SetActivation,
            Help = "The line the plane has to cross to make this checkpoint the one it comes back to. It is drawn on the map when the checkpoint is selected. A v line is a height on the map (toward the back of the dungeon); a u line is a column (to the right)."
        };
        yield return new FieldSpec("activeAtV", "Line at v", FieldKind.Number)
        {
            Min = -3000, Max = 3000, Increment = 0.5,
            EnabledWhen = data => !Json.Has(data, "activeAtU"),
            Help = "The checkpoint works once a plane has passed this v. Used when the checkpoint works by a v line."
        };
        yield return new FieldSpec("activeAtU", "Line at u", FieldKind.Number)
        {
            Min = -3000, Max = 3000, Increment = 0.5,
            EnabledWhen = data => Json.Has(data, "activeAtU"),
            Help = "The checkpoint works once a plane has passed this u. Used when the checkpoint works by a u line."
        };
        yield return Coordinate("u", "u");
        yield return Coordinate("v", "v");
        yield return Rotation("rot", MapCoords.FacePlusV);
    }

    private static IEnumerable<FieldSpec> SignFields()
    {
        yield return new FieldSpec("key", "Text key", FieldKind.Text) { Help = "Key of the client's lore table. Required." };
        yield return Coordinate("u", "u");
        yield return Coordinate("v", "v");
        yield return new FieldSpec("radius", "Radius", FieldKind.Number) { Min = 1, Max = 200, Default = 14, Help = "The text appears when the plane is closer than this." };
        yield return Rotation();
    }

    // The picture of a decoration or a floor piece of the list (by its name, or by its id when it has no name).
    private static AssetPicture? GroundPicture(ListItem item)
    {
        return EditorAssets.Current.PictureOfGround(Json.Str(item.Data, "name"), Json.Int(item.Data, "id"));
    }

    private static IEnumerable<FieldSpec> GroundNameFields(string idKey)
    {
        yield return new FieldSpec(idKey, "Ground asset id", FieldKind.Int) { Min = 0, Max = 99999999, Help = "Id of the floor asset in the game (ground_assets.txt). Picking a name below fills it." };
        yield return new FieldSpec("name", "Ground asset", FieldKind.Asset)
        {
            Catalog = AssetCatalog.Ground,
            AllowEmpty = false,
            Help = "Click to see a big picture of every ground asset of the game, by area and kind (floor, walls, cliffs, decoration...), with a filter. Names come from ground_assets.txt. Picking one fills the id."
        };
    }

    private static IEnumerable<FieldSpec> DecorFields()
    {
        foreach (FieldSpec field in GroundNameFields("id")) yield return field;
        yield return Coordinate("u", "u");
        yield return Coordinate("v", "v");
        yield return new FieldSpec("z", "Height (z)", FieldKind.Number)
        {
            Min = -100,
            Max = 100,
            Default = 0.5,
            Help = "0.5 is the floor level; a smaller number is higher."
        };
        yield return Rotation("rot", 45);
    }

    private IEnumerable<FieldSpec> BuildingFields()
    {
        yield return new FieldSpec("prefab", "Prefab index", FieldKind.Int)
        {
            Min = 0,
            Max = 999,
            Help = "Index in prefab_table.txt: 12 Hangar, 14 Storage, 21 Storage carrier, 23 Tavern, 24 Store, 26 Crafter, 27 Pilot School, 28 Flock Hall, 29 Combat Sim, 30 Mega Carrier. In a dungeon only 21 works."
        };
        yield return new FieldSpec("name", "Name", FieldKind.Text) { Help = "Name of the building, only to tell it apart." };
        yield return Coordinate("u", "u");
        yield return Coordinate("v", "v");
        yield return Rotation("rot", MapCoords.FacePlusV);
        yield return new FieldSpec("store", "Store id", FieldKind.Text) { Help = "Only for the store building." };
        yield return new FieldSpec("leavesAfter", "Leaves after (s)", FieldKind.OptionalNumber)
        {
            Min = 0,
            Max = 100000,
            Increment = 5,
            EnabledWhen = IsStorageCarrierData,
            Help = "Storage carrier: how many seconds after the dungeon starts it flies away. Empty = it does not leave because of time."
        };
        yield return new FieldSpec("leavesWhen", "Leaves when", FieldKind.Condition)
        {
            Condition = Context.EndConditions,
            EnabledWhen = IsStorageCarrierData,
            Help = "Storage carrier: what makes it leave (a room is cleared, a unit type dies, a quest is done). With several conditions all of them must be true. Empty = it does not leave because of a condition. With neither this nor the time it stays until the dungeon ends."
        };
    }

    private static bool IsStorageCarrierData(JsonObject data)
    {
        return Json.Int(data, "prefab") == DungeonBuildings.StorageCarrier;
    }

    private static IEnumerable<FieldSpec> PieceFields()
    {
        yield return new FieldSpec("p", "Slot p", FieldKind.Int) { Min = -400, Max = 400, Help = "Slot of 6 u." };
        yield return new FieldSpec("q", "Slot q", FieldKind.Int) { Min = -400, Max = 400, Help = "Slot of 6 u along the v axis (p is along u). A tile has 2 x 2 slots." };
        foreach (FieldSpec field in GroundNameFields("id")) yield return field;
        yield return new FieldSpec("rot", "Rotation (counter-clockwise, relative to the tile)", FieldKind.OptionalNumber)
        {
            Help = "Empty = the client picks a random turn. Track pieces need a rotation."
        };
    }
}
