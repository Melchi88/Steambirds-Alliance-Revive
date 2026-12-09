using System.Text.Encodings.Web;
using System.Text.Json;

namespace SteambirdsLauncher.Core;

// launcher.json, next to the exe. Unknown or missing fields fall back to the defaults below.
public sealed class LauncherSettings
{
    // Folder with Steambirds.exe (depot 386011). Empty = detect from the Steam install.
    public string GameFolder { get; set; } = "";

    // Player name the other players see. Empty = the name of the Steam account. The account on the server is always
    // the Steam account (SteamID), whatever the name.
    public string PlayerName { get; set; } = "";

    // Server the Play button joins: "" = the server of this PC; otherwise "<host>:<login port>" of another PC.
    public string ServerAddress { get; set; } = "";

    // Name of that server (shown while the list is not searched again).
    public string ServerAddressName { get; set; } = "";

    // Servers typed in "Connect by IP" ("<host>:<port>"), most recent first. The search also asks them directly.
    public List<string> RecentServers { get; set; } = new List<string>();

    // Featured servers (LauncherInfo.FeaturedServers, "<host>:<port>") removed from the list on this PC.
    public List<string> HiddenFeaturedServers { get; set; } = new List<string>();

    // UDP port where the launcher looks for servers (network.json "searchPort" of the servers; 6444 by default).
    public int SearchPort { get; set; } = ServerNetworkFile.DefaultSearchPort;

    // Searches the local network and the VPNs when the launcher opens and every minute while the Client tab is open.
    public bool AutoSearch { get; set; } = true;

    // Launcher language: "en" (built in) or the name of a file in lang\ without .json ("pt-BR").
    public string Language { get; set; } = L.English;

    // Dark theme for the launcher windows.
    public bool DarkTheme { get; set; }

    // Game language: a locale id of the game ("en-US"...) passed with -locale, or empty to let the game decide
    // (the language picked in the game's own options menu).
    public string GameLocale { get; set; } = "";

    // "Play" starts the server of this PC first when it is not running (only when the chosen server is this PC).
    public bool StartServerWithGame { get; set; } = true;

    // Discord Rich Presence: shows on your Discord profile the plane, level and place while you play, and the server and how
    // many pilots are online while you host. Never the IP, the port or the account.
    public bool DiscordPresence { get; set; } = true;

    // Application ID of the Discord app; empty = LauncherInfo.DiscordApplicationId.
    public string DiscordApplicationId { get; set; } = "";

    // Hides the HarmonyX IL dumps and the "referenced script is missing" warnings in the client console.
    public bool HideClientLogNoise { get; set; } = true;

    // Server console: also show the info lines (what the players do: skills, shots, messages...). Off = warnings,
    // errors and the events of the server (connections, dungeons...). The log file always has every line.
    public bool ShowServerInfoLines { get; set; }

    // Server > Open world > Map: which drawings of the settings are on the picture (WorldMapOverlays flags). Default: the safe zone,
    // the spawn sites and the reach of a plane at the mouse.
    public int WorldMapOverlays { get; set; } = 7;

    // Writes logs\server-report.txt every time the server stops.
    public bool ReportOnServerStop { get; set; } = true;

    public int WindowX { get; set; } = -1;
    public int WindowY { get; set; } = -1;
    public int WindowWidth { get; set; } = 1180;
    public int WindowHeight { get; set; } = 820;
    public bool WindowMaximized { get; set; }

    // Opens PLAY (the Client and Server tabs) by itself when the launcher starts. Off: the launcher starts on the welcome page.
    public bool PlayOnStart { get; set; }

    // Game controller: the D-pad and the left stick move between controls, A presses, B goes back, LB and RB change tabs (Controller\).
    // Only while a window of the launcher is in front. Off: the controller is not read at all.
    public bool ControllerNavigation { get; set; } = true;

    // Looks for a newer GitHub release when the launcher opens and asks once. Off: Settings > General > Check now still looks.
    // Ignored when RecompLauncher started the launcher (it brings each release itself).
    public bool CheckForUpdates { get; set; } = true;

    // Sizes of the panels and splitters of the Enemy AI and Formation editors, which panels are folded and which sections are
    // open (key: "ai.left", "ai.section.movement"...; value: pixels at 96 dpi, or 1/0 for a flag). Kept by UI.LayoutMemory.
    public Dictionary<string, int> EditorLayout { get; set; } = new Dictionary<string, int>();

    // Enemy AI and Formation editors: the fields a choice does not read are hidden (true) or shown gray (false).
    public bool HideUnreadFields { get; set; } = true;

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static LauncherSettings Load(out string? warning)
    {
        warning = null;
        string path = LauncherPaths.SettingsFile;
        if (!File.Exists(path)) return new LauncherSettings();
        try
        {
            LauncherSettings settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), Options) ?? new LauncherSettings();
            settings.RecentServers ??= new List<string>();
            settings.HiddenFeaturedServers ??= new List<string>();
            settings.ServerAddress ??= "";
            settings.ServerAddressName ??= "";
            settings.PlayerName ??= "";
            settings.DiscordApplicationId ??= "";
            settings.EditorLayout ??= new Dictionary<string, int>();
            if (settings.SearchPort < 1 || settings.SearchPort > 65535) settings.SearchPort = ServerNetworkFile.DefaultSearchPort;
            return settings;
        }
        catch (Exception e)
        {
            warning = "Could not read " + path + " (" + e.Message + "); using the default settings.";
            return new LauncherSettings();
        }
    }

    public bool Save(out string? error)
    {
        error = null;
        try
        {
            TextFiles.WriteAtomic(LauncherPaths.SettingsFile, JsonSerializer.Serialize(this, Options), withBom: false);
            return true;
        }
        catch (Exception e)
        {
            error = L.F("Could not save {0}: {1}", LauncherPaths.SettingsFile, e.Message);
            return false;
        }
    }
}
