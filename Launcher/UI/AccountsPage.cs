using System.Globalization;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// "Accounts" page of the Server tab: the accounts of this server, one per player (Steam account), in
// server\accounts\<key>\ (account.json + inventory.json). Each one can be edited (in its own window), get a new
// portrait or be removed while the server is stopped. The starting state of NEW accounts is on its own page
// (NewAccountsPage, "New account defaults").
internal sealed class AccountsPage : UserControl
{
    private readonly LauncherContext context;
    private readonly ThemedListView summary;
    private readonly ThemedListView planes;
    private readonly Label accountStatus;
    private readonly Label serverNote;
    private readonly ThemedButton editButton;
    private readonly ThemedButton removeButton;
    private readonly ThemedButton folderButton;
    private readonly ThemedButton rerollButton;
    private readonly ThemedButton exportButton;
    private readonly ThemedButton importButton;
    private readonly PortraitParts portraitParts = PortraitParts.Load();
    private readonly System.Windows.Forms.Timer watchTimer;
    private List<AccountStore.Summary> accounts = new List<AccountStore.Summary>();
    private DateTime loadedStamp = DateTime.MinValue;

    public AccountsPage(LauncherContext context)
    {
        this.context = context;

        summary = Ui.Grid((L.T("Player"), 170), (L.T("Steam ID"), 140), (L.T("Last played"), 120), (L.T("Pilot rank"), 80),
            (L.T("Planes"), 60), (L.T("Portrait"), 150), (L.T("Kills"), 60), (L.T("Bosses"), 60), (L.T("Planes lost"), 90), (L.T("Unlocks"), 70),
            (L.T("Finished dungeons"), 300));
        summary.SelectedIndexChanged += (_, _) => ShowSelected();
        summary.DoubleClick += (_, _) => EditAccount();
        planes = Ui.Grid((L.T("Plane"), 160), (L.T("Variant"), 100), (L.T("Level"), 60), (L.T("XP"), 80), (L.T("Plane id"), 230));

        accountStatus = Ui.Note("");
        editButton = Ui.Primary(L.T("Edit account..."), (_, _) => EditAccount());
        removeButton = Ui.Danger(L.T("Remove account"), (_, _) => RemoveAccount());
        rerollButton = Ui.Button(L.T("Reroll portrait"), (_, _) => RerollPortrait());
        exportButton = Ui.Button(L.T("Export account..."), (_, _) => ExportAccount());
        importButton = Ui.Button(L.T("Import account..."), (_, _) => ImportAccount());
        folderButton = Ui.Button(L.T("Accounts folder"), (_, _) =>
        {
            Directory.CreateDirectory(AccountStore.AccountsFolder);
            Ui.OpenFolder(FindForm(), AccountStore.AccountsFolder);
        });

        // Two groups with a gap: what acts on the selected account (the destructive one last, away from Edit), then what acts on the list.
        importButton.Margin = new Padding(28, importButton.Margin.Top, importButton.Margin.Right, importButton.Margin.Bottom);
        HelpButton help = Ui.Help(L.T("Each player of this server has one account, saved on this PC in `server\\accounts`: pilot, planes, items and money.\n% Warning **Stop the server** to edit or remove an account: while it runs, the server keeps accounts in memory and would write over the change.\n% Star **Edit account...** (or double-click): pilot rank, planes, unlocks, finished dungeons, money, ingredients and portrait. A copy of the old files goes to `server\\_backup`.\n% Trash **Remove account** moves it to `server\\_backup`; the player gets a new one at their next visit.\n% Link **Export** and **Import account...** move a player to another server: the other host imports the file.\n% Heart **Reroll portrait** picks a new pilot picture.\n[What new accounts start with](show:server/newaccounts)\n[Accounts in the help](#accounts)"),
            L.T("Accounts"));
        help.Margin = new Padding(8, 8, 3, 3);
        FlowLayoutPanel buttons = HelpIds.Mark(Ui.WrapFlow(
            editButton, rerollButton, exportButton, removeButton,
            importButton, Ui.Button(L.T("Refresh"), (_, _) => LoadAccounts(force: true)), folderButton,
            help, accountStatus), "actions");
        buttons.Dock = DockStyle.Top;

        serverNote = Ui.Wrapping("", 900, gray: false);
        serverNote.Dock = DockStyle.Top;
        Resize += (_, _) => serverNote.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 10), 0);

        Label planesTitle = Ui.Heading(L.T("Planes of the selected account"));
        planesTitle.Dock = DockStyle.Top;

        // Two lists share the height: the accounts above, the planes of the selected one below.
        var lists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        lists.RowStyles.Add(new RowStyle(SizeType.Percent, 52f));
        lists.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lists.RowStyles.Add(new RowStyle(SizeType.Percent, 48f));
        lists.Controls.Add(HelpIds.Mark(Ui.Framed(summary), "list"), 0, 0);
        lists.Controls.Add(planesTitle, 0, 1);
        lists.Controls.Add(HelpIds.Mark(Ui.Framed(planes), "planes"), 0, 2);

        // Fill first; the Top controls added later end up above it, the last one at the very top.
        Controls.Add(lists);
        Controls.Add(serverNote);
        Controls.Add(buttons);

        context.ServerStateChanged += UpdateButtons;

        watchTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        // Only while the page is on screen: reading every account folder every two seconds kept the launcher busy for nothing.
        watchTimer.Tick += (_, _) =>
        {
            if (Visible) LoadAccounts(force: false);
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) LoadAccounts(force: false);
        };
        watchTimer.Start();
        LoadAccounts(force: true);
    }

    // ------------------------------------------------------------------ the accounts

    private AccountStore.Summary? Selected =>
        summary.SelectedItems.Count > 0 && summary.SelectedItems[0].Tag is AccountStore.Summary chosen ? chosen : null;

    private void UpdateButtons()
    {
        bool serverRunning = context.Server.IsActive;
        bool selected = Selected != null;
        editButton.Enabled = selected && !serverRunning && Selected!.Error.Length == 0;
        removeButton.Enabled = selected && !serverRunning;
        rerollButton.Enabled = selected && !serverRunning && Selected!.Error.Length == 0 && portraitParts.Available;
        // Exporting only reads the files; importing writes them, so it waits for the server to stop like editing does.
        exportButton.Enabled = selected && Selected!.Error.Length == 0 && AccountTransfer.IsSafeKey(Selected.Key);
        importButton.Enabled = !serverRunning;
        if (serverRunning)
        {
            serverNote.Text = L.T("Stop the server to edit or remove accounts: the server keeps the accounts of the players who joined in memory while it runs and would write over the changes.");
            Ui.SetRole(serverNote, TextRole.Warn);
        }
        else
        {
            serverNote.Text = L.T("One account per player (the Steam account, or the username without Steam), saved in server\\accounts on this PC.");
            Ui.SetRole(serverNote, TextRole.Muted);
        }
    }

    // Reads the accounts again when a file changed (the server saves them while the players play).
    private void LoadAccounts(bool force)
    {
        UpdateButtons();
        DateTime stamp = AccountStore.LatestChange();
        if (!force && stamp == loadedStamp) return;
        loadedStamp = stamp;

        string? selectedFolder = Selected?.Folder;
        summary.BeginUpdate();
        try
        {
            summary.Items.Clear();
            accounts = AccountStore.List();
            if (accounts.Count == 0)
            {
                accountStatus.Text = L.T("No accounts yet: each player gets one the first time they join the server.");
                return;
            }

            foreach (AccountStore.Summary account in accounts)
            {
                AccountFile.Account? data = account.Data;
                AccountFile.Pilot? pilot = data?.Pilot;
                var item = new ListViewItem(new[]
                {
                    account.Name,
                    account.SteamId.Length > 0 ? account.SteamId : account.Key,
                    account.LastSeen.HasValue ? account.LastSeen.Value.ToString("dd/MM/yyyy HH:mm") : "—",
                    pilot != null ? Number(pilot.Level) : "—",
                    data != null ? data.Planes.Count.ToString(CultureInfo.InvariantCulture) : "—",
                    pilot != null ? portraitParts.Describe(pilot.Portrait) : "—",
                    pilot != null ? Number(pilot.Kills) : "—",
                    pilot != null ? Number(pilot.BossKills) : "—",
                    pilot != null ? Number(pilot.PlanesLost) : "—",
                    pilot != null ? pilot.Unlocks.Count.ToString(CultureInfo.InvariantCulture) : "—",
                    account.Error.Length > 0 ? L.F("Could not read account.json: {0}", account.Error)
                        : data == null || data.FinishedDungeons.Count == 0 ? L.T("none") : string.Join(", ", data.FinishedDungeons)
                })
                {
                    Tag = account
                };
                summary.Items.Add(item);
            }

            ListViewItem? again = summary.Items.Cast<ListViewItem>()
                .FirstOrDefault(i => i.Tag is AccountStore.Summary a && string.Equals(a.Folder, selectedFolder, StringComparison.OrdinalIgnoreCase));
            (again ?? summary.Items[0]).Selected = true;
            accountStatus.Text = L.F("{0} account(s). Read at {1}.", accounts.Count, DateTime.Now.ToString("HH:mm:ss"));
        }
        catch (Exception e)
        {
            accountStatus.Text = L.F("Could not read the accounts: {0}", e.Message);
        }
        finally
        {
            summary.EndUpdate();
            ShowSelected();
        }
    }

    private void ShowSelected()
    {
        planes.BeginUpdate();
        try
        {
            planes.Items.Clear();
            AccountFile.Account? data = Selected?.Data;
            if (data == null) return;
            foreach (AccountFile.Plane plane in data.Planes)
            {
                string name = context.GameData.FindClass(plane.Class)?.ToString() ?? plane.Class;
                planes.Items.Add(new ListViewItem(new[] { name, plane.Variant, Number(plane.Level), Number(plane.Xp), plane.CharacterId }));
            }
        }
        finally
        {
            planes.EndUpdate();
            UpdateButtons();
        }
    }

    private static string Number(double value) => value.ToString("0", CultureInfo.InvariantCulture);

    private bool ServerStoppedOrWarn()
    {
        if (!context.Server.IsActive) return true;
        Ui.ShowError(FindForm(), L.T("Stop the server to edit or remove accounts: the server keeps the accounts of the players who joined in memory while it runs and would write over the changes."));
        return false;
    }

    private void EditAccount()
    {
        AccountStore.Summary? chosen = Selected;
        if (chosen == null || !ServerStoppedOrWarn()) return;
        AccountStore store;
        try
        {
            store = AccountStore.Load(chosen.Folder);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not read the account: {0}", e.Message));
            return;
        }

        using var editor = new AccountEditorForm(context, store);
        if (editor.ShowDialog(FindForm()) == DialogResult.OK) LoadAccounts(force: true);
    }

    // New random portrait for the selected account, saved at once (copy in server\_backup).
    private void RerollPortrait()
    {
        AccountStore.Summary? chosen = Selected;
        if (chosen == null || !ServerStoppedOrWarn()) return;
        try
        {
            AccountStore store = AccountStore.Load(chosen.Folder);
            Dictionary<string, int>? rolled = portraitParts.Roll(new Random());
            if (rolled == null) return;
            store.Portrait = rolled;
            string backup = store.Save();
            context.ServerNotice(L.F("new portrait for {0}: {1}; previous copy in {2}", chosen.Name, portraitParts.Describe(rolled), backup));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not save the account: {0}", e.Message));
        }
        LoadAccounts(force: true);
    }

    private void RemoveAccount()
    {
        AccountStore.Summary? chosen = Selected;
        if (chosen == null || !ServerStoppedOrWarn()) return;
        string question = L.F("Remove the account of {0}?\n\nIts pilot, planes, items and currencies are moved to server\\_backup. The player gets a new account the next time they join.", chosen.Name);
        if (!Ui.Confirm(FindForm(), question)) return;
        try
        {
            string backup = AccountStore.Delete(chosen.Folder);
            context.ServerNotice(L.F("account of {0} removed; copy in {1}", chosen.Name, backup));
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not remove the account: {0}", e.Message));
        }
        LoadAccounts(force: true);
    }

    // ------------------------------------------------------------------ moving an account to another host

    // Writes the selected account to a .sbaccount file the host of another server can import (Core\AccountTransfer.cs).
    private void ExportAccount()
    {
        AccountStore.Summary? chosen = Selected;
        if (chosen == null) return;
        using var dialog = new SaveFileDialog
        {
            Title = L.T("Export account"),
            Filter = L.T("Account packages") + " (*" + AccountTransfer.Extension + ")|*" + AccountTransfer.Extension,
            DefaultExt = AccountTransfer.Extension.TrimStart('.'),
            AddExtension = true,
            OverwritePrompt = true,
            FileName = AccountTransfer.SuggestedFileName(chosen)
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            List<string> included = AccountTransfer.Export(chosen, dialog.FileName, ServerNetworkFile.Read().ServerName);
            context.ServerNotice(L.F("account of {0} exported to {1} ({2})", chosen.Name, dialog.FileName, string.Join(", ", included)));
            string text = L.F("The account of {0} was exported to:\n{1}\n\nGive this file to the host of the other server. They import it here, in Server > Players > Accounts, with their server stopped.", chosen.Name, dialog.FileName);
            if (context.Server.IsActive) text += "\n\n" + L.T("The server is running and saves an account now and then: stop it before exporting to be sure the file has the newest progress.");
            Ui.ShowInfo(FindForm(), text);
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not export the account: {0}", e.Message));
        }
    }

    // Reads a .sbaccount file, shows whose account it is and writes it to server\accounts (a copy of the account it replaces goes to server\_backup).
    private void ImportAccount()
    {
        if (!ServerStoppedOrWarn()) return;
        using var dialog = new OpenFileDialog
        {
            Title = L.T("Import account"),
            Filter = L.T("Account packages") + " (*" + AccountTransfer.Extension + ")|*" + AccountTransfer.Extension + "|" + L.T("All files") + "|*.*"
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;

        AccountTransfer.Package package;
        try
        {
            package = AccountTransfer.Read(dialog.FileName);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("Could not import the account: {0}", e.Message));
            return;
        }

        AccountTransfer.Manifest made = package.Manifest;
        AccountStore.Summary? existing = AccountTransfer.FindExisting(package);
        string question = L.F("Import the account of {0}?\n\nKey {1}, pilot rank {2}, {3} plane(s). Exported from \"{4}\" on {5}.",
            made.Name.Length > 0 ? made.Name : made.Key, made.Key, made.PilotLevel, made.Planes,
            made.SourceServer.Length > 0 ? made.SourceServer : "?", made.ExportedAt.ToString("dd/MM/yyyy HH:mm"));
        if (existing != null)
        {
            AccountFile.Pilot? pilot = existing.Data?.Pilot;
            question += "\n\n" + L.F("This server already has an account with this key ({0}: pilot rank {1}, {2} plane(s)). Importing REPLACES it; its files are copied to server\\_backup first.",
                existing.Name, pilot != null ? Number(pilot.Level) : "?", existing.Data?.Planes.Count ?? 0);
        }
        if (!Ui.Confirm(FindForm(), question)) return;

        try
        {
            AccountTransfer.ImportResult result = AccountTransfer.Import(package, replace: existing != null);
            context.ServerNotice(result.Replaced
                ? L.F("account {0} imported from {1}; the account it replaced was copied to {2}", result.Key, dialog.FileName, result.Backup)
                : L.F("account {0} imported from {1}", result.Key, dialog.FileName));
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("Could not import the account: {0}", e.Message));
        }
        LoadAccounts(force: true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            context.ServerStateChanged -= UpdateButtons;
            watchTimer.Stop();
            watchTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
