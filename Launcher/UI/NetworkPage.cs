using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "Network and multiplayer" page of the Server tab:
//  - "How other players join" (NetworkPage.Join.cs, a card that folds): the addresses other players use to join this server
//    (one per network: local network, Radmin VPN, Hamachi..., and the public one once the router ports are open), the Windows
//    Firewall rule for the server (other PCs are blocked without it on "public" networks, like most VPNs) and the test of the
//    router ports (NetworkPage.Internet.cs);
//  - the settings of server\network.json: name, who can join, max players, the Nexus (how many, Nexus combat), chat commands, welcome
//    message and ports.
internal sealed partial class NetworkPage : UserControl
{
    private readonly LauncherContext context;
    private readonly System.Windows.Forms.Timer refreshTimer;

    public NetworkPage(LauncherContext context)
    {
        this.context = context;
        ToolTip tip = context.ToolTip;

        // ------------------------------------------------------------ how to join
        FoldCard join = BuildJoinCard();

        // ------------------------------------------------------------ network.json
        // Which keys change when: the name, the player limits, the commands and the message are read again by the server by itself;
        // "players of other PCs", the Nexus count and the ports change when the server restarts.
        string[] whoJoins = { "serverName", "allowOtherPlayers", "showInServerSearch", "maxPlayers" };
        string[] nexus = { "nexusCount", "extraNexusPort", "maxPlayersPerNexus", "nexusFriendJoinExtra", "nexusCombat" };
        string[] chat = { "chatCommands", "welcomeMessage" };
        string[] ports = { "httpPort", "nexusPort", "tutorialPort", "dungeonPort", "worldPort", "combatSimPort", "searchPort" };
        string restartNote = L.T("This changes when the server restarts.");
        string rereadNote = L.T("The server reads this again by itself; \"players of other PCs\" changes when the server restarts.");

        // An older network.json lacks the keys added since (nexusCombat, nexusCount...), and this page only shows the keys the file has:
        // they are written into it now with their default values (Shared\Network\NetworkFileKeys.cs; the server does the same at startup).
        if (File.Exists(ServerNetworkFile.FilePath))
        {
            List<string> added = NetworkFileKeys.AddMissing(ServerNetworkFile.FilePath, NetworkFileDefaults.Text, null);
            if (added.Count > 0)
                context.ServerNotice(L.F("network.json: added the settings it lacked, with their default values: {0}", string.Join(", ", added)));
        }

        var settings = new SettingsPage(tip,
            L.T("Name, who can join and ports of the server of this PC (network.json). The launcher of this PC opens the game on these ports by itself; players of other PCs type the login port (httpPort) after the IP when it is not 6443."),
            SettingsSection.Part(L.T("Who can join"), ServerNetworkFile.FileName, whoJoins, rereadNote),
            SettingsSection.Part(L.T("Nexus"), ServerNetworkFile.FileName, nexus,
                L.T("The number of Nexus and their ports change when the server restarts; Nexus combat when a player arrives at the Nexus (or within 30 seconds there).")),
            SettingsSection.Part(L.T("Chat"), ServerNetworkFile.FileName, chat, L.T("The server reads this again by itself.")),
            SettingsSection.Part(L.T("Ports"), ServerNetworkFile.FileName, ports, restartNote),
            SettingsSection.Rest(L.T("Other"), ServerNetworkFile.FileName, whoJoins.Concat(nexus).Concat(chat).Concat(ports), restartNote))
        {
            Dock = DockStyle.Fill
        };

        settings.AddAbove(join);
        Controls.Add(settings);

        refreshTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        // Only while the page is on screen: listing the network cards is not free.
        refreshTimer.Tick += (_, _) =>
        {
            if (Visible) RefreshState();
        };
        VisibleChanged += (_, _) =>
        {
            if (Visible) RefreshState();
        };
        refreshTimer.Start();
        RefreshState();
        _ = CheckFirewallAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refreshTimer.Stop();
            refreshTimer.Dispose();
            internetCancel.Cancel();
        }
        base.Dispose(disposing);
    }
}
