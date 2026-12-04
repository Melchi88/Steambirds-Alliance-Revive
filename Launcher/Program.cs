using System.Security.Cryptography;
using System.Text;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--quieter-config-selftest")
        {
            try
            {
                QuieterConfig.SelfTest();
                Console.WriteLine("ok");
                Environment.Exit(0);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                Environment.Exit(1);
            }
            return;
        }
        if (args.Length > 0 && args[0] == "--notes-selftest")
        {
            try
            {
                ReleaseNotes.SelfTest();
                Console.WriteLine("ok");
                Environment.Exit(0);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                Environment.Exit(1);
            }
            return;
        }
        if (args.Length > 0 && args[0] == "--self-update-selftest")
        {
            try
            {
                SelfUpdate.RunSelfTest();
                Environment.Exit(0);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                Environment.Exit(1);
            }
            return;
        }
        if (args.Length >= 2 && args[0] == "--apply-update")
        {
            Environment.Exit(SelfUpdate.ApplyFromFile(args[1], text =>
                MessageBox.Show(text, LauncherInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Error)));
            return;
        }

        // One launcher per folder: two launchers would fight over the same server, ports and settings.
        string mutexName = "SteambirdsLauncher_" + StableHash(LauncherPaths.BaseFolder.ToLowerInvariant());
        using var mutex = new Mutex(true, mutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            L.Load(LauncherSettings.Load(out _).Language, out _);
            MessageBox.Show(L.T("The launcher is already open."), LauncherInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Release packages carry the host settings, maps, rooms, AI files and loot tables in server\defaults (so an update never
        // replaces what the player made or changed): create the ones that do not exist yet, so the launcher's pages find them
        // before the first server start.
        SteambirdsShared.SettingsDefaults.CopyMissing(LauncherPaths.ServerFolder);

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("Segoe UI", 9f));

        // Unexpected errors go to logs\launcher-errors.txt instead of closing the launcher silently.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => CrashLog.Report(e.Exception, showDialog: true);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) CrashLog.Report(ex, showDialog: false);
        };

        Application.Run(new MainForm());
    }

    private static string StableHash(string text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash, 0, 8);
    }
}
