namespace SteambirdsShared;

// The default server\network.json (the reader skips the comments): the file the server writes when there is none, and the keys, with
// their comments, that NetworkFileKeys adds to an older file. Compiled into the server (Server\Network\ServerNetworkSettings.cs) and the
// launcher (Launcher\UI\NetworkPage.cs). A new key of network.json goes here, with its comment, where it should stand in the file.
public static class NetworkFileDefaults
{
    public const string FileName = "network.json";

    public const string Text =
@"// Network settings of the server. Ports and allowOtherPlayers only change when the server restarts.
{
  // Name shown in the server lists of the launchers.
  ""serverName"": ""Steambirds server"",

  // true: players of other PCs (local network, Radmin, Hamachi, internet) can join. false: only this PC.
  ""allowOtherPlayers"": true,

  // true: answers the ""find servers"" of the launchers on the local network and on VPNs.
  ""showInServerSearch"": true,

  // Players at the same time.
  ""maxPlayers"": 16,

  // Several Nexus: how many Nexus this server runs (1 to 8). Each extra one has its own UDP port and its own crowd: the players see
  // the list in the game's options menu (Teleport to other Nexus). Changes when the server restarts.
  ""nexusCount"": 1,

  // First UDP port of the extra Nexus (Nexus 2 uses it, Nexus 3 the next one...). Forward these ports in the router too.
  ""extraNexusPort"": 1121,

  // Players at the same time in each Nexus (0 = no limit besides maxPlayers). Only matters with more than one Nexus.
  ""maxPlayersPerNexus"": 0,

  // Friends: how many players over the limit of a Nexus may still come in by using Join Server on a friend or a flockmate who is in it
  // (-1 = always, the game's own rule; 0 = the limit is firm for everybody; a number = that many over). Only matters with more than one Nexus.
  ""nexusFriendJoinExtra"": -1,

  // true: players shoot and use their skills in the Nexus, and the other players there see it (needs Steambirds Quieter 1.33.0).
  // false: the Nexus is peaceful, as in the original game. A player's game reads it when it arrives at the Nexus.
  ""nexusCombat"": false,

  // Who can use the chat commands (/xp, /dungeon, /items...): ""host"" (only the game of this PC), ""everyone"" or ""none"".
  // The player commands (/leave, /players, /redeem, /stall, /friends, /addfriend, /events) always work.
  ""chatCommands"": ""host"",

  // Extra chat message for every player who arrives at the Nexus (empty = none).
  ""welcomeMessage"": """",

  // true: a new Steam player registers in the game (name, e-mail, password);
  // accounts that already exist keep logging in through Steam. false: one account per Steam ID.
  // A game opened without Steam always uses username and password, either way.
  ""passwordLogin"": false,

  // TCP port of the login (the launcher opens the game with OZY_URL=http://<ip>:<httpPort>/ozy).
  ""httpPort"": 6443,

  // UDP ports of the Nexus, the tutorial, the dungeons, the open world and the Combat Sim.
  ""nexusPort"": 1111,
  ""tutorialPort"": 1112,
  ""dungeonPort"": 1113,
  ""worldPort"": 1114,
  ""combatSimPort"": 1115,

  // UDP port of the server search of the launchers (they search on 6444 unless set otherwise).
  ""searchPort"": 6444
}
";
}
