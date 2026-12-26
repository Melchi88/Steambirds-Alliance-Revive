using SteambirdsShared;

// The world rules of the 0.20.0 batch (world.json): spawn pacing, the island mission's guards, the island timer and the difficulty
// scaling. Each one is written into an older world.json by Shared\Maps\WorldFileEnsure.Rules.cs. docs\open-world.md has the rules.
public sealed partial class WorldSettings
{
    public sealed partial class EnemySettings
    {
        // No spawn site makes a group closer than this to a pilot (units): nothing pops in beside the plane. The game's own value (global
        // dontSpawnWithinDistOfPlayer) is 60; 0 = off.
        public float MinSpawnDistance { get; set; } = WorldSpawnRules.MinSpawnDistanceDefault;
        // A unit the biome keeps (a boss, a Five Star, a train) is not placed closer than this to a pilot (global
        // questSpawningDefaultMinPlayerSpawnDist, 30). 0 = off.
        public float QuestSpawnMinDistance { get; set; } = WorldSpawnRules.QuestSpawnMinDistanceDefault;
        // Seconds between two spawns of the units the biomes keep (global secondsBetweenBosses, 10). 0 = off.
        public float BossGapSeconds { get; set; } = WorldSpawnRules.BossGapSecondsDefault;
        // Most groups the spawn sites make in one check of the world (twice a second). 0 = no limit.
        public int MaxGroupsPerCheck { get; set; } = WorldSpawnRules.GroupsPerCheckDefault;
        // A unit whose AI file says which pilot to go for (AiBrainFile.TargetPriority) does it. false: every unit goes for the nearest.
        public bool AiTargetPriority { get; set; } = AiRoomRules.TargetPriorityDefault;
        // Units far from every pilot freeze (AiRoomRules): none of a unit's family is within this many units of a pilot. 0 = never.
        public float FreezeDistance { get; set; } = AiRoomRules.WorldFreezeDefault;
    }

    public const string TimerRestart = "restart";
    public const string TimerMeowza = "meowza";

    // The guards of Meowza by the player level the game's island is meant for (islandMin / islandMax of the unit catalog, the game's
    // islandQuestEnemies). 0 = by tier (meowzaGuardMinTier).
    public int MeowzaGuardLevel { get; set; }

    // The island timer (a reconstruction of the original server's triggerFinalPhaseAfterTimeout 3600, ...RandomAdd 3600 and
    // ...WaitBeforeRestart 900): an island that has had pilots for this long (plus a random part) ends. 0 = never.
    public float IslandTimerSeconds { get; set; }
    public float IslandTimerRandomSeconds { get; set; } = 3600f;
    // "restart": a warning, then everybody goes back to Rebel City after IslandTimerWaitSeconds and the next pilot gets a new world
    // (the game's restartOverworldInsteadOfMeowza is true). "meowza": a warning too (the old servers sent everybody to Meowza with no word),
    // then everybody goes to The Great Leader's Command Center, as when the guards are down.
    public string IslandTimerAction { get; set; } = TimerRestart;
    public float IslandTimerWaitSeconds { get; set; } = 900f;

    // Difficulty scaling by the pilots near each enemy (Shared\Maps\DifficultyRules.cs). Off by default.
    public DifficultySettings Difficulty { get; set; } = new DifficultySettings();
}

internal static class WorldRulesFix
{
    // Puts the values of WorldSettings.Rules.cs in the range the world can work with (WorldSettingsFile.Fix calls it).
    public static void Apply(WorldSettings s)
    {
        WorldSettings.EnemySettings e = s.Enemies ??= new WorldSettings.EnemySettings();
        e.MinSpawnDistance = WorldSpawnRules.ClampMinSpawnDistance(e.MinSpawnDistance);
        e.QuestSpawnMinDistance = WorldSpawnRules.ClampQuestSpawnMinDistance(e.QuestSpawnMinDistance);
        e.BossGapSeconds = WorldSpawnRules.ClampBossGapSeconds(e.BossGapSeconds);
        e.MaxGroupsPerCheck = WorldSpawnRules.ClampGroupsPerCheck(e.MaxGroupsPerCheck);
        e.FreezeDistance = AiRoomRules.ClampFreeze(e.FreezeDistance);
        s.MeowzaGuardLevel = Math.Clamp(s.MeowzaGuardLevel, 0, 99);
        s.IslandTimerSeconds = float.IsFinite(s.IslandTimerSeconds) && s.IslandTimerSeconds > 0f ? Math.Clamp(s.IslandTimerSeconds, 60f, 604800f) : 0f;
        s.IslandTimerRandomSeconds = float.IsFinite(s.IslandTimerRandomSeconds) ? Math.Clamp(s.IslandTimerRandomSeconds, 0f, 604800f) : 0f;
        s.IslandTimerWaitSeconds = float.IsFinite(s.IslandTimerWaitSeconds) ? Math.Clamp(s.IslandTimerWaitSeconds, 10f, 86400f) : 900f;
        s.IslandTimerAction = string.Equals((s.IslandTimerAction ?? "").Trim(), WorldSettings.TimerMeowza, StringComparison.OrdinalIgnoreCase)
            ? WorldSettings.TimerMeowza
            : WorldSettings.TimerRestart;
        s.Difficulty = DifficultyRules.Fixed(s.Difficulty);
    }
}
