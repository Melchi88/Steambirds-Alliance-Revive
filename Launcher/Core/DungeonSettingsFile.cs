using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SteambirdsProcedural;

namespace SteambirdsLauncher.Core;

// The settings of a procedural dungeon, two files in server\procedural_dungeons\<folder>\ (Shared\Procedural\DungeonFiles.cs, docs/procedural-dungeons.md):
//   _dungeonassets.json   the creator's: the look, the unit types, the unit that closes a gate and the geometry limits
//   _dungeonhost.json     the host's: the AI and formation of every unit type, the gates and the shape of the dungeon
// The forms of the launcher edit one merged tree: Read puts the two files together, Write takes the tree apart again (DungeonFiles.Split decides what
// goes where). Saving keeps every field a form does not show, except the keys the host's file holds that this version does not know.
internal static class DungeonSettingsFile
{
    public const string AssetsFileName = DungeonFiles.AssetsFile;
    public const string HostFileName = DungeonFiles.HostFile;

    // For messages that are about both files.
    public const string FileName = AssetsFileName + " / " + HostFileName;

    private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string AssetsPath(string folder) => Path.Combine(LauncherPaths.ProceduralFolder, folder, AssetsFileName);
    public static string HostPath(string folder) => Path.Combine(LauncherPaths.ProceduralFolder, folder, HostFileName);

    // The host file the release ships for a dungeon (null in a tree that has no server\defaults).
    public static string? ShippedHostPath(string folder)
    {
        string path = Path.Combine(LauncherPaths.ServerProgramFolder, SteambirdsShared.SettingsDefaults.FolderName, "procedural_dungeons", folder, HostFileName);
        return File.Exists(path) ? path : null;
    }

    // The two files as one tree. Throws when the assets file is missing, a file is not a JSON object or a field is in the wrong file (the caller shows
    // the message). A missing host file is the defaults.
    public static JsonObject Read(string folder, out bool hasBom)
    {
        string assetsPath = AssetsPath(folder);
        if (!File.Exists(assetsPath)) throw new FileNotFoundException(L.F("There is no {0} in procedural_dungeons\\{1}.", AssetsFileName, folder));
        string assetsText = TextFiles.ReadKeepingBom(assetsPath, out hasBom);
        string? hostText = File.Exists(HostPath(folder)) ? TextFiles.ReadShared(HostPath(folder)) : null;
        var errors = new List<string>();
        JsonObject? merged = DungeonFiles.MergeTexts(assetsText, hostText, errors);
        if (merged == null) throw new FormatException(string.Join("\n", errors));
        return merged;
    }

    // What the generator would make of this tree: the errors the server would stop at. Empty = fine.
    public static List<string> Check(JsonObject root)
    {
        var errors = new List<string>();
        try
        {
            // through the two files and back, as the server reads them
            DungeonFiles.Split(root, out JsonObject assets, out JsonObject host);
            JsonObject? merged = DungeonFiles.MergeTexts(assets.ToJsonString(), host.ToJsonString(), errors);
            if (merged != null) DungeonSettings.Parse(merged.ToJsonString(), errors);
        }
        catch (Exception e)
        {
            errors.Add(e.Message);
        }
        return errors;
    }

    // Takes the tree apart and writes both files.
    public static void Write(string folder, JsonObject root, bool hasBom)
    {
        WriteAssets(folder, root, hasBom);
        WriteHost(folder, root);
    }

    // Only the creator's file (the Room editor edits that side; the host's file is not touched).
    public static void WriteAssets(string folder, JsonObject root, bool hasBom)
    {
        DungeonFiles.Split(root, out JsonObject assets, out _);
        Directory.CreateDirectory(Path.Combine(LauncherPaths.ProceduralFolder, folder));
        TextFiles.WriteAtomic(AssetsPath(folder), assets.ToJsonString(WriteOptions) + Environment.NewLine, hasBom);
    }

    // Only the host's file (Server > Procedural edits that side; the creator's file is not touched, so a dungeon the creator is changing is not overwritten).
    public static void WriteHost(string folder, JsonObject root)
    {
        DungeonFiles.Split(root, out _, out JsonObject host);
        Directory.CreateDirectory(Path.Combine(LauncherPaths.ProceduralFolder, folder));
        TextFiles.WriteAtomic(HostPath(folder), host.ToJsonString(WriteOptions) + Environment.NewLine, false);
    }

    // Puts the host's side of the settings back as the release ships it (the host's file in server\defaults\procedural_dungeons\<folder>), or, in a tree
    // with no such file, the gates and the shape of the dungeon back to their defaults (the AI of the units stays). The creator's side is not touched and
    // nothing is written. Throws with the reason when the shipped file cannot be read.
    public static JsonObject RestoredHost(JsonObject root, string folder)
    {
        string? shipped = ShippedHostPath(folder);
        DungeonFiles.Split(root, out JsonObject assets, out JsonObject host);
        JsonObject restored;
        if (shipped != null)
        {
            restored = JsonNode.Parse(TextFiles.ReadShared(shipped), null, JsoncFile.ParseOptions) as JsonObject
                ?? throw new FormatException(L.F("{0} is not a JSON object", HostFileName));
        }
        else
        {
            host.Remove("generator");
            host.Remove("doors");
            restored = host;
        }
        var problems = new List<string>();
        JsonObject merged = DungeonFiles.Merge(assets, restored, problems);
        if (problems.Count > 0) throw new FormatException(string.Join("\n", problems));
        return merged;
    }
}
