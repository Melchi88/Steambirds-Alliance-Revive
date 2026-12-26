using SteambirdsShared;

// The entering and joining rules of dungeons.json (Shared\Maps\DungeonEntryRules.cs holds the limits; docs/dungeon-server.md, "Entering and
// joining a dungeon"). The top-level numbers apply to every dungeon; an entry's own "maxPlayers", "joinWindowSeconds" and "friendJoinExtra"
// replace them for it.
public static partial class DungeonCatalog
{
    // false: every dungeon is closed (Entry.IsOpen says so): no carrier, no mission, no key, no /dungeon. The game's doesntSpawnDungeons.
    public static bool DungeonsOpen => Reload().DungeonsOpen;

    // Pilots in one run of this dungeon (the dungeon's own number, else the top-level one). A run that has this many takes nobody more:
    // the next pilot starts another run of the same dungeon.
    public static int MaxPlayersOf(Entry? entry) =>
        DungeonEntryRules.ClampPlayers(entry?.MaxPlayers ?? Reload().MaxPlayers);

    // Seconds after a run starts during which others can still join it; 0 = until the run ends.
    public static float JoinWindowOf(Entry? entry) =>
        DungeonEntryRules.ClampJoinWindow(entry?.JoinWindowSeconds ?? Reload().JoinWindowSeconds);

    // Pilots over the run's limit (and past its join window) that may still come in by joining a friend or a flockmate who is in the run:
    // -1 = always (the game's own rule), 0 = the limit is firm, a number = that many over it. The dungeon's own number, else the top-level one.
    public static int FriendJoinExtraOf(Entry? entry) =>
        DungeonEntryRules.ClampFriendJoinExtra(entry?.FriendJoinExtra ?? Reload().FriendJoinExtra);

    // How long the carrier an item opens in a dungeon stays open (0 = until the dungeon's automatic exit).
    public static float PortalOpenSeconds => DungeonEntryRules.ClampPortalOpen(Reload().PortalOpenSeconds);

    // A carrier to a dungeon is not made within this many units of one made in the last PortalDuplicateSeconds (either 0 = no check).
    public static float PortalDuplicateRadius => DungeonEntryRules.ClampDuplicateRadius(Reload().PortalDuplicateRadius);

    public static float PortalDuplicateSeconds => DungeonEntryRules.ClampDuplicateSeconds(Reload().PortalDuplicateSeconds);
}
