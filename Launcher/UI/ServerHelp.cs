namespace SteambirdsLauncher.UI;

// The help of the Server tab (PLAY): the "Help (F1)" button of its header and F1, which opens the topic of the page on screen
// (ServerTab.Help.cs). A topic's id is the key of its page, so "#progression" and "show:server/progression" go together.
// The tutorial and the problems are in ServerHelp.Tutorial.cs, the game rules and the economy in ServerHelp.Rules.cs, the
// players, the world and the network in ServerHelp.World.cs. English texts: the window translates every paragraph with L.T.
internal static partial class ServerHelp
{
    public static readonly IReadOnlyList<HelpTopic> Topics = new[]
    {
        Tutorial(),
        ConsolePage(), ChatPage(), ReportsPage(), DeathsPage(),
        ProgressionPage(), EnemiesPage(), QuestsPage(),
        ItemsPage(), StorePage(), CraftingPage(), CodesPage(),
        AccountsPage(), NewAccountsPage(), SocialPage(),
        MapsPage(), WorldPage(),
        NetworkPage(),
        Troubleshooting()
    };

    // ------------------------------------------------------------------ Monitor

    private static HelpTopic ConsolePage() => new HelpTopic("Console",
        "What the server prints while it runs, and a way to run chat commands for the players without typing them in the game.",
        "{shot:console.log,console.commands,console.bar}",
        "@ The output of the server and of the game logs.",
        "@ Every chat command of the server. Click one to put it in the box below; its arguments are listed beside it.",
        "@ The command bar: who it runs for, the command, **Send**.",
        "## Reading the output",
        "% Eye **Show player actions (info)** adds every skill, shot and game message of the players. Off, you see warnings, errors and events (players joining and leaving, dungeons, portals, deaths).",
        "% Info **Filter** keeps only the lines with what you type. **Auto-scroll** follows the newest line.",
        "% Folder **Write report now** writes `logs\\server-report.txt`: the server output, the game logs, `account.json` and the text files of BepInEx. Send it with a problem report.",
        "## Running a command",
        "+ In **Run for**, pick the player: the game of this PC, one player online, or **All players online**.",
        "+ Type the command, for example `/xp 500`, or click it in the list.",
        "+ Press **Enter**. The answer goes to that player's chat and a `[CONSOLE]` line appears here.",
        "> The up and down arrows bring back the last commands. Commands run from here do not need chat permission.",
        "=> [Show me the command bar](show:server/console.bar)")
    {
        Id = "console"
    };

    private static HelpTopic ChatPage() => new HelpTopic("Chat",
        "What the players say, by map.",
        "{shot:chat.options,chat.maps,chat.messages}",
        "@ What to show, and the filter.",
        "@ The maps with their message counts. **All maps** shows everything together.",
        "@ The messages.",
        "% Eye Untick **Show whispers and flock chat** to see only what is said on the map: whispers (`/w`) and flock chat (`/f`) are private between players.",
        "% Info The list starts empty every time the server starts. Only the chat the server relays is listed: the tutorial is private to each player.",
        "{figure:chat.reach}",
        "~ How far a chat line travels is set on the Social and Open world pages.",
        "=> [Chat settings](show:server/social.settings)")
    {
        Id = "chat"
    };

    private static HelpTopic ReportsPage() => new HelpTopic("Abuse reports",
        "What players send with **Report** in the friend list of the game: cheating, chat abuse or something else.",
        "{shot:reports.actions,reports.list,reports.report}",
        "@ Open the file or its folder, copy a report, or show only one kind.",
        "@ The reports: when, who was reported, who reported and why.",
        "@ The whole text of the selected report.",
        "% Plugin The reports reach your server only when the player uses the Quieter plugin with **Abuse reports go to the host** on. Without the plugin the game sends them to its original developer.",
        "% Folder They are kept in `abuse-reports.txt` in the server folder.",
        "% Warning **(not verified)** means the server could not confirm which player sent the report.")
    {
        Id = "reports"
    };

    private static HelpTopic DeathsPage() => new HelpTopic("Deaths",
        "What happened when a plane was destroyed on this server: a GIF of the last seconds, and if you like, a post on Discord.",
        "## Death clips",
        "{shot:deaths.clips}",
        "% Heart Every player's game saves the last 7 seconds when their plane is destroyed. A player on another PC sends a copy to this server (the `death-clips` folder).",
        "% Plugin Those players need the Quieter plugin with **Record GIFs of the game** on. The limits (how many clips, how big) are in `death-clips.json`.",
        "% Info The clips of your own game are listed here too; delete those on [Client > GIFs](show:client/gifs).",
        "% Trash **Delete** (or the Delete key) sends the selected GIFs to the Recycle Bin.",
        "## Discord",
        "{shot:deaths.connect,deaths.posted}",
        "+ In Discord, open the settings of the channel (the gear) > Integrations > Webhooks > New Webhook, then **Copy Webhook URL**.",
        "+ Press **Paste** in **Connect a Discord channel**, then **Send a test message**: a message appears in the channel.",
        "+ Turn **Post every death to Discord** on, write the sentence in your own language and press **Save**.",
        "> The webhook address is a password: anyone who has it can post in your channel. It stays on this PC and is never part of a release or sent to players.",
        "=> [Show me the Discord tab](show:server/deaths.connect)")
    {
        Id = "deaths"
    };
}
