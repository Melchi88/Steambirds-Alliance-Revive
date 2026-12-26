using SteambirdsShared;

// The keys of the game's `territories` config that the open world follows (docs\open-world.md, "The game's territories keys"). Each one is
// written into an older world.json by Shared\Maps\WorldFileEnsure.Territories.cs; the numbers and ranges are in Shared\Maps\WorldTerritoryRules.cs.
public sealed partial class WorldSettings
{
    // localChatDistance of the game (0 in the open world): how far a pilot's chat reaches, in units. 0 = the whole world hears it.
    public float ChatDistance { get; set; } = WorldTerritoryRules.ChatDistanceDefault;

    // isFriendJoinIsAlwaysAllowed / maxAllowedFriendJoins of the game: pilots over MaxPlayers that may still come in by joining a friend
    // or a flockmate. -1 = always (the game's value for the open world), 0 = MaxPlayers is firm.
    public int FriendJoinExtra { get; set; } = WorldTerritoryRules.FriendJoinExtraDefault;

    // The wall strips of the zones are spaced by the game's strip distance divided by the root of this: 1 = the game's own, 0 = no walls.
    public float WallDensity { get; set; } = WorldTerritoryRules.WallDensityDefault;
}

internal static class WorldTerritoryFix
{
    // Puts the values of WorldSettings.Territories.cs in the range the world can work with (WorldSettingsFile.Fix calls it).
    public static void Apply(WorldSettings s)
    {
        s.ChatDistance = WorldTerritoryRules.ClampChatDistance(s.ChatDistance);
        s.FriendJoinExtra = WorldTerritoryRules.ClampFriendJoinExtra(s.FriendJoinExtra);
        s.WallDensity = WorldTerritoryRules.ClampWallDensity(s.WallDensity);
    }
}
