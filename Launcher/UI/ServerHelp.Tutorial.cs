namespace SteambirdsLauncher.UI;

// The help of the Server tab: the tutorial (first in the list) and the usual problems (last).
internal static partial class ServerHelp
{
    private static HelpTopic Tutorial() => new HelpTopic("Tutorial: host your first server",
        "In a few minutes this PC runs a server, you play on it, and friends can join you.",
        "> Press **Beside the launcher** at the top of this window to follow along. The buttons below show you where each thing is.",
        "## The Server tab",
        "{shot:buttons,state,nav}",
        "@ **Start server**, **Stop** and **Restart**, in the header of every page.",
        "@ The state of the server, and how many connections are open.",
        "@ The pages, grouped. **F1** opens the help of the page you are on.",
        "## 1. Start the server",
        "+ Press **Start server** ([show me](show:server/buttons)). The first start creates the config files.",
        "+ Wait until the state says **Running**. The [Console](show:server/console) shows what the server prints.",
        "## 2. Play on it",
        "+ On the [Client tab](show:client/list), the first row, **This PC**, is your server.",
        "+ Click it and press **PLAY**. With **Start the server of this PC with the game** ticked, PLAY starts the server for you.",
        "## 3. Let friends in",
        "{figure:net.join}",
        "+ On [Network and multiplayer](show:server/network.join), keep **Players of other PCs can join** on and press **Allow in the Windows Firewall**.",
        "+ Friends on the same network or VPN (Radmin VPN, Hamachi) see your server in their list. Others type your IP in **Connect by IP**.",
        "+ Over the internet, forward the ports in your router too ([Network and multiplayer](#network)).",
        "## 4. Make it yours",
        "% Star [Progression](#progression): XP, what a crash costs, classes.",
        "% Lightning [Enemies and difficulty](#enemies): how tough the enemies are.",
        "% Trash [Items and loot](#items) and [Store](#store): what drops and what it costs.",
        "% Pin [Maps and dungeons](#maps) and [Open world](#world): what is played on.",
        "> Change a value and press **Save**. Each field has a **?** with what it does, its default and whether it needs a restart.",
        "=> [Problems and answers](#troubleshooting)")
    {
        Id = "tutorial",
        Tutorial = true
    };

    private static HelpTopic Troubleshooting() => new HelpTopic("Problems and answers",
        "## The server does not start",
        "% Warning **Stopped (another server is running on this PC, outside the launcher)**: close that server, or just play on it.",
        "% Info The [Console](show:server/console) shows why it closed. **Write report now** puts everything in one file.",
        "## Friends cannot connect",
        "+ Is **Players of other PCs can join** on, and the [firewall allowed](show:server/network.join)?",
        "+ Are you on the same network or VPN, and is the VPN connected?",
        "+ Do they use the same game build? Their list shows **game build** when it differs.",
        "+ Over the internet, are the ports forwarded in the router?",
        "## A change does not show",
        "% Check Press **Save** on the page: nothing is written before.",
        "% Restart The ports and the number of Nexus need a restart; changes to the island apply to the next world; most others apply at once.",
        "## Accounts",
        "% Lock Stop the server before editing accounts.",
        "% People A player who \"lost\" their account probably logged in another way (another Steam account, or a username). Look in [Accounts](show:server/accounts).")
    {
        Id = "troubleshooting"
    };
}
