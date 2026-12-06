using System.Runtime.CompilerServices;
using Lidgren.Network;

// The rest of the carrier missions' message chain, beside the list and the join of MissionTransport:
//
//   ClientMissionsChanged (12002, no data): "the list of missions is not the one you have". The client (GameClient.ClientMissionsChanged
//     -> OnAvailableMissionsChanged) asks for the list again, which is what keeps an open mission window right. The original server
//     sent it when a mission was added, filled or ended (missions config missionListUpdatePeriod, 10 s). Here the list is the open
//     dungeons of dungeons.json, so it changes when a dungeon opens (its "opensAt" passes), when the host turns one on or off, or
//     changes entryMode: the Nexus looks at it every missionListUpdatePeriod and tells its players when it differs.
//   The schedule: the "Upcoming" half of the list (MissionTransport.Upcoming), the dungeons that open later.
//   ClientMissionsPickFollowUpMission (12003, no data): the client shows "press the missions key to pick a follow-up mission" for
//     pickFollowUpTimeout (600 s, the config's); the key opens the same mission list (GameClient -> PlayerHud.OpenMissions). Sent to
//     every player of a dungeon when it is completed. While the banner is up the dungeon server answers the list and the join like the
//     Nexus does (FollowUpOpen), so the next run can be picked from the dungeon, before the exit carrier takes the player back.
//
// What is rebuilt: when they are sent; the game's own server code is not in the client. The `followUps` of the missions config (how many
// open-world missions follow a dungeon) have no counterpart here: there are no open-world missions in the list.
public static class MissionUpdates
{
    public const ushort MsgClientMissionsChanged = 12002;
    public const ushort MsgClientMissionsPickFollowUpMission = 12003;

    private static readonly object gate = new object();
    private static readonly Dictionary<NetServer, (string Signature, double Next)> watched = new Dictionary<NetServer, (string, double)>();
    private static readonly ConditionalWeakTable<NetConnection, object> followUps = new ConditionalWeakTable<NetConnection, object>();

    // Called by the UDP loop of the Nexus: when the list of missions changed, every connected player is told.
    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        if (!DungeonCatalog.MissionTransportEnabled && !Watching(server)) return;
        lock (gate)
        {
            if (watched.TryGetValue(server, out var state) && now < state.Next) return;
            float period = ConfigBinary.Loaded ? Math.Max(1f, ConfigBinary.Get("missions")["missionListUpdatePeriod"].AsFloat(10f)) : 10f;
            string signature = Signature();
            bool changed = watched.TryGetValue(server, out state) && state.Signature != signature;
            watched[server] = (signature, now + period);
            if (!changed) return;
        }
        int told = 0;
        foreach (NetConnection connection in server.Connections)
        {
            if (connection.Status != NetConnectionStatus.Connected) continue;
            NetOutgoingMessage m = server.CreateMessage();
            m.Write(MsgClientMissionsChanged);
            server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
            told++;
        }
        log("MISSION", "[nexus] the mission list changed: " + told + " player(s) told (ClientMissionsChanged)");
    }

    private static bool Watching(NetServer server)
    {
        lock (gate) return watched.ContainsKey(server);
    }

    // What the list and the schedule hold, as one text: a different text is a different list.
    private static string Signature()
    {
        var parts = new List<string>();
        foreach (MissionTransport.MissionRef m in MissionTransport.Available()) parts.Add("open:" + m.ConfigId);
        foreach (MissionTransport.MissionRef m in MissionTransport.Upcoming()) parts.Add("soon:" + m.ConfigId + "@" + m.StartUtc.Ticks);
        return DungeonCatalog.MissionTransportEnabled ? string.Join("|", parts) : "";
    }

    // The player's run is done: the client offers to pick the next mission. Does nothing when the host has no mission list.
    public static bool PickFollowUp(NetServer server, NetConnection connection, Action<string, string> log)
    {
        if (!DungeonCatalog.MissionTransportEnabled || connection.Status != NetConnectionStatus.Connected) return false;
        followUps.AddOrUpdate(connection, new object());
        NetOutgoingMessage m = server.CreateMessage();
        m.Write(MsgClientMissionsPickFollowUpMission);
        server.SendMessage(m, connection, NetDeliveryMethod.ReliableOrdered, 0);
        log("MISSION", "[dungeon] " + PlayerSessions.NameOf(connection) + ": follow-up mission offered (ClientMissionsPickFollowUpMission)");
        return true;
    }

    // Does this connection have the follow-up banner up (so the dungeon server may answer the mission list)?
    public static bool FollowUpOpen(NetConnection connection) => followUps.TryGetValue(connection, out _);

    // The player picked a mission: the banner is done.
    public static void Joined(NetConnection connection) => followUps.Remove(connection);
}
