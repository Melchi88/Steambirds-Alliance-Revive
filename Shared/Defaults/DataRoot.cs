namespace SteambirdsShared;

// One data folder for everything the programs of the project write: RecompLauncher's {data} ("Recomp Standards": one option that
// moves all of it). Compiled into the server, the launcher and SteambirdsGameFiles.exe (Shared\Defaults\*.cs), so the three read the
// same option and agree on the layout.
//
//   --data <folder>   or the environment variable RECOMPLAUNCHER_DATA (the option wins)
//
// Without either, nothing changes: every program keeps its files next to itself, as in a release unzipped by hand.
// With a data folder <D>, the programs (SteambirdsLauncher.exe, SteambirdsServer.exe, SteambirdsGameFiles.exe, lang\, plugin\,
// server\defaults\, appsettings.json) stay where the release put them, and everything a player makes or the programs write is here:
//
//   <D>\launcher.json     launcher settings (game folder, theme, language...)
//   <D>\logs\             launcher, server and tool logs, server-report.txt
//   <D>\editor-assets\    the map editor pictures made from the player's copy of the game
//   <D>\server\           the server's working folder: accounts\, data\ (from the game), host settings, maps, rooms, AI files, loot tables
//
// docs\recomplauncher.md has the rest.
public static class DataRoot
{
    public const string EnvironmentVariable = "RECOMPLAUNCHER_DATA";
    public const string OptionName = "--data";

    public const string ServerFolderName = "server";
    public const string LogsFolderName = "logs";
    public const string EditorAssetsFolderName = "editor-assets";
    public const string SettingsFileName = "launcher.json";

    public static string Server(string root) => Path.Combine(root, ServerFolderName);
    public static string Logs(string root) => Path.Combine(root, LogsFolderName);
    public static string EditorAssets(string root) => Path.Combine(root, EditorAssetsFolderName);

    // The data folder asked for, as a full path: "--data <folder>" or "--data=<folder>" in args, else RECOMPLAUNCHER_DATA, else null
    // (no data folder). The folder is created. On a bad value it returns null and says why in `error`; the caller shows it and stops.
    public static string? Resolve(string[] args, out string? error)
    {
        error = null;
        string? value = null;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg.Equals(OptionName, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = OptionName + " needs a folder";
                    return null;
                }
                value = args[i + 1];
                break;
            }
            if (arg.StartsWith(OptionName + "=", StringComparison.OrdinalIgnoreCase))
            {
                value = arg.Substring(OptionName.Length + 1);
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(value)) value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(value)) return null;

        try
        {
            string full = Path.GetFullPath(value.Trim().Trim('"'));
            if (File.Exists(full))
            {
                error = "the data folder is a file: " + full;
                return null;
            }
            Directory.CreateDirectory(full);
            return full;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = "the data folder cannot be used (" + e.Message + "): " + value;
            return null;
        }
    }

    // args without "--data <folder>" / "--data=<folder>", for code that rejects options it does not know.
    public static string[] Without(string[] args)
    {
        var kept = new List<string>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals(OptionName, StringComparison.OrdinalIgnoreCase))
            {
                i++;    // its value
                continue;
            }
            if (args[i].StartsWith(OptionName + "=", StringComparison.OrdinalIgnoreCase)) continue;
            kept.Add(args[i]);
        }
        return kept.ToArray();
    }
}
