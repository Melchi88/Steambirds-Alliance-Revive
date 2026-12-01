namespace SteambirdsShared;

// First-start copies of the host settings, for release packages.
//
// The release zip does not carry the host settings (progression.json, items.json, network.json...) next to the server:
// an update that unpacks over the folder would replace the values the host chose. It carries them in server\defaults\
// instead, and this class copies each one to server\ only when the file is missing. Nothing already in server\ is ever
// overwritten, and a folder without defaults\ (the project tree, Launcher\dist) is left alone.
//
// Compiled into the server, the launcher and SteambirdsGameFiles.exe (Shared\Defaults\*.cs): whichever runs first from a fresh
// package creates the files, so the launcher's settings pages, the server and the tool (which reads network.json for the ports
// of its export server) all see the same files as before.
public static class SettingsDefaults
{
    public const string FolderName = "defaults";

    // Copies every *.json of <serverFolder>\defaults to <serverFolder> when the file there does not exist; the ones in a subfolder keep it
    // (defaults\procedural_dungeons\dungeon_bomb\_dungeonhost.json goes to server\procedural_dungeons\dungeon_bomb\: the settings of a
    // procedural dungeon are the host's, the rooms next to them are the release's).
    // Returns the names copied (with the subfolder). Never throws: a file that cannot be copied (locked, no permission, or another process
    // copied it a moment ago) is skipped and tried again at the next start.
    public static List<string> CopyMissing(string serverFolder)
    {
        var copied = new List<string>();
        try
        {
            string source = Path.Combine(serverFolder, FolderName);
            if (!Directory.Exists(source)) return copied;

            foreach (string file in Directory.GetFiles(source, "*.json", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(source, file);
                string target = Path.Combine(serverFolder, name);
                if (File.Exists(target)) continue;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: false);
                    copied.Add(name);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return copied;
    }
}
