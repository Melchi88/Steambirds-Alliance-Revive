using System.Diagnostics;
using System.Net;
using Lidgren.Network;

// Entry point of the server: shared state, startup order and the small helpers used by the other parts of `Program`.
// Parts: Program.Transfers.cs (server switches and plane spawn), Program.Messages.cs (client messages),
// Program.Udp.cs (UDP loop), Program.Http.cs (login and the launcher's server info).

public static partial class Program
{
    // Values copied from the client code
    private const string AppId = "Steambirds-394"; // CopperConfig: Name + "-" + Version
    private const string ProtocolVersion = "394";  // EntityHandler.gameProtocolVersion
    private const string BuildVersion = "201219.1413";
    private const ushort MsgServerSetSessionTicket = 28035; // 0x6D83
    private const ushort MsgServerSendMeToTutorial = 4060;  // 0x0FDC
    private const ushort MsgServerSetPlayerActiveQuest = 54190;   // string activeQuestId (World\WorldServer.Guidance.cs)
    private const ushort MsgServerSendMeToNexus = 28737;    // 0x7041: the player asked to go back to the Nexus
    private const ushort MsgServerSendMeToOtherNexus = 28738; // 0x7042: string procId, the Nexus picked in the options menu (Several Nexus)
    private const ushort MsgServerSendMeThroughPortal = 43982; // 0xABCE: int portalShortId
    private const ushort MsgSendMarkDungeonFinished = 60494;   // 0xEC4E: entered a dungeon exit portal
    private const ushort MsgSendResetDungeonFinished = 60495;  // 0xEC4F: /reset_tutorial
    private const ushort MsgServerRequestSpawnPlayerPlane = 4940;    // 0x134C: string characterId, bool isAtHangar, GeneralID
    private const ushort MsgServerRequestChangePlayerPlane = 15839;  // 0x3DDF: string characterId (swap in the hangar)
    private const ushort MsgSlashCommand = 29486;                    // List<string> pieces (chat command)
    private const byte RoleNexus = 0;              // ServerRole.Nexus
    private const byte RoleWorld = 1;              // ServerRole.World (the open world, terrain "Basic")
    private const byte RoleDungeon = 2;            // ServerRole.Dungeon
    private const byte RoleTutorial = 3;           // ServerRole.Tutorial
    private const byte RoleCombatSim = 4;          // ServerRole.CombatSim
    private const long HostIdNexus = 1;            // RegisteredHost.id of the Nexus (the same peerid of the account)
    private const long HostIdTutorial = 2;         // RegisteredHost.id of the tutorial
    private const long HostIdDungeon = 3;          // RegisteredHost.id of the dungeon server
    private const long HostIdWorld = 4;            // RegisteredHost.id of the open world server
    private const long HostIdCombatSim = 5;        // RegisteredHost.id of the Combat Sim server

    // Shared state of the running server. Everything here is assigned once in Main, before any thread starts.
    private static readonly object LogLock = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly string[] NexusTags = { "nexus" };   // the "nexus" tag shows the Nexus loading screen

    private static NetworkPorts Ports = null!;
    private static int HttpPort;       // OZY_URL=http://<ip>:6443/ozy
    private static int NexusPort;      // Nexus server (login, hangar, EULA)
    private static int TutorialPort;   // tutorial server
    private static int DungeonPort;    // dungeon server (maps\dungeon_*.json, list in dungeons.json)
    private static int WorldPort;      // open world server (terrain Basic, world.json)
    private static int CombatSimPort;  // Combat Sim server (ServerRole.CombatSim, terrain from the day's variant)

    // The server keeps its own addresses as 127.0.0.1; PlayerSessions.AddressFor swaps in the address that each player's game
    // used to reach it (LAN, Radmin, Hamachi, internet) when sending.
    private static IPEndPoint NexusAddress = null!;
    private static IPEndPoint DungeonAddress = null!;
    private static IPEndPoint WorldAddress = null!;
    private static IPEndPoint CombatSimAddress = null!;

    // Players who already got the buildings and the welcome message of the Nexus (Rebel City, Nexus). Every Nexus has its own
    // thread (Several Nexus), so the set is only used through the two methods below.
    private static readonly HashSet<long> WelcomedInNexus = new();
    private static bool MarkWelcomedInNexus(long peer) { lock (WelcomedInNexus) return WelcomedInNexus.Add(peer); }
    private static void ForgetWelcomedInNexus(long peer) { lock (WelcomedInNexus) WelcomedInNexus.Remove(peer); }


    public static void Main(string[] args)
    {
        // Data folder (--data <folder> or RECOMPLAUNCHER_DATA, SteambirdsShared.DataRoot): the server works in <data>\server, where it
        // reads and writes everything (accounts, game data, host settings, maps...), while the program files stay where they are.
        // Without one the server keeps using the folder it was started in, as before. The launcher already starts it in that folder.
        string? dataRoot = SteambirdsShared.DataRoot.Resolve(args, out string? dataError);
        if (dataError != null)
        {
            Console.Error.WriteLine("ERROR: " + dataError);
            Environment.ExitCode = 2;
            return;
        }
        args = SteambirdsShared.DataRoot.Without(args);
        if (dataRoot != null)
        {
            string dataServerFolder = SteambirdsShared.DataRoot.Server(dataRoot);
            Directory.CreateDirectory(dataServerFolder);
            Directory.SetCurrentDirectory(dataServerFolder);
        }

        // Release packages carry the host settings, maps, rooms, AI files and loot tables in defaults\: create the ones that do not exist
        // yet and bring the maps, AI, rooms and loot tables up to the release (SettingsDefaults). Without a defaults folder (the project tree) nothing happens.
        // The defaults\ folder is next to the program, which is not the working folder when a data folder is in use.
        var release = new SteambirdsShared.ReleaseContent.Changes();
        List<string> created = SteambirdsShared.SettingsDefaults.CopyMissing(Directory.GetCurrentDirectory(), AppContext.BaseDirectory, release);
        SteambirdsShared.DefaultUnitAi.UseFolder(Directory.GetCurrentDirectory());
        // Crowd resistance of the units (Settings > Units): read from the same file, a formula typed by hand with a mistake is reported.
        SteambirdsShared.UnitResistance.UseFolder(Directory.GetCurrentDirectory());
        SteambirdsShared.UnitResistance.Warn = message => Log("ENEMY", "[enemy] " + message);
        if (dataRoot != null) Log("DATA", "data folder: " + dataRoot);
        if (created.Count > 0)
            Log("SETTINGS", "created from " + SteambirdsShared.SettingsDefaults.FolderName + "\\: " + SteambirdsShared.SettingsDefaults.Describe(created));
        if (SteambirdsShared.SettingsDefaults.Describe(release) is { Length: > 0 } updated) Log("SETTINGS", updated);

        // One-shot run for the launcher's "Test loadout" window: writes the short item lists it offers and exits (no server).
        if (MapTestLoadout.HandleExportCommand(args, Log)) return;

        // One-shot run for Server > Open world: draws the world from world.json and exits. Does not write world-map.json.
        if (WorldPreview.Handle(args, Log)) return;

        // Map test mode (--test-map, started by the launcher's map editor): one map, this PC only, ports and accounts of its own.
        if (!MapTest.Start(args, Log))
        {
            Environment.ExitCode = 2;
            return;
        }

        // Network settings (network.json, Network\): server name, who can join and the ports of this run.
        if (MapTest.Active) ServerNetworkSettingsFile.StartForMapTest(MapTest.Ports, Log);
        else ServerNetworkSettingsFile.Start(Log);
        Ports = ServerNetworkSettingsFile.Ports;
        HttpPort = Ports.Http;
        NexusPort = Ports.Nexus;
        TutorialPort = Ports.Tutorial;
        DungeonPort = Ports.Dungeon;
        WorldPort = Ports.World;
        CombatSimPort = Ports.CombatSim;
        NexusRooms.Configure(Ports);

        // Accounts: one per player in accounts\<key>\ (account.json, inventory.json, acceptances.json), loaded at the login.
        Accounts.Load(Log);

        // Progression (Progression folder): reads the game's configBinary (XP tables, skills, unlocks, buffs)
        // and the host's progression.json.
        PilotProgression.Start(Log);

        // Items (Items folder): catalog of the configBinary, items.json and the loot tables (loot_tables folder).
        // Writes catalog\item_catalog.md when the game version changes. The inventories belong to each account.
        InventoryHandler.Start(Log);

        // Stores (Stores folder): the game's store config (configBinary), stores.json and what each account bought (accounts\<key>\store.json).
        StoreHandler.Start(Log);

        // Flight model of each class (planeName of the configBinary): walker and paladin fly in 8 directions and aim with the mouse,
        // olfaithful always flies forward... (Planes\PlayerPlaneTemplates.cs).
        PlayerPlaneTemplates.Load(Log);

        NexusAddress = new IPEndPoint(IPAddress.Loopback, NexusPort);
        DungeonAddress = new IPEndPoint(IPAddress.Loopback, DungeonPort);
        WorldAddress = new IPEndPoint(IPAddress.Loopback, WorldPort);
        CombatSimAddress = new IPEndPoint(IPAddress.Loopback, CombatSimPort);

        // The content root is the program's folder (appsettings.json is next to the exe), not the working folder: with a data folder
        // the working folder holds only the host's files.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        // allowOtherPlayers: listens on all the PC's networks (LAN, Radmin, Hamachi); otherwise, only on the PC itself.
        builder.WebHost.UseUrls(ServerNetworkSettingsFile.OpenToOtherPcs ? $"http://*:{HttpPort}" : $"http://localhost:{HttpPort}");
        var app = builder.Build();
        MapHttp(app);

        // Maps ("maps" folder): the Nexus's now, the tutorial's at its Start. Without them the server stops here with the reason.
        Nexus.Start(Log);

        // Tutorial script (default types and the exit portal's destination), then the unit catalog
        // (BepInEx\units_config.txt) and enemies.json: both are reread by themselves when they change.
        Tutorial.Start(NexusAddress, HostIdNexus, BuildVersion, NexusTags, Log);
        // Tutorial exit without the carrier (automatic exit and /leave): the first mission goes to the open world.
        Tutorial.ExitToNexus = (server, connection, reason) => LeaveTutorial(server, connection, reason);
        Enemies.Start(Log);

        // Dungeon server: dungeons.json (which dungeons, which map file, carriers in the Nexus) and the links
        // going (Nexus carrier and /dungeon) and coming back (exit carrier, /leave and automatic exit).
        DungeonServer.Start(DungeonAddress, HostIdDungeon, NexusAddress, HostIdNexus, BuildVersion, NexusTags, Log);
        DungeonServer.ReturnToNexus = (server, connection, reason) => SendToNexus(server, connection, reason);
        DungeonServer.SwitchToDungeon = (server, connection, type, reason) => SendToDungeon(server, connection, type, reason);

        // Open world (World folder): the map is built from world.json when the first player arrives; the links are the way
        // in (Nexus portal and /world), the carriers that lead to dungeons and the way back.
        WorldServer.Start(WorldAddress, HostIdWorld, BuildVersion, Log);
        WorldServer.SwitchToWorld = (server, connection, reason) => SendToWorld(server, connection, reason);
        WorldServer.SwitchToDungeon = (server, connection, type, reason) => SendToDungeon(server, connection, type, reason);
        WorldServer.ReturnToNexus = (server, connection, reason) => SendToNexus(server, connection, reason);
        FirstMission.GoToNexus = (server, connection, reason) => SendToNexus(server, connection, reason);

        // Social (Social folder): friends, flocks and the way to a friend (social.json, flocks.json, accounts\<key>\social.json).
        // "Join Server" switches between the Nexus and the open world with the same links.
        SocialHandler.Start(Log);
        SecureTrade.Start(Log);
        // Redeem codes (Codes folder): redeem-codes.json (the host's codes) and redeemed-codes.json (the uses).
        RedeemCodes.Start(Log);
        // Death clips (Admin\DeathClips.cs): death-clips.json and the death-clips folder with the GIF of every death and its stats.
        DeathClips.Start(Log);
        SocialHandler.SwitchToNexus = (server, connection, reason, nexus) => SendToNexus(server, connection, reason, nexus);
        SocialHandler.SwitchToWorld = (server, connection, reason) => SendToWorld(server, connection, reason);
        SocialHandler.SwitchToDungeon = (server, connection, type, reason) => SendToDungeon(server, connection, type, reason);

        // Combat Sim (CombatSim\): the Nexus menu's join, then a fifth UDP server for the arena.
        if (!MapTest.Active)
        {
            CombatSimServer.Start(Log);
            CombatSimServer.ProgramSwitch = (server, connection, terrain) => SendToCombatSim(server, connection, terrain);
            CombatSimServer.ReturnToNexus = (server, connection, reason) => SendToNexus(server, connection, reason);
        }

        // Commands typed in the server console (Admin\ConsoleCommands.cs).
        ConsoleCommands.Start(Log);

        // Map test mode: the Nexus (only the login passes through it) and the dungeon server; nothing else.
        StartUdp(NexusPort, RoleNexus);
        // Several Nexus: every extra one is one more UDP server with its own port and crowd (Network\NexusRooms.cs).
        if (!MapTest.Active)
        {
            for (int nexus = 1; nexus < NexusRooms.Count; nexus++) StartUdp(NexusRooms.Port(nexus), RoleNexus, nexus);
        }
        if (!MapTest.Active) StartUdp(TutorialPort, RoleTutorial);
        StartUdp(DungeonPort, RoleDungeon);
        if (!MapTest.Active) StartUdp(WorldPort, RoleWorld);
        if (!MapTest.Active) StartUdp(CombatSimPort, RoleCombatSim);

        // Server search of the launchers (local network and VPNs): answers on the UDP port searchPort.
        if (!MapTest.Active) LanDiscovery.Start(Ports.Search, ServerInfo, Log);

        if (ServerNetworkSettingsFile.OpenToOtherPcs)
        {
            List<IPAddress> addresses = PlayerSessions.LocalAddresses().Where(a => !IPAddress.IsLoopback(a)).ToList();
            Log("NETWORK", "other PCs join through: " + (addresses.Count == 0 ? "(no network found)" : string.Join(", ", addresses.Select(a => a + ":" + HttpPort))) +
                " (in the launcher: server list or Connect by IP)");
        }
        Log("HTTP", $"listening on http://{(ServerNetworkSettingsFile.OpenToOtherPcs ? "*" : "localhost")}:{HttpPort} (use OZY_URL=http://localhost:{HttpPort}/ozy)");
        app.Run();
    }


    static void Log(string tag, string text)
    {
        lock (LogLock) Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{tag}] {text}");
    }

    static string RoleName(byte role) => role == RoleNexus ? "nexus" : role == RoleDungeon ? DungeonServer.Role : role == RoleWorld ? WorldServer.Role : role == RoleCombatSim ? CombatSimServer.Role : "tutorial";

    // Chat message for every player of this UDP server, except "except".
    static void TellOthers(NetServer server, NetConnection? except, string text)
    {
        foreach (NetConnection other in server.Connections)
        {
            if (ReferenceEquals(other, except) || other.Status != NetConnectionStatus.Connected) continue;
            if (PlayerSessions.Of(other) == null) continue;
            WorldObjects.SendChat(server, other, text);
        }
    }
}
