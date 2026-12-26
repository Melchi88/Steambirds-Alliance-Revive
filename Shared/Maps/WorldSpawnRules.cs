using static SteambirdsShared.RuleNumbers;

namespace SteambirdsShared;

// The spawn pacing rules of the open world (world.json > enemies). The original game's server read them from the global config
// (dontSpawnWithinDistOfPlayer 60, questSpawningDefaultMinPlayerSpawnDist 30, secondsBetweenBosses 10, maxStandardSpawnsPerFrame
// 5000); the client never uses them, so the meaning below is the one the names give. Each default is the game's own value.
// The server uses them (WorldServer.Sites.cs) and the launcher shows them on Server > Open world > Enemies; docs\open-world.md
// ("Spawn pacing") has the rules.
public static class WorldSpawnRules
{
    // No enemy group of a spawn site appears closer than this to a player (units): nothing pops in beside the plane. 0 = off.
    public const float MinSpawnDistanceDefault = 60f;
    public const float MinSpawnDistanceMax = 140f;

    // A unit a biome keeps (a boss, a Five Star, a train) that comes in for a quest or a guard is not placed closer than this to a
    // player (units). 0 = off.
    public const float QuestSpawnMinDistanceDefault = 30f;
    public const float QuestSpawnMinDistanceMax = 100f;

    // Seconds between two spawns of the units the biomes keep, so several bosses do not appear in one blow. 0 = off.
    public const float BossGapSecondsDefault = 10f;
    public const float BossGapSecondsMax = 600f;

    // Most spawn-site groups made in one check of the world (about twice a second). 0 = no limit, the game's own 5000.
    public const int GroupsPerCheckDefault = 0;
    public const int GroupsPerCheckMax = 200;

    public static float ClampMinSpawnDistance(float value) => Clamp(value, MinSpawnDistanceDefault, 0f, MinSpawnDistanceMax);
    public static float ClampQuestSpawnMinDistance(float value) => Clamp(value, QuestSpawnMinDistanceDefault, 0f, QuestSpawnMinDistanceMax);
    public static float ClampBossGapSeconds(float value) => Clamp(value, BossGapSecondsDefault, 0f, BossGapSecondsMax);
    public static int ClampGroupsPerCheck(int value) => Math.Clamp(value, 0, GroupsPerCheckMax);

    // The distance that is really used: a site only spawns between this and the spawn radius, so it stays well inside the radius.
    public static float Effective(float distance, float spawnRadius) => Math.Min(distance, spawnRadius * 0.8f);
}
