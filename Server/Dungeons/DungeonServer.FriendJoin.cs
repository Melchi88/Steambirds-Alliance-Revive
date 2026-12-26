using Lidgren.Network;
using SteambirdsShared;

// Joining a friend in a dungeon (Join Server on a friend or a flockmate who is in a run). The game's own territories say a friend can
// always come into a run (isFriendJoinIsAlwaysAllowed); here dungeons.json "friendJoinExtra" (all the dungeons, or an entry's own) says how
// far over the run's pilot limit and past its join window that goes: -1 = always (the game's rule), 0 = the limit and the window are firm
// for everybody, N = that many pilots over the limit (Shared\Maps\DungeonEntryRules.cs). Docs: docs/dungeon-server.md, "Entering and
// joining a dungeon".
//
// The request is kept for FriendJoinSeconds: the next connection of the account to the dungeon server joins that run (PrepareSession)
// instead of the one JoinableRun would pick, as long as the run is still going and the number of pilots fits the rule.
public static partial class DungeonServer
{
    private const double FriendJoinSeconds = 120.0;

    // Account id -> the run it is on its way to and until when that counts.
    private static readonly Dictionary<string, (string RunId, DateTime Until)> friendJoins =
        new Dictionary<string, (string, DateTime)>(StringComparer.Ordinal);

    // The run the connection is in (its id, "dungeon:3", and its dungeon type), or null when it is in none. Takes the lock itself.
    public static (string RunId, string Type)? RunOf(NetConnection? connection)
    {
        if (connection == null) return null;
        lock (Game.Lock)
        {
            return sessions.TryGetValue(connection.RemoteUniqueIdentifier, out Session? s) && s.Map != null && !s.Left
                ? (s.Id, s.Entry.Type) : null;
        }
    }

    // Can one more pilot join the friend who is on this connection? The dungeon has to be open to others, the run going, and the pilots with
    // the newcomer within the run's limit plus the friend-join extra of the dungeon. Takes the lock itself.
    public static bool FriendCanJoin(NetConnection? friend)
    {
        if (friend == null) return false;
        lock (Game.Lock)
        {
            return sessions.TryGetValue(friend.RemoteUniqueIdentifier, out Session? run) && FriendFits(run, out _);
        }
    }

    // Does a friend fit in this run? Call with Game.Lock held. `why` says what stopped it ("" when it fits).
    private static bool FriendFits(Session run, out string why)
    {
        why = "";
        if (run.Map == null || run.Finished || run.Left)
        {
            why = "the run is over";
            return false;
        }
        if (!run.Entry.IsOpen(DateTime.Now, out string closed) || DungeonCatalog.IsCampaign(run.Entry.Type))
        {
            why = DungeonCatalog.IsCampaign(run.Entry.Type) ? "the tutorial missions' dungeons are not joined by friends" : closed;
            return false;
        }
        int inside = run.Members.Count(c => c.Status == NetConnectionStatus.Connected);
        if (inside == 0)
        {
            why = "nobody is in the run";
            return false;
        }
        int cap = DungeonCatalog.MaxPlayersOf(run.Entry);
        int extra = DungeonCatalog.FriendJoinExtraOf(run.Entry);
        if (!DungeonEntryRules.FriendJoinFits(inside + 1, cap, extra))
        {
            why = "the run has " + inside + "/" + cap + " pilots and friendJoinExtra is " + extra;
            return false;
        }
        return true;
    }

    // SocialHandler.SendMeToPlayer: this account is on its way to a friend in this run.
    public static void ExpectFriendJoin(string accountId, string runId)
    {
        DateTime now = DateTime.UtcNow;
        lock (friendJoins)
        {
            foreach (string old in friendJoins.Where(p => p.Value.Until < now).Select(p => p.Key).ToList()) friendJoins.Remove(old);
            friendJoins[accountId] = (runId, now.AddSeconds(FriendJoinSeconds));
        }
    }

    // The run this account was on its way to, once (the request is used up), when it still takes the pilot. Call with Game.Lock held.
    private static Session? TakeFriendJoin(string accountId, out string why)
    {
        why = "";
        (string RunId, DateTime Until) wanted;
        lock (friendJoins)
        {
            if (!friendJoins.Remove(accountId, out wanted) || wanted.Until < DateTime.UtcNow) return null;
        }
        Session? run = sessions.Values.FirstOrDefault(x => x.Id == wanted.RunId);
        if (run == null)
        {
            why = "the friend's run is gone";
            return null;
        }
        return FriendFits(run, out why) ? run : null;
    }
}
