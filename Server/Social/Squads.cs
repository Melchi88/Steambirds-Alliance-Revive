using Lidgren.Network;

// Squads (13500-13505): the group a player flies with in the open world and the dungeons.
//
// What is from the game: the messages and what the client does with them (GameClient.ClientSquadJoined / Left / Updated). The client
// keeps the squad's id, leader and member accounts, and with the squad config showNonSquadPlayersInRadar false (this build) it only draws
// the players of its squad on the radar and minimap outside the Nexus (IsAccountSquadVisible). Without a squad no other player is on the
// radar at all, which is what happened before this file. The config also says assignToSquadOnConnect true: a player is put in a squad
// when they connect.
//   ClientSquadJoined 13502 (id, leader account, the member accounts), ClientSquadLeft 13503 (id), ClientSquadUpdated 13504 (id, change
//   ADD_MEMBER / SET_LEADER / REMOVE_MEMBER, account), ServerSquadRequestToJoin 13500 (a unit's short id: "join the squad of that
//   player"), ServerSquadRequestToLeave 13501 (id).
// What is rebuilt: the original server grouped players by distance (aroundDistanceThreshold 30), by flock and by mission and kept a leader
// with timers (pickLeaderWhenGroupChanges...). Here every room of the relay (the open world, one dungeon instance) is one squad: the first
// player in is the leader, the next one in the room joins it, and when the leader goes the next in line takes over. A player can leave the
// squad (the client's leave button) and ask to join it again.
// Not sent: ClientSquadSetPowerLevel 13505 (the damage and armor factors that even out planes of different levels in a squad: the client then
// uses factor 1, nothing is nerfed or lifted).
public static class Squads
{
    public const ushort MsgServerSquadRequestToJoin = 13500;
    public const ushort MsgServerSquadRequestToLeave = 13501;
    public const ushort MsgClientSquadJoined = 13502;
    public const ushort MsgClientSquadLeft = 13503;
    public const ushort MsgClientSquadUpdated = 13504;

    private const byte AddMember = 0;      // SquadChange
    private const byte SetLeader = 1;
    private const byte RemoveMember = 2;

    private sealed class Member
    {
        public NetServer Server = null!;
        public NetConnection Connection = null!;
        public byte[] Account = new byte[16];
        public string Name = "";
        public string Room = "";
        public bool InSquad;            // false after "leave squad" (until the player asks to join again)
    }

    private sealed class Squad
    {
        public int Id;
        public byte[]? Leader;
        public readonly List<long> Order = new List<long>();     // peers in the squad, in the order they came in
    }

    private static readonly object gate = new object();
    private static readonly Dictionary<long, Member> members = new Dictionary<long, Member>();
    private static readonly Dictionary<string, Squad> squads = new Dictionary<string, Squad>(StringComparer.Ordinal);
    private static int nextId = 1;

    // A player of the open world or of a dungeon instance (the room of PlayerRelay) joined: they enter their room's squad.
    public static void Joined(NetServer server, NetConnection connection, string room, byte[] account, string name, Action<string, string> log)
    {
        lock (gate)
        {
            // The same client coming from another server (the world, a dungeon): it leaves the squad it had there first.
            if (members.TryGetValue(connection.RemoteUniqueIdentifier, out Member? before)) Leave(before, false, log);
            members[connection.RemoteUniqueIdentifier] = new Member
            {
                Server = server, Connection = connection, Account = (byte[])account.Clone(), Name = name, Room = room
            };
            Enter(members[connection.RemoteUniqueIdentifier], log);
        }
    }

    // The connection dropped or left for another server.
    public static void Left(NetConnection? connection, Action<string, string> log)
    {
        if (connection == null) return;
        lock (gate)
        {
            long peer = connection.RemoteUniqueIdentifier;
            if (!members.TryGetValue(peer, out Member? member) || member.Connection != connection) return;
            Leave(member, false, log);
            members.Remove(peer);
        }
    }

    // ServerSquadRequestToJoin / ServerSquadRequestToLeave. The message is positioned after the message id.
    public static bool Handle(NetIncomingMessage msg, ushort msgId, string role, Action<string, string> log)
    {
        if (msgId != MsgServerSquadRequestToJoin && msgId != MsgServerSquadRequestToLeave) return false;
        int value = msg.ReadInt32();
        lock (gate)
        {
            if (!members.TryGetValue(msg.SenderConnection.RemoteUniqueIdentifier, out Member? member))
            {
                log("SQUAD", "[" + role + "] " + PlayerSessions.NameOf(msg.SenderConnection) + ": squad request outside a squad room, ignored");
                return true;
            }
            if (msgId == MsgServerSquadRequestToJoin)
            {
                // Join the squad of the player whose unit it is: every player of the room is in the same one.
                if (member.InSquad) Refresh(member);
                else Enter(member, log);
                log("SQUAD", "[" + role + "] " + member.Name + " asked to join the squad of unit " + value);
            }
            else
            {
                if (squads.TryGetValue(member.Room, out Squad? squad) && squad.Id == value && member.InSquad) Leave(member, true, log);
                log("SQUAD", "[" + role + "] " + member.Name + " asked to leave squad " + value);
            }
        }
        return true;
    }

    // ------------------------------------------------------------------ the squad of a room (call inside the lock)

    private static void Enter(Member member, Action<string, string> log)
    {
        if (!squads.TryGetValue(member.Room, out Squad? squad))
        {
            squad = new Squad { Id = nextId++ };
            squads[member.Room] = squad;
        }
        long peer = member.Connection.RemoteUniqueIdentifier;
        if (!squad.Order.Contains(peer)) squad.Order.Add(peer);
        member.InSquad = true;
        if (squad.Leader == null) squad.Leader = member.Account;

        // The others learn about the newcomer, the newcomer gets the whole squad.
        foreach (long other in squad.Order)
        {
            if (other == peer || !members.TryGetValue(other, out Member? o)) continue;
            Send(o, m =>
            {
                m.Write(MsgClientSquadUpdated);
                m.Write(squad.Id);
                m.Write(AddMember);
                InventoryWire.WriteGeneralId(m, member.Account);
            });
        }
        Refresh(member);
        log("SQUAD", "[" + member.Room + "] " + member.Name + " is in squad " + squad.Id + " (" + squad.Order.Count + " player(s))");
    }

    // ClientSquadJoined to one player: the squad as it is now.
    private static void Refresh(Member member)
    {
        if (!squads.TryGetValue(member.Room, out Squad? squad)) return;
        List<Member> inSquad = squad.Order.Select(p => members.TryGetValue(p, out Member? m) ? m : null).Where(m => m != null).Select(m => m!).ToList();
        Send(member, m =>
        {
            m.Write(MsgClientSquadJoined);
            m.Write(squad.Id);
            InventoryWire.WriteGeneralId(m, squad.Leader ?? member.Account);
            m.WriteVariableUInt32((uint)inSquad.Count + 1u);        // HashSet serializer: count + 1 (0 = null)
            foreach (Member p in inSquad) InventoryWire.WriteGeneralId(m, p.Account);
        });
    }

    // The player leaves the squad: told themselves (tell = true: they asked, the client clears its squad) and the others.
    private static void Leave(Member member, bool tell, Action<string, string> log)
    {
        if (!member.InSquad || !squads.TryGetValue(member.Room, out Squad? squad)) return;
        long peer = member.Connection.RemoteUniqueIdentifier;
        squad.Order.Remove(peer);
        member.InSquad = false;
        if (tell) Send(member, m =>
        {
            m.Write(MsgClientSquadLeft);
            m.Write(squad.Id);
        });

        bool leaderLeft = squad.Leader != null && squad.Leader.SequenceEqual(member.Account);
        Member? next = null;
        if (leaderLeft)
        {
            foreach (long p in squad.Order)
            {
                if (members.TryGetValue(p, out Member? candidate)) { next = candidate; break; }
            }
            squad.Leader = next?.Account;
        }
        foreach (long p in squad.Order)
        {
            if (!members.TryGetValue(p, out Member? other)) continue;
            Send(other, m =>
            {
                m.Write(MsgClientSquadUpdated);
                m.Write(squad.Id);
                m.Write(RemoveMember);
                InventoryWire.WriteGeneralId(m, member.Account);
            });
            if (next != null) Send(other, m =>
            {
                m.Write(MsgClientSquadUpdated);
                m.Write(squad.Id);
                m.Write(SetLeader);
                InventoryWire.WriteGeneralId(m, next.Account);
            });
        }
        if (squad.Order.Count == 0) squads.Remove(member.Room);
        log("SQUAD", "[" + member.Room + "] " + member.Name + " left squad " + squad.Id + " (" + squad.Order.Count + " player(s) left)" +
            (next != null ? ", the leader is now " + next.Name : ""));
    }

    private static void Send(Member to, Action<NetOutgoingMessage> write)
    {
        if (to.Connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage m = to.Server.CreateMessage();
        write(m);
        to.Server.SendMessage(m, to.Connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
