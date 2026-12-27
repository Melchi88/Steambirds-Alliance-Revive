using Lidgren.Network;

// Squads (13500-13505): the group a player flies with in the open world and the dungeons.
//
// What is from the game: the messages and what the client does with them (GameClient.ClientSquadJoined / Left / Updated /
// SetPowerLevel). The client keeps the squad's id, leader and member accounts, and with the squad config showNonSquadPlayersInRadar false
// (this build) it only draws the players of its squad on the radar and minimap outside the Nexus (IsAccountSquadVisible). Without a squad
// no other player is on the radar at all. The config also says assignToSquadOnConnect true: a player is put in a squad when they connect.
//   ClientSquadJoined 13502 (id, leader account, the member accounts), ClientSquadLeft 13503 (id), ClientSquadUpdated 13504 (id, change
//   ADD_MEMBER / SET_LEADER / REMOVE_MEMBER, account), ServerSquadRequestToJoin 13500 (a unit's short id: "join the squad of that
//   player"), ServerSquadRequestToLeave 13501 (id), ClientSquadSetPowerLevel 13505 (Squads.Power.cs).
// What is rebuilt (the original server's code is not in the client, only the numbers of the "squad" config): who is grouped
// (Squads.Grouping.cs: by the game's rule, or one squad for a whole room), who leads, and the power levels (Squads.Power.cs). The host
// chooses all of it in social.json (docs/social.md, "Squads"). The Nexus and the tutorial have no squads: the radar draws everybody in
// the Nexus, whatever the squad.
// A player can leave the squad (the client's leave button) and stays out of the automatic grouping until they ask to join again.
public static partial class Squads
{
    public const ushort MsgServerSquadRequestToJoin = 13500;
    public const ushort MsgServerSquadRequestToLeave = 13501;
    public const ushort MsgClientSquadJoined = 13502;
    public const ushort MsgClientSquadLeft = 13503;
    public const ushort MsgClientSquadUpdated = 13504;
    public const ushort MsgClientSquadSetPowerLevel = 13505;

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
        // The open world groups by distance and flocks; a dungeon run is one squad (the mission).
        public bool OpenWorld;
        // false after "leave squad": the automatic grouping leaves the player alone until they ask to join again.
        public bool WantsSquad = true;
        public Squad? Squad;
        // When the player came into the squad they are in (seconds, TickCount64): "the longest in the squad" breaks a tie of the leader.
        public double SquadSince;
        // The plane XP last seen (Squads.Grouping.cs), for the leader.
        public int Xp;
        // The power message the client has (Squads.Power.cs): "" = none, else its text; PowerDirty = send it again whatever it says.
        public string PowerKey = "";
        public bool PowerDirty = true;
        public int NerfPercent;     // how much the damage is lowered now (Squads.Nerf.cs)
        public int NerfTold;        // the percentage of the last chat line about it
    }

    private sealed class Squad
    {
        public int Id;
        public string Room = "";
        public byte[]? Leader;
        public readonly List<Member> Members = new List<Member>();
        public double LeaderPickedAt;
        // The squad changed since the leader was picked.
        public bool Changed;
    }

    private static readonly object gate = new object();
    private static readonly Dictionary<long, Member> members = new Dictionary<long, Member>();
    private static readonly List<Squad> squads = new List<Squad>();
    private static int nextId = 1;

    private static double Seconds => Environment.TickCount64 / 1000.0;

    // A player of the open world or of a dungeon instance (the room of PlayerRelay) joined: they enter a squad.
    public static void Joined(NetServer server, NetConnection connection, string room, byte[] account, string name, bool openWorld, Action<string, string> log)
    {
        lock (gate)
        {
            // The same client coming from another server (the world, a dungeon): it leaves the squad it had there first.
            if (members.TryGetValue(connection.RemoteUniqueIdentifier, out Member? before))
            {
                Detach(before, false, log);
                members.Remove(connection.RemoteUniqueIdentifier);
            }
            if (!SquadRules.Enabled) return;
            var member = new Member
            {
                Server = server, Connection = connection, Account = (byte[])account.Clone(), Name = name, Room = room, OpenWorld = openWorld
            };
            members[connection.RemoteUniqueIdentifier] = member;
            Place(member, log);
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
            Detach(member, false, log);
            members.Remove(peer);
        }
    }

    // ServerSquadRequestToJoin / ServerSquadRequestToLeave. The message is positioned after the message id.
    public static bool Handle(NetIncomingMessage msg, ushort msgId, string role, Action<string, string> log)
    {
        if (msgId != MsgServerSquadRequestToJoin && msgId != MsgServerSquadRequestToLeave) return false;
        int value = msg.ReadInt32();
        Member? member;
        List<Member> roomMates;
        lock (gate)
        {
            if (!members.TryGetValue(msg.SenderConnection.RemoteUniqueIdentifier, out member))
            {
                log("SQUAD", "[" + role + "] " + PlayerSessions.NameOf(msg.SenderConnection) + ": squad request outside a squad room, ignored");
                return true;
            }
            roomMates = members.Values.Where(m => m != member && m.Room == member.Room && m.Squad != null).ToList();
        }

        if (msgId == MsgServerSquadRequestToJoin)
        {
            // The unit is the plane of the player whose squad the client wants to join (its short id: found outside the lock, Game has its own).
            Member? target = roomMates.FirstOrDefault(m => Game.GetPlaneShortId(m.Connection) == value);
            lock (gate)
            {
                if (!members.TryGetValue(member.Connection.RemoteUniqueIdentifier, out Member? still) || still != member) return true;
                member.WantsSquad = true;
                Squad? squad = target?.Squad;
                if (squad != null && member.Squad != squad)
                {
                    Detach(member, false, log);
                    Add(member, squad, log);
                }
                else if (member.Squad == null) Place(member, log);
                else Refresh(member);
            }
            log("SQUAD", "[" + role + "] " + member.Name + " asked to join the squad of unit " + value);
        }
        else
        {
            lock (gate)
            {
                if (member.Squad != null && member.Squad.Id == value)
                {
                    member.WantsSquad = false;
                    Detach(member, true, log);
                    ApplyNerf(member, 1f, log);
                }
            }
            log("SQUAD", "[" + role + "] " + member.Name + " asked to leave squad " + value);
        }
        return true;
    }

    // ------------------------------------------------------------------ membership (call inside the lock)

    // A player enters their first squad: the one of a pilot of their flock, or of the room when the whole room is one squad, else a new
    // one (the grouping by distance joins them to the others at the next look, Squads.Grouping.cs).
    private static void Place(Member member, Action<string, string> log)
    {
        Squad? target = null;
        if (!SquadRules.GroupByGame || !member.OpenWorld) target = squads.FirstOrDefault(s => s.Room == member.Room);
        else target = FlockMateSquad(member);
        Add(member, target ?? NewSquad(member.Room), log);
    }

    private static Squad NewSquad(string room)
    {
        var squad = new Squad { Id = nextId++, Room = room };
        squads.Add(squad);
        return squad;
    }

    private static void Add(Member member, Squad squad, Action<string, string> log)
    {
        squad.Members.Add(member);
        member.Squad = squad;
        member.SquadSince = Seconds;
        member.PowerKey = "";
        member.PowerDirty = true;
        squad.Changed = true;
        if (squad.Leader == null)
        {
            squad.Leader = member.Account;
            squad.LeaderPickedAt = Seconds;
        }

        // The others learn about the newcomer, the newcomer gets the whole squad.
        foreach (Member other in squad.Members)
        {
            if (other == member) continue;
            Send(other, m =>
            {
                m.Write(MsgClientSquadUpdated);
                m.Write(squad.Id);
                m.Write(AddMember);
                InventoryWire.WriteGeneralId(m, member.Account);
            });
        }
        Refresh(member);
        log("SQUAD", "[" + member.Room + "] " + member.Name + " is in squad " + squad.Id + " (" + squad.Members.Count + " player(s))");
    }

    // ClientSquadJoined to one player: the squad as it is now.
    private static void Refresh(Member member)
    {
        Squad? squad = member.Squad;
        if (squad == null) return;
        member.PowerKey = "";
        member.PowerDirty = true;                      // the client forgets its power levels when it is told its squad
        Send(member, m =>
        {
            m.Write(MsgClientSquadJoined);
            m.Write(squad.Id);
            InventoryWire.WriteGeneralId(m, squad.Leader ?? member.Account);
            m.WriteVariableUInt32((uint)squad.Members.Count + 1u);        // HashSet serializer: count + 1 (0 = null)
            foreach (Member p in squad.Members) InventoryWire.WriteGeneralId(m, p.Account);
        });
    }

    // The player leaves the squad: told themselves (tell = true: they asked, the client clears its squad) and the others.
    private static void Detach(Member member, bool tell, Action<string, string> log)
    {
        Squad? squad = member.Squad;
        if (squad == null) return;
        squad.Members.Remove(member);
        member.Squad = null;
        squad.Changed = true;
        if (tell) Send(member, m =>
        {
            m.Write(MsgClientSquadLeft);
            m.Write(squad.Id);
        });

        bool leaderLeft = squad.Leader != null && squad.Leader.SequenceEqual(member.Account);
        Member? next = null;
        if (leaderLeft)
        {
            next = BestLeader(squad);
            squad.Leader = next?.Account;
            squad.LeaderPickedAt = Seconds;
        }
        foreach (Member other in squad.Members)
        {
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
        if (squad.Members.Count == 0) squads.Remove(squad);
        log("SQUAD", "[" + member.Room + "] " + member.Name + " left squad " + squad.Id + " (" + squad.Members.Count + " player(s) left)" +
            (next != null ? ", the leader is now " + next.Name : ""));
    }

    // Who leads: the pilot whose plane has the most XP (squadLeaderByXp), the one who has been in the squad the longest breaking a tie
    // and deciding when the host turned the XP off.
    private static Member? BestLeader(Squad squad)
    {
        IEnumerable<Member> ordered = SquadRules.LeaderByXp
            ? squad.Members.OrderByDescending(m => m.Xp).ThenBy(m => m.SquadSince)
            : squad.Members.OrderBy(m => m.SquadSince);
        return ordered.FirstOrDefault();
    }

    // A squad of the same room that has a pilot sharing a flock with this one (the flocks of a pilot fly together).
    private static Squad? FlockMateSquad(Member member)
    {
        if (!SquadRules.FlocksStayTogether || !FlockRules.Enabled) return null;
        string? mine = PlayerSessions.AccountOf(member.Connection)?.IdText;
        if (mine == null) return null;
        List<Flock> flocks = FlockStore.MembershipsOf(mine);
        if (flocks.Count == 0) return null;
        foreach (Member other in members.Values)
        {
            if (other == member || other.Room != member.Room || other.Squad == null) continue;
            string? theirs = PlayerSessions.AccountOf(other.Connection)?.IdText;
            if (theirs != null && flocks.Any(f => f.ActiveMember(theirs) != null)) return other.Squad;
        }
        return null;
    }

    private static void Send(Member to, Action<NetOutgoingMessage> write)
    {
        if (to.Connection.Status != NetConnectionStatus.Connected) return;
        NetOutgoingMessage m = to.Server.CreateMessage();
        write(m);
        to.Server.SendMessage(m, to.Connection, NetDeliveryMethod.ReliableOrdered, 0);
    }
}
