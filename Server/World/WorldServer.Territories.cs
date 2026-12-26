using Lidgren.Network;
using SteambirdsShared;

// Open world: joining a friend. The game's `territories` > Basic says isFriendJoinIsAlwaysAllowed and isGeneralJoinIsAlwaysAllowed are true
// and maxAllowedFriendJoins is 0: a pilot who uses Join Server on a friend or a flockmate comes in even when the world has reached its
// player limit. world.json friendJoinExtra is that rule (-1 = always, the game's own; a number = that many pilots over maxPlayers;
// 0 = maxPlayers is firm). Someone who flies into the Nexus portal is still refused at maxPlayers.
public static partial class WorldServer
{
    // Accounts that asked to join a friend or a flockmate in the world, and until when that request counts.
    private static readonly Dictionary<string, DateTime> friendJoins = new Dictionary<string, DateTime>(StringComparer.Ordinal);
    private const double FriendJoinSeconds = 120.0;

    // SocialHandler.SendMeToPlayer: this account is on its way to a friend or a flockmate in the world.
    public static void ExpectFriendJoin(string accountId)
    {
        DateTime now = DateTime.UtcNow;
        lock (friendJoins)
        {
            foreach (string old in friendJoins.Where(p => p.Value < now).Select(p => p.Key).ToList()) friendJoins.Remove(old);
            friendJoins[accountId] = now.AddSeconds(FriendJoinSeconds);
        }
    }

    // True once, when this connection's account is one that was on its way to a friend (the request is used up).
    private static bool TakeFriendJoin(NetConnection connection)
    {
        string? id = PlayerSessions.Of(connection)?.Account.IdText;
        if (id == null) return false;
        lock (friendJoins)
        {
            return friendJoins.Remove(id, out DateTime until) && until >= DateTime.UtcNow;
        }
    }

    // The player limit applied to a pilot who has just come in (counted: the pilot): full for a plain entry; a friend join may go over it.
    private static bool WorldFullFor(NetConnection connection, int membersNow, int max)
    {
        if (membersNow <= max) return false;
        return !(TakeFriendJoin(connection) && WorldTerritoryRules.FriendJoinFits(membersNow, max, WorldSettingsFile.Current.FriendJoinExtra));
    }

    // Can one more pilot join a friend here (the friend list and Join Server ask this)? The world has to be on and not over the rule.
    public static bool HasRoomForFriend()
    {
        lock (Game.Lock)
        {
            Session? s = session;
            if (s == null) return true;
            int inside = s.Members.Count(c => c.Status == NetConnectionStatus.Connected);
            WorldSettings settings = WorldSettingsFile.Current;
            return WorldTerritoryRules.FriendJoinFits(inside + 1, settings.MaxPlayers, settings.FriendJoinExtra);
        }
    }
}
