using System.Diagnostics;
using System.Text;

namespace SteambirdsGameFiles;

// Steambirds Game Files: takes from the player's own copy of Steambirds Alliance the files that cannot be published
// on GitHub, and puts them where the server and the map editor read them. Steps:
//   1. finds the game (Steam depot folder) and copies its configBinary to the server's data folder;
//   2. installs BepInEx and the Steambirds Quieter plugin in the game folder (BepInEx is downloaded from its GitHub);
//   3. starts the server of the package in its map test mode (one map, a test pilot, this PC only: LocalServer.cs) and
//      opens the game once in export mode (STEAMBIRDS_EXPORT): the player can fly around while the plugin writes the data
//      files (units, actions, map info, portraits, floor assets), draws the map editor pictures, shows the progress in the
//      game's chat and closes the game;
//   4. copies the data files to the server and the pictures to editor-assets.
// See README.md. Everything shown is also written to logs\game-files.log.
internal static class Program
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        Options options = Options.Parse(args);
        if (options.Help || options.Error != null)
        {
            if (options.Error != null) ConsoleUi.Error(options.Error);
            Console.WriteLine(Options.Usage);
            return options.Error != null ? 2 : 0;
        }

        ConsoleUi.Interactive = !options.NoPause;
        ConsoleUi.Prepare = options.Prepare;
        ToolLayout layout = ToolLayout.Resolve(options);
        if (layout.DataError != null)
        {
            ConsoleUi.Error(layout.DataError);
            Console.WriteLine(Options.Usage);
            return 2;
        }
        ConsoleUi.OpenLog(Path.Combine(layout.LogsFolder, "game-files.log"));

        int code;
        try
        {
            code = Run(options, layout);
        }
        catch (Exception e)
        {
            // The whole exception (with its stack) goes to the log only: in the launcher's setup window the player
            // reads the last line, and a line of a stack trace would say nothing they can act on.
            ConsoleUi.Write("unexpected error: " + e);
            ConsoleUi.Error("unexpected error: " + e.GetType().Name + ": " + e.Message + " (the full error is in the log named below)");
            code = 1;
        }

        if (ConsoleUi.LogPath != null) ConsoleUi.Say("Log: " + ConsoleUi.LogPath);
        ConsoleUi.Close();
        // --prepare: the setup window shows the last line of the output, so the reason goes last.
        if (options.Prepare && code != 0 && ConsoleUi.LastError != null) Console.WriteLine(ConsoleUi.LastError);
        ConsoleUi.WaitForEnter("Press Enter to close");
        return code;
    }

    private static int Run(Options options, ToolLayout layout)
    {
        string version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?";
        ConsoleUi.Say("=== STEAMBIRDS GAME FILES " + version + " ===", ConsoleColor.Cyan);
        ConsoleUi.Say("Takes from YOUR copy of Steambirds Alliance the files that cannot be shared on GitHub:");
        ConsoleUi.Say("  - configBinary and the data the server needs (units, skills, map info, portraits);");
        ConsoleUi.Say("  - the pictures of the floor pieces, units, visual effects and icons over the head for the map editor and the Enemy AI editor.");
        ConsoleUi.Say("Package: " + layout.Kind + " (" + layout.BaseFolder + ")");
        if (layout.DataFolder.Length > 0) ConsoleUi.Say("  data folder     -> " + layout.DataFolder);
        ConsoleUi.Say("  server data     -> " + layout.ServerDataFolder);
        ConsoleUi.Say("  editor pictures -> " + layout.EditorAssetsFolder);

        // Release packages carry the host settings and the server's data (maps, rooms, AI files, loot tables) in server\defaults. This
        // tool may be the first program to run from a fresh or an updated package, and the export server needs the data and its map,
        // so it creates the missing files and brings the maps, AI, rooms and loot tables up to the release itself (SettingsDefaults).
        // Without a defaults folder nothing happens.
        var release = new SteambirdsShared.ReleaseContent.Changes();
        List<string> created = SteambirdsShared.SettingsDefaults.CopyMissing(layout.ServerFolder, layout.ServerProgramFolder, release);
        if (created.Count > 0)
            ConsoleUi.Info("server files created from " + SteambirdsShared.SettingsDefaults.FolderName + "\\: " + SteambirdsShared.SettingsDefaults.Describe(created));
        if (SteambirdsShared.SettingsDefaults.Describe(release) is { Length: > 0 } replaced) ConsoleUi.Info(replaced);

        // ------------------------------------------------------------ 1. game
        ConsoleUi.Title("Game");
        ConsoleUi.Progress(0.02, "Looking for your copy of the game");
        string? game = FindGame(options);
        if (game == null) return 1;
        ConsoleUi.Info("folder: " + game);
        string build = GameInstallation.ReadBuildId(game);
        if (build.Length > 0) ConsoleUi.Info("build: " + build + (build == "201219.1413" ? "" : " (the project targets 201219.1413)"));

        ConsoleUi.Title("Game configs (configBinary)");
        ConsoleUi.Progress(0.05, "Copying the game's configs");
        GameDataCopy.CopyConfigBinary(game, layout.ServerDataFolder);

        if (options.CopyOnly)
        {
            ConsoleUi.Title("Data files already in the game's BepInEx folder");
            GameDataCopy.CopyPluginFiles(game, layout.ServerDataFolder, layout.EditorAssetsFolder, null);
            ConsoleUi.Info("(--copy-only: the game was not opened, so no pictures were drawn)");
            return 0;
        }

        // ------------------------------------------------------------ 1b. --prepare: already built?
        // The step may run again. When the last complete run was made from this game build and this plugin
        // (and BepInEx is in the game folder), only the plugin is brought up to date: no need to open the game again.
        string? identity = options.Prepare ? PrepareStamp.Identity(build, layout) : null;
        if (options.Prepare)
        {
            ConsoleUi.Progress(0.08, "Checking what was built before");
            if (PrepareStamp.IsBuilt(identity, layout) && BepInExSetup.IsInstalled(game))
            {
                string? updateError = BepInExSetup.InstallPlugin(game, layout.PluginFile, out bool updated);
                if (updateError != null)
                {
                    ConsoleUi.Error("could not install the plugin in " + BepInExSetup.PluginPath(game) + ": " + updateError);
                    return 1;
                }
                GameInstallation.EnsureSteamAppId(game);
                BepInExSetup.RemoveExportPlugin(game);
                SteambirdsShared.Game.BepInExConsole.EnsureHidden(GameInstallation.BepInExFolder(game));
                ConsoleUi.Done("already built from this game build and this plugin" + (updated ? " (the plugin in the game folder was updated)" : "") + ".");
                ConsoleUi.Progress(1, "Already built");
                return 0;
            }
            // A run that is cut short must never look finished.
            PrepareStamp.Remove(layout);
        }

        // ------------------------------------------------------------ 2. plan
        bool hasBepInEx = BepInExSetup.IsInstalled(game);
        ConsoleUi.Title("Export from the game");
        ConsoleUi.Say("Next steps:");
        ConsoleUi.Say(hasBepInEx
            ? "  - update the Steambirds Quieter plugin in the game folder (BepInEx is already there);"
            : "  - install BepInEx " + BepInExSetup.Version + " (downloaded from its GitHub) and the Steambirds Quieter plugin in the game folder;");
        ConsoleUi.Say(options.NoServer
            ? "  - open the game once, without a server (Steam must be open);"
            : "  - open the game once, on a small test map of its own (Steam must be open; your accounts are not touched);");
        ConsoleUi.Say("  - wait while the plugin writes the data and draws the pictures; the game closes by itself (a few minutes).");
        ConsoleUi.Say("The game runs VERY slowly while it does this. That is normal: its chat shows the progress.");
        ConsoleUi.Say("If the game asks something (language, terms), answer it: the export goes on by itself.");
        if (!ConsoleUi.Ask("Continue?", true)) return 0;

        // ------------------------------------------------------------ 3. Steam and the game
        ConsoleUi.Progress(0.1, "Checking that Steam is open");
        if (!WaitForSteam()) return 1;
        if (!CloseRunningGame()) return 1;

        // ------------------------------------------------------------ 4. BepInEx and the plugin
        ConsoleUi.Title("BepInEx and the plugin");
        ConsoleUi.Progress(0.15, hasBepInEx ? "Updating the Quieter plugin in your game folder" : "Installing BepInEx and the Quieter plugin in your game folder");
        if (!hasBepInEx)
        {
            bool? x64 = GameInstallation.Is64Bit(game);
            if (x64 == null) ConsoleUi.Warn("could not read the architecture of " + GameInstallation.ExeName + "; using the 64-bit BepInEx.");
            string? error = BepInExSetup.Install(game, layout.BaseFolder, x64 ?? true);
            if (error != null)
            {
                ConsoleUi.Error("BepInEx was not installed: " + error);
                ConsoleUi.Say("Install it by hand: extract " + BepInExSetup.DownloadUrl(x64 ?? true));
                ConsoleUi.Say("into " + game + " (or put that zip next to this tool) and run the tool again.");
                return 1;
            }
            ConsoleUi.Done("BepInEx " + BepInExSetup.Version + " installed in " + GameInstallation.BepInExFolder(game));
        }
        else
        {
            ConsoleUi.Info("BepInEx is already installed.");
        }

        if (!File.Exists(layout.PluginFile))
        {
            ConsoleUi.Error("the plugin is missing from the package: " + layout.PluginFile);
            return 1;
        }
        if (!File.Exists(layout.ExportPluginFile))
        {
            ConsoleUi.Error("the export plugin is missing from the package: " + layout.ExportPluginFile);
            return 1;
        }
        string? pluginError = BepInExSetup.InstallPlugin(game, layout.PluginFile, out bool pluginChanged);
        if (pluginError != null)
        {
            ConsoleUi.Error("could not install the plugin in " + BepInExSetup.PluginPath(game) + ": " + pluginError);
            return 1;
        }
        if (pluginChanged) ConsoleUi.Done("plugin installed: " + BepInExSetup.PluginPath(game));
        else ConsoleUi.Info("the plugin is up to date.");

        string? consoleError = SteambirdsShared.Game.BepInExConsole.EnsureHidden(GameInstallation.BepInExFolder(game));
        if (consoleError != null) ConsoleUi.Warn("could not switch off the BepInEx log window: " + consoleError);

        string? appIdError = GameInstallation.EnsureSteamAppId(game);
        if (appIdError != null) ConsoleUi.Warn("could not create steam_appid.txt: " + appIdError);

        // ------------------------------------------------------------ 5. server
        using var server = new LocalServer();
        bool useServer = !options.NoServer;
        if (useServer)
        {
            ConsoleUi.Title("Server");
            ConsoleUi.Progress(0.25, "Starting the test server for the export");
            string? map = LocalServer.FindMap(layout.ServerFolder, layout.ServerProgramFolder);
            if (server.IsAnswering())
            {
                ConsoleUi.Info("a map test server is already running on port " + server.HttpPort + " (the map editor's Play test): using it.");
            }
            else if (!layout.HasServer)
            {
                ConsoleUi.Warn(ToolLayout.ServerExeName + " is not in " + layout.ServerProgramFolder + "; the game opens without a server.");
                useServer = false;
            }
            else if (map == null)
            {
                ConsoleUi.Warn("maps\\" + LocalServer.MapFileName + " is not in the server folder; the game opens without a server.");
                useServer = false;
            }
            else
            {
                ConsoleUi.Info("starting " + layout.ServerExe + " on the test map " + map);
                string? serverError = server.Start(layout.ServerExe, layout.ServerFolder, map, game, Path.Combine(layout.LogsFolder, "game-files-server.log"));
                if (serverError != null)
                {
                    ConsoleUi.Warn(serverError);
                    ConsoleUi.Warn("the game opens without a server; the export may still work.");
                    server.Stop();
                    useServer = false;
                }
                else
                {
                    ConsoleUi.Done("test server running on port " + server.HttpPort + ".");
                }
            }
        }

        // ------------------------------------------------------------ 6. export
        ConsoleUi.Title("Export");
        ConsoleUi.Progress(0.3, "Opening the game once to read its data (a few minutes)");
        string exportFolder = Path.Combine(Path.GetTempPath(), "SteambirdsGameFiles", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        DateTime exportStartUtc = DateTime.UtcNow.AddSeconds(-5);
        ExportRun.Result result;
        try
        {
            string? exportError = BepInExSetup.InstallExportPlugin(game, layout.ExportPluginFile);
            if (exportError != null)
            {
                ConsoleUi.Error("could not install the export plugin in " + BepInExSetup.ExportPluginPath(game) + ": " + exportError);
                return 1;
            }
            result = ExportRun.Run(game, exportFolder, server.HttpPort, server.NexusPort, useServer);
        }
        finally
        {
            BepInExSetup.RemoveExportPlugin(game);
            if (server.StartedHere)
            {
                // A few seconds for the server to save the test pilot of the game that just left.
                Thread.Sleep(3000);
                server.Stop();
                ConsoleUi.Info("server stopped.");
            }
        }

        // ------------------------------------------------------------ 7. copy
        ConsoleUi.Title("Copying to the server and the map editor");
        ConsoleUi.Progress(0.9, "Copying the data to the server and the map editor");
        GameDataCopy.CopyPluginFiles(game, layout.ServerDataFolder, layout.EditorAssetsFolder, exportStartUtc);
        int pictures = 0;
        if (result.Finished)
        {
            pictures = GameDataCopy.CopyPictures(exportFolder, layout.EditorAssetsFolder);
            ConsoleUi.Done(pictures + " picture(s) copied to " + layout.EditorAssetsFolder);
            try { Directory.Delete(exportFolder, recursive: true); } catch { }
        }
        ReportItemCatalog(layout);

        // ------------------------------------------------------------ 8. result
        ConsoleUi.Title("Result");
        if (!result.Finished)
        {
            ConsoleUi.Error("the export did not finish: " + result.Outcome + ".");
            ConsoleUi.Say("Look at " + Path.Combine(GameInstallation.BepInExFolder(game), "LogOutput.log") + " (lines with \"Export mode\").");
            ConsoleUi.Say("The pictures drawn so far stay in " + exportFolder);
            return 1;
        }

        ConsoleUi.Info("export: " + result.Outcome + " - " + result.Value("detail"));
        ConsoleUi.Info("floor pictures: " + result.Value("ground") + ", unit pictures: " + result.Value("units") + ", effect pictures: " + result.Value("effects") +
            ", icon pictures: " + result.Value("emotes") + ", bullet pictures: " + result.Value("bullets") + ", shot effects: " + result.Value("shot_effects"));
        List<string> problems = result.Values("problem").ToList();
        if (problems.Count > 0)
        {
            ConsoleUi.Info(problems.Count + " object(s) without a picture (details in the log).");
            foreach (string problem in problems) ConsoleUi.Write("  problem: " + problem);
        }
        if (!layout.IsLauncherPackage)
            ConsoleUi.Say("Map editor: copy the folder " + layout.EditorAssetsFolder + " next to SteambirdsLauncher.exe (or run this tool from the launcher folder).");
        ConsoleUi.Say("Start (or restart) the server so it reads the new files.");
        if (result.Outcome != "ok")
        {
            if (options.Prepare)
                ConsoleUi.Error("the export ended as \"" + result.Outcome + "\", so the data is not complete. Press Set Up again; if it keeps happening, send the log named above.");
            return 1;
        }

        PrepareStamp.Write(identity, layout);
        ConsoleUi.Progress(1, "Done");
        return 0;
    }

    // The item catalog (server\catalog\item_catalog.md and .json: the names the launcher shows) is not part of the project.
    // The server writes it from the configBinary copied above each time it starts, so the test server of this run wrote it.
    private static void ReportItemCatalog(ToolLayout layout)
    {
        string folder = Path.Combine(layout.ServerFolder, "catalog");
        if (File.Exists(Path.Combine(folder, "item_catalog.json"))) ConsoleUi.Done("item catalog in " + folder);
        else ConsoleUi.Info("item catalog: the server writes it in " + folder + " the next time it starts.");
    }

    private static string? FindGame(Options options)
    {
        if (!string.IsNullOrWhiteSpace(options.GameFolder))
        {
            string full = Path.GetFullPath(options.GameFolder);
            if (GameInstallation.HasGame(full)) return full;
            ConsoleUi.Error(GameInstallation.ExeName + " is not in " + full);
            return null;
        }

        string? found = GameInstallation.Find();
        if (found != null) return found;

        ConsoleUi.Error("the game was not found.");
        ConsoleUi.Say("Download it with Steam (Steambirds Alliance must be in your library): open the Steam console,");
        ConsoleUi.Say("paste the command below and press Enter:");
        ConsoleUi.Say("  " + GameInstallation.DepotCommand, ConsoleColor.White);
        ConsoleUi.Say("When Steam says \"Depot download complete\", run this tool again (or use --game <folder>).");
        if (ConsoleUi.Interactive && ConsoleUi.Ask("Open the Steam console now?", true))
            GameInstallation.OpenSteam("steam://open/console");
        return null;
    }

    // The game logs in with the Steam account: Steam must be open.
    private static bool WaitForSteam()
    {
        if (GameInstallation.IsSteamRunning()) return true;

        ConsoleUi.Warn("Steam is not open. Opening it...");
        GameInstallation.OpenSteam("steam://open/main");
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            Thread.Sleep(1000);
            if (GameInstallation.IsSteamRunning()) break;
        }

        while (!GameInstallation.IsSteamRunning())
        {
            if (!ConsoleUi.Interactive)
            {
                ConsoleUi.Error(ConsoleUi.Prepare ? "Steam is not open. Open Steam, sign in, then press Set Up again." : "Steam is not open.");
                return false;
            }
            if (!ConsoleUi.Ask("Steam is still closed. Open Steam, sign in and answer Y to try again (N stops)", true))
                return false;
        }
        ConsoleUi.Info("Steam is open. If it is still signing in, wait for it before the game opens.");
        if (ConsoleUi.Interactive) ConsoleUi.WaitForEnter("Press Enter when Steam shows your library... ");
        return true;
    }

    // The game must start again with the export variable.
    private static bool CloseRunningGame()
    {
        Process[] running = GameInstallation.RunningGames();
        try
        {
            if (running.Length == 0) return true;
            ConsoleUi.Warn("the game is open; it has to start again for the export.");
            if (!ConsoleUi.Ask("Close it now?", true)) return false;
            foreach (Process process in running)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(10000);
                }
                catch
                {
                }
            }
            return true;
        }
        finally
        {
            foreach (Process process in running) process.Dispose();
        }
    }
}
