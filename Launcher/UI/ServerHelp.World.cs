namespace SteambirdsLauncher.UI;

// The help of the Server tab: the players, the world and the network pages.
internal static partial class ServerHelp
{
    // ------------------------------------------------------------------ Players

    private static HelpTopic AccountsPage() => new HelpTopic("Accounts",
        "Every player of this server: pilot, planes, items and money, saved on this PC in `server\\accounts`.",
        "{shot:accounts.actions,accounts.list,accounts.planes}",
        "@ Actions on the selected account, then on the list.",
        "@ The accounts. Double-click one to edit it.",
        "@ The planes of the selected account.",
        "% Warning **Stop the server** to edit or remove an account: a running server keeps accounts in memory and writes over the change.",
        "% Star **Edit account...**: pilot rank, planes, unlocks, finished dungeons, money, ingredients and portrait. A copy of the old files goes to `server\\_backup`.",
        "% Trash **Remove account** moves it to `server\\_backup`; the player gets a new one at their next visit.",
        "% Link **Export account...** and **Import account...** move a player to another server.",
        "% Info One account per player: the Steam account, or the username without Steam. Changing the player name keeps the account.",
        "=> [What new accounts start with](show:server/newaccounts)")
    {
        Id = "accounts"
    };

    private static HelpTopic NewAccountsPage() => new HelpTopic("New account defaults",
        "What a player gets on the first visit to this server.",
        "{shot:newaccounts.startingPilotLevel,newaccounts.startingUnlocks}",
        "@ The pilot rank a new account starts at.",
        "@ Plane classes and other unlocks given to every account.",
        "% People Accounts that already exist do not change, except **unlocks**: those are given to them too, at their next login.",
        "% Warning Unlocks are never taken back.",
        "% Folder The item ids for starting items are in `catalog\\item_catalog.md`.",
        "=> [Edit an existing account](#accounts)")
    {
        Id = "newaccounts"
    };

    private static HelpTopic SocialPage() => new HelpTopic("Social",
        "Friends, flocks, trading, sale stalls, chat and squads (`social.json`). The server reads it again while it runs.",
        "## Flocks",
        "{shot:social.flocks}",
        "@ The flocks of this server: click one to see its members.",
        "% Info The list comes from `flocks.json`; change that file only with the server stopped.",
        "## Settings",
        "% Heart **Friends** and **Flocks**: how many, and the XP bonus for flying near flockmates.",
        "% Star **Trading and sale stalls**: safe trade, trade tokens and stalls.",
        "{figure:trade.tokens}",
        "{figure:stall.radius}",
        "% People **Squads**: who is grouped, and squad power levels.",
        "{figure:squads.group}",
        "{figure:squads.power}",
        "% Globe **Chat** speed limit, and **Teleport and Join Server**.",
        "=> [Show me the settings](show:server/social.settings)")
    {
        Id = "social"
    };

    // ------------------------------------------------------------------ World

    private static HelpTopic MapsPage() => new HelpTopic("Maps and dungeons",
        "Which maps the server plays, which dungeons are open and when, and how runs work (`dungeons.json`).",
        "{shot:maps.toolbar,maps.nexusmaps,maps.table,maps.preview}",
        "@ Save, undo and the tools. The **?** here explains every column of the table.",
        "@ The maps of the Nexus and of the tutorial.",
        "@ One row per dungeon.",
        "@ The map of the selected row.",
        "## Change the map of a dungeon",
        "+ Select its row in the [table](show:server/maps.table).",
        "+ In **Map file / Rooms folder**, pick another map (your maps are in `server\\maps`).",
        "+ Check the [preview](show:server/maps.preview) and press **Save**: the next entry uses it.",
        "## The other tabs",
        "% Pin [Procedural](show:server/maps.procedural): the shape, gates and units of the dungeons built from rooms.",
        "% Clock [Dungeon settings](show:server/maps.settings): how players enter, the automatic exit, enemy fire rate, fog of war, modifiers.",
        "% People [Joining](show:server/maps.joining): how many pilots a run holds and who can join late.",
        "% Lightning [Difficulty](show:server/maps.difficulty): tougher enemies when more pilots are near.",
        "% Globe [Open world carriers](show:server/maps.carriers): when dungeon portals appear in the open world.")
    {
        Id = "maps"
    };

    private static HelpTopic WorldPage() => new HelpTopic("Open world",
        "The island where everybody flies together: its shape, its enemies, its events and its hints (`world.json`).",
        "{shot:world.actions,world.layers,world.picture,world.legend}",
        "@ Reroll the world, or spawn a dungeon carrier.",
        "@ What to draw on the map.",
        "@ The island and the players on it. Right click to spawn the boss of a biome, or a carrier, there.",
        "@ Legend, Enemies, World settings and Difficulty.",
        "## The island",
        "{figure:world.layouts}",
        "+ Open [World settings](show:server/world.rules) > **Map generation** and pick a layout and size.",
        "+ Press **Save**. With nobody in the open world the server builds it at once; otherwise when it is empty.",
        "{figure:world.edge}",
        "## Enemies",
        "{figure:world.radii}",
        "% Lightning [Enemies](show:server/world.spawns): how many, how far and how fast they come back.",
        "% Eye [Enemies of each biome](show:server/world.biomes): which units live where, their AI, amount and frequency. Press **Save lists**.",
        "## Events and hints",
        "{figure:world.island}",
        "{figure:world.event}",
        "% Clock [World settings](show:server/world.rules) also sets the island timer and the event bosses.",
        "% Info [Hints and events](show:server/world.hints): what the game shows when something happens (hints, speech bubbles, fireworks).")
    {
        Id = "world"
    };

    // ------------------------------------------------------------------ Connection

    private static HelpTopic NetworkPage() => new HelpTopic("Network and multiplayer",
        "The name of the server, who can join, chat and ports (`network.json`).",
        "{shot:network.join}",
        "@ Whether players of other PCs can join, the addresses to send them and the firewall.",
        "## Let other players in",
        "{figure:net.join}",
        "+ Turn **Players of other PCs can join** on.",
        "+ Press **Allow in the Windows Firewall** (Windows asks for administrator permission).",
        "+ Send a friend one of the **Addresses to share**. On the same network or VPN, the server also shows up in their list by itself.",
        "+ Over the internet, forward in your router: **TCP 6443** and **UDP 1111 to 1115** (and from 1121 for extra Nexus).",
        "% Check While the server runs, **Router ports** tries each port through your public IP. When they are open, that IP joins the addresses to share.",
        "% Info Click the title of **How other players join** to fold it: folded, it still shows the address to send, with its Copy button.",
        "## Several Nexus",
        "{figure:net.nexus}",
        "% Info Players choose in the options menu of the game: **Teleport to other Nexus**.",
        "## Chat and accounts",
        "% Lock **Who can use chat commands**: only your game, everyone or nobody. Player commands such as `/leave` and `/redeem` always work.",
        "% Plugin **Nexus combat** lets players shoot in the Nexus; they need the Quieter plugin.",
        "% Restart Some changes need a restart of the server: the **?** of each field says which.")
    {
        Id = "network"
    };
}
