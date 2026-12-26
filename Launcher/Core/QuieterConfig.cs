using System.Text;
using System.Text.RegularExpressions;

namespace SteambirdsLauncher.Core;

// The BepInEx config of the Quieter plugin: <game>\BepInEx\config\local.steambirds.quieter.cfg.
// Keys mirror QuieterPlugin.Awake (plugin 1.45.0). A new Config.Bind there needs a row in All.
// Writing changes one value and leaves every other line (comments, unknown keys, the plugin's own
// header) as it was. The plugin reads the file when the game opens and writes it back when the game
// closes, so a change made while the game is open would be lost.
internal static class QuieterConfig
{
    public const string Guid = "local.steambirds.quieter";
    public const string FileName = "local.steambirds.quieter.cfg";

    // Header version used only when the launcher creates the file. The plugin rewrites the header
    // with its own version the next time the game closes.
    private const string FallbackVersion = "1.45.0";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    internal sealed class Setting
    {
        public Setting(string section, string key, string label, string description)
        {
            Section = section;
            Key = key;
            Label = label;
            Description = description;
        }

        public string Section { get; }
        public string Key { get; }
        public bool Default => true;
        public string Label { get; }
        public string Description { get; }
    }

    // Order inside a section is the order the plugin binds the keys. Sections follow the file BepInEx writes.
    // 1.31.0: the Diagnostics section is gone (the plugin has no diagnostic switches; the data files of the server are written
    // only when SteambirdsGameFiles.exe opens the game). A file written by an older plugin still has those keys: they are left alone.
    public static readonly Setting[] All =
    {
        new("Fixes", "PlayLocationMusic", "Play the music of each place",
            "Title screen, Rebel City, the open world, dungeons and boss fights. Off leaves the game's mixer as it is."),
        new("Fixes", "FixDeathScreen", "Fix the death window",
            "From the second death on, the window waits for the new numbers instead of showing the previous death."),
        new("Fixes", "FixClassAbilities", "Fix class abilities",
            "Damage boost and yellow numbers, the dagger knight's shield, the shieldmaiden's resistance, every poison number, and the assault's bash reported to the server."),
        new("Fixes", "FixInventoryDrop", "Drop cargo into the world",
            "Right-click a cargo slot, drag it onto the world, or use that slot's drop button. The item becomes a loot bag. The inventory menu entry named drop still recycles the item."),
        new("Fixes", "PasswordLoginWithoutSteam", "Log in without Steam",
            "When Steam is closed, the game shows its username and password screen. Off, the game keeps asking Steam and cannot log in."),
        new("Fixes", "PlayerRadarAnyDistance", "Radar: every player, any distance",
            "Every other player of your squad is a marker around your plane, at any distance and with no limit on how many. The server puts the players in squads (the host's choice: everybody of the room, or the game's own grouping by distance and flock), and the game only marks the pilots of your squad. Off uses the game's own cutoff and cap, which hide almost everyone in the open world."),
        new("Fixes", "IslandMission", "Open-world island mission",
            "Shows the open world's mission: kill the bosses guarding Meowza, then take down Meowza. This game build turns it off. Off keeps it hidden."),
        new("Fixes", "AbuseReportsToHost", "Abuse reports go to the host",
            "The friend list's Report button sends the report to the host of the server you are on (abuse-reports.txt) instead of the original developer's error service. Off uses the game's own method."),
        new("Fixes", "GifRecorder", "Record GIFs of the game",
            "Turns on the game's GIF recorder, which this client build ships switched off. It keeps the last 7 seconds of play, and the Capture GIF key (Options > Controls) saves them as a GIF in the game's data folder. A bug or abuse report attaches the clip too. Your plane's death is saved the same way (Client > GIFs), and a server on another PC that keeps death clips gets a copy. Off keeps the recorder off."),
        new("Fixes", "FilterChat", "Filter chat",
            "Replaces words the game bans in chat lines and in the bubbles over other planes. They become squawk or quack (and squawking, quacking, squawked or quacked in English). On: the game's own filter, which starts on; Options > Interface > Chat Profanity Filter can turn it off. Off: nothing is replaced while the game is open."),
        new("Fixes", "StorageRightClickMove", "Right-click moves the item",
            "While the storage window is open, right-click an item and it moves to the other inventory (the plane or the storage), into the first free slot. The menu entry that moves it stays. Off: a right-click there does nothing."),
        new("Fixes", "StorageScrapKey", "Scrap key in the storage",
            "While the storage window is open, the inventory scrap key recycles junk in the storage instead of the plane cargo, by the same rules. Favorites, soulbound items, specs, elementals, crafted items, tier 10 items and anything that is not equipment stay. Off: that key keeps recycling the plane cargo."),

        new("Fixes", "UnitLook", "Draw the size, opacity and tint of enemies",
            "When an enemy's AI state asks for a size, an opacity or a tint, the unit is drawn that way. Opacity and tint put lit, see-through copies of the unit's materials on it while they last. Off: the game's own drawing, which reads those fields and shows nothing."),

        new("Logs", "HideDebugAndWarnings", "Hide debug and warnings",
            "Player.log keeps errors and exceptions and drops Debug.Log and Debug.LogWarning.")
    };

    public static string FilePath(string gameFolder) =>
        Path.Combine(GameInstall.BepInExFolder(gameFolder), "config", FileName);

    public static bool HasFile(string gameFolder) => File.Exists(FilePath(gameFolder));

    // Known keys. A missing file, or a key the file does not mention yet, comes back as the plugin default (on).
    public static Dictionary<string, bool> Read(string gameFolder)
    {
        var values = All.ToDictionary(s => s.Key, s => s.Default);
        string path = FilePath(gameFolder);
        if (!File.Exists(path)) return values;
        Apply(SplitLines(File.ReadAllText(path)), values);
        return values;
    }

    public static void Set(string gameFolder, Setting setting, bool value)
    {
        string path = FilePath(gameFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            var values = All.ToDictionary(s => s.Key, s => s.Default);
            values[setting.Key] = value;
            AtomicWrite(path, Render(values, "\r\n", VersionFor(gameFolder)));
            return;
        }

        string text = File.ReadAllText(path);
        string nl = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        List<string> lines = SplitLines(text);
        if (!TryReplace(lines, setting.Section, setting.Key, value))
            Insert(lines, setting, value);
        AtomicWrite(path, Join(lines, nl));
    }

    // Every known key back to on. Keys the plugin wrote that this launcher does not know stay as they are.
    public static void RestoreDefaults(string gameFolder)
    {
        string path = FilePath(gameFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            AtomicWrite(path, Render(All.ToDictionary(s => s.Key, s => s.Default), "\r\n", VersionFor(gameFolder)));
            return;
        }

        string text = File.ReadAllText(path);
        string nl = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        List<string> lines = SplitLines(text);
        foreach (Setting setting in All)
        {
            if (!TryReplace(lines, setting.Section, setting.Key, setting.Default))
                Insert(lines, setting, setting.Default);
        }
        AtomicWrite(path, Join(lines, nl));
    }

    // Throws when a read or a write would drop a value, an unknown key, or a comment.
    public static void SelfTest()
    {
        string root = Path.Combine(Path.GetTempPath(), "sb-quieter-cfg-" + System.Guid.NewGuid().ToString("N"));
        string game = Path.Combine(root, "game");
        try
        {
            Setting music = All.First(s => s.Key == "PlayLocationMusic");
            Setting death = All.First(s => s.Key == "FixDeathScreen");

            Set(game, music, false);
            Dictionary<string, bool> created = Read(game);
            Check(created["PlayLocationMusic"] == false, "a new file did not store the switch that was turned off");
            Check(created["IslandMission"], "a new file did not keep the other switches on");
            string createdText = File.ReadAllText(FilePath(game));
            Check(createdText.Contains("[Fixes]", StringComparison.Ordinal), "a new file has no Fixes section");
            Check(createdText.Contains("PlayLocationMusic = false", StringComparison.Ordinal), "a new file did not write false");
            Check(createdText.Contains("IslandMission = true", StringComparison.Ordinal), "a new file did not write the default");

            string sample = string.Join("\r\n", new[]
            {
                "## Settings file was created by plugin Steambirds Quieter v1.31.1",
                "## Plugin GUID: local.steambirds.quieter",
                "",
                "[CustomSection]",
                "",
                "## A key this launcher does not know.",
                "# Setting type: Boolean",
                "# Default value: false",
                "ExtraFlag = false",
                "",
                "[Fixes]",
                "",
                "## Plays the game's music for the title screen.",
                "# Setting type: Boolean",
                "# Default value: true",
                "PlayLocationMusic = false",
                "",
                "## Shows the open world mission.",
                "# Setting type: Boolean",
                "# Default value: true",
                "IslandMission = false",
                ""
            }) + "\r\n";
            File.WriteAllText(FilePath(game), sample, Utf8);

            Dictionary<string, bool> read = Read(game);
            Check(read["PlayLocationMusic"] == false, "reading did not see PlayLocationMusic off");
            Check(read["IslandMission"] == false, "reading did not see IslandMission off");
            Check(read["FixDeathScreen"], "a key missing from the file did not fall back to on");

            Set(game, death, false);
            string edited = File.ReadAllText(FilePath(game));
            Check(edited.Contains("ExtraFlag = false", StringComparison.Ordinal), "an unknown key was dropped");
            Check(edited.Contains("[CustomSection]", StringComparison.Ordinal), "an unknown section was dropped");
            Check(edited.Contains("## Plays the game's music for the title screen.", StringComparison.Ordinal), "a comment was dropped");
            Check(edited.Contains("IslandMission = false", StringComparison.Ordinal), "a switch that was not touched changed");
            Check(edited.Contains("PlayLocationMusic = false", StringComparison.Ordinal), "a switch that was not touched changed");
            Check(edited.Contains("FixDeathScreen = false", StringComparison.Ordinal), "a missing key was not added");
            Check(edited.Contains("\r\n", StringComparison.Ordinal), "the file's line endings were changed");
            Dictionary<string, bool> after = Read(game);
            Check(after["FixDeathScreen"] == false, "the added key did not read back");
            Check(after["IslandMission"] == false, "IslandMission did not read back");

            RestoreDefaults(game);
            string restored = File.ReadAllText(FilePath(game));
            Check(restored.Contains("ExtraFlag = false", StringComparison.Ordinal), "restore dropped an unknown key");
            Check(restored.Contains("IslandMission = true", StringComparison.Ordinal), "restore did not turn a known key on");
            Check(restored.Contains("PlayLocationMusic = true", StringComparison.Ordinal), "restore did not turn PlayLocationMusic on");
            Check(Read(game).Values.All(v => v), "restore left a known key off");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* the temp folder is disposable */ }
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string VersionFor(string gameFolder)
    {
        string installed = GameInstall.InstalledPluginPath(gameFolder);
        if (File.Exists(installed))
        {
            string? version = PluginInfo.ReadVersion(installed);
            if (!string.IsNullOrEmpty(version)) return version;
        }
        if (File.Exists(LauncherPaths.BundledPlugin))
        {
            string? version = PluginInfo.ReadVersion(LauncherPaths.BundledPlugin);
            if (!string.IsNullOrEmpty(version)) return version;
        }
        return FallbackVersion;
    }

    private static void Apply(IReadOnlyList<string> lines, Dictionary<string, bool> values)
    {
        string section = "";
        foreach (string line in lines)
        {
            string trim = line.Trim();
            if (trim.Length >= 3 && trim[0] == '[' && trim[^1] == ']')
            {
                section = trim[1..^1].Trim();
                continue;
            }
            if (trim.Length == 0 || trim[0] == '#') continue;
            int eq = trim.IndexOf('=');
            if (eq <= 0) continue;
            string key = trim[..eq].Trim();
            string raw = trim[(eq + 1)..].Trim();
            Setting? setting = All.FirstOrDefault(s => s.Section == section && s.Key == key);
            if (setting == null) continue;
            if (bool.TryParse(raw, out bool parsed)) values[key] = parsed;
        }
    }

    private static bool TryReplace(List<string> lines, string section, string key, bool value)
    {
        int start = FindSection(lines, section);
        if (start < 0) return false;
        int end = SectionEnd(lines, start);
        var pattern = new Regex("^(\\s*)" + Regex.Escape(key) + "(\\s*=\\s*)(.*)$");
        for (int i = start + 1; i < end; i++)
        {
            Match match = pattern.Match(lines[i]);
            if (!match.Success) continue;
            lines[i] = match.Groups[1].Value + key + match.Groups[2].Value + (value ? "true" : "false");
            return true;
        }
        return false;
    }

    private static void Insert(List<string> lines, Setting setting, bool value)
    {
        string[] block =
        {
            "",
            "## " + setting.Description,
            "# Setting type: Boolean",
            "# Default value: " + (setting.Default ? "true" : "false"),
            setting.Key + " = " + (value ? "true" : "false")
        };
        int start = FindSection(lines, setting.Section);
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
            lines.Add("[" + setting.Section + "]");
            lines.AddRange(block);
            return;
        }
        int at = SectionEnd(lines, start);
        while (at > start + 1 && lines[at - 1].Trim().Length == 0) at--;
        lines.InsertRange(at, block);
    }

    private static int FindSection(IReadOnlyList<string> lines, string section)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            string trim = lines[i].Trim();
            if (trim.Length >= 3 && trim[0] == '[' && trim[^1] == ']' &&
                string.Equals(trim[1..^1].Trim(), section, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private static int SectionEnd(IReadOnlyList<string> lines, int sectionLine)
    {
        for (int i = sectionLine + 1; i < lines.Count; i++)
        {
            string trim = lines[i].Trim();
            if (trim.Length >= 3 && trim[0] == '[' && trim[^1] == ']') return i;
        }
        return lines.Count;
    }

    private static string Render(Dictionary<string, bool> values, string nl, string version)
    {
        var sb = new StringBuilder();
        sb.Append("## Settings file was created by plugin Steambirds Quieter v").Append(version).Append(nl);
        sb.Append("## Plugin GUID: ").Append(Guid).Append(nl).Append(nl);
        foreach (string section in new[] { "Fixes", "Logs" })
        {
            sb.Append('[').Append(section).Append(']').Append(nl).Append(nl);
            foreach (Setting setting in All)
            {
                if (setting.Section != section) continue;
                sb.Append("## ").Append(setting.Description).Append(nl);
                sb.Append("# Setting type: Boolean").Append(nl);
                sb.Append("# Default value: true").Append(nl);
                sb.Append(setting.Key).Append(" = ").Append(values[setting.Key] ? "true" : "false").Append(nl);
                sb.Append(nl);
            }
        }
        return sb.ToString();
    }

    private static List<string> SplitLines(string text)
    {
        string norm = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (norm.EndsWith('\n')) norm = norm[..^1];
        if (norm.Length == 0) return new List<string>();
        return new List<string>(norm.Split('\n'));
    }

    private static string Join(IReadOnlyList<string> lines, string nl)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append(nl);
            sb.Append(lines[i]);
        }
        sb.Append(nl);
        return sb.ToString();
    }

    private static void AtomicWrite(string path, string text)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text, Utf8);
        try
        {
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* the original file is untouched */ }
            throw;
        }
    }
}
