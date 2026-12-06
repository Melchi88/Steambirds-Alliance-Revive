namespace SteambirdsLauncher.Core;

// The launcher's command line (Recomp Standards: the game's location and the data folder can be passed in):
//
//   SteambirdsLauncher.exe [--data <folder>] [--game <folder>]
//
//   --data <folder>   one folder for everything the launcher, the server and SteambirdsGameFiles.exe write (launcher.json, logs,
//                     editor pictures, the server's data and settings). Also RECOMPLAUNCHER_DATA; the option wins.
//                     See SteambirdsShared.DataRoot and docs\recomplauncher.md.
//   --game <folder>   the folder with Steambirds.exe (the Steam depot folder). It is remembered in launcher.json as if it had been
//                     picked in the Client tab, so a shortcut or a script can start the launcher without anyone editing the file.
//
// "--option=value" works too. Anything else on the command line is ignored here (the self-test and update-helper options are
// read in Program.Main before this).
internal static class LauncherArgs
{
    public const string GameOption = "--game";

    // The value of "--game <folder>" or "--game=<folder>", or null when it was not given.
    public static string? GameFolder(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg.Equals(GameOption, StringComparison.OrdinalIgnoreCase))
                return i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : "";
            if (arg.StartsWith(GameOption + "=", StringComparison.OrdinalIgnoreCase)) return arg.Substring(GameOption.Length + 1);
        }
        return null;
    }

    // Applies --game: a folder with Steambirds.exe becomes the game folder of launcher.json (saved only when it changes).
    // Returns the message to show when the option was given but cannot be used, else null. The launcher still opens with the folder it had.
    public static string? ApplyGameFolder(string[] args)
    {
        string? asked = GameFolder(args);
        if (asked == null) return null;

        string folder;
        try
        {
            folder = asked.Trim().Trim('"');
            if (folder.Length == 0) return L.F("{0} needs the folder that has Steambirds.exe.", GameOption);
            folder = Path.GetFullPath(folder);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return L.F("{0}: this is not a folder: {1}", GameOption, asked);
        }
        if (!GameInstall.HasGame(folder))
            return L.F("{0}: Steambirds.exe was not found in:\n{1}", GameOption, folder);

        LauncherSettings settings = LauncherSettings.Load(out _);
        if (string.Equals(settings.GameFolder, folder, StringComparison.OrdinalIgnoreCase)) return null;
        settings.GameFolder = folder;
        return settings.Save(out string? error) ? null : error;
    }
}
