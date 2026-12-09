using System.Text;

namespace SteambirdsShared.Game;

// Keeps BepInEx's own log window ([Logging.Console] Enabled) switched off in the game's BepInEx\config\BepInEx.cfg.
// BepInEx opens that window before any plugin runs, so the plugin cannot do it: the launcher calls this before it opens the game
// and SteambirdsGameFiles.exe calls it after it installs BepInEx, so a new install and an old one end up the same.
// The log is still written to BepInEx\LogOutput.log.
public static class BepInExConsole
{
    private const string Section = "Logging.Console";
    private const string Key = "Enabled";

    public static string ConfigPath(string bepInExFolder) => Path.Combine(bepInExFolder, "config", "BepInEx.cfg");

    // Returns an error text, or null when the file is right (it is only written when it has to change).
    public static string? EnsureHidden(string bepInExFolder)
    {
        try
        {
            if (!Directory.Exists(bepInExFolder)) return null; // no BepInEx in the game folder: nothing opens a window
            string path = ConfigPath(bepInExFolder);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "[" + Section + "]\r\n\r\n" + Key + " = false\r\n", new UTF8Encoding(false));
                return null;
            }

            string text = File.ReadAllText(path);
            string? fixedText = Hide(text);
            if (fixedText != null) File.WriteAllText(path, fixedText, new UTF8Encoding(false));
            return null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    // The text with the console switched off, or null when it already is.
    public static string? Hide(string text)
    {
        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = new List<string>(text.Split('\n'));
        for (int i = 0; i < lines.Count; i++)
            if (lines[i].EndsWith('\r')) lines[i] = lines[i].TrimEnd('\r');

        int header = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (string.Equals(lines[i].Trim(), "[" + Section + "]", StringComparison.OrdinalIgnoreCase)) { header = i; break; }
        }

        if (header < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            lines.Add("");
            lines.Add("[" + Section + "]");
            lines.Add("");
            lines.Add(Key + " = false");
            lines.Add("");
            return string.Join(newline, lines);
        }

        for (int i = header + 1; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[')) break; // next section: the key is missing here
            if (trimmed.StartsWith('#') || trimmed.StartsWith(';')) continue;
            int equals = trimmed.IndexOf('=');
            if (equals < 0 || !string.Equals(trimmed.Substring(0, equals).Trim(), Key, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(trimmed.Substring(equals + 1).Trim(), "false", StringComparison.OrdinalIgnoreCase)) return null;
            lines[i] = Key + " = false";
            return string.Join(newline, lines);
        }

        lines.Insert(header + 1, Key + " = false");
        return string.Join(newline, lines);
    }
}
