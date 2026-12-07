using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Editor;

// What the Map editor needs to know about a document that is a ROOM of a procedural dungeon (room mode) and not a map file.
internal sealed class RoomInfo
{
    public string Dungeon = "";
    public string Id = "";
    // The room file: null for a room that was not saved yet. The folder it is in is the type of the room (the `type` of the document says what it is now).
    public string? Path;
    public string OriginalType = "";
    public RoomLimits Limits = new RoomLimits();
    // The area "hall" and the point "center" follow the floor while they were the size of it when the room was opened.
    public bool HallFollowsFloor = true;
    // The room had no encounter: the editor made an empty one (area "hall") so the Enemy tool has a room; it is not written while it is empty.
    public bool SynthesizedHall;
    // The area "hall" was made by the editor too (the room had none).
    public bool SynthesizedArea;
}

// A room file as a document of the Map editor, and back. The editor works on a map-format tree, so the room is opened as one: the room's own content is the
// same sections a map has (`floor`, `points`, `groups`, `areas`, `routes`, `encounters`, `gates`, `decor`, `buildings`, `script`...), and what the dungeon decides is
// put in to be drawn and edited: the terrain and the territory (the textures of the floor and the walls), the floor art, and the unit types (the dungeon's types with
// what the room changes on top: `typeOverrides`). Saving takes them out again: the types become `typeOverrides` (only what differs from the dungeon's type and is
// not the host's), the floor keeps only its drawing and pieces, and the room is moved so its lowest tile is 0, 0. The doors (`doors`), the weight, the name and
// everything else of the file stay in the tree as they are, so undo and redo carry them too. The `type` key holds the type of the room (its folder).
internal static class RoomDocument
{
    // Opens a room. Throws (FormatException, JsonException, IOException...) with the reason when the room or the dungeon cannot be read.
    public static MapDocument Open(string dungeon, RoomType type, string id, string roomText, string? path)
    {
        if (JsonNode.Parse(roomText, null, JsoncFile.ParseOptions) is not JsonObject root) throw new FormatException(L.T("The file is not a JSON object."));
        JsonObject settings = DungeonSettingsFile.Read(dungeon, out _);
        var parseErrors = new List<string>();
        DungeonSettings? parsed = DungeonSettings.Parse(settings.ToJsonString(), parseErrors);

        // the unit types: the dungeon's, with what this room changes on top
        JsonObject types = settings["types"] is JsonObject known ? (JsonObject)known.DeepClone() : new JsonObject();
        if (root["typeOverrides"] is JsonObject overrides)
        {
            foreach ((string typeId, JsonNode? fields) in overrides)
            {
                if (fields is JsonObject changes && types[typeId] is JsonObject target) ProceduralJson.DeepMerge(target, changes);
            }
        }
        root.Remove("typeOverrides");

        root["format"] = MapDocument.FormatName;
        root["version"] = MapDocument.FormatVersion;
        root["id"] = id;
        root["type"] = ProceduralRules.FolderName(type);
        root["terrain"] = Json.Str(settings, "terrain");
        root["territory"] = Json.Int(settings, "territory");
        root["types"] = types;
        // the art of the floor (the dungeon's), so the room is drawn with the real textures
        if (settings["floor"] is JsonObject art && art["drawingPieces"] is JsonArray pieces)
        {
            JsonObject floor = Json.Obj(root, "floor");
            floor["drawingPieces"] = pieces.DeepClone();
            if (art["pieceWeights"] is JsonObject weights) floor["pieceWeights"] = weights.DeepClone();
        }

        var info = new RoomInfo
        {
            Dungeon = dungeon,
            Id = id,
            Path = path,
            OriginalType = ProceduralRules.FolderName(type),
            Limits = parsed?.ToRoomLimits() ?? new RoomLimits()
        };
        var document = new MapDocument(root) { Room = info };
        PrepareHall(document, type);
        return document;
    }

    // The room of a model of the Room editor (a new room, a copy of an area of a map).
    public static MapDocument Open(string dungeon, RoomModel model, string? path) => Open(dungeon, model.Type, model.Id, model.ToJson(), path);

    // The area "hall" (the room's own place: the encounter and the doors use it) follows the floor; a room with no encounter gets an empty one to put enemies in.
    private static void PrepareHall(MapDocument document, RoomType type)
    {
        JsonObject root = document.Root;
        RoomInfo info = document.Room!;
        if (!document.Floor.GetBounds(out int minA, out int maxA, out int minB, out int maxB)) return;
        JsonObject areas = Json.Obj(root, "areas");
        if (areas["hall"] is JsonObject hall)
        {
            info.HallFollowsFloor = Close(Json.Num(hall, "minU"), 12.0 * minA) && Close(Json.Num(hall, "maxU"), 12.0 * (maxA + 1)) &&
                                    Close(Json.Num(hall, "minV"), 12.0 * minB) && Close(Json.Num(hall, "maxV"), 12.0 * (maxB + 1));
        }
        else if (Json.ArrOrNull(root, "encounters") == null || Json.ArrOrNull(root, "encounters")!.Count == 0)
        {
            areas["hall"] = Bounds(minA, maxA, minB, maxB);
            info.SynthesizedArea = true;
            info.HallFollowsFloor = true;
        }
        JsonArray encounters = Json.Arr(root, "encounters");
        if (encounters.Count == 0 && areas["hall"] != null)
        {
            var hallEncounter = new JsonObject { ["room"] = "hall", ["area"] = "hall", ["wakes"] = "onEnter" };
            if (type == RoomType.Miniboss) hallEncounter["miniboss"] = true;
            if (type == RoomType.Boss) hallEncounter["boss"] = true;
            encounters.Add(hallEncounter);
            info.SynthesizedHall = true;
        }
        JsonObject points = Json.Obj(root, "points");
        if (points["center"] == null) points["center"] = new JsonObject { ["u"] = Json.Round(6.0 * (minA + maxA + 1)), ["v"] = Json.Round(6.0 * (minB + maxB + 1)), ["rot"] = 45 };
    }

    private static bool Close(double a, double b) => Math.Abs(a - b) < 0.01;

    private static JsonObject Bounds(int minA, int maxA, int minB, int maxB) =>
        new JsonObject { ["minU"] = 12 * minA, ["maxU"] = 12 * (maxA + 1), ["minV"] = 12 * minB, ["maxV"] = 12 * (maxB + 1) };

    // ------------------------------------------------------------------ back to a room file

    // The type the document says the room is (its folder).
    public static RoomType TypeOf(MapDocument document) =>
        ProceduralRules.TryParseType(Json.Str(document.Root, "type"), out RoomType type) ? type : RoomType.Common;

    // The room file as text, from the document as it is now: nothing of the document is changed.
    public static string ToText(MapDocument document)
    {
        RoomInfo info = document.Room ?? throw new InvalidOperationException("not a room");
        JsonObject root = (JsonObject)JsonNode.Parse(document.Serialize())!;
        var work = new MapDocument(root);
        RoomType type = TypeOf(document);

        // the room is moved so its lowest tile is 0, 0 (the doors, the points, the enemies... go with it)
        int maxA = 0, maxB = 0;
        bool hasFloor = work.Floor.GetBounds(out int minA, out int maxTileA, out int minB, out int maxTileB);
        if (hasFloor)
        {
            if (minA != 0 || minB != 0) MapTransforms.Shift(work, -minA, -minB);
            maxA = maxTileA - minA;
            maxB = maxTileB - minB;
        }
        work.Floor.Save(work.FloorJson);

        // the types: only what this room changes goes in the file
        JsonObject basis = BaseTypes(info.Dungeon);
        var changes = new JsonObject();
        if (root["types"] is JsonObject edited)
        {
            foreach ((string typeId, JsonNode? node) in edited)
            {
                if (node is not JsonObject typeNow || basis[typeId] is not JsonObject typeBefore) continue;
                JsonObject diff = Diff(typeNow, typeBefore, topLevel: true);
                if (diff.Count > 0) changes[typeId] = diff;
            }
        }

        foreach (string key in new[] { "terrain", "territory", "types", "type", "draft", "spawn" }) root.Remove(key);
        root["format"] = ProceduralRules.RoomFormat;
        root["version"] = 1;
        root["id"] = info.Id;

        // the floor: the drawing and the pieces only
        var floor = new JsonObject();
        if (root["floor"] is JsonObject drawn)
        {
            if (drawn["drawing"] is JsonObject drawing)
            {
                floor["drawing"] = new JsonObject { ["siStart"] = drawing["siStart"]?.DeepClone(), ["sjStart"] = drawing["sjStart"]?.DeepClone(), ["lines"] = drawing["lines"]?.DeepClone() };
            }
            if (drawn["pieces"] is JsonArray pieces && pieces.Count > 0) floor["pieces"] = pieces.DeepClone();
        }
        root["floor"] = floor;

        // the area "hall" and the point "center" follow the floor
        if (hasFloor)
        {
            JsonObject areas = Json.Obj(root, "areas");
            if (info.HallFollowsFloor && areas["hall"] != null) areas["hall"] = Bounds(0, maxA, 0, maxB);
            JsonObject points = Json.Obj(root, "points");
            if (info.HallFollowsFloor || points["center"] == null)
                points["center"] = new JsonObject { ["u"] = Json.Round(6.0 * (maxA + 1)), ["v"] = Json.Round(6.0 * (maxB + 1)), ["rot"] = 45 };
        }

        // an encounter the editor made and nobody used is not a part of the room
        if (info.SynthesizedHall && root["encounters"] is JsonArray encounters && encounters.Count == 1 && encounters[0] is JsonObject only &&
            Json.Str(only, "room") == "hall" && IsEmpty(only))
        {
            root.Remove("encounters");
            if (root["areas"] is JsonObject areasNow && areasNow["hall"] != null && info.SynthesizedArea) areasNow.Remove("hall");
            if (root["areas"] is JsonObject emptyAreas && emptyAreas.Count == 0) root.Remove("areas");
        }

        // a boss room has the exit
        if (type == RoomType.Boss && root["exit"] == null && hasFloor)
        {
            JsonObject points = Json.Obj(root, "points");
            points["exit"] = new JsonObject { ["u"] = Json.Round(6.0 * (maxA + 1)), ["v"] = Json.Round(6.0 * (maxB + 1) * 0.6), ["rot"] = 135 };
            bool hasHall = root["encounters"] is JsonArray found && found.Any(e => e is JsonObject o && Json.Str(o, "room") == "hall");
            root["exit"] = hasHall ? new JsonObject { ["point"] = "exit", ["when"] = "cleared:hall" } : new JsonObject { ["point"] = "exit" };
        }
        if (changes.Count > 0) root["typeOverrides"] = changes;
        return CompactJson.Write(root);
    }

    private static bool IsEmpty(JsonObject encounter) =>
        (encounter["enemies"] is not JsonArray enemies || enemies.Count == 0) && (encounter["waves"] is not JsonArray waves || waves.Count == 0);

    // The dungeon's unit types as the rooms see them (the creator's with the host's fields).
    private static JsonObject BaseTypes(string dungeon)
    {
        JsonObject settings = DungeonSettingsFile.Read(dungeon, out _);
        return settings["types"] as JsonObject ?? new JsonObject();
    }

    // What `edited` changes on `basis`: every field that differs, objects field by field. The game unit and the host's fields are never a room's to change.
    private static JsonObject Diff(JsonObject edited, JsonObject basis, bool topLevel)
    {
        var diff = new JsonObject();
        foreach ((string key, JsonNode? value) in edited)
        {
            if (value == null) continue;
            if (topLevel && (key == "template" || DungeonFiles.IsHostTypeKey(key))) continue;
            JsonNode? before = basis[key];
            if (value is JsonObject valueObject && before is JsonObject beforeObject)
            {
                JsonObject inner = Diff(valueObject, beforeObject, topLevel: false);
                if (inner.Count > 0) diff[key] = inner;
            }
            else if (!JsonNode.DeepEquals(value, before)) diff[key] = value.DeepClone();
        }
        return diff;
    }

    // ------------------------------------------------------------------ what the server says about it

    // The server's own parser on the room as it is now.
    public static RoomParse Parse(MapDocument document)
    {
        RoomInfo info = document.Room ?? throw new InvalidOperationException("not a room");
        return RoomFile.Parse(ToText(document), info.Id, TypeOf(document), info.Limits);
    }

    public static List<MapIssue> Issues(MapDocument document)
    {
        var issues = new List<MapIssue>();
        RoomParse parsed;
        try
        {
            parsed = Parse(document);
        }
        catch (Exception e)
        {
            issues.Add(new MapIssue(IssueLevel.Error, L.T("Room"), e.Message));
            return issues;
        }
        foreach (string error in parsed.Errors) issues.Add(new MapIssue(IssueLevel.Error, L.T("Room"), error));
        foreach (string warning in parsed.Warnings) issues.Add(new MapIssue(IssueLevel.Warning, L.T("Room"), warning));
        return issues;
    }
}
