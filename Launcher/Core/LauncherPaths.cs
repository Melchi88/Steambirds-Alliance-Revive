namespace SteambirdsLauncher.Core;

// Everything the launcher reads or writes lives in the folder of the exe:
//   SteambirdsLauncher.exe
//   launcher.json            launcher settings (game folder, theme, languages, options, window)
//   lang\                    translations (pt-BR.json...; English is built in)
//   logs\                    server session logs, server-report.txt, launcher errors
//   server\                  SteambirdsServer.exe and its data (maps, configs, accounts)
//   server\_backup\          copies made before the launcher (or the build script) replaced a file
//   plugin\                  QuieterPlugin.dll, copied into the game's BepInEx\plugins on request; SteambirdsExport.dll, the tool's
//
// With a data folder (--data <folder> or RECOMPLAUNCHER_DATA, SteambirdsShared.DataRoot) the programs stay where they are (the exe,
// lang\, plugin\, server\SteambirdsServer.exe and server\defaults\) and everything written moves to <data>: launcher.json, logs\,
// editor-assets\ and server\ (the server's working folder: accounts, game data, settings, maps...). BaseFolder is the programs'
// folder, DataFolder the one for the files.
public static class LauncherPaths
{
    // The folder of the programs: the exe, lang\, plugin\, GameFiles and the server's exe.
    public static string BaseFolder { get; } = ResolveBaseFolder();

    // The folder of what is written: BaseFolder, or the data folder when one was asked for (UseDataFolder).
    public static string DataFolder { get; private set; } = BaseFolder;

    // True when a data folder is in use (DataFolder is not the programs' folder).
    public static bool HasDataFolder { get; private set; }

    // Called once by Main, before anything reads a path.
    public static void UseDataFolder(string folder)
    {
        DataFolder = Path.GetFullPath(folder);
        HasDataFolder = !string.Equals(DataFolder.TrimEnd('\\', '/'), BaseFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
    }

    public static string SettingsFile => Path.Combine(DataFolder, "launcher.json");
    // The update helper runs from a temp copy of the exe and reads the install's lang\ through this.
    public static string? LangFolderOverride { get; set; }

    public static string LangFolder =>
        string.IsNullOrEmpty(LangFolderOverride) ? Path.Combine(BaseFolder, "lang") : LangFolderOverride;
    public static string LogsFolder => Path.Combine(DataFolder, "logs");
    public static string ReportFile => Path.Combine(LogsFolder, "server-report.txt");
    public static string ErrorLogFile => Path.Combine(LogsFolder, "launcher-errors.txt");

    // The server's working folder: its data, host settings, maps, rooms, AI files and accounts.
    public static string ServerFolder => Path.Combine(DataFolder, "server");
    // Where SteambirdsServer.exe is, with its defaults\ (the release's copies of the host settings, maps, rooms, AI files and loot tables).
    public static string ServerProgramFolder => Path.Combine(BaseFolder, "server");
    public static string ServerExeName => "SteambirdsServer.exe";
    public static string ServerExe => Path.Combine(ServerProgramFolder, ServerExeName);
    public static string MapsFolder => Path.Combine(ServerFolder, "maps");
    // Rooms of the procedural dungeons: one folder per dungeon, with its two settings files (_dungeonassets.json, _dungeonhost.json) and the rooms by type (docs/procedural-dungeons.md).
    public static string ProceduralFolder => Path.Combine(ServerFolder, "procedural_dungeons");
    // Enemy AI files: ai\behaviors\*.json and ai\brains\*.json (the Enemy AI tab edits them; the server reads them).
    public static string AiFolder => Path.Combine(ServerFolder, "ai");
    public static string BackupFolder => Path.Combine(ServerFolder, "_backup");

    public static string PluginFolder => Path.Combine(BaseFolder, "plugin");
    public static string BundledPlugin => Path.Combine(PluginFolder, "QuieterPlugin.dll");

    public static string ServerFile(string name) => Path.Combine(ServerFolder, name);

    public static void EnsureLogsFolder() => Directory.CreateDirectory(LogsFolder);

    // New folder server\_backup\<kind>-<date> for copies made before changing files.
    public static string NewBackupFolder(string kind)
    {
        string folder = Path.Combine(BackupFolder, kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string ResolveBaseFolder()
    {
        // Environment.ProcessPath is the real exe, also for single-file builds.
        string? exe = Environment.ProcessPath;
        string? folder = string.IsNullOrEmpty(exe) ? null : Path.GetDirectoryName(exe);
        return string.IsNullOrEmpty(folder) ? AppContext.BaseDirectory : folder;
    }
}
