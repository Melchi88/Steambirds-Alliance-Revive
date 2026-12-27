namespace SteambirdsLauncher.UI;

// The help of the Client tab (PLAY): the "Help (F1)" button above the server list and F1, which opens the topic of the sub-tab
// on screen (ClientTab.Help.cs). The sub-tab topics have the ids "servers", "gifs", "plugin" and "console"; the cards of the
// first sub-tab have their own topics. English texts: the window translates every paragraph with L.T.
internal static class ClientHelp
{
    public static readonly IReadOnlyList<HelpTopic> Topics = new[]
    {
        new HelpTopic("Tutorial: play on a server",
            "From opening the launcher to flying with other players.",
            "> Press **Beside the launcher** at the top of this window to follow along. The buttons below show you where each thing is.",
            "## The Client tab",
            "{shot:list,pilot,game,plugin,playbar}",
            "@ The servers: this PC, the community server and the ones found around you.",
            "@ Your name.",
            "@ Whether the game is ready.",
            "@ The Quieter plugin.",
            "@ Where you join, and **PLAY**.",
            "## 1. Get the game",
            "+ Look at the [Game card](show:client/game): **Game** should show a build in green.",
            "+ If it says **Not found**, press **Download the game with Steam** and follow the steps of the window ([the game](#game)).",
            "## 2. Pick a server",
            "{figure:client.find}",
            "+ Click a row of [Servers](show:client/list). It turns bold: PLAY goes there.",
            "+ Not in the list? Type its address in [Connect by IP](show:client/ip).",
            "## 3. Play",
            "+ Type your name in [Pilot](show:client/pilot) (empty = your Steam name).",
            "+ Press [PLAY](show:client/playbar). It installs the Quieter plugin when needed, starts your server when you chose **This PC**, and opens the game.",
            "=> [Problems and answers](#troubleshooting) [Host your own server](server#tutorial)")
        {
            Id = "tutorial",
            Tutorial = true
        },

        new HelpTopic("Servers",
            "Where **PLAY** takes you.",
            "{shot:search,rows,ip}",
            "@ Search the local network and the VPNs again, or let it search every minute.",
            "@ The servers, with players, ping, network and status.",
            "@ Add a server by its address, or remove one you added.",
            "% Home **This PC** (your own server) and **the community server** are always listed.",
            "% Link Servers of your local network and of VPNs such as Radmin VPN and Hamachi show up by themselves.",
            "## The dot of each row",
            "% Check **Green**: the server answers.",
            "% Warning **Yellow**: full, made for another build of the game, or your own server starting or stopping.",
            "% Cross **Gray**: offline, or not checked yet.",
            "{figure:client.find}",
            "## Connect by IP",
            "+ Type the IP of the server PC, plus `:port` when it is not 6443: `26.10.20.30` (Radmin), `25.1.2.3` (Hamachi), `192.168.0.15` (local network).",
            "+ Press **Connect**. The server stays in your list.",
            "> Click a row to choose it (it turns bold); double-click to play there at once.")
        {
            Id = "servers"
        },

        new HelpTopic("Your pilot",
            "Who the others see, and where your progress is kept.",
            "{shot:pilot}",
            "@ Your name, and the Steam account you sign in with.",
            "% Info **Name**: what the other players see. Empty = your Steam name.",
            "% Lock Your account on each server is your **Steam account** (without Steam, the username you log in with): changing the name keeps your pilot and your planes.",
            "% People Each server keeps its own accounts: what you earn on one does not go to another. A host can move an account with export and import.")
        {
            Id = "pilot"
        },

        new HelpTopic("The game",
            "Whether this PC is ready to fly.",
            "{shot:game}",
            "@ The game, Steam, the folder and the language.",
            "% Check **Game** has to be the build the servers are made for: another build shows in yellow and the download is offered.",
            "% Folder **Folder**: Steam's own download is found by itself; **Change...** picks another one in Settings.",
            "% Play **Steam** has to be running to sign in with your Steam account. Closed, the game asks for a username and password (the Quieter plugin does that).",
            "% Globe **Language**: the language of the game, chosen in Settings.",
            "## Download the game",
            "+ Press **Download the game with Steam** (shown when the game is missing or another build).",
            "+ The window opens the Steam console with the download command ready to paste: **Ctrl+V**, then **Enter**.",
            "+ Keep the window open: it follows the download and moves on by itself.",
            "> Do not use the Install button of your Steam library: that version no longer has the game's content.")
        {
            Id = "game"
        },

        new HelpTopic("The Quieter plugin",
            "A small mod (BepInEx) that runs inside your own game.",
            "{shot:plugin}",
            "@ Its state, **Install** or **Update**, and **Configure**.",
            "% Play **PLAY** installs it, or updates it, by itself.",
            "% Shield It fixes bugs of the game: the numbers of the death window, class abilities and dropping cargo items.",
            "% Lock Login without Steam, with the game's username and password screen.",
            "% Heart The music of each place and storage shortcuts.",
            "% Eye What a server asks for: enemy size and tint, engine plumes, shooting in the Nexus and the pre-release planes.",
            "% Star GIFs of your deaths, and the island mission.",
            "% Stop The game no longer sends its errors and reports to the original developer.",
            "## Configure",
            "+ Press **Configure** ([show me](show:client/quieter)).",
            "+ Turn each fix on or off; **?** explains them. Changes apply at the next start of the game.",
            "> Without the plugin the game still opens and plays through Steam, with those bugs. A server does not need it.")
        {
            Id = "plugin"
        },

        new HelpTopic("GIFs",
            "The clips your game saved.",
            "{shot:gifs}",
            "@ Your GIFs: pick one to watch it.",
            "% Heart The plugin saves the last 7 seconds when your plane is destroyed, on any server.",
            "% Star The **Capture GIF** key of the game (Options > Controls) saves one whenever you like.",
            "% Plugin It needs **Record GIFs of the game** on in [Quieter](show:client/quieter).",
            "% Trash **Delete** sends a GIF to the Recycle Bin. A copy may stay on the server you played on, and on Discord if the host posts deaths.")
        {
            Id = "gifs"
        },

        new HelpTopic("Game logs",
            "What the game writes while it runs: the logs of the plugin (BepInEx\\LogOutput.log) and of the game (Player.log).",
            "{shot:console}",
            "@ The lines, as they are written.",
            "% Info **Filter** keeps only the lines with what you type.",
            "% Eye **Hide noise** leaves out lines that are known to be harmless.",
            "% Folder **Copy all** copies the lines, to send them with a problem report.")
        {
            Id = "console"
        },

        new HelpTopic("Problems and answers",
            "## The game does not start",
            "+ Is the game in the folder shown in the [Game card](show:client/game), and is it the right build?",
            "+ Is Steam open? Without it you sign in with a username and password, which needs the Quieter plugin.",
            "+ Look at the [game logs](show:client/console) for the reason.",
            "## A server does not show up",
            "+ Are you on the same network or VPN as its PC, and is the VPN connected?",
            "+ Type its address in [Connect by IP](show:client/ip).",
            "+ Ask the host to check **Players of other PCs can join** and the firewall.",
            "## I cannot log in",
            "% Lock A server may ask for a username and password: register on the game's screen the first time.",
            "% People A full server says **Server full**: try another one, or come back later.")
        {
            Id = "troubleshooting"
        }
    };
}
