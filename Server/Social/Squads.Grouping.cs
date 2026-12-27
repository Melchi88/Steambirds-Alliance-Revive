using Lidgren.Network;

// Squads, part 2: looking at the squads again every squadCheckSeconds (5 in the game) and the power levels that go with it.
//
// Grouping (social.json "squadGrouping"):
//   "original"  the game's rule, rebuilt from the numbers of its "squad" config. In the open world the pilots that are within
//               aroundDistanceThreshold (30) units of each other are one squad, and the link chains (A near B and B near C make one squad);
//               the pilots of one flock are one squad wherever they are (minFlockMembersToSplit 20000: the game never splits a flock);
//               everybody in one dungeon run is one squad (the mission). A pilot who left the squad stays out until they ask to join.
//   "room"      everybody in the same open world or the same dungeon run is one squad.
// The squads keep their ids when pilots move about: a group takes the squad most of its pilots were in, and the others get a new one.
// The leader is picked again when the squad changed, at most every pickLeaderWhenGroupChangesTimeout (60) seconds.
// The game's other leader timers (tmpLeaderBlacklistSize, durationLeaderWithoutOthersToDemote, timeBetweenDemotes) and the teleports of
// a squad are not rebuilt.
public static partial class Squads
{
    // What one look at a pilot found (taken outside the lock: Game, the accounts and the inventory have their own).
    private sealed class Info
    {
        public Member Member = null!;
        public bool HasPos;
        public bool Alive;
        public float X, Y;
        public int ShortId;
        public int Xp;
        public List<Flock> Flocks = new List<Flock>();
        public bool HasPower;
        public float Damage, Armor;
        public int Tier;
    }

    private static readonly Dictionary<NetServer, double> nextLook = new Dictionary<NetServer, double>();

    // Called by the update loop of the open world and of the dungeon server.
    public static void Update(NetServer server, double now, Action<string, string> log)
    {
        List<Member> mine;
        lock (gate)
        {
            if (members.Count == 0) return;
            if (nextLook.TryGetValue(server, out double next) && now < next) return;
            nextLook[server] = now + SquadRules.CheckSeconds;
            mine = members.Values.Where(m => m.Server == server).ToList();
        }
        if (mine.Count == 0) return;

        var infos = new Dictionary<Member, Info>();
        foreach (Member member in mine) infos[member] = Look(member);

        lock (gate)
        {
            List<Info> alive = infos.Values.Where(i => members.TryGetValue(i.Member.Connection.RemoteUniqueIdentifier, out Member? m) && m == i.Member).ToList();
            foreach (Info info in alive) info.Member.Xp = info.Xp;
            Regroup(alive, log);
            var touched = new List<Squad>();
            foreach (Info info in alive)
            {
                if (info.Member.Squad != null && !touched.Contains(info.Member.Squad)) touched.Add(info.Member.Squad);
            }
            double seconds = Seconds;
            foreach (Squad squad in touched) KeepLeader(squad, seconds);
            SendPower(touched, infos, log);
        }
    }

    // One pilot: where the plane is, its XP and flocks, and its power and tier (the last two only when the host uses the power levels).
    private static Info Look(Member member)
    {
        var info = new Info { Member = member };
        NetConnection connection = member.Connection;
        info.HasPos = Game.GetPlane(connection.RemoteUniqueIdentifier, out info.X, out info.Y, out info.Alive, out info.ShortId);
        if (SquadRules.FlocksStayTogether && FlockRules.Enabled)
        {
            string? id = PlayerSessions.AccountOf(connection)?.IdText;
            if (id != null) info.Flocks = FlockStore.MembershipsOf(id);
        }
        if (!SquadRules.LeaderByXp && !SquadRules.PowerOn) return info;
        if (PlayerSessions.AccountOf(connection) == null) return info;       // Accounts.UseFor would read another player's data
        try
        {
            using Accounts.Scope scope = Accounts.UseFor(connection);
            string? characterId = Game.GetPlaneCharacterId(connection);
            Accounts.SavedPlane? plane = characterId == null ? null : Accounts.GetPlane(characterId);
            if (plane == null) return info;
            info.Xp = plane.Xp;
            if (SquadRules.PowerOn && info.HasPos && info.Alive)
            {
                info.HasPower = SquadPower.Of(characterId!, plane.Level, out info.Damage, out info.Armor);
                info.Tier = member.OpenWorld
                    ? WorldServer.RegionAt(connection, info.X, info.Y)?.Tier ?? 0
                    : DungeonServer.TierOf(connection);
            }
        }
        catch (Exception)
        {
            // A pilot whose account cannot be read this time is looked at again at the next look.
        }
        return info;
    }

    // ------------------------------------------------------------------ the groups (inside the lock)

    private static void Regroup(List<Info> infos, Action<string, string> log)
    {
        foreach (IGrouping<string, Info> room in infos.GroupBy(i => i.Member.Room))
        {
            bool byGame = SquadRules.GroupByGame && room.First().Member.OpenWorld;
            // A pilot with no plane in the air (shot down, in the death window) keeps the squad they are in: they would only be put in a squad
            // of their own and back again when the new plane flies.
            List<Info> eligible = room.Where(i => i.Member.WantsSquad && (!byGame || i.Member.Squad == null || (i.HasPos && i.Alive))).ToList();
            if (eligible.Count == 0) continue;
            List<List<Info>> groups = byGame ? Components(eligible) : new List<List<Info>> { eligible };

            var claimed = new HashSet<Squad>();
            foreach (List<Info> group in groups.OrderByDescending(g => g.Count))
            {
                // The squad most of the group was in keeps its id; a squad is never given to two groups.
                Squad? target = group.Select(i => i.Member.Squad)
                    .Where(s => s != null && !claimed.Contains(s))
                    .GroupBy(s => s!)
                    .OrderByDescending(g => g.Count())
                    .Select(g => g.Key)
                    .FirstOrDefault();
                target ??= NewSquad(room.Key);
                claimed.Add(target);
                foreach (Info info in group)
                {
                    if (info.Member.Squad == target) continue;
                    Detach(info.Member, false, log);
                    Add(info.Member, target, log);
                }
            }
        }
    }

    // The pilots linked by distance (both planes flying, within the around distance) or by a flock, as groups.
    private static List<List<Info>> Components(List<Info> infos)
    {
        int n = infos.Count;
        int[] parent = Enumerable.Range(0, n).ToArray();
        int Find(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        float around = SquadRules.AroundDistance;
        float around2 = around * around;
        bool flocks = SquadRules.FlocksStayTogether;
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                Info p = infos[a], q = infos[b];
                bool linked = false;
                if (p.HasPos && q.HasPos && p.Alive && q.Alive)
                {
                    float dx = p.X - q.X, dy = p.Y - q.Y;
                    linked = dx * dx + dy * dy <= around2;
                }
                if (!linked && flocks && p.Flocks.Count > 0 && q.Flocks.Count > 0)
                {
                    string? theirs = PlayerSessions.AccountOf(q.Member.Connection)?.IdText;
                    linked = theirs != null && p.Flocks.Any(f => f.ActiveMember(theirs) != null);
                }
                if (linked) parent[Find(a)] = Find(b);
            }
        }
        var groups = new Dictionary<int, List<Info>>();
        for (int i = 0; i < n; i++)
        {
            int root = Find(i);
            if (!groups.TryGetValue(root, out List<Info>? list))
            {
                list = new List<Info>();
                groups[root] = list;
            }
            list.Add(infos[i]);
        }
        return groups.Values.ToList();
    }

    // The leader of a squad: picked again when the squad changed since the last pick and the timer is up (or there is none).
    private static void KeepLeader(Squad squad, double seconds)
    {
        Member? leader = squad.Leader == null ? null : squad.Members.FirstOrDefault(m => m.Account.SequenceEqual(squad.Leader));
        bool due = leader == null || (squad.Changed && seconds - squad.LeaderPickedAt >= SquadRules.LeaderPickSeconds);
        if (!due) return;
        squad.Changed = false;
        squad.LeaderPickedAt = seconds;
        Member? best = BestLeader(squad);
        if (best == null || (leader != null && best.Account.SequenceEqual(leader.Account))) return;
        squad.Leader = best.Account;
        foreach (Member member in squad.Members)
        {
            Send(member, m =>
            {
                m.Write(MsgClientSquadUpdated);
                m.Write(squad.Id);
                m.Write(SetLeader);
                InventoryWire.WriteGeneralId(m, best.Account);
            });
        }
    }
}
