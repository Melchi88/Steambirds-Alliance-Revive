using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of network.json.
internal static partial class SettingLabels
{
    private static void AddNetwork(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- network.json: who can join
        labels["serverName"] = new SettingInfo("Server name",
            "% Globe The name players see in the server list of their launcher.");
        labels["allowOtherPlayers"] = new SettingInfo("Players of other PCs can join",
            "{figure:net.join}\n" +
            "% Check **On:** players of the local network, a VPN (Radmin, Hamachi) or the internet can join.\n" +
            "% Lock **Off:** only the game of this PC.\n" +
            "> Then allow the server in the Windows Firewall (the button at the top of this page).");
        labels["showInServerSearch"] = new SettingInfo("Show up in the server search",
            "% Eye **On:** the server answers the search of the launchers on the local network and VPNs, so it appears in their list.\n" +
            "% Cross **Off:** players type its address in **Connect by IP**.");
        labels["maxPlayers"] = new SettingInfo("Maximum players",
            "% People Players at the same time, on the whole server. When it is full, the next one reads \"server full\".");

        // ---------------------------------------------------------------- Nexus
        labels["nexusCount"] = new SettingInfo("Number of Nexus",
            "The Nexus is Rebel City, where players meet. Running more than one splits the crowd.\n" +
            "{figure:net.nexus}\n" +
            "% Info 1 to 8. Players choose in the game: options menu, **Teleport to other Nexus**.\n" +
            "% Warning Each extra Nexus uses one more UDP port ([first one](show:server/network.extraNexusPort)): forward them in the router too.");
        labels["extraNexusPort"] = new SettingInfo("First port of the extra Nexus (UDP)",
            "Nexus 2 listens on this UDP port, Nexus 3 on the next one, and so on.\n" +
            "% Link Only used with [more than one Nexus](show:server/network.nexusCount). On the internet, forward them in the router.");
        labels["maxPlayersPerNexus"] = new SettingInfo("Maximum players per Nexus",
            "% People Players at the same time in **each** Nexus. **0** = no limit besides the [maximum players](show:server/network.maxPlayers).\n" +
            "% Info Only matters with more than one Nexus.");
        labels["nexusFriendJoinExtra"] = new SettingInfo("Players over the limit for friend joins",
            "Lets a player into a full Nexus through **Join Server** on a friend or flockmate who is there.\n" +
            "% Info **-1** = always (the game's rule). **0** = the limit is firm. **3** = up to 3 over it.\n" +
            "% Warning The limit of the whole server still applies to a player who is not online yet.",
            ValueNote: "always (the game's rule)");
        labels["nexusCombat"] = new SettingInfo("Nexus combat",
            "% Cross **Off:** the Nexus is peaceful, as in the original game.\n" +
            "% Play **On:** players shoot and use every skill there (weapons, maneuvers, clouds, turrets, mines) and others see it. **No damage** between players.\n" +
            "% Plugin Each player needs Steambirds Quieter 1.33.0 or newer to shoot there.");

        // ---------------------------------------------------------------- chat
        labels["chatCommands"] = new SettingInfo("Who can use chat commands",
            "Who may type commands such as /xp, /dungeon or /items in the game chat.\n" +
            "% Home **Only the game of this PC:** just you, the host.\n" +
            "% People **Everyone** can.\n" +
            "% Lock **Nobody** can.\n" +
            "% Info These always work for every player: /leave, /players, /redeem, /stall, /friends, /addfriend and /events.",
            new[] { "everyone", "host", "none" });
        labels["welcomeMessage"] = new SettingInfo("Welcome message",
            "% Star A chat message every player reads when they arrive at the Nexus. Empty = none.");
        labels["passwordLogin"] = new SettingInfo("Accounts with username and password",
            "% Check **On:** a new Steam player registers in the game (name, e-mail, password). Accounts that already exist keep logging in with Steam.\n" +
            "% Cross **Off:** one account per Steam account.\n" +
            "% Info A game opened without Steam always asks for a username and password (Quieter plugin), either way.");

        // ---------------------------------------------------------------- ports
        labels["httpPort"] = new SettingInfo("Login port (TCP)",
            "The door the launcher knocks on first, to log in.\n" +
            "% Globe Players of other PCs type it after the IP when it is not 6443: `26.10.20.30:7000`.\n" +
            "% Warning TCP (the other ports here are UDP).");
        labels["nexusPort"] = new SettingInfo("Nexus port (UDP)", "% Globe Rebel City. Forward it in the router to play over the internet.");
        labels["tutorialPort"] = new SettingInfo("Tutorial port (UDP)", "% Globe The Training Grounds. Forward it in the router to play over the internet.");
        labels["dungeonPort"] = new SettingInfo("Dungeon port (UDP)", "% Globe The dungeons. Forward it in the router to play over the internet.");
        labels["worldPort"] = new SettingInfo("Open world port (UDP)", "% Globe The open world. Forward it in the router to play over the internet.");
        labels["combatSimPort"] = new SettingInfo("Combat Sim port (UDP)", "% Globe The Combat Sim arenas. Forward it in the router to play over the internet.");
        labels["searchPort"] = new SettingInfo("Server search port (UDP)",
            "The port that answers the launchers looking for servers.\n" +
            "% Warning The launchers search on **6444** unless each player changed it in their Settings tab, so keep it unless you know why.");
    }
}
