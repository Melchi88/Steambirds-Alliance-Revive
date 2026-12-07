namespace SteambirdsShared;

// First-start copies of the files a player may change, for release packages.
//
// The release zip does not carry the host settings (progression.json, items.json, network.json...), the maps, the rooms of the
// procedural dungeons, the AI files or the loot tables next to the server: an update that unpacks over the folder would replace
// what the player made or changed. It carries them in server\defaults\ instead, and this class creates each one in server\ only
// when the file is not there. Nothing already in server\ is ever overwritten, and a folder without defaults\ (the project tree,
// Launcher\dist) is left alone.
//
// Compiled into the server, the launcher and SteambirdsGameFiles.exe (Shared\Defaults\*.cs): whichever runs first from a fresh
// package creates the files, so the launcher's pages, the server and the tool (which reads network.json for the ports of its
// export server) all see the same files.
public static class SettingsDefaults
{
    public const string FolderName = "defaults";

    // The data files this folder was already given, one path per line (in server\). A map, room, AI file or loot table that the
    // player deletes afterwards stays deleted. Removing this list brings every missing one back at the next start.
    public const string DeliveredFileName = "defaults-delivered.txt";

    // Creates in <serverFolder> every file of <serverFolder>\defaults that does not exist there, with the same subfolder
    // (defaults\maps\x.json goes to server\maps\x.json).
    //   - settings (the files in the root of defaults\ and each _dungeonhost.json) come back whenever they are missing;
    //   - the other files are given once (DeliveredFileName); a file a later release adds is created as any new one;
    //   - a dungeon a later release adds to dungeons.json is added to the host's dungeons.json too, once (DungeonListDefaults).
    // Returns the names created (with the subfolder). Never throws: a file that cannot be copied (locked, no permission, or another
    // process copied it a moment ago) is skipped and tried again at the next start.
    //
    // programServerFolder: where the release's server\ (with defaults\) is, when it is not <serverFolder> itself: with a data folder
    // (DataRoot) the programs stay in the install and <serverFolder> is <data>\server. A defaults\ already in <serverFolder> wins.
    public static List<string> CopyMissing(string serverFolder, string? programServerFolder = null)
    {
        var copied = new List<string>();
        try
        {
            string source = Path.Combine(serverFolder, FolderName);
            if (!Directory.Exists(source) && !string.IsNullOrEmpty(programServerFolder))
                source = Path.Combine(programServerFolder, FolderName);
            if (!Directory.Exists(source)) return copied;

            string record = Path.Combine(serverFolder, DeliveredFileName);
            var delivered = new HashSet<string>(File.Exists(record) ? File.ReadAllLines(record) : Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var added = new List<string>();

            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(source, file);
                string target = Path.Combine(serverFolder, name);
                bool setting = IsSetting(name);
                if (!File.Exists(target))
                {
                    if (!setting && delivered.Contains(name)) continue;     // deleted by the player
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(file, target, overwrite: false);
                        copied.Add(name);
                    }
                    catch (IOException)
                    {
                        continue;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        continue;
                    }
                }
                if (!setting && delivered.Add(name)) added.Add(name);
            }

            // A dungeon a release adds reaches a dungeons.json the host already has (DungeonListDefaults.cs).
            copied.AddRange(DungeonListDefaults.AddNew(source, serverFolder, delivered, added));

            if (added.Count > 0) File.AppendAllLines(record, added);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return copied;
    }

    // One short line for the logs: the settings of the root by name, the rest counted by folder.
    public static string Describe(IReadOnlyList<string> copied)
    {
        var parts = copied.Where(n => n.IndexOf(Path.DirectorySeparatorChar) < 0).ToList();
        parts.AddRange(copied.Where(n => n.IndexOf(Path.DirectorySeparatorChar) >= 0)
            .GroupBy(n => n.Substring(0, n.IndexOf(Path.DirectorySeparatorChar)))
            .Select(g => g.Count() + " file(s) in " + g.Key + Path.DirectorySeparatorChar));
        return string.Join(", ", parts);
    }

    // A setting is needed by the server and deleting it is how a host goes back to the release's values.
    private static bool IsSetting(string name) =>
        name.IndexOf(Path.DirectorySeparatorChar) < 0 || string.Equals(Path.GetFileName(name), "_dungeonhost.json", StringComparison.OrdinalIgnoreCase);
}
