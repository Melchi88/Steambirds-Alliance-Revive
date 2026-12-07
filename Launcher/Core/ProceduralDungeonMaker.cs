using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// "New dungeon...": makes the folder of a procedural dungeon, server\procedural_dungeons\<folder>\ with its two settings files and one room of each type (so it can
// generate at once, and the rooms are there to be edited), or a copy of the folder of another procedural dungeon. The terrain, the territory, the key item
// and the floor of the dungeon are the ones of a map of the game (the terrain decides how the dungeon looks and plays in the client).
internal static class ProceduralDungeonMaker
{
    // A map file that can lend its look: its file name, the name of the dungeon and its terrain.
    internal sealed record Look(string Map, string Name, string Terrain);

    public static List<Look> Looks()
    {
        var list = new List<Look>();
        if (!Directory.Exists(LauncherPaths.MapsFolder)) return list;
        foreach (string path in Directory.EnumerateFiles(LauncherPaths.MapsFolder, "dungeon_*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is not JsonObject map) continue;
                string terrain = Text(map["terrain"]);
                if (terrain.Length == 0) continue;
                string name = Text(map["name"]);
                list.Add(new Look(Path.GetFileNameWithoutExtension(path), name.Length > 0 ? name : Path.GetFileNameWithoutExtension(path), terrain));
            }
            catch (Exception e) when (e is System.Text.Json.JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                // a map that cannot be read lends nothing
            }
        }
        return list;
    }

    // The folder names the host may use: lower case letters, digits and underscores.
    public static string? FolderNameProblem(string folder)
    {
        if (folder.Length == 0) return L.T("Give the folder a name.");
        if (folder.Length > 40 || !folder.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return L.T("The folder name may have only lower case letters, digits and underscores (up to 40).");
        if (Directory.Exists(Path.Combine(LauncherPaths.ProceduralFolder, folder))) return L.F("There is already a folder procedural_dungeons\\{0}.", folder);
        return null;
    }

    // Makes the folder. `copyFrom` (the name of another procedural folder) copies its rooms and settings; with null the rooms are one 3 x 3 room of each type and the
    // look is the one of `look`. Returns the problem, or null when the folder is made.
    public static string? Create(string folder, string name, Look? look, string? copyFrom)
    {
        string? problem = FolderNameProblem(folder);
        if (problem != null) return problem;
        string target = Path.Combine(LauncherPaths.ProceduralFolder, folder);
        try
        {
            if (copyFrom != null)
            {
                string source = Path.Combine(LauncherPaths.ProceduralFolder, copyFrom);
                if (!Directory.Exists(source)) return L.F("There is no folder procedural_dungeons\\{0} to copy.", copyFrom);
                CopyFolder(source, target);
                string settings = DungeonSettingsFile.AssetsPath(folder);
                if (File.Exists(settings))
                {
                    JsonObject copied = DungeonSettingsFile.Read(folder, out bool bom);
                    copied["name"] = name;
                    DungeonSettingsFile.Write(folder, copied, bom);
                }
                return null;
            }

            Directory.CreateDirectory(target);
            JsonObject root = new JsonObject
            {
                ["format"] = ProceduralRules.DungeonFormat,
                ["version"] = 1,
                ["name"] = name
            };
            if (look != null) LendLook(root, look);
            root["types"] = new JsonObject();
            root["doors"] = new JsonObject { ["gates"] = new JsonObject { ["mode"] = "bosses", ["density"] = 0.35 }, ["lootGate"] = true };
            root["note"] = "The creator's side of this procedural dungeon: the look (terrain, territory, floor), the unit types its rooms may name, the unit that closes a gate and the limits the rooms and the generator need. Every value of the generator is optional.";
            root["hostNote"] = "The host's side of this procedural dungeon: the AI and formation of every unit type (the same in every room), the gates and the shape of the dungeons it makes. The creator's side is in _dungeonassets.json.";
            List<string> errors = DungeonSettingsFile.Check(root);
            if (errors.Count > 0) return string.Join("; ", errors);
            DungeonSettingsFile.Write(folder, root, false);

            foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
            {
                string typeName = ProceduralRules.FolderName(type);
                string roomName = char.ToUpperInvariant(typeName[0]) + typeName.Substring(1) + " room";
                RoomModel room = RoomModel.NewRoom(type, typeName + "_room", roomName);
                string directory = Path.Combine(target, typeName);
                Directory.CreateDirectory(directory);
                room.Save(Path.Combine(directory, room.Id + ".json"));
            }
            return null;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Text.Json.JsonException)
        {
            return e.Message;
        }
    }

    // The terrain, territory, key item, values and floor of a map file.
    private static void LendLook(JsonObject root, Look look)
    {
        string path = Path.Combine(LauncherPaths.MapsFolder, look.Map + ".json");
        if (JsonNode.Parse(TextFiles.ReadShared(path), null, JsoncFile.ParseOptions) is not JsonObject map) return;
        root["terrain"] = look.Terrain;
        if (map["territory"] != null) root["territory"] = map["territory"]!.DeepClone();
        if (Text(map["key"]).Length > 0) root["key"] = Text(map["key"]);
        if (map["values"] is JsonObject values) root["values"] = values.DeepClone();
        if (map["floor"] is JsonObject floor)
        {
            var kept = new JsonObject();
            foreach (string key in new[] { "wallsOnEdges", "voidMargin", "voidTerritory", "drawingPieces", "pieceWeights" })
            {
                if (floor[key] != null) kept[key] = floor[key]!.DeepClone();
            }
            if (kept.Count > 0) root["floor"] = kept;
        }
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (string directory in Directory.GetDirectories(source)) CopyFolder(directory, Path.Combine(target, Path.GetFileName(directory)));
    }

    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) && s != null ? s : "";
}
