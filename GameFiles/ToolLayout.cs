namespace SteambirdsGameFiles;

// Where the tool takes its files from and where it writes, by the package it sits in:
//   launcher package (next to SteambirdsLauncher.exe): server\, server\data\, editor-assets\, plugin\, logs\
//   server package   (next to SteambirdsServer.exe):   .\,      data\,        editor-assets\, plugin\, logs\
// --server, --editor-assets and --plugin choose other places (for example the project folders while developing).
// --data <folder> (or RECOMPLAUNCHER_DATA) moves everything the tool and the server write into one folder (SteambirdsShared.DataRoot):
// server\ (the server's working folder), editor-assets\ and logs\ go there, and the programs stay where the package put them.
internal sealed class ToolLayout
{
    public const string ServerExeName = "SteambirdsServer.exe";
    public const string LauncherExeName = "SteambirdsLauncher.exe";

    public string BaseFolder { get; init; } = "";
    public string Kind { get; init; } = "";
    // The server's working folder: where its data, host settings, maps and accounts are.
    public string ServerFolder { get; init; } = "";
    // Where SteambirdsServer.exe and its defaults\ are. The same as ServerFolder unless a data folder is in use.
    public string ServerProgramFolder { get; init; } = "";
    // The data folder (--data or RECOMPLAUNCHER_DATA), or "" when everything stays next to the programs.
    public string DataFolder { get; init; } = "";
    public string? DataError { get; init; }
    public string EditorAssetsFolder { get; init; } = "";
    public string PluginFile { get; init; } = "";
    // The export mode, a plugin of its own next to the other one: in the game's plugins folder only while an export runs.
    public string ExportPluginFile => Path.Combine(Path.GetDirectoryName(PluginFile) ?? "", BepInExSetup.ExportPluginName);
    public string LogsFolder { get; init; } = "";

    public bool IsLauncherPackage { get; init; }

    public string ServerDataFolder => Path.Combine(ServerFolder, "data");
    public string ServerExe => Path.Combine(ServerProgramFolder, ServerExeName);
    public bool HasServer => File.Exists(ServerExe);

    public static ToolLayout Resolve(Options options)
    {
        string baseFolder = BaseFolderOfExe();
        bool launcher = File.Exists(Path.Combine(baseFolder, LauncherExeName));
        bool server = File.Exists(Path.Combine(baseFolder, ServerExeName));

        string serverProgramFolder = launcher ? Path.Combine(baseFolder, "server") : baseFolder;
        string serverFolder = serverProgramFolder;
        if (!string.IsNullOrWhiteSpace(options.ServerFolder))
        {
            serverFolder = Path.GetFullPath(options.ServerFolder);
            serverProgramFolder = serverFolder;
        }

        string logsFolder = Path.Combine(baseFolder, "logs");
        string defaultEditorAssets = Path.Combine(baseFolder, "editor-assets");

        // One data folder for everything that is written (--data, else RECOMPLAUNCHER_DATA). --server and --editor-assets still win.
        string[] dataArgs = string.IsNullOrWhiteSpace(options.DataFolder)
            ? Array.Empty<string>()
            : new[] { SteambirdsShared.DataRoot.OptionName, options.DataFolder };
        string? data = SteambirdsShared.DataRoot.Resolve(dataArgs, out string? dataError);
        if (data != null)
        {
            if (string.IsNullOrWhiteSpace(options.ServerFolder)) serverFolder = SteambirdsShared.DataRoot.Server(data);
            logsFolder = SteambirdsShared.DataRoot.Logs(data);
            defaultEditorAssets = SteambirdsShared.DataRoot.EditorAssets(data);
        }

        string editorAssets = !string.IsNullOrWhiteSpace(options.EditorAssetsFolder)
            ? Path.GetFullPath(options.EditorAssetsFolder)
            : defaultEditorAssets;

        string plugin = !string.IsNullOrWhiteSpace(options.PluginFile)
            ? Path.GetFullPath(options.PluginFile)
            : Path.Combine(baseFolder, "plugin", "QuieterPlugin.dll");

        string kind = launcher ? "launcher package" : server ? "server package" : "folder of the tool";
        return new ToolLayout
        {
            BaseFolder = baseFolder,
            Kind = kind,
            IsLauncherPackage = launcher,
            ServerFolder = serverFolder,
            ServerProgramFolder = serverProgramFolder,
            DataFolder = data ?? "",
            DataError = dataError,
            EditorAssetsFolder = editorAssets,
            PluginFile = plugin,
            LogsFolder = logsFolder
        };
    }

    private static string BaseFolderOfExe()
    {
        // Environment.ProcessPath is the real exe, also for single-file builds.
        string? exe = Environment.ProcessPath;
        string? folder = string.IsNullOrEmpty(exe) ? null : Path.GetDirectoryName(exe);
        return string.IsNullOrEmpty(folder) ? AppContext.BaseDirectory : folder;
    }
}
