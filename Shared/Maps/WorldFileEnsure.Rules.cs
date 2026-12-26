namespace SteambirdsShared;

// The keys the 0.20.0 world rules add to world.json (see WorldFileEnsure.cs): spawn pacing in "enemies", the guards of Meowza, the island
// timer and the difficulty scaling at the top level. An older file gets them with their comment and their default value.
public static partial class WorldFileEnsure
{
    private const string RulesSnippet =
@"{
  // Boss guards of Meowza by level. 0 = by tier (meowzaGuardMinTier). 1 to 99 = the bosses the zones keep that the game's own island list
  // (islandQuestEnemies) gives a level window with this level in it. The game's island is for level 9.
  ""meowzaGuardLevel"": 0,

  // Island timer. A reconstruction of the original server's final phase timer: an island that has had pilots for this many seconds (plus a
  // random part up to islandTimerRandomSeconds) ends. 0 = never. The game's own numbers are 3600, 3600 and 900.
  ""islandTimerSeconds"": 0,
  // Random seconds added to islandTimerSeconds, a different amount for each island.
  ""islandTimerRandomSeconds"": 3600,
  // ""restart"": everybody is sent back to Rebel City after islandTimerWaitSeconds and the next pilot gets a new world (the game's own
  // choice). ""meowza"": everybody goes to The Great Leader's Command Center, as when the guards are down (meowzaTransport must be on); the
  // old servers did this with no word, and the new pilots died without knowing why, so here the chat warns first (islandTimerWaitSeconds).
  ""islandTimerAction"": ""restart"",
  // Seconds between the warning in the chat and the end of the island (the pilots go back to Rebel City, or to Meowza). The chat warns
  // again 60 seconds before.
  ""islandTimerWaitSeconds"": 900,

  // Difficulty scaling (off). The enemies get tougher when more pilots fly together: every pilot beyond the first within ""radius"" units of
  // an enemy adds the shown part (0.5 = +50%) to its health (it takes less from each hit), its rate of fire and the followers of a group
  // when it spawns; ""max..."" is the most each can grow to. Only ""enabled"" is needed to turn it on. A reconstruction: the game has no numbers.
  // Edited in the launcher: Server > Open world > Difficulty.
  ""difficulty"": {
    ""enabled"": false,
    ""radius"": 60,
    ""healthPerPlayer"": 0.5,
    ""fireRatePerPlayer"": 0.1,
    ""groupSizePerPlayer"": 0.5,
    ""maxHealthScale"": 4,
    ""maxFireRateScale"": 2,
    ""maxGroupScale"": 2
  }
}";

    private static void InsertRules(string path, Action<string, string>? log)
    {
        NetworkFileKeys.AddMissing(path, RulesSnippet, log, "WORLD");
        InsertEnemiesKey(path, "minSpawnDistance", "60", new[]
        {
            "No spawn site makes a group closer than this to a pilot (units), so nothing pops in beside the plane. The game's own value is 60.",
            "0 = off. A site that is too close waits until the pilot flies away."
        }, "added enemies.minSpawnDistance (60)", "the server uses 60", log);
        InsertEnemiesKey(path, "questSpawnMinDistance", "30", new[]
        {
            "A unit the biome keeps (a boss, a Five Star, a train) is not placed closer than this to a pilot (units). The game's own value is 30. 0 = off."
        }, "added enemies.questSpawnMinDistance (30)", "the server uses 30", log);
        InsertEnemiesKey(path, "bossGapSeconds", "10", new[]
        {
            "Seconds between two spawns of the units the biomes keep, so several bosses do not come in one blow. The game's own value is 10. 0 = off."
        }, "added enemies.bossGapSeconds (10)", "the server uses 10", log);
        InsertEnemiesKey(path, "aiTargetPriority", "true", new[]
        {
            "true: a unit whose AI file says which pilot to go for does it when several are near (the pilot with the most supercharged items, for the",
            "Meowza fights). false: every unit goes for the nearest pilot."
        }, "added enemies.aiTargetPriority (true)", "the server uses true", log);
        InsertEnemiesKey(path, "freezeDistance", "20", new[]
        {
            "Units far from every pilot freeze: when no unit of a unit's family (what it summoned, what summoned it, its formation, its group) is within",
            "this many units of a pilot, the whole family stops where it is, thinks and shoots nothing, and starts again when a pilot comes within it or",
            "something hits it. The game's own distance is 20. 0 = never freeze. A unit with the game's deactivationType never or activateOnSpawn never",
            "freezes. A sleeping unit wakes by enemies.wakeRadius first; it freezes again when the pilots are beyond this distance."
        }, "added enemies.freezeDistance (20)", "the server uses 20", log);
        InsertEnemiesKey(path, "maxGroupsPerCheck", "0", new[]
        {
            "Most groups the spawn sites make in one check of the world (twice a second). 0 = no limit (the game's own 5000)."
        }, "added enemies.maxGroupsPerCheck (0)", "the server uses 0", log);
    }
}
