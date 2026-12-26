using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// The names a map script can point to: what the map has (points, groups of points, areas, lines, gates, rooms, unit types,
// checkpoints) and what the script makes itself (rules, spawn names, groups and ids of the spawns). Read from the map every time
// they are asked for, so a drop-down always shows the current names. The checks of the server (MapScript.Validate) use the same sets.
internal sealed class ScriptNames
{
    private readonly EditorContext context;

    public ScriptNames(EditorContext context)
    {
        this.context = context;
    }

    public JsonObject Root => context.Root;

    // The room editor shows a room file: its script has its own rules (docs/map-script.md, "In a room of a procedural dungeon").
    public bool RoomMode => context.Document.Room != null;

    public JsonObject? Script => Json.ObjOrNull(Root, "script");

    public IEnumerable<JsonObject> RuleObjects() => Json.Objects(Json.ArrOrNull(Script, "rules"));

    public IEnumerable<JsonObject> SpawnObjects() => Json.Objects(Json.ArrOrNull(Script, "spawns"));

    // ------------------------------------------------------------------ what the script makes

    public IEnumerable<string> Rules() => Distinct(RuleObjects().Select(r => Json.Str(r, "id")));

    // Only the spawns that wait for a "spawn" action are worth picking, but a spawn that starts by itself is still a valid name.
    public IEnumerable<string> SpawnNames() => Distinct(SpawnObjects().Select(s => Json.Str(s, "name")));

    public IEnumerable<string> Groups() => Distinct(SpawnObjects().Select(s => Json.Str(s, "group")));

    public IEnumerable<string> Aliases() => Distinct(SpawnObjects().Select(s => Json.Str(s, "id")));

    public IEnumerable<string> AliasesAndGroups() => Distinct(Aliases().Concat(Groups()));

    public IEnumerable<string> Portraits()
    {
        JsonObject? speakers = Json.ObjOrNull(Script, "speakers");
        return speakers == null ? Enumerable.Empty<string>() : Distinct(speakers.Select(p => Json.AsString(p.Value)));
    }

    public List<string> Stages() => Json.Strings(Script?["stages"]);

    // The words the AI files of the server tell the map script (Tell a word to the entrances or the exits).
    public IEnumerable<string> Words() => ScriptWords.Told();

    // ------------------------------------------------------------------ what the map has

    public IEnumerable<string> Points() => context.PointNames();

    public IEnumerable<string> PointGroups() => KeysOfArrays(Json.ObjOrNull(Root, "groups"));

    public IEnumerable<string> Areas() => context.AreaNames();

    public IEnumerable<string> Lines() => context.LineNames();

    public IEnumerable<string> Rooms() => context.RoomNames();

    public IEnumerable<string> Types() => context.TypeNames();

    public IEnumerable<string> Gates() => Distinct(
        Json.Objects(Json.ArrOrNull(Root, "gates")).Concat(Json.Objects(Json.ArrOrNull(Root, "sideGates"))).Select(g => Json.Str(g, "name")));

    public IEnumerable<string> Checkpoints() => Distinct(Json.Objects(Json.ArrOrNull(Root, "checkpoints")).Select(c => Json.Str(c, "name")));

    // ------------------------------------------------------------------ helpers

    private static IEnumerable<string> Distinct(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in names)
        {
            if (name.Length > 0 && seen.Add(name)) yield return name;
        }
    }

    // A group of points is a list of positions under a name ("towers": [ {u, v}, ... ]), not an object.
    private static IEnumerable<string> KeysOfArrays(JsonObject? groups)
    {
        if (groups == null) yield break;
        foreach (KeyValuePair<string, JsonNode?> pair in groups)
        {
            if (pair.Value is JsonArray) yield return pair.Key;
        }
    }
}
