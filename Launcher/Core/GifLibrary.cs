using System.Globalization;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace SteambirdsLauncher.Core;

// One GIF of the game: a clip the Quieter plugin saved, with what is known about it. Two folders hold them:
//  - the game's own folder (GifLibrary.GameFolder): every GIF this PC's game saved, on a death or by the Capture GIF key, on any server.
//    The plugin writes GifCapture-<time>.json next to each GIF (QuieterPlugin\GifClips.cs); a GIF with no json (an older plugin, or a file
//    put there by hand) is still listed, as a plain clip, dated by its file name.
//  - the server's death-clips folder (GifLibrary.ServerFolder): the copies that the games of players on other PCs sent to the host
//    (Server\Admin\DeathClips.cs writes <id>.gif and <id>.json).
// The launcher only reads them; deleting goes to the Recycle Bin.
public sealed class GifEntry
{
    // The .gif file.
    public string Path { get; init; } = "";

    // "death" (the plane was destroyed) or "clip" (saved with the Capture GIF key, or a file with no details).
    public string Kind { get; init; } = "clip";

    // When it was saved (local time).
    public DateTime Time { get; init; }

    public string Player { get; init; } = "";

    // The plane class: an id from the game ("heavy_fighter") or the name the server wrote ("Walker"); PlaneText makes it readable.
    public string Plane { get; init; } = "";
    public int PlaneLevel { get; init; }
    public int PilotLevel { get; init; }

    // "nexus", "world", "dungeon", "tutorial" or "combatsim" ("" = not known), and the name of the place ("Bomb Factory").
    public string Place { get; init; } = "";
    public string Where { get; init; } = "";

    // The game's KillReason ("DestroyedFromDamage").
    public string Reason { get; init; } = "";

    // host:port of the server the player was on, and whether that server runs on this PC.
    public string Server { get; init; } = "";
    public bool Local { get; init; }

    // A copy reached the server's death-clips folder.
    public bool Sent { get; init; }

    // The server's own sentence for a death ("John Doe died in the Bomb Factory at level 12"), when it wrote one.
    public string Description { get; init; } = "";

    public float X { get; init; }
    public float Y { get; init; }

    public long Bytes { get; init; }

    // The .json next to the .gif exists.
    public bool HasDetails { get; init; }

    // True: the file is in the server's death-clips folder; false: in the game's own folder.
    public bool InServerFolder { get; init; }

    public bool IsDeath => Kind == "death";
    public string JsonPath => System.IO.Path.ChangeExtension(Path, ".json");
}

public static class GifLibrary
{
    // %USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance: where the game puts what it saves (Player.log, GifCapture-*.gif).
    public static string GameFolder => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "SpryFox", "Steambirds Alliance");

    public static string ServerFolder => System.IO.Path.Combine(LauncherPaths.ServerFolder, "death-clips");

    // The GIFs the game of this PC saved, the newest first.
    public static List<GifEntry> ReadGameFolder() => Read(GameFolder, "GifCapture-*.gif", inServerFolder: false);

    // The copies the server kept, the newest first.
    public static List<GifEntry> ReadServerFolder() => Read(ServerFolder, "*.gif", inServerFolder: true);

    // The deaths the host's own game saved while it was on the server of this PC. They are not copied into the server's folder: the Server
    // tab reads them here, next to the copies of the other players.
    public static List<GifEntry> ReadLocalDeaths() =>
        ReadGameFolder().Where(e => e.IsDeath && e.Local).ToList();

    // Changes whenever a GIF or its json is added, changed or removed in the folder (a cheap check for a page that refreshes itself).
    public static string Stamp(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return "";
            long count = 0, size = 0, newest = 0;
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                string extension = System.IO.Path.GetExtension(file);
                if (!extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var info = new FileInfo(file);
                count++;
                size += info.Length;
                newest = Math.Max(newest, info.LastWriteTimeUtc.Ticks);
            }
            return count + "|" + size + "|" + newest;
        }
        catch (IOException)
        {
            return "?";
        }
    }

    private static List<GifEntry> Read(string folder, string pattern, bool inServerFolder)
    {
        var result = new List<GifEntry>();
        if (!Directory.Exists(folder)) return result;
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder, pattern).ToList();
        }
        catch (IOException)
        {
            return result;
        }

        foreach (string gif in files)
        {
            if (!gif.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                result.Add(ReadOne(gif, inServerFolder));
            }
            catch (IOException)
            {
                // Removed or still being written while the folder was read: left out of this list.
            }
        }
        result.Sort((a, b) => b.Time.CompareTo(a.Time));
        return result;
    }

    private static GifEntry ReadOne(string gif, bool inServerFolder)
    {
        var file = new FileInfo(gif);
        string jsonPath = System.IO.Path.ChangeExtension(gif, ".json");
        DateTime time = TimeFromName(file.Name) ?? file.LastWriteTime;

        if (File.Exists(jsonPath))
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                JsonElement r = document.RootElement;
                if (r.ValueKind == JsonValueKind.Object)
                {
                    DateTime parsed = time;
                    if (r.TryGetProperty("time", out JsonElement t) && t.ValueKind == JsonValueKind.String &&
                        DateTime.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
                        parsed = utc.ToLocalTime();

                    // The server's json has no "kind": everything in its folder is a death.
                    string kind = Text(r, "kind");
                    if (kind.Length == 0) kind = inServerFolder ? "death" : "clip";
                    return new GifEntry
                    {
                        Path = gif,
                        Kind = kind == "death" ? "death" : "clip",
                        Time = parsed,
                        Player = Text(r, "player"),
                        Plane = Text(r, "plane"),
                        PlaneLevel = Number(r, "planeLevel"),
                        PilotLevel = Number(r, "pilotLevel"),
                        Place = Text(r, "place").ToLowerInvariant(),
                        Where = Text(r, "where"),
                        Reason = Text(r, "reason"),
                        Server = Text(r, "server"),
                        Local = Flag(r, "local"),
                        Sent = Flag(r, "sent"),
                        Description = Text(r, "description"),
                        X = Number(r, "x"),
                        Y = Number(r, "y"),
                        Bytes = file.Length,
                        HasDetails = true,
                        InServerFolder = inServerFolder
                    };
                }
            }
            catch (JsonException)
            {
                // A json written by hand or cut short: the GIF is listed without details.
            }
            catch (IOException)
            {
            }
        }

        return new GifEntry { Path = gif, Kind = inServerFolder ? "death" : "clip", Time = time, Bytes = file.Length, InServerFolder = inServerFolder };
    }

    // GifCapture-yyyyMMddHHmmssffff.gif: the game names the file with the local time it was saved.
    private static DateTime? TimeFromName(string name)
    {
        const string prefix = "GifCapture-";
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length < prefix.Length + 14) return null;
        return DateTime.TryParseExact(name.Substring(prefix.Length, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)
            ? time
            : null;
    }

    private static string Text(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Number(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? (int)Math.Round(d) : 0;

    private static bool Flag(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    // Sends the GIF and its json to the Recycle Bin (nothing is lost for good). Returns the error text, or null when it worked.
    public static string? Recycle(GifEntry entry)
    {
        try
        {
            if (File.Exists(entry.Path))
                FileSystem.DeleteFile(entry.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            if (File.Exists(entry.JsonPath))
                FileSystem.DeleteFile(entry.JsonPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return null;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is OperationCanceledException)
        {
            return e.Message;
        }
    }

    // ------------------------------------------------------------------ words

    // "heavy_fighter" -> "Heavy fighter"; a name the server already wrote ("Walker") stays.
    public static string PlaneText(string plane)
    {
        if (plane.Length == 0) return "";
        string text = plane.Replace('_', ' ').Trim();
        return text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text.Substring(1) : text;
    }

    public static string PlaceKind(string place) => place switch
    {
        "nexus" => L.T("Rebel City"),
        "world" => L.T("Open world"),
        "dungeon" => L.T("Dungeon"),
        "tutorial" => L.T("Training Grounds"),
        "combatsim" => L.T("Combat Sim"),
        _ => ""
    };

    // The name of the place for a list: the dungeon's name, else the kind of place.
    public static string PlaceText(GifEntry entry) => entry.Where.Length > 0 ? entry.Where : PlaceKind(entry.Place);

    // "Today 21:14", "Yesterday 18:02" or the date and time.
    public static string FriendlyTime(DateTime local)
    {
        DateTime today = DateTime.Now.Date;
        string clock = local.ToString("T");
        if (local.Date == today) return L.F("Today {0}", clock);
        if (local.Date == today.AddDays(-1)) return L.F("Yesterday {0}", clock);
        return local.ToString("g");
    }

    public static string SizeText(long bytes) =>
        bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, bytes / 1024) + " KB";
}
