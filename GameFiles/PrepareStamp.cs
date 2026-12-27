using System.Security.Cryptography;

namespace SteambirdsGameFiles;

// --prepare (the launcher's setup window) may run again, for instance after the game is downloaded again. The export opens the game and
// takes minutes, so this file records what the last complete run was made from: the build of the game and the plugin that
// exported. When both are the same and everything the run leaves is still there, the step only makes sure BepInEx and the
// plugin are in the game folder and ends with "Already built".
// Written when an export has finished well, removed before a new one starts (a run that is cut short never looks finished).
internal static class PrepareStamp
{
    // Bump when a new version of this tool writes other files or other content: a run of the old tool is then not enough.
    public const int Format = 2;
    public const string FileName = "game-files.stamp";

    public static string PathIn(ToolLayout layout) => Path.Combine(layout.ServerDataFolder, FileName);

    // The text that identifies a run: the format of this tool, the build of the game and the plugins of the export.
    // null when the build is unknown or the plugin is not in the package (nothing can be compared then).
    public static string? Identity(string build, ToolLayout layout)
    {
        try
        {
            if (build.Length == 0 || !File.Exists(layout.PluginFile)) return null;
            using FileStream plugin = File.OpenRead(layout.PluginFile);
            if (!File.Exists(layout.ExportPluginFile)) return null;
            using FileStream export = File.OpenRead(layout.ExportPluginFile);
            return "format=" + Format + "\nbuild=" + build + "\nplugin=" + Convert.ToHexString(SHA256.HashData(plugin)) +
                "\nexport=" + Convert.ToHexString(SHA256.HashData(export));
        }
        catch (IOException)
        {
            return null;
        }
    }

    // true when the last complete run has this identity and the files it leaves are all still there.
    public static bool IsBuilt(string? identity, ToolLayout layout)
    {
        if (identity == null) return false;
        try
        {
            string path = PathIn(layout);
            if (!File.Exists(path)) return false;
            if (File.ReadAllText(path).Replace("\r\n", "\n").Trim() != identity) return false;
            return LeftFiles(layout).All(File.Exists);
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static void Write(string? identity, ToolLayout layout)
    {
        if (identity == null) return;
        try
        {
            Directory.CreateDirectory(layout.ServerDataFolder);
            File.WriteAllText(PathIn(layout), identity + "\n");
        }
        catch (IOException e)
        {
            ConsoleUi.Warn("could not write " + PathIn(layout) + " (" + e.Message + "): the next setup will export again.");
        }
    }

    public static void Remove(ToolLayout layout)
    {
        try
        {
            File.Delete(PathIn(layout));
        }
        catch (IOException)
        {
        }
    }

    // What a complete export leaves for the server and the map editor.
    private static IEnumerable<string> LeftFiles(ToolLayout layout)
    {
        yield return Path.Combine(layout.ServerDataFolder, "configBinary");
        foreach (string name in GameDataCopy.ServerDataFiles) yield return Path.Combine(layout.ServerDataFolder, name);
        yield return Path.Combine(layout.ServerDataFolder, GameDataCopy.GroundAssetsFile);
        yield return Path.Combine(layout.EditorAssetsFolder, GameDataCopy.GroundAssetsFile);
        yield return Path.Combine(layout.EditorAssetsFolder, "thumbs.json");
    }
}
