namespace SteambirdsShared;

// The game's friend-join rule, the same for every place a pilot can join a friend or a flockmate (Join Server in the friend list and in the flock
// roster): the open world (world.json friendJoinExtra), a dungeon run (dungeons.json friendJoinExtra, all the dungeons or one's own) and a
// Nexus when there are several (network.json nexusFriendJoinExtra). The game's own territories say a friend can always join
// (isFriendJoinIsAlwaysAllowed), so -1 = always is the default everywhere; 0 = the limit is firm for everybody; a number = that many pilots
// over the limit. Kept once here so the server and the launcher cannot disagree.
public static class FriendJoinRule
{
    public const int Always = -1;
    public const int Max = 128;

    public static int Clamp(int value) => value < 0 ? Always : Math.Min(value, Max);

    // Can this many pilots be in the place when the last one came in by joining a friend or a flockmate? `pilotsInside` counts that pilot.
    public static bool Fits(int pilotsInside, int limit, int extra) => extra < 0 || pilotsInside <= limit + extra;
}
