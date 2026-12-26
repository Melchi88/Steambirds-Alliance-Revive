using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Reset to defaults" of the Server tab pages: asks, keeps a copy of the file in server\_backup, puts the default back and says what it did.
// The default is the project's own copy of the settings file (Core\ServerDefaults.cs). Every page calls the same two methods, so the
// question and the wording are the same on all of them: RunKeys for a page of settings tiles (only the keys it shows), RunFile for a
// page that edits a whole file.
internal static class ServerDefaultsPrompt
{
    // One thing to reset: a file, the keys of it the page owns (null = all), and the object inside the file they are in (null = top level).
    public readonly record struct Target(string FileName, Func<string, bool> Include, string? ObjectKey = null);

    public static string ButtonText => L.T("Reset to defaults");

    public static string ButtonTip(string what) => L.F("Puts the default value back on {0}. It asks first and keeps a copy of the file in server\\_backup.", what);

    // Settings tiles. Returns the status text when something was reset, null when nothing changed (cancelled, already default, error).
    public static string? RunKeys(IWin32Window? owner, IEnumerable<Target> targets, bool unsavedEdits)
    {
        var plan = new List<(Target Target, List<string> Keys)>();
        foreach (Target target in targets)
        {
            try
            {
                List<string> keys = ServerDefaults.Differing(target.FileName, target.Include, target.ObjectKey);
                if (keys.Count > 0) plan.Add((target, keys));
            }
            catch (FileNotFoundException e)
            {
                Ui.ShowInfo(owner, e.Message);
                return null;
            }
            catch (Exception e)
            {
                Ui.ShowError(owner, L.F("Could not read the default of {0}:\n{1}", target.FileName, e.Message));
                return null;
            }
        }
        if (plan.Count == 0)
        {
            Ui.ShowInfo(owner, L.T("Everything on this page already has its default value."));
            return null;
        }

        int total = plan.Sum(p => p.Keys.Count);
        var names = plan.SelectMany(p => p.Keys.Select(key => SettingLabels.Title(key, p.Target.FileName))).Distinct().ToList();
        string list = string.Join(", ", names.Take(10)) + (names.Count > 10 ? L.F(" and {0} more", names.Count - 10) : "");
        string question = L.F("Put the default value back on {0} setting(s) of this page?", total) + "\n\n" + list + "\n\n" +
                          L.F("A copy of {0} is kept in server\\_backup.", string.Join(", ", plan.Select(p => p.Target.FileName).Distinct())) +
                          (unsavedEdits ? "\n" + L.T("Changes not saved yet on this page are lost.") : "");
        if (!Ui.Confirm(owner, question)) return null;

        var backups = new List<string>();
        int done = 0;
        foreach ((Target target, List<string> _) in plan)
        {
            ServerDefaults.Result result = ServerDefaults.ResetKeys(target.FileName, target.Include, target.ObjectKey);
            if (result.Error != null)
            {
                Ui.ShowError(owner, L.F("Could not reset {0}:\n{1}", target.FileName, result.Error));
                return done > 0 ? Report(done, backups) : null;
            }
            done += result.Changed;
            if (result.BackupPath.Length > 0) backups.Add(Path.GetFileName(result.BackupPath));
        }
        return Report(done, backups);
    }

    // A page that edits one whole file: the file becomes the default one. warning says what is lost (the codes, the shelves...).
    public static string? RunFile(IWin32Window? owner, string fileName, string warning, bool unsavedEdits)
    {
        string path = LauncherPaths.ServerFile(fileName);
        if (!File.Exists(path))
        {
            Ui.ShowInfo(owner, L.F("File not found: {0}. The server creates it with the default values the first time it starts.", path));
            return null;
        }
        if (ServerDefaults.IsDefault(fileName))
        {
            Ui.ShowInfo(owner, L.T("Everything on this page already has its default value."));
            return null;
        }
        string question = L.F("Replace {0} with the default one?", fileName) + "\n\n" + warning + "\n\n" +
                          L.T("A copy of the current file is kept in server\\_backup.") +
                          (unsavedEdits ? "\n" + L.T("Changes not saved yet on this page are lost.") : "");
        if (!Ui.Confirm(owner, question)) return null;

        ServerDefaults.Result result = ServerDefaults.ResetFile(fileName);
        if (result.Error != null)
        {
            Ui.ShowError(owner, L.F("Could not reset {0}:\n{1}", fileName, result.Error));
            return null;
        }
        return Report(result.Changed, result.BackupPath.Length > 0 ? new List<string> { Path.GetFileName(result.BackupPath) } : new List<string>());
    }

    private static string Report(int changed, List<string> backups) =>
        L.F("Defaults put back at {0}.", DateTime.Now.ToString("HH:mm:ss")) + " " +
        (backups.Count > 0 ? L.F("The old file is in server\\_backup ({0}).", string.Join(", ", backups)) : "");
}
