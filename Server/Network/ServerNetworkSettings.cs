using SteambirdsShared;
using System.Text.Json;
using System.Text.Json.Serialization;

// Network settings of the server (network.json, next to progression.json): name, who can join, ports and the server
// search of the launchers. The launcher edits this file in Server > Network and multiplayer.
// Ports only change when the server restarts; the rest is reloaded by itself.
public sealed class ServerNetworkSettings
{
    // Name shown in the server lists of the launchers.
    public string ServerName { get; set; } = "Steambirds server";

    // true: players of other PCs (local network, Radmin, Hamachi, internet) can join. false: only this PC.
    public bool AllowOtherPlayers { get; set; } = true;

    // true: answers the "find servers" of the launchers on the local network and on VPNs.
    public bool ShowInServerSearch { get; set; } = true;

    // Players at the same time (accounts online). Whoever comes when it is full gets "server full".
    public int MaxPlayers { get; set; } = 16;

    // Several Nexus (Network\NexusRooms.cs): how many Nexus this server runs (1 to 8). Each extra one is one more UDP server with its
    // own port and its own crowd; the game's options menu lists them ("Teleport to other Nexus"). Changes when the server restarts.
    public int NexusCount { get; set; } = 1;

    // First UDP port of the extra Nexus (Nexus 2 uses it, Nexus 3 the next one...). Changes when the server restarts.
    public int ExtraNexusPort { get; set; } = NetworkPorts.DefaultExtraNexus;

    // Players at the same time in each Nexus (0 = no limit besides "maxPlayers"). Only matters with more than one Nexus.
    public int MaxPlayersPerNexus { get; set; }

    // Friends (Network\NexusRooms.cs): how many players over the limit of a Nexus may still come in by Join Server on a friend or a flockmate
    // who is in it. -1 = always (the game's own rule, the default), 0 = the limit is firm, a number = that many over. Several Nexus only.
    public int NexusFriendJoinExtra { get; set; } = SteambirdsShared.FriendJoinRule.Always;

    // Nexus combat (Network\NexusCombat.cs): true = in the Nexus the players shoot and use every skill (secondary weapon, maneuvers,
    // clouds, turrets and mines) and the other players of that Nexus see it. false = the original game: the Nexus is peaceful.
    // The game of whoever shoots needs Steambirds Quieter 1.33.0 (the client itself refuses those actions in the Nexus). Read again
    // by itself; a player's game asks for it when it arrives at the Nexus and every 30 seconds there.
    public bool NexusCombat { get; set; }

    // Who can use the chat commands (/xp, /dungeon, /items...): "host" (only the game of this PC, the default), "everyone"
    // or "none". The player commands (ServerNetworkSettingsFile.IsPlayerCommand, and /players) always work.
    public string ChatCommands { get; set; } = "host";

    // Extra chat message for every player who arrives at the Nexus (empty = none).
    public string WelcomeMessage { get; set; } = "";

    // true: a new Steam player registers in the game (name, e-mail, password); accounts that already exist keep logging in
    // through Steam. false: one account per Steam ID (the default). A game opened without Steam always uses username and
    // password, either way (Network/AccountLogins.cs, Quieter plugin).
    public bool PasswordLogin { get; set; }

    // TCP port of the login (OZY_URL = http://<ip>:<httpPort>/ozy).
    public int HttpPort { get; set; } = NetworkPorts.DefaultHttp;

    // UDP ports of the game servers.
    public int NexusPort { get; set; } = NetworkPorts.DefaultNexus;
    public int TutorialPort { get; set; } = NetworkPorts.DefaultTutorial;
    public int DungeonPort { get; set; } = NetworkPorts.DefaultDungeon;
    public int WorldPort { get; set; } = NetworkPorts.DefaultWorld;
    public int CombatSimPort { get; set; } = NetworkPorts.DefaultCombatSim;

    // UDP port that answers the server search of the launchers. Launchers search on 6444 unless set otherwise.
    public int SearchPort { get; set; } = NetworkPorts.DefaultSearch;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownKeys { get; set; }
}

// Ports the server uses in this run (read once at startup: changing network.json needs a restart).
public sealed class NetworkPorts
{
    public const int DefaultHttp = 6443;
    public const int DefaultNexus = 1111;
    public const int DefaultTutorial = 1112;
    public const int DefaultDungeon = 1113;
    public const int DefaultWorld = 1114;
    public const int DefaultCombatSim = 1115;
    public const int DefaultExtraNexus = 1121;
    public const int DefaultSearch = 6444;

    public int Http { get; init; } = DefaultHttp;
    public int Nexus { get; init; } = DefaultNexus;

    // Several Nexus: how many run in this session and the first UDP port of the extra ones (Nexus 2 = ExtraNexus, Nexus 3 = +1...).
    public int NexusCount { get; init; } = 1;
    public int ExtraNexus { get; init; } = DefaultExtraNexus;
    public int Tutorial { get; init; } = DefaultTutorial;
    public int Dungeon { get; init; } = DefaultDungeon;
    public int World { get; init; } = DefaultWorld;
    public int CombatSim { get; init; } = DefaultCombatSim;
    public int Search { get; init; } = DefaultSearch;

    // UDP port of Nexus "index" (0 = the first one).
    public int NexusPortOf(int index) => index <= 0 ? Nexus : ExtraNexus + index - 1;

    public override string ToString() =>
        "HTTP " + Http + " (TCP), Nexus " + Nexus + (NexusCount > 1 ? " (+" + (NexusCount - 1) + " more from " + ExtraNexus + ")" : "") +
        ", tutorial " + Tutorial + ", dungeon " + Dungeon + ", world " + World + ", combat sim " + CombatSim + ", search " + Search + " (UDP)";
}

public static class ServerNetworkSettingsFile
{
    public const string FileName = "network.json";

    private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static readonly object gate = new object();
    private static ServerNetworkSettings current = new ServerNetworkSettings();
    private static DateTime readAt = DateTime.MinValue;
    private static DateTime nextCheck = DateTime.MinValue;
    private static Action<string, string> log = (_, _) => { };

    public static string FilePath => Path.Combine(Directory.GetCurrentDirectory(), FileName);

    // Names this run of the server in GET /revive/info and in the answers to the router port test (Shared\Network\PortProbe.cs).
    public static string InstanceId { get; } = Guid.NewGuid().ToString("N").Substring(0, 16);

    // Ports of this run (Start fills them).
    public static NetworkPorts Ports { get; private set; } = new NetworkPorts();

    // true when the HTTP and UDP servers accept other PCs in this run (read at startup, like the ports).
    public static bool OpenToOtherPcs { get; private set; } = true;

    // Current settings. The file is checked again at most once per second (name, players, commands, message).
    public static ServerNetworkSettings Current
    {
        get
        {
            lock (gate)
            {
                if (DateTime.UtcNow >= nextCheck)
                {
                    nextCheck = DateTime.UtcNow.AddSeconds(1);
                    ReloadIfChanged(false);
                }
                return current;
            }
        }
    }

    // Map test mode (MapTest): the ports are given, only this PC, and network.json is not read.
    private static bool fixedForTest;

    public static void StartForMapTest(NetworkPorts ports, Action<string, string> log)
    {
        lock (gate)
        {
            fixedForTest = true;
            ServerNetworkSettingsFile.log = log;
            Ports = ports;
            OpenToOtherPcs = false;
            current = new ServerNetworkSettings
            {
                ServerName = "Map test",
                AllowOtherPlayers = false,
                ShowInServerSearch = false,
                MaxPlayers = 4,
                ChatCommands = "everyone",
                HttpPort = ports.Http, NexusPort = ports.Nexus, TutorialPort = ports.Tutorial,
                DungeonPort = ports.Dungeon, WorldPort = ports.World, CombatSimPort = ports.CombatSim, SearchPort = ports.Search
            };
            log("NETWORK", "map test: " + Ports + "; only this PC");
        }
    }

    // Reads (or creates) network.json and fixes the ports of this run.
    public static void Start(Action<string, string> log)
    {
        lock (gate)
        {
            ServerNetworkSettingsFile.log = log;
            if (!File.Exists(FilePath))
            {
                try
                {
                    File.WriteAllText(FilePath, NetworkFileDefaults.Text);
                    log("NETWORK", FilePath + " created with the default values");
                }
                catch (Exception e)
                {
                    log("NETWORK", "could not create " + FilePath + ": " + e.Message);
                }
            }
            else
            {
                // An older file gets the keys this version reads and it lacks, with their default values, so the launcher shows them.
                NetworkFileKeys.AddMissing(FilePath, NetworkFileDefaults.Text, log);
            }
            ReloadIfChanged(true);

            ServerNetworkSettings s = current;
            int http = ValidPort(s.HttpPort, NetworkPorts.DefaultHttp, "httpPort");
            int nexus = ValidPort(s.NexusPort, NetworkPorts.DefaultNexus, "nexusPort");
            int tutorial = ValidPort(s.TutorialPort, NetworkPorts.DefaultTutorial, "tutorialPort");
            int dungeon = ValidPort(s.DungeonPort, NetworkPorts.DefaultDungeon, "dungeonPort");
            int world = ValidPort(s.WorldPort, NetworkPorts.DefaultWorld, "worldPort");
            int combatSim = ValidPort(s.CombatSimPort, NetworkPorts.DefaultCombatSim, "combatSimPort");
            int search = ValidPort(s.SearchPort, NetworkPorts.DefaultSearch, "searchPort");

            // The UDP game ports and the search port must be different (TCP and UDP can share a number).
            // A port another one already holds falls back to its own default when that is free (an older network.json had the Combat Sim
            // on the dungeon port): only that port changes, the others stay as the host wrote them.
            var heldPorts = new HashSet<int>();
            nexus = FreeUdpPort(nexus, NetworkPorts.DefaultNexus, heldPorts, "nexusPort", log);
            tutorial = FreeUdpPort(tutorial, NetworkPorts.DefaultTutorial, heldPorts, "tutorialPort", log);
            dungeon = FreeUdpPort(dungeon, NetworkPorts.DefaultDungeon, heldPorts, "dungeonPort", log);
            world = FreeUdpPort(world, NetworkPorts.DefaultWorld, heldPorts, "worldPort", log);
            combatSim = FreeUdpPort(combatSim, NetworkPorts.DefaultCombatSim, heldPorts, "combatSimPort", log);
            search = FreeUdpPort(search, NetworkPorts.DefaultSearch, heldPorts, "searchPort", log);

            var udp = new[] { nexus, tutorial, dungeon, world, combatSim, search };
            if (udp.Distinct().Count() != udp.Length)
            {
                log("NETWORK", "repeated UDP ports in " + FileName + " (nexus " + nexus + ", tutorial " + tutorial + ", dungeon " + dungeon +
                    ", world " + world + ", combat sim " + combatSim + ", search " + search + "): using the default ports 1111, 1112, 1113, 1114, 1115 and 6444");
                nexus = NetworkPorts.DefaultNexus;
                tutorial = NetworkPorts.DefaultTutorial;
                dungeon = NetworkPorts.DefaultDungeon;
                world = NetworkPorts.DefaultWorld;
                combatSim = NetworkPorts.DefaultCombatSim;
                search = NetworkPorts.DefaultSearch;
            }

            // Several Nexus: the extra ones take consecutive UDP ports that must not clash with the ports above.
            int nexusCount = Math.Clamp(s.NexusCount, 1, NexusRooms.MaxCount);
            if (nexusCount != s.NexusCount) log("NETWORK", "nexusCount = " + s.NexusCount + " is not between 1 and " + NexusRooms.MaxCount + ": using " + nexusCount);
            int extraNexus = ValidPort(s.ExtraNexusPort, NetworkPorts.DefaultExtraNexus, "extraNexusPort");
            if (nexusCount > 1)
            {
                var taken = new HashSet<int> { nexus, tutorial, dungeon, world, combatSim, search };
                if (!ExtraNexusPortsFit(extraNexus, nexusCount, taken))
                {
                    log("NETWORK", "the ports " + extraNexus + " to " + (extraNexus + nexusCount - 2) + " of the extra Nexus clash with another UDP port or pass 65535: using " +
                        NetworkPorts.DefaultExtraNexus + " onward");
                    extraNexus = NetworkPorts.DefaultExtraNexus;
                    if (!ExtraNexusPortsFit(extraNexus, nexusCount, taken))
                    {
                        log("NETWORK", "the default extra Nexus ports clash too: running one Nexus (change extraNexusPort in " + FileName + ")");
                        nexusCount = 1;
                    }
                }
            }

            Ports = new NetworkPorts
            {
                Http = http, Nexus = nexus, Tutorial = tutorial, Dungeon = dungeon, World = world, CombatSim = combatSim, Search = search,
                NexusCount = nexusCount, ExtraNexus = extraNexus
            };
            OpenToOtherPcs = s.AllowOtherPlayers;
            log("NETWORK", "server '" + s.ServerName + "': " + Ports + "; " +
                (OpenToOtherPcs ? "accepts players from other PCs" : "only this PC (allowOtherPlayers = false)") +
                ", up to " + Math.Max(1, s.MaxPlayers) + " player(s)" +
                (nexusCount > 1 ? " (" + (s.MaxPlayersPerNexus > 0 ? s.MaxPlayersPerNexus + " per Nexus" : "no limit per Nexus") + ")" : "") + ", " +
                (s.ShowInServerSearch ? "shows in the launchers' search" : "does not show in the search") +
                ", chat commands: " + NormalizedCommands(s.ChatCommands) +
                ", Nexus combat " + (s.NexusCombat ? "on" : "off"));
        }
    }

    // "everyone", "host" or "none" (anything else = "host", the default).
    public static string NormalizedCommands(string? value)
    {
        string v = (value ?? "").Trim().ToLowerInvariant();
        return v == "everyone" || v == "none" ? v : "host";
    }

    // Commands every player may always use, whatever "chatCommands" says: they are game features with their own switches
    // (redeem-codes.json, social.json), not cheats or host tools. /players is answered by the gate itself.
    private static readonly HashSet<string> PlayerCommands = new(StringComparer.OrdinalIgnoreCase)
        { "/leave", "/redeem", "/stall", "/friends", "/addfriend", "/events" };

    public static bool IsPlayerCommand(string command) => PlayerCommands.Contains(command);

    private static bool ExtraNexusPortsFit(int first, int nexusCount, HashSet<int> taken)
    {
        if (first + nexusCount - 2 > 65535) return false;
        for (int i = 0; i < nexusCount - 1; i++)
        {
            if (taken.Contains(first + i)) return false;
        }
        return true;
    }

    private static int ValidPort(int port, int fallback, string key)
    {
        if (port >= 1 && port <= 65535) return port;
        log("NETWORK", key + " = " + port + " is not a valid port (1 to 65535): using " + fallback);
        return fallback;
    }

    // The port itself while no earlier UDP port holds it, else the default of this one when that is free (it is then the one in use).
    private static int FreeUdpPort(int port, int fallback, HashSet<int> held, string key, Action<string, string> log)
    {
        if (held.Add(port)) return port;
        if (!held.Add(fallback))
        {
            // The default is held too: leave the clash to the check below, which puts every port back to its default.
            return port;
        }
        log("NETWORK", key + " = " + port + " is already another UDP port of this server: using " + fallback);
        return fallback;
    }

    private static void ReloadIfChanged(bool atStart)
    {
        try
        {
            if (fixedForTest || !File.Exists(FilePath)) return;
            DateTime modified = File.GetLastWriteTimeUtc(FilePath);
            if (modified == readAt) return;
            readAt = modified;

            ServerNetworkSettings? read = JsonSerializer.Deserialize<ServerNetworkSettings>(File.ReadAllText(FilePath), ReadOptions);
            if (read == null) return;
            read.ServerName = string.IsNullOrWhiteSpace(read.ServerName) ? "Steambirds server" : read.ServerName.Trim();
            if (read.ServerName.Length > 48) read.ServerName = read.ServerName.Substring(0, 48);
            read.WelcomeMessage ??= "";
            if (read.MaxPlayers < 1) read.MaxPlayers = 1;
            if (read.MaxPlayersPerNexus < 0) read.MaxPlayersPerNexus = 0;
            read.NexusFriendJoinExtra = SteambirdsShared.FriendJoinRule.Clamp(read.NexusFriendJoinExtra);

            bool portsChanged = !atStart && (read.HttpPort != Ports.Http || read.NexusPort != Ports.Nexus ||
                                             read.NexusCount != Ports.NexusCount || (read.NexusCount > 1 && read.ExtraNexusPort != Ports.ExtraNexus) ||
                                             read.TutorialPort != Ports.Tutorial || read.DungeonPort != Ports.Dungeon || read.WorldPort != Ports.World ||
                                             read.CombatSimPort != Ports.CombatSim ||
                                             read.SearchPort != Ports.Search || read.AllowOtherPlayers != OpenToOtherPcs);
            bool combatChanged = read.NexusCombat != current.NexusCombat;
            current = read;
            if (!atStart)
            {
                log("NETWORK", FilePath + " read again: name '" + read.ServerName + "', up to " + read.MaxPlayers + " player(s), commands " +
                    NormalizedCommands(read.ChatCommands) + (portsChanged ? " (ports and allowOtherPlayers only change when the server restarts)" : ""));
                if (combatChanged)
                    log("NETWORK", "Nexus combat " + (read.NexusCombat ? "on" : "off") + ": the games of the players see it when they arrive at the " +
                        "Nexus or within 30 seconds there; the server " + (read.NexusCombat ? "shows" : "no longer shows") + " their shots and skills to the others now");
            }
            if (read.UnknownKeys != null && read.UnknownKeys.Count > 0)
                log("NETWORK", "key(s) this version does not use in " + FileName + ": " + string.Join(", ", read.UnknownKeys.Keys));
        }
        catch (Exception e)
        {
            // A broken file keeps the last good settings.
            log("NETWORK", "error in " + FilePath + " (" + e.Message + "): keeping the previous configuration");
        }
    }
}
