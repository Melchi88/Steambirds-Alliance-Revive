using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsShared;
using static SteambirdsProcedural.ProceduralJson;

namespace SteambirdsProcedural;

// The settings of a procedural dungeon are two files, because two different people own them:
//
//   _dungeonassets.json   the creator's (edited in the Room editor, comes in the zip with the rooms and is replaced by an update): the look of the
//                         dungeon (terrain, territory, key item, floor art), the unit types with everything that is theirs (what a room can change),
//                         the unit that closes a gate, and the geometry limits the rooms and the generator need (room and layout sizes, corridor
//                         shapes, the search limits).
//   _dungeonhost.json     the host's (edited in Server > Maps and dungeons, copied from server\defaults only when missing, never replaced): what
//                         the units do (the AI and the formation of every type, what a unit leaves when it dies, what it summons: the same in
//                         every room), which rooms get a gate, and the shape of the dungeon (direction, how many rooms of each kind, whether rooms touch, loops).
//
// The generator, the assembler and the server read one merged object (`steambirds-dungeon`, DungeonSettings): Merge puts the host's fields into
// the types and the sections of the assets; Split takes a merged object apart again (the launcher's forms edit the two files through it).
// A field in the wrong file is an error with the name of the right one: it would silently do nothing otherwise.
public static class DungeonFiles
{
    public const string AssetsFile = "_dungeonassets.json";
    public const string HostFile = "_dungeonhost.json";
    public const string AssetsFormat = "steambirds-dungeon-assets";
    public const string HostFormat = "steambirds-dungeon-host";

    // The fields of a unit type that are the host's: what it does (the AI, the formation), what it leaves when it dies and what it summons. They are the
    // same in every room; every other field of a type is the creator's and a room may change it (`typeOverrides` of the room).
    public static readonly string[] HostTypeKeys = { "ai", "formation", "onDeath", "sequence", "durationSeconds", "visualEffect", "periodicSummon" };

    public static bool IsHostTypeKey(string key) => HostTypeKeys.Contains(key, StringComparer.Ordinal);

    // generator: the host decides the shape of the dungeon, the assets say what fits.
    private static readonly string[] HostGeneratorKeys = { "direction", "mainPath", "minibosses", "lootRooms", "trophyRooms", "branches" };
    private static readonly string[] AssetGeneratorKeys = { "minRoomTiles", "maxRoomTiles", "maxExtentTiles", "attemptsPerRoom", "maxRestarts", "maxTrials", "maxMillis" };
    private static readonly string[] HostCorridorKeys = { "chance", "oneTile" };
    private static readonly string[] AssetCorridorKeys = { "straightMax", "lMax", "zMax", "maxBends" };
    private static readonly string[] HostLoopKeys = { "min", "max", "touching", "reconnectChance" };
    private static readonly string[] AssetLoopKeys = { "maxTiles" };
    private static readonly string[] HostDoorKeys = { "gates", "lootGate" };
    private static readonly string[] AssetDoorKeys = { "gateType" };

    // ------------------------------------------------------------------ merging

    // The assets and the host's file as one object. Either may be null (a missing file: the defaults). Errors name the file a field belongs to.
    public static JsonObject Merge(JsonObject? assets, JsonObject? host, List<string> errors)
    {
        assets ??= new JsonObject();
        host ??= new JsonObject();
        if (assets["format"] != null && Text(assets["format"]) != AssetsFormat) errors.Add(Msg.F("{0}: \"format\" must be \"{1}\"", AssetsFile, AssetsFormat));
        if (host["format"] != null && Text(host["format"]) != HostFormat) errors.Add(Msg.F("{0}: \"format\" must be \"{1}\"", HostFile, HostFormat));

        var merged = (JsonObject)assets.DeepClone();
        merged["format"] = ProceduralRules.DungeonFormat;
        merged.Remove("version");
        if (host["note"] is JsonValue hostNote) merged["hostNote"] = hostNote.DeepClone();     // the note of the host's file

        // types: the host's fields go into the creator's type
        if (assets["types"] is JsonObject assetTypes)
        {
            foreach ((string id, JsonNode? node) in assetTypes)
            {
                if (node is not JsonObject type) continue;
                foreach (string key in type.Select(p => p.Key).Where(IsHostTypeKey))
                    errors.Add(Msg.F("{0}: type '{1}' has \"{2}\", which is the host's (it goes in {3}, where it is the same in every room)", AssetsFile, id, key, HostFile));
            }
        }
        if (host["types"] is JsonObject hostTypes)
        {
            if (merged["types"] is not JsonObject mergedTypes) merged["types"] = mergedTypes = new JsonObject();
            foreach ((string id, JsonNode? node) in hostTypes)
            {
                if (node is not JsonObject hostType) continue;
                if (mergedTypes[id] is not JsonObject type)
                {
                    errors.Add(Msg.F("{0}: it sets the type '{1}', which is not in {2}", HostFile, id, AssetsFile));
                    continue;
                }
                foreach ((string key, JsonNode? value) in hostType)
                {
                    if (!IsHostTypeKey(key)) errors.Add(Msg.F("{0}: type '{1}' has \"{2}\", which is the creator's (it goes in {3} and a room may change it)", HostFile, id, key, AssetsFile));
                    else type[key] = value?.DeepClone();
                }
            }
        }

        // doors and generator: each file may only hold its own keys
        MergeSection(merged, assets, host, "doors", AssetDoorKeys, HostDoorKeys, errors);
        MergeSection(merged, assets, host, "generator", AssetGeneratorKeys.Concat(new[] { "corridors", "loops" }).ToArray(), HostGeneratorKeys.Concat(new[] { "corridors", "loops" }).ToArray(), errors);
        CheckNested(assets["generator"] as JsonObject, "corridors", AssetCorridorKeys, HostCorridorKeys, AssetsFile, errors);
        CheckNested(assets["generator"] as JsonObject, "loops", AssetLoopKeys, HostLoopKeys, AssetsFile, errors);
        CheckNested(host["generator"] as JsonObject, "corridors", HostCorridorKeys, AssetCorridorKeys, HostFile, errors);
        CheckNested(host["generator"] as JsonObject, "loops", HostLoopKeys, AssetLoopKeys, HostFile, errors);
        return merged;
    }

    // Both files' `section`, side by side in the merged object. A section that both have as an object (generator.corridors, generator.loops) holds
    // the keys of both.
    private static void MergeSection(JsonObject merged, JsonObject assets, JsonObject host, string section, string[] assetKeys, string[] hostKeys, List<string> errors)
    {
        JsonObject? a = assets[section] as JsonObject, h = host[section] as JsonObject;
        if (a == null && h == null) return;
        if (a != null)
        {
            foreach (string key in a.Select(p => p.Key).Where(k => hostKeys.Contains(k, StringComparer.Ordinal) && !assetKeys.Contains(k, StringComparer.Ordinal)))
                errors.Add(Msg.F("{0}: \"{1}.{2}\" is the host's (it goes in {3})", AssetsFile, section, key, HostFile));
        }
        if (h != null)
        {
            foreach (string key in h.Select(p => p.Key).Where(k => assetKeys.Contains(k, StringComparer.Ordinal) && !hostKeys.Contains(k, StringComparer.Ordinal)))
                errors.Add(Msg.F("{0}: \"{1}.{2}\" is the creator's (it goes in {3})", HostFile, section, key, AssetsFile));
        }
        var result = a != null ? (JsonObject)a.DeepClone() : new JsonObject();
        if (h != null)
        {
            foreach ((string key, JsonNode? value) in h)
            {
                if (value is JsonObject nested && result[key] is JsonObject existing)
                {
                    foreach ((string inner, JsonNode? innerValue) in nested) existing[inner] = innerValue?.DeepClone();
                }
                else result[key] = value?.DeepClone();
            }
        }
        merged[section] = result;
    }

    // `own` are the keys the file may hold in generator.<name>, `other` the other file's: one of those is an error.
    private static void CheckNested(JsonObject? generator, string name, string[] own, string[] other, string file, List<string> errors)
    {
        if (generator?[name] is not JsonObject section) return;
        foreach (string key in section.Select(p => p.Key).Where(k => other.Contains(k, StringComparer.Ordinal) && !own.Contains(k, StringComparer.Ordinal)))
            errors.Add(Msg.F("{0}: \"generator.{1}.{2}\" belongs in {3}", file, name, key, (file == AssetsFile ? HostFile : AssetsFile)));
    }

    // The two texts (either may be null: a missing file) as one object. Null, with the reasons in `errors`, when a text is not a JSON object.
    public static JsonObject? MergeTexts(string? assetsText, string? hostText, List<string> errors)
    {
        JsonObject? assets = ReadObject(assetsText, AssetsFile, errors, out bool assetsBad);
        JsonObject? host = ReadObject(hostText, HostFile, errors, out bool hostBad);
        if (assetsBad || hostBad) return null;
        int before = errors.Count;
        JsonObject merged = Merge(assets, host, errors);
        return errors.Count == before ? merged : null;
    }

    private static JsonObject? ReadObject(string? text, string file, List<string> errors, out bool bad)
    {
        bad = false;
        if (text == null) return null;
        try
        {
            if (JsonNode.Parse(text, null, Options) is JsonObject root) return root;
            errors.Add(Msg.F("{0} is not a JSON object", file));
        }
        catch (JsonException e)
        {
            errors.Add(Msg.F("{0} is not valid JSON: {1}", file, e.Message));
        }
        bad = true;
        return null;
    }

    // ------------------------------------------------------------------ splitting

    // A merged object taken apart: what goes in each file. Unknown keys stay in the assets (the creator's file), so nothing the launcher does not
    // show is lost.
    public static void Split(JsonObject merged, out JsonObject assets, out JsonObject host)
    {
        assets = new JsonObject { ["format"] = AssetsFormat, ["version"] = 1 };
        host = new JsonObject { ["format"] = HostFormat, ["version"] = 1 };

        foreach ((string key, JsonNode? value) in merged)
        {
            if (key is "format" or "version" or "types" or "doors" or "generator") continue;
            if (key == "hostNote")
            {
                host["note"] = value?.DeepClone();
                continue;
            }
            assets[key] = value?.DeepClone();
        }

        if (merged["types"] is JsonObject types)
        {
            var assetTypes = new JsonObject();
            var hostTypes = new JsonObject();
            foreach ((string id, JsonNode? node) in types)
            {
                if (node is not JsonObject type)
                {
                    assetTypes[id] = node?.DeepClone();
                    continue;
                }
                var own = new JsonObject();
                var hosted = new JsonObject();
                foreach ((string key, JsonNode? value) in type)
                {
                    if (IsHostTypeKey(key)) hosted[key] = value?.DeepClone();
                    else own[key] = value?.DeepClone();
                }
                assetTypes[id] = own;
                if (hosted.Count > 0) hostTypes[id] = hosted;
            }
            assets["types"] = assetTypes;
            if (hostTypes.Count > 0) host["types"] = hostTypes;
        }

        if (merged["doors"] is JsonObject doors)
        {
            var own = new JsonObject();
            var hosted = new JsonObject();
            foreach ((string key, JsonNode? value) in doors)
            {
                if (HostDoorKeys.Contains(key, StringComparer.Ordinal)) hosted[key] = value?.DeepClone();
                else own[key] = value?.DeepClone();
            }
            if (own.Count > 0) assets["doors"] = own;
            if (hosted.Count > 0) host["doors"] = hosted;
        }

        if (merged["generator"] is JsonObject generator)
        {
            var own = new JsonObject();
            var hosted = new JsonObject();
            foreach ((string key, JsonNode? value) in generator)
            {
                if (key == "corridors" || key == "loops")
                {
                    if (value is not JsonObject nested) { own[key] = value?.DeepClone(); continue; }
                    string[] hostKeys = key == "corridors" ? HostCorridorKeys : HostLoopKeys;
                    var ownNested = new JsonObject();
                    var hostedNested = new JsonObject();
                    foreach ((string inner, JsonNode? innerValue) in nested)
                    {
                        if (hostKeys.Contains(inner, StringComparer.Ordinal)) hostedNested[inner] = innerValue?.DeepClone();
                        else ownNested[inner] = innerValue?.DeepClone();
                    }
                    if (ownNested.Count > 0) own[key] = ownNested;
                    if (hostedNested.Count > 0) hosted[key] = hostedNested;
                }
                else if (HostGeneratorKeys.Contains(key, StringComparer.Ordinal)) hosted[key] = value?.DeepClone();
                else own[key] = value?.DeepClone();
            }
            if (own.Count > 0) assets["generator"] = own;
            if (hosted.Count > 0) host["generator"] = hosted;
        }
    }
}
