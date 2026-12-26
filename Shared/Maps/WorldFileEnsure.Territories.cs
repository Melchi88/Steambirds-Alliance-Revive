namespace SteambirdsShared;

// The keys the audit of the game's `territories` config adds to world.json (see WorldFileEnsure.cs and WorldTerritoryRules.cs): the chat
// distance, the friend join rule and the wall density. An older file gets them with their comment and their default value, so the
// launcher's pages show them and the file says what the server uses.
public static partial class WorldFileEnsure
{
    private const string TerritoriesSnippet =
@"{
  // Chat: how far a pilot's chat line and quick chat reach, in units. 0 = every pilot of the open world hears it, as in the game (its own
  // localChatDistance is 0 here and in Rebel City). A number (50 to 5000) = only the pilots within that distance of the sender.
  ""chatDistance"": 0,

  // Joining a friend: how many pilots over maxPlayers may still come into the open world by using Join Server on a friend or a flockmate.
  // -1 = always (the game's own rule for the open world, isFriendJoinIsAlwaysAllowed). 0 = maxPlayers is firm for everybody. The player
  // limit of network.json still applies to the whole server.
  ""friendJoinExtra"": -1,

  // Walls: how many wall strips the zones get. 1 = the game's own spacing (the strip distance of each zone), 2 = twice as many strips,
  // 0.5 = half as many, 0 = no walls in the zones. A change builds the waiting world again.
  ""wallDensity"": 1
}";

    private static void InsertTerritories(string path, Action<string, string>? log) =>
        NetworkFileKeys.AddMissing(path, TerritoriesSnippet, log, "WORLD");
}
