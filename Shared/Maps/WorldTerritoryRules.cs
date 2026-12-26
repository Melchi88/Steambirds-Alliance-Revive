namespace SteambirdsShared;

// The open-world rules that come from the game's own `territories` config (the Basic terrain), so the server and the launcher
// agree on the numbers and the ranges (docs\open-world.md, "The game's territories keys").
//
//   localChatDistance            -> chatDistance      how far a pilot's chat reaches. The game's value is 0 in the open world and in
//                                                     Rebel City: the whole map hears it.
//   isFriendJoinIsAlwaysAllowed  -> friendJoinExtra   how many pilots over the player limit may still come in by joining a friend or
//   isGeneralJoinIsAlwaysAllowed                      a flockmate ("Join Server"). The game's value for the open world is "always".
//   maxAllowedFriendJoins                             (maxAllowedFriendJoins is the number the game counts when it is not "always").
//   strip.distance of each zone  -> wallDensity       how many wall strips the zones get (1 = the game's own spacing).
public static class WorldTerritoryRules
{
    // chatDistance: 0 = every pilot of the world hears it (the game's own value); a number = only the pilots within that many units.
    public const float ChatDistanceDefault = 0f;
    public const float ChatDistanceMin = 50f;
    public const float ChatDistanceMax = 5000f;

    // friendJoinExtra: -1 = always allowed (the game's own value for the open world); 0 = the player limit is firm; a number = that
    // many pilots over the limit.
    public const int FriendJoinExtraDefault = FriendJoinRule.Always;
    public const int FriendJoinExtraMax = FriendJoinRule.Max;

    // wallDensity: 1 = the game's own spacing of the wall strips; 2 = twice as many strips; 0 = no walls in the zones.
    public const float WallDensityDefault = 1f;
    public const float WallDensityMax = 4f;

    public static float ClampChatDistance(float value) =>
        float.IsFinite(value) && value > 0f ? Math.Clamp(value, ChatDistanceMin, ChatDistanceMax) : 0f;

    public static int ClampFriendJoinExtra(int value) => FriendJoinRule.Clamp(value);

    public static float ClampWallDensity(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, WallDensityMax) : WallDensityDefault;

    // Does a pilot's line reach another pilot? The squared distance between them is compared, so no root is taken.
    public static bool ChatReaches(float dx, float dy, float chatDistance) =>
        chatDistance <= 0f || dx * dx + dy * dy <= chatDistance * chatDistance;

    // Can this many pilots be in the world when the last one came in by joining a friend or a flockmate?
    public static bool FriendJoinFits(int playersInside, int maxPlayers, int extra) => FriendJoinRule.Fits(playersInside, maxPlayers, extra);

    // The distance between two wall strips of a zone: the game's `distance` (in 3-unit wall cells) divided by the root of the density,
    // because the strips are laid on a grid and the density counts strips per area. 0 = no strips. Never closer than 2 cells.
    public static int StripSpacing(int gameDistance, float density)
    {
        if (density <= 0f) return 0;
        if (Math.Abs(density - 1f) < 0.0001f) return gameDistance;
        return Math.Max(2, (int)MathF.Round(gameDistance / MathF.Sqrt(density)));
    }
}
