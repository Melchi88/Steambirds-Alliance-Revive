using System.Net;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// NetworkPage (part): the "How other players join" card. It folds (FoldCard): folded, it says who can reach the server and
// shows the best address to send, with its copy button. Open, it shows every address as a tile and then a checklist: the
// players of other PCs, the Windows Firewall and the router ports (NetworkPage.Internet.cs).
internal sealed partial class NetworkPage
{
    private FoldCard joinCard = null!;
    private HelpButton joinHelp = null!;
    private FlowLayoutPanel addresses = null!;
    private CheckRow playersRow = null!;
    private CheckRow firewallRow = null!;
    private ThemedButton firewallButton = null!;
    private string shownAddresses = "";
    private string mainAddress = "";
    private bool checkingFirewall;
    private bool addingRule;
    private bool? firewallAllowed;

    private FoldCard BuildJoinCard()
    {
        ToolTip tip = context.ToolTip;
        joinCard = new FoldCard(L.T("How other players join"));
        joinHelp = Ui.Help(JoinHelpText(ServerNetworkFile.Read()), L.T("How other players join"));
        joinHelp.Margin = new Padding(4, LogicalToDeviceUnits(5), 3, 0);
        joinCard.Tools.Controls.Add(joinHelp);
        joinCard.PeekButton = CopyButton(L.T("Copy"), () => mainAddress);

        Label heading = Ui.Note(L.T("Addresses to share"));
        heading.Margin = new Padding(0, LogicalToDeviceUnits(6), 0, 0);
        joinCard.Add(heading);
        addresses = joinCard.Add(Ui.WrapFlow());

        playersRow = joinCard.Add(new CheckRow(L.T("Players of other PCs")));
        firewallRow = joinCard.Add(new CheckRow(L.T("Windows Firewall")));
        firewallButton = Ui.Button(L.T("Allow in the Windows Firewall"), async (_, _) => await AddFirewallRuleAsync());
        tip.SetToolTip(firewallButton, L.F("Creates the inbound rule \"{0}\" for server\\SteambirdsServer.exe on every network (local network, VPNs and internet). Windows asks for administrator permission.", FirewallRule.RuleName));
        firewallRow.Actions.Controls.Add(firewallButton);
        joinCard.Add(BuildInternetRow());

        joinCard.MemoryKey = "server.network.join";
        return HelpIds.Mark(joinCard, "join");
    }

    // The "?" of the card names the ports of this host, so it is written again when network.json changes.
    private static string JoinHelpText(ServerNetworkFile file)
    {
        var udp = new List<int> { file.NexusPort };
        udp.AddRange(file.ExtraNexusPorts);
        udp.AddRange(new[] { file.TutorialPort, file.DungeonPort, file.WorldPort, file.CombatSimPort });
        return L.T("% People **Same network or VPN** (Radmin VPN, Hamachi, ZeroTier...): this server shows up in the list of their launcher, or they type an address above in \"Connect by IP\".") + "\n" +
            L.F("% Globe **Over the internet**: forward these ports in your router to this PC: **TCP {0}** (login) and **UDP {1}** (the game). While the server runs, **Router ports** tests them and, when they are open, your public IP joins the addresses to share.", file.HttpPort, string.Join(", ", udp)) + "\n" +
            L.T("% Shield **Windows Firewall**: the button below lets the server through on every network. Without it, players of other PCs are often blocked, above all on VPNs.") + "\n" +
            "{figure:net.join}\n" +
            L.T("[Network and multiplayer in the help](#network)");
    }

    private void RefreshState()
    {
        ServerNetworkFile file = ServerNetworkFile.Read();
        string help = JoinHelpText(file);
        if (joinHelp.HelpText != help) joinHelp.HelpText = help;

        if (!file.AllowOtherPlayers)
            playersRow.Set(RowState.Warn, L.T("only this PC (\"allowOtherPlayers\" is off below)"), TextRole.Warn);
        else
            playersRow.Set(RowState.Ok, file.ShowInServerSearch
                ? L.F("accepted (up to {0} players), and the server shows up in the search of the launchers", file.MaxPlayers)
                : L.F("accepted (up to {0} players), but hidden from the search: they type the address", file.MaxPlayers), TextRole.Muted);

        RefreshInternet(file);
        List<LocalNetwork> networks = LocalNetworks.List();
        RefreshAddresses(file, networks);
        RefreshSummary(file, networks.Count > 0);
    }

    // The tiles: the public address first once it is open, then each network. Until then a placeholder says why it is missing.
    private void RefreshAddresses(ServerNetworkFile file, List<LocalNetwork> networks)
    {
        IPAddress? open = OpenPublicAddress;
        string missing = !file.AllowOtherPlayers || open != null ? "" : PublicAddressMissing();
        string key = file.HttpPort + "|" + file.AllowOtherPlayers + "|" + open + "|" + missing + "|" +
                     string.Join(",", networks.Select(n => n.Kind + "=" + n.Address));
        if (key == shownAddresses) return;
        shownAddresses = key;

        var found = new List<(string Kind, string Address)>();
        if (file.AllowOtherPlayers)
        {
            if (open != null) found.Add((L.T("Internet"), WithPort(file, open)));
            foreach (LocalNetwork network in networks)
                if (!network.Address.Equals(open)) found.Add((network.Kind, WithPort(file, network.Address)));
        }

        addresses.SuspendLayout();
        foreach (Control old in addresses.Controls.Cast<Control>().ToList()) old.Dispose();
        addresses.Controls.Clear();
        for (int i = 0; i < found.Count; i++)
        {
            string address = found[i].Address;
            addresses.Controls.Add(new AddressTile(found[i].Kind, address, i == 0, CopyButton(L.T("Copy"), () => address)));
        }
        if (!file.AllowOtherPlayers) addresses.Controls.Add(Ui.Note(L.T("none: only this PC can join")));
        else if (networks.Count == 0 && open == null) addresses.Controls.Add(Ui.Note(L.T("no network found on this PC")));
        if (missing.Length > 0) addresses.Controls.Add(new AddressTile(L.T("Internet"), missing, false, null));
        addresses.ResumeLayout(true);
        addresses.Parent?.PerformLayout();

        mainAddress = found.Count > 0 ? found[0].Address : "";
        string kind = found.Count > 0 ? found[0].Kind : "";
        joinCard.SetPeek(kind.Length == 0 ? kind : char.ToUpper(kind[0]) + kind.Substring(1), mainAddress);
    }

    // The pill of the title row: how far the server can be reached from, or what stands in the way.
    private void RefreshSummary(ServerNetworkFile file, bool anyNetwork)
    {
        (string text, TextRole role) =
            !file.AllowOtherPlayers ? (L.T("Only this PC"), TextRole.Warn)
            : firewallAllowed == false ? (L.T("The firewall may block players"), TextRole.Warn)
            : OpenPublicAddress != null ? (L.T("Open to the internet"), TextRole.Good)
            : !anyNetwork ? (L.T("No network found"), TextRole.Warn)
            : testingInternet ? (L.T("Testing the ports..."), TextRole.Muted)
            : (L.T("Local network and VPN"), TextRole.Good);
        joinCard.SetStatus(text, role);
    }

    private static string WithPort(ServerNetworkFile file, IPAddress ip) =>
        file.HttpPort == ServerNetworkFile.DefaultHttpPort ? ip.ToString() : ip + ":" + file.HttpPort;

    // A copy button that says it worked for a moment: copying shows nothing by itself.
    private ThemedButton CopyButton(string copy, Func<string> what)
    {
        string copied = L.T("Copied ✓");
        ThemedButton button = Ui.Button(copy);
        // As wide as the longer of its two texts, so nothing moves when it changes.
        Size normal = button.GetPreferredSize(Size.Empty);
        button.Text = copied;
        Size done = button.GetPreferredSize(Size.Empty);
        button.Text = copy;
        button.AutoSize = false;
        button.Size = new Size(Math.Max(normal.Width, done.Width), normal.Height);
        button.Click += async (_, _) =>
        {
            if (!CopyText(what())) return;
            button.Text = copied;
            await Task.Delay(1400);
            if (!button.IsDisposed) button.Text = copy;
        };
        return button;
    }

    private bool CopyText(string text)
    {
        if (text.Length == 0) return false;
        try
        {
            Clipboard.SetText(text);
            context.ServerNotice(L.F("copied: {0}", text));
            return true;
        }
        catch (Exception e)
        {
            Ui.ShowError(FindForm(), L.F("Could not copy: {0}", e.Message));
            return false;
        }
    }

    private async Task CheckFirewallAsync()
    {
        if (checkingFirewall) return;
        checkingFirewall = true;
        firewallRow.Set(RowState.Busy, L.T("checking..."), TextRole.Muted);
        bool? exists = await Task.Run(() => FirewallRule.Exists());
        checkingFirewall = false;
        if (IsDisposed) return;
        firewallAllowed = exists;
        // Only the rule that is missing asks for attention: the button stands out then.
        firewallButton.Kind = exists == false ? ButtonKind.Primary : ButtonKind.Normal;
        firewallButton.Text = exists == true ? L.T("Create the rule again") : L.T("Allow in the Windows Firewall");
        if (exists == true) firewallRow.Set(RowState.Ok, L.T("the server is allowed on every network"), TextRole.Muted);
        else if (exists == false) firewallRow.Set(RowState.Warn, L.T("no rule yet: Windows may block players of other PCs (above all on VPNs)"), TextRole.Warn);
        else firewallRow.Set(RowState.Unknown, L.T("could not check the firewall"), TextRole.Muted);
        firewallRow.Refit();
        RefreshState();
    }

    // A second click while Windows asks for permission does nothing. The button is not disabled: that would move the focus,
    // and the page would scroll after it.
    private async Task AddFirewallRuleAsync()
    {
        if (addingRule) return;
        addingRule = true;
        try
        {
            string? error = await Task.Run(() => FirewallRule.Add());
            if (error == null) context.ServerNotice(L.F("firewall: rule \"{0}\" created for {1}", FirewallRule.RuleName, LauncherPaths.ServerExe));
            else if (error.Length == 0) context.ServerNotice(L.T("firewall: the administrator permission was not given; nothing changed"));
            else Ui.ShowError(FindForm(), L.F("Could not create the firewall rule: {0}", error));
        }
        finally
        {
            addingRule = false;
        }
        await CheckFirewallAsync();
    }
}
