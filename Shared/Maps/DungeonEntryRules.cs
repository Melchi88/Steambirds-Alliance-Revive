namespace SteambirdsShared;

// Who can be in a dungeon run, how long others can still join it, and how long a portal made by an item stays open: the numbers and their
// limits, shared by the server (Dungeons\DungeonCatalog.Rules.cs) and the launcher (Server > Maps and dungeons > Joining) so the two cannot
// disagree. dungeons.json holds them: the top-level keys apply to every dungeon and an entry of "dungeons" may carry its own "maxPlayers" and
// "joinWindowSeconds" (docs/dungeon-server.md, "Entering and joining a dungeon").
//
// Where the numbers come from. The game's own config says: a mission's squad holds maxPlayersPerSquad pilots (20; 60 for the three big fights)
// and stays open to joiners for maxJoinTimePerSquad seconds (120; the three big fights have none); a dungeon portal stays open for
// dungeonPortalStayOpenForSeconds (30) and a second portal is not made within sqrt(portalDeduplicateRadiusSq) = 10 units for
// portalDeduplicateTimeout = 10 seconds. How the original server used them is not in the client, so what they do here is a reconstruction.
// Since 0.20.0 the defaults are the game's own numbers (20 pilots, 120 seconds); the shipped dungeons.json gives the four big fights 60.
public static class DungeonEntryRules
{
    public const int PlayersMin = 1;
    public const int PlayersMax = 100;
    // The game's missions say 20 (GamePlayers); before 0.20.0 the project used 10.
    public const int PlayersDefault = 20;

    // 0 = a run takes joiners until it ends. The game's missions say 120 seconds (GameJoinSeconds); before 0.20.0 the project used 0.
    public const float JoinWindowMax = 3600f;
    public const float JoinWindowDefault = 120f;

    // Friends: how many pilots over the run's limit (and past its join window) may still come in by Join Server on a friend or a flockmate who
    // is in the run. -1 = always (the game's own rule: its territories say isFriendJoinIsAlwaysAllowed); 0 = the limit and the window are firm
    // for everybody; a number = that many pilots over the limit. The same rule as the open world's friendJoinExtra and the Nexus' one.
    public const int FriendJoinExtraDefault = FriendJoinRule.Always;
    public const int FriendJoinExtraMax = FriendJoinRule.Max;

    public static int ClampFriendJoinExtra(int value) => FriendJoinRule.Clamp(value);

    // Can this many pilots be in the run when the last one came in by joining a friend or a flockmate?
    public static bool FriendJoinFits(int pilotsInside, int maxPlayers, int extra) => FriendJoinRule.Fits(pilotsInside, maxPlayers, extra);

    // How long the carrier an item opens inside a dungeon (the Pain Idol) stays; 0 = until the automatic exit, as before 0.20.0.
    public const float PortalOpenMax = 3600f;
    public const float PortalOpenDefault = 30f;

    // No second carrier to the same dungeon within this many units for this many seconds of one made by an item.
    public const float DuplicateRadiusMax = 200f;
    public const float DuplicateRadiusDefault = 10f;
    public const float DuplicateSecondsMax = 600f;
    public const float DuplicateSecondsDefault = 10f;

    // Dungeons the game's mission config gives 60 pilots (the rest 20), and the ones whose mission has no join time.
    private static readonly string[] BigFights = { "Dungeon3Brothers", "DungeonFinalBoss", "DungeonFinalBoss2", "DungeonOrbitroid" };
    private static readonly string[] NoJoinTime = { "Dungeon3Brothers", "DungeonFinalBoss2", "DungeonOrbitroid" };

    // The game's own number of pilots per run of this dungeon terrain (build 201219, "missions" config).
    public static int GamePlayers(string? type) => Has(BigFights, type) ? 60 : 20;

    // The game's own join time of this dungeon's mission, in seconds (0 = its mission gives none).
    public static float GameJoinSeconds(string? type) => Has(NoJoinTime, type) ? 0f : 120f;

    public static int ClampPlayers(int value) => Math.Clamp(value, PlayersMin, PlayersMax);

    public static float ClampJoinWindow(float value) => Clean(value, JoinWindowMax);

    public static float ClampPortalOpen(float value) => Clean(value, PortalOpenMax);

    public static float ClampDuplicateRadius(float value) => Clean(value, DuplicateRadiusMax);

    public static float ClampDuplicateSeconds(float value) => Clean(value, DuplicateSecondsMax);

    // Whether a run started at `startedAt` still takes joiners at `now` (the same clock): no window, or not yet past it.
    public static bool WindowOpen(float windowSeconds, double startedAt, double now) =>
        windowSeconds <= 0f || startedAt <= 0 || now - startedAt <= windowSeconds;

    // Seconds the window of the run has left (0 = it has none).
    public static double WindowLeft(float windowSeconds, double startedAt, double now) =>
        windowSeconds <= 0f || startedAt <= 0 ? 0 : Math.Max(0, startedAt + windowSeconds - now);

    private static float Clean(float value, float max) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Clamp(value, 0f, max);

    private static bool Has(string[] list, string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return false;
        foreach (string item in list)
        {
            if (string.Equals(item, type.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
