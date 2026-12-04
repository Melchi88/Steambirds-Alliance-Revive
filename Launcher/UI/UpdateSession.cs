using System.Diagnostics;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The same words on the welcome page and in Settings > General.
internal readonly record struct UpdateHeadline(string Title, string Detail, TextRole Role);

// What the welcome page needs from one look at the GitHub check.
internal sealed class UpdateOffer
{
    public UpdateHeadline Headline;
    public string Block = "";
    public bool Checking;
    public bool CanCheck;
    public bool CanInstall;
    public Func<Task>? Install;
    public string PageUrl = "";
    public string RemoteVersion = "";
    public string RemoteNotes = "";
}

internal static class UpdateText
{
    public static string Status(bool running, SelfUpdate.CheckResult? check)
    {
        if (running) return L.T("Checking for updates...");
        if (check?.Error != null) return check.Error;
        if (check is { UpdateAvailable: true, Release: { } available })
            return L.F("Version {0} is available (you have {1}).", available.Version, LauncherInfo.Version);
        if (check?.Release != null && SelfUpdate.IsNewer(LauncherInfo.Version, check.Release.Version))
            return L.F("This launcher ({0}) is newer than the latest release ({1}).", LauncherInfo.Version, check.Release.Version);
        if (check?.Release != null)
            return L.F("You have the latest release ({0}).", check.Release.Version);
        return L.F("You have version {0}.", LauncherInfo.Version);
    }

    // A title and a line under it, for the welcome page. Settings keeps the one sentence from Status.
    public static UpdateHeadline Headline(bool running, SelfUpdate.CheckResult? check)
    {
        string have = LauncherInfo.Version;
        if (running)
            return new UpdateHeadline(L.T("Checking for updates..."), L.F("You have version {0}.", have), TextRole.Muted);
        if (check?.Error != null)
            return new UpdateHeadline(L.T("Could not check for updates"), check.Error, TextRole.Bad);
        if (check is { UpdateAvailable: true, Release: { } available })
            return new UpdateHeadline(
                L.F("Version {0} is available", available.Version),
                L.F("You have version {0}. Your settings, maps, rooms and enemy AI are not replaced.", have),
                TextRole.Warn);
        if (check?.Release != null && SelfUpdate.IsNewer(have, check.Release.Version))
            return new UpdateHeadline(
                L.T("This launcher is newer than the latest release"),
                L.F("This launcher ({0}) is newer than the latest release ({1}).", have, check.Release.Version),
                TextRole.Muted);
        if (check?.Release != null)
            return new UpdateHeadline(
                L.T("Your launcher is up to date"),
                L.F("You have the latest release ({0}).", check.Release.Version),
                TextRole.Good);
        return new UpdateHeadline(
            L.F("You have version {0}.", have),
            L.T("The launcher has not checked GitHub yet."),
            TextRole.Muted);
    }

    public static bool CanInstall(bool running, SelfUpdate.CheckResult? check) =>
        !running && SelfUpdate.WhyBlocked() == SelfUpdate.BlockReason.None &&
        check is { UpdateAvailable: true, Release: not null };
}

// Asks, downloads the release and hands the zip to a copy of this launcher, which applies it after this process exits.
internal static class UpdateSession
{
    private static bool busy;

    public static async Task Run(Form owner, LauncherContext context, SelfUpdate.Release release)
    {
        if (busy) return;
        if (SelfUpdate.WhyBlocked() != SelfUpdate.BlockReason.None) return;
        busy = true;
        try
        {
            if (owner is MainForm main && !main.ConfirmSavedForUpdate()) return;
            string question = L.F("Download version {0} and install it?\n\nThe launcher closes, replaces its programs and opens again. Your accounts, maps, rooms, enemy AI, loot tables and settings stay. The game folder is not touched. The server of this PC is stopped first. Close the game if it is open.\n\nIf the Client tab then says the plugin is old, use Install plugin.", release.Version);
            if (!Ui.Confirm(owner, question)) return;

            using var download = new UpdateDownloadForm(release);
            if (download.ShowDialog(owner) != DialogResult.OK)
            {
                if (download.Error != null) Ui.ShowError(owner, download.Error);
                return;
            }

            Cursor? previous = owner.Cursor;
            owner.Cursor = Cursors.WaitCursor;
            try
            {
                bool serverWasRunning = context.Server.IsActive;
                string? logPath = context.Server.SessionLogPath;
                context.ShuttingDown = true;
                context.Server.StopAndWait(8000);
                if (serverWasRunning && context.Settings.ReportOnServerStop)
                {
                    try { ReportWriter.Write(logPath, context.GameFolder); }
                    catch (Exception error) { CrashLog.Report(error, showDialog: false); }
                }
                context.MapTestServer.StopAndWait(8000);
                if (!await WaitUntilOurServerIsGone().ConfigureAwait(true))
                {
                    context.ShuttingDown = false;
                    Ui.ShowError(owner, L.T("The server of this PC is still running, so the update stopped. Nothing was changed."));
                    return;
                }

                Process helper = SelfUpdate.StartHelper(LauncherPaths.BaseFolder, release.Version);
                if (owner is MainForm closing)
                {
                    closing.CloseForUpdate();
                    if (closing.Visible)
                    {
                        context.ShuttingDown = false;
                        try { helper.Kill(entireProcessTree: true); } catch { /* it may already have exited */ }
                        Ui.ShowInfo(owner, L.T("The update was cancelled. Nothing was changed."));
                    }
                }
            }
            catch (Exception e)
            {
                context.ShuttingDown = false;
                Ui.ShowError(owner, L.F("The update could not start: {0}", e.Message));
            }
            finally
            {
                if (!owner.IsDisposed) owner.Cursor = previous ?? Cursors.Default;
            }
        }
        finally
        {
            busy = false;
        }
    }

    // A server started outside the launcher can still lock SteambirdsServer.exe. Only one whose program is this install is stopped.
    private static async Task<bool> WaitUntilOurServerIsGone()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            List<NetworkCheck.ServerProcessInfo> ours = NetworkCheck.FindServerProcesses(null)
                .Where(p => p.IsLauncherServer)
                .ToList();
            if (ours.Count == 0) return true;
            foreach (NetworkCheck.ServerProcessInfo process in ours)
                NetworkCheck.KillProcess(process.Id, out _);
            await Task.Delay(400).ConfigureAwait(true);
        }
        return NetworkCheck.FindServerProcesses(null).All(p => !p.IsLauncherServer);
    }

    private sealed class UpdateDownloadForm : Form
    {
        private readonly Label status;
        public string? Error { get; private set; }

        public UpdateDownloadForm(SelfUpdate.Release release)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = L.T("Update");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Size = new Size(480, 168);
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            ShowInTaskbar = false;

            status = Ui.Wrapping(L.F("Downloading version {0}...", release.Version), 430, gray: false);
            status.Dock = DockStyle.Top;
            var cancel = Ui.Button(L.T("Cancel"));
            var buttons = Ui.Flow(cancel);
            buttons.Dock = DockStyle.Bottom;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            Ui.AddRow(root, status);
            root.RowCount++;
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Ui.AddRow(root, buttons);
            Controls.Add(root);
            ResumeLayout(true);
            Theme.AttachWindow(this);

            var cts = new CancellationTokenSource();
            cancel.Click += (_, _) => cts.Cancel();
            FormClosing += (_, _) => cts.Cancel();
            Shown += async (_, _) =>
            {
                var progress = new Progress<string>(text =>
                {
                    if (!status.IsDisposed) status.Text = text;
                });
                DialogResult result = DialogResult.OK;
                try
                {
                    await SelfUpdate.DownloadAsync(release, progress, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    result = DialogResult.Cancel;
                }
                catch (Exception e)
                {
                    Error = e.Message;
                    result = DialogResult.Abort;
                }
                if (IsDisposed) return;
                DialogResult = result;
                Close();
            };
        }
    }
}
