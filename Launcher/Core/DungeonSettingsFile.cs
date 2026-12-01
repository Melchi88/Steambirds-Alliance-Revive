using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// server\procedural_dungeons\<folder>\_dungeon.json: the settings of a procedural dungeon (terrain, the unit types its rooms may name,
// the gates and everything the generator does; docs/procedural-dungeons.md). The launcher edits it in DungeonSettingsForm; the server
// and the preview read it through Shared\Procedural (DungeonSettings). Saving keeps every field the form does not show.
internal static class DungeonSettingsFile
{
    public const string FileName = "_dungeon.json";

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string PathOf(string folder) => Path.Combine(LauncherPaths.ProceduralFolder, folder, FileName);

    // The file as a tree. Throws when it is missing or is not a JSON object (the caller shows the message).
    public static JsonObject Read(string folder, out bool hasBom)
    {
        string path = PathOf(folder);
        if (!File.Exists(path)) throw new FileNotFoundException(L.F("There is no {0} in procedural_dungeons\\{1}.", FileName, folder));
        string text = TextFiles.ReadKeepingBom(path, out hasBom);
        JsonNode? node = JsonNode.Parse(text, null, JsoncFile.ParseOptions);
        return node as JsonObject ?? throw new FormatException(L.F("{0} is not a JSON object", FileName));
    }

    // What the generator would make of this tree: the errors the server would stop at. Empty = fine.
    public static List<string> Check(JsonObject root)
    {
        var errors = new List<string>();
        try
        {
            DungeonSettings.Parse(root.ToJsonString(), errors);
        }
        catch (Exception e)
        {
            errors.Add(e.Message);
        }
        return errors;
    }

    public static void Write(string folder, JsonObject root, bool hasBom) =>
        TextFiles.WriteAtomic(PathOf(folder), root.ToJsonString(WriteOptions) + Environment.NewLine, hasBom);
}
