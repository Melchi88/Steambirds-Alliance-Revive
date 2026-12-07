using System.Text.Json;
using System.Text.Json.Serialization;

// Host settings of the death clips (death-clips.json, next to social.json and dungeons.json): the game of a player on another PC sends the
// server a copy of the GIF of their plane's death, and the server keeps it (Admin\DeathClips.cs; docs\admin-tools.md). A flat file, created
// with the defaults the first time the server starts and read again when it changes.
public sealed class DeathClipSettings
{
    public string Note { get; set; } = "";

    // false: no clip is taken and games are told the server keeps none; the clips already saved stay where they are.
    public bool Enabled { get; set; } = true;

    // A clip bigger than this (megabytes) is refused. A clip is about 1 to 3 MB.
    public int MaxClipMegabytes { get; set; } = 8;

    // Clips kept in the death-clips folder (the oldest are deleted first) and the days they are kept (0 = no limit of days).
    public int KeepClips { get; set; } = 300;
    public int KeepDays { get; set; } = 30;

    // The Combat Sim and the Training Grounds are practice: no clip unless the host asks for it.
    public bool CombatSim { get; set; }
    public bool Tutorial { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }
}

public static class DeathClipSettingsFile
{
    public const string FileName = "death-clips.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static readonly object gate = new object();
    private static DeathClipSettings current = new DeathClipSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Current settings; the file is checked again at most once per second.
    public static DeathClipSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged(false);
                }
                return current;
            }
        }
    }

    public static void Start(Action<string, string> logger)
    {
        lock (gate)
        {
            log = logger;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, DefaultFileText);
                    log("DEATHCLIP", FilePath + " created with the default values");
                }
                catch (Exception e)
                {
                    log("DEATHCLIP", "could not create " + FilePath + ": " + e.Message);
                }
            }
            ReloadIfChanged(true);
        }
    }

    private static void ReloadIfChanged(bool atStart)
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            DeathClipSettings? read = JsonSerializer.Deserialize<DeathClipSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            Fix(read);
            current = read;
            log("DEATHCLIP", (atStart ? "" : "read again: ") + FilePath + ": clips " + (read.Enabled ? "on" : "OFF") +
                ", keep " + read.KeepClips + " clip(s) / " + (read.KeepDays > 0 ? read.KeepDays + " day(s)" : "no day limit") +
                ", Combat Sim " + (read.CombatSim ? "on" : "off") + ", Training Grounds " + (read.Tutorial ? "on" : "off"));
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("DEATHCLIP", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            log("DEATHCLIP", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }

    private static void Fix(DeathClipSettings s)
    {
        s.MaxClipMegabytes = Math.Clamp(s.MaxClipMegabytes, 1, 50);
        s.KeepClips = Math.Clamp(s.KeepClips, 10, 5000);
        s.KeepDays = Math.Clamp(s.KeepDays, 0, 3650);
    }

    public const string DefaultFileText =
@"// Death clips: the game of a player who joined from another PC saves a GIF of the last seconds when their plane is destroyed (the Quieter
// plugin turns on the game's own GIF recorder) and sends the server a copy. The server keeps it in the death-clips folder, with the date,
// the place, the plane and the level, and Server > Deaths of the launcher lists them. A game on this PC sends nothing: its clips stay in
// its own folder (%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance), which that page reads too. Reloaded when it changes.
{
  // false: no clip is taken (games are told the server keeps none).
  ""enabled"": true,

  // A clip bigger than this (megabytes) is refused. A clip is about 1 to 3 MB.
  ""maxClipMegabytes"": 8,

  // The oldest clips are deleted beyond this many, and after this many days (keepDays 0 = no limit of days).
  ""keepClips"": 300,
  ""keepDays"": 30,

  // The Combat Sim and the Training Grounds are practice: no clip unless you turn these on.
  ""combatSim"": false,
  ""tutorial"": false
}
";
}
