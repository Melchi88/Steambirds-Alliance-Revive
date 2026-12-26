using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The spawns of a script: the units that appear in the map (by themselves when the script starts, or when a rule says so).
// Every spawn has a name, a unit type, a place and the group or id the rules talk about it by.
internal sealed class ScriptSpawnSource : ObjectArraySource
{
    public ScriptSpawnSource(Func<JsonArray?> find, Func<JsonArray> findOrCreate, Func<string, JsonObject> create)
        : base(find, findOrCreate, "name", create, orderMatters: true)
    {
    }

    // A spawn does not need a name: the list shows what identifies it best.
    public static string Label(JsonObject spawn)
    {
        string name = Json.Str(spawn, "name");
        string group = Json.Str(spawn, "group");
        string id = Json.Str(spawn, "id");
        string type = Json.Str(spawn, "type");
        string first = name.Length > 0 ? name : group.Length > 0 ? group : id.Length > 0 ? id : "(" + L.T("no name") + ")";
        return type.Length > 0 && type != first ? first + "  [" + type + "]" : first;
    }

    public override List<ListItem> Load()
    {
        List<ListItem> items = base.Load();
        foreach (ListItem item in items) item.Text = Label(item.Data);
        return items;
    }

    public override string TextOf(ListItem item) => Label(item.Data);

    public override ListItem? Add(string suggestedName)
    {
        ListItem? item = base.Add(suggestedName);
        if (item != null) item.Text = Label(item.Data);
        return item;
    }

    public override ListItem? Duplicate(ListItem item)
    {
        ListItem? copy = base.Duplicate(item);
        if (copy == null) return null;
        // a unit id names one unit: the copy does not take it
        copy.Data.Remove("id");
        copy.Text = Label(copy.Data);
        return copy;
    }
}

internal sealed class ScriptSpawnsPanel : Panel
{
    private const string PointPlace = "point";
    private const string PointsPlace = "points";
    private const string RingPlace = "ellipse";

    private readonly EditorContext context;
    private readonly ScriptNames names;

    public ScriptSpawnsPanel(EditorContext context, ScriptBinder binder, Action listChanged)
    {
        this.context = context;
        names = binder.Names;
        Dock = DockStyle.Fill;

        var source = new ScriptSpawnSource(
            () => Json.ArrOrNull(Json.ObjOrNull(context.Root, "script"), "spawns"),
            () => Json.Arr(Json.Obj(context.Root, "script"), "spawns"),
            name => NewSpawn(name));

        List = new CollectionPanel(context.Session, source, Fields(), "spawn", listHeight: 130) { SizeKey = "script spawns" };
        List.ListChanged += listChanged;
        List.UseRows(MapRows.Spawn);
        List.EmptyText = L.T("No spawns. A spawn makes a unit appear in the map, awake or asleep. Add makes one.");
        Controls.Add(List);
    }

    public CollectionPanel List { get; }

    private JsonObject NewSpawn(string name)
    {
        var spawn = new JsonObject
        {
            ["name"] = name,
            ["type"] = context.DefaultUnitType()
        };
        string? point = names.Points().FirstOrDefault();
        if (point != null) spawn["point"] = point;
        return spawn;
    }

    // ------------------------------------------------------------------ place: one of three keys

    private static string PlaceOf(JsonObject spawn)
    {
        if (spawn.ContainsKey("points")) return PointsPlace;
        if (spawn["ellipse"] is JsonObject) return RingPlace;
        return PointPlace;
    }

    private void SetPlace(JsonObject spawn, string place)
    {
        foreach (string key in new[] { "point", "points", "ellipse", "atUnit" }) spawn.Remove(key);
        switch (place)
        {
            case PointsPlace:
                spawn["points"] = names.PointGroups().FirstOrDefault() ?? "";
                break;
            case RingPlace:
                spawn["ellipse"] = new JsonObject
                {
                    ["center"] = names.Points().FirstOrDefault() ?? "",
                    ["count"] = 8,
                    ["radiusU"] = 6,
                    ["radiusV"] = 6
                };
                break;
            default:
                string? point = names.Points().FirstOrDefault();
                if (point != null) spawn["point"] = point;
                break;
        }
    }

    private static string PlaceLabel(string place) => place switch
    {
        PointsPlace => L.T("Every point of a group of points"),
        RingPlace => L.T("A ring of units around a point"),
        _ => L.T("One point")
    };

    // ------------------------------------------------------------------ renames that follow

    // A group or an id that no other spawn has any more was renamed: the rules that point to it follow.
    private void Renamed(JsonObject spawn, ScriptName kind, string key, string oldName, string newName)
    {
        if (oldName.Length == 0 || newName.Length == 0) return;
        if (kind != ScriptName.SpawnName && ScriptRefactor.UsedByAnotherSpawn(context.Root, spawn, key, oldName)) return;
        ScriptRefactor.Rename(context.Root, kind, oldName, newName);
    }

    // ------------------------------------------------------------------ the form

    private IEnumerable<FieldSpec> Fields()
    {
        yield return new FieldSpec("name", "Name", FieldKind.Text)
        {
            Help = "What a \"make the units of a spawn\" action calls it. Needed only for a spawn that waits for a rule.",
            OnChanged = (spawn, oldName, newName) => Renamed(spawn, ScriptName.SpawnName, "name", oldName, newName)
        };
        yield return new FieldSpec("type", "Unit type", FieldKind.Asset)
        {
            Catalog = context.TypeCatalog,
            Help = "The unit that appears: a type of the Units tab (a dungeon) or of enemies.json. Click to pick it from pictures."
        };
        yield return new FieldSpec("id", "Unit id", FieldKind.Text)
        {
            Help = "Names this one unit, so the script can talk about it: it says a line, a condition asks whether it is dead, the guide follows it. Leave empty for a crowd.",
            OnChanged = (spawn, oldName, newName) => Renamed(spawn, ScriptName.Alias, "id", oldName, newName)
        };
        yield return new FieldSpec("group", "Group", FieldKind.EditableChoice)
        {
            Choices = names.Groups,
            Help = "A name for several units: rules wake them, put them to wait, remove them or ask whether they are all dead. A spawn that shares the name of another joins that group.",
            OnChanged = (spawn, oldName, newName) => Renamed(spawn, ScriptName.Group, "group", oldName, newName)
        };

        yield return FieldSpec.Header("Where");
        yield return new FieldSpec("place", "Place", FieldKind.Choice)
        {
            AllowEmpty = false,
            Choices = () => new[] { PointPlace, PointsPlace, RingPlace },
            ChoiceLabel = PlaceLabel,
            Reader = PlaceOf,
            Writer = SetPlace,
            Help = "One point: one unit there. Group of points: one unit on each point of the group. Ring: units spread around a point."
        };
        yield return new FieldSpec("point", "Point", FieldKind.Choice)
        {
            Choices = names.Points,
            EnabledWhen = spawn => PlaceOf(spawn) == PointPlace,
            Help = "A point of the Objects tab."
        };
        yield return new FieldSpec("atUnit", "Where it was", FieldKind.Choice)
        {
            Choices = names.Aliases,
            EnabledWhen = spawn => PlaceOf(spawn) == PointPlace,
            Help = "Appears where that unit (a unit id) last was, for example the wreck of a boss. The point above is used when that unit was never there."
        };
        yield return new FieldSpec("points", "Group of points", FieldKind.Choice)
        {
            Choices = names.PointGroups,
            EnabledWhen = spawn => PlaceOf(spawn) == PointsPlace,
            Help = "A group of the Objects tab: one unit appears on each of its points."
        };
        yield return new FieldSpec("ellipse.center", "Ring: center", FieldKind.Choice)
        {
            Choices = names.Points,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "The point the ring is drawn around."
        };
        yield return new FieldSpec("ellipse.count", "Ring: units", FieldKind.Int)
        {
            Min = 1, Max = 200, Default = 8,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "How many units stand on the ring."
        };
        yield return new FieldSpec("ellipse.radiusU", "Ring: radius u", FieldKind.Number)
        {
            Min = 0, Max = 500, Default = 6,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "Half the width of the ring, in units."
        };
        yield return new FieldSpec("ellipse.radiusV", "Ring: radius v", FieldKind.Number)
        {
            Min = 0, Max = 500, Default = 6,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "Half the height of the ring, in units."
        };
        yield return new FieldSpec("ellipse.startDegrees", "Ring: start angle", FieldKind.Number)
        {
            Min = -360, Max = 720, Default = 270,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "Where the first unit stands, in degrees. The gap of the ring is centered on this angle plus 180."
        };
        yield return new FieldSpec("ellipse.opening", "Ring: gap", FieldKind.Number)
        {
            Min = 0, Max = 360, Default = 0,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "Degrees of the ring left without a unit (an opening to fly through). 0 = a closed ring."
        };
        yield return new FieldSpec("ellipse.faceCenter", "Ring: face the center", FieldKind.Bool)
        {
            DefaultBool = true,
            EnabledWhen = spawn => PlaceOf(spawn) == RingPlace,
            Help = "Every unit of the ring faces the center."
        };

        yield return FieldSpec.Header("Behavior");
        yield return new FieldSpec("area", "Area", FieldKind.Choice)
        {
            Placeholder = "(the unit type's AI decides)",
            Choices = names.Areas,
            Help = "The area the unit's AI flies in (an area of the Objects tab). Empty = the AI of the unit type decides."
        };
        yield return new FieldSpec("asleep", "Starts asleep", FieldKind.Bool)
        {
            Help = "The unit waits, idle, until a rule wakes its group, a player gets within the wake radius, or one of them hits it."
        };
        yield return new FieldSpec("wakeRadius", "Wake radius", FieldKind.Number)
        {
            Min = 0, Max = 1000, Default = 0,
            EnabledWhen = spawn => Json.Bool(spawn, "asleep"),
            Help = "A player this close wakes the unit up. 0 = never by distance."
        };
        yield return new FieldSpec("invulnerable", "Invulnerable", FieldKind.Choice)
        {
            Placeholder = "(what the unit type says)",
            Choices = () => new[] { "yes", "no" },
            ChoiceLabel = id => id == "yes" ? L.T("Yes") : L.T("No"),
            Reader = spawn => spawn["invulnerable"] == null ? "" : Json.Bool(spawn, "invulnerable") ? "yes" : "no",
            Writer = (spawn, value) =>
            {
                if (value.Length == 0) spawn.Remove("invulnerable");
                else spawn["invulnerable"] = value == "yes";
            },
            Help = "Empty = what the unit type says. Yes: nothing hurts it. No: it takes damage even where the type says it cannot."
        };
        yield return new FieldSpec("rot", "Rotation", FieldKind.OptionalNumber)
        {
            Help = "The angle the unit faces when it appears (0 = +v, 90 = +u, clockwise). Empty = the one of its point."
        };
        yield return new FieldSpec("when", "Appears", FieldKind.Choice)
        {
            Choices = () => new[] { "start", "manual" },
            ChoiceLabel = id => id == "manual" ? L.T("When a rule asks for it") : L.T("When the script starts"),
            Help = "When the script starts (default), or only when a rule has a \"make the units of a spawn\" action for this spawn."
        };
        yield return new FieldSpec("note", "Note", FieldKind.Text)
        {
            Help = "A reminder for whoever reads the file. The server ignores it."
        };
    }
}
