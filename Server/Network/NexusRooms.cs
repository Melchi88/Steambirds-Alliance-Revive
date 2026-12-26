using System.Net;
using Lidgren.Network;

// Several Nexus on one host.
//
// The original game ran many Nexus processes and listed them in the "procs" of the login; the client shows them in the options menu
// ("Teleport to other Nexus") and switches with ServerSendMeToOtherNexus(procId). Here each extra Nexus is one more UDP server of this
// process with its own port, its own relay room (so players of different Nexus do not see each other) and its own player count.
// The client picks a Nexus only by the address it connects to (the hail carries nothing but the version), so the UDP server that
// accepts the connection is what says which Nexus the player is in.
//
// network.json: "nexusCount" (1 = the one Nexus the host always had), "extraNexusPort" (first UDP port of the extra Nexus, one more
// for each) and "maxPlayersPerNexus". Nexus 1 keeps its port ("nexusPort"), its procId "revive-1" and its relay room "nexus", so a
// host with one Nexus behaves exactly as before.
public static class NexusRooms
{
    public const int MaxCount = 8;

    // RegisteredHost.id of the extra Nexus: 0x100 + index (Nexus 1 keeps Program's HostIdNexus = 1).
    private const long FirstExtraHostId = 0x100;

    private static readonly object gate = new object();
    private static readonly Dictionary<NetServer, int> byServer = new Dictionary<NetServer, int>();
    private static int count = 1;
    private static int firstPort = NetworkPorts.DefaultNexus;
    private static int extraPort = NetworkPorts.DefaultExtraNexus;

    // Called once at startup with the ports of this run.
    public static void Configure(NetworkPorts ports)
    {
        lock (gate)
        {
            count = Math.Clamp(ports.NexusCount, 1, MaxCount);
            firstPort = ports.Nexus;
            extraPort = ports.ExtraNexus;
        }
    }

    public static int Count
    {
        get
        {
            lock (gate) return count;
        }
    }

    public static bool Several => Count > 1;

    // UDP port of Nexus "index" (0 = the first one).
    public static int Port(int index)
    {
        lock (gate) return index <= 0 ? firstPort : extraPort + index - 1;
    }

    // The server keeps its own endpoints as 127.0.0.1:<port>; PlayerSessions.AddressFor swaps in the address a player's game used.
    public static IPEndPoint Address(int index) => new IPEndPoint(IPAddress.Loopback, Port(index));

    public static string ProcId(int index) => "revive-" + (Math.Max(0, index) + 1);

    public static long HostId(int index) => index <= 0 ? 1 : FirstExtraHostId + index;

    // Relay room of the Nexus: "nexus" for the first one (as always), "nexus:2", "nexus:3"... for the others.
    public static string RoomKey(int index) => index <= 0 ? PlayerRelay.NexusRoom : PlayerRelay.NexusRoom + ":" + (index + 1);

    // Name in the client's Nexus list. A host with one Nexus keeps the server name.
    public static string Name(int index)
    {
        string server = ServerNetworkSettingsFile.Current.ServerName;
        return Count > 1 ? server + " - Nexus " + (Math.Max(0, index) + 1) : server;
    }

    // Short label for logs and chat: "Nexus 2" (or "the Nexus" when there is only one).
    public static string Label(int index) => Count > 1 ? "Nexus " + (Math.Max(0, index) + 1) : "the Nexus";

    // The Nexus whose procId this is (the client sends the procId of the one it picked), or -1.
    public static int IndexOfProcId(string? procId)
    {
        for (int i = 0; i < Count; i++)
        {
            if (string.Equals(ProcId(i), procId?.Trim(), StringComparison.Ordinal)) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ the UDP servers

    public static void Register(NetServer server, int index)
    {
        lock (gate) byServer[server] = Math.Max(0, index);
    }

    // The Nexus a UDP server is (0 for any other server).
    public static int IndexOf(NetServer server)
    {
        lock (gate) return byServer.TryGetValue(server, out int index) ? index : 0;
    }

    // ------------------------------------------------------------------ players

    // Players that can be in one Nexus at the same time: "maxPlayersPerNexus", or "maxPlayers" when that is 0.
    public static int Capacity
    {
        get
        {
            ServerNetworkSettings settings = ServerNetworkSettingsFile.Current;
            int cap = settings.MaxPlayersPerNexus > 0 ? settings.MaxPlayersPerNexus : settings.MaxPlayers;
            return Math.Max(1, cap);
        }
    }

    // Players in this Nexus right now. "except" is not counted (a player who is being sent here again).
    public static int PlayersIn(int index, Accounts.Account? except = null) =>
        PlayerRelay.CountInRoom(RoomKey(index), except?.Id);

    // Does this Nexus have a free place for the player? (With one Nexus the callers do not ask: "maxPlayers" is checked at the login, as always.)
    public static bool HasRoom(int index, Accounts.Account? except = null) => PlayersIn(index, except) < Capacity;

    // Friends: may one more pilot come in by Join Server on a friend or a flockmate who is in this Nexus? A full Nexus takes them as far as
    // network.json "nexusFriendJoinExtra" allows (-1 = always, the game's own rule; 0 = the limit is firm; N = that many over it).
    public static bool HasRoomForFriend(int index, Accounts.Account? except = null) =>
        SteambirdsShared.FriendJoinRule.Fits(PlayersIn(index, except) + 1, Capacity, ServerNetworkSettingsFile.Current.NexusFriendJoinExtra);

    // The accounts on their way to a friend in a Nexus, and which one (the request lasts two minutes and is used up at the login there).
    private static readonly Dictionary<string, (int Index, DateTime Until)> friendJoins = new Dictionary<string, (int, DateTime)>(StringComparer.Ordinal);
    private const double FriendJoinSeconds = 120.0;

    // SocialHandler.SendMeToPlayer: this account is on its way to a friend in this Nexus.
    public static void ExpectFriendJoin(string accountId, int index)
    {
        DateTime now = DateTime.UtcNow;
        lock (friendJoins)
        {
            foreach (string old in friendJoins.Where(p => p.Value.Until < now).Select(p => p.Key).ToList()) friendJoins.Remove(old);
            friendJoins[accountId] = (index, now.AddSeconds(FriendJoinSeconds));
        }
    }

    // True once, when this account was on its way to a friend in this Nexus (the request is used up, only the first login counts).
    public static bool TakeFriendJoin(Accounts.Account account, int index)
    {
        lock (friendJoins)
        {
            return friendJoins.Remove(account.IdText, out (int Index, DateTime Until) wanted) && wanted.Index == index && wanted.Until >= DateTime.UtcNow;
        }
    }

    // The first Nexus with a free place, or -1 when they are all full.
    public static int FirstWithRoom(Accounts.Account? except = null)
    {
        for (int i = 0; i < Count; i++)
        {
            if (HasRoom(i, except)) return i;
        }
        return -1;
    }

    // What the login "procs" shows for this Nexus. One Nexus: the whole server, as before.
    public static int PlayersShown(int index) => Count > 1 ? PlayersIn(index) : PlayerSessions.OnlineCount();
}
