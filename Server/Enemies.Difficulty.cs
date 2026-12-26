using SteambirdsShared;

// Difficulty scaling (Shared\Maps\DifficultyRules.cs, a reconstruction): the enemies get tougher when more pilots fly near them.
//   - health: a hit takes 1 / scale of its damage (the game's own way, "absorption": the health bar and the shares of the damage keep
//     their meaning), asked in TakeDamage;
//   - rate of fire: multiplies the unit's rate of fire (the damage of a bullet is taken by the player's own game, so it cannot be scaled);
//   - the followers of a group are added when the open world makes the group (WorldServer.Rules.cs).
// The pilots counted are the ones alive within the radius of the unit, counted again at most once a second for each unit, so a hit or a
// shot never walks the player list more than that. Only real enemies are scaled: not allies, walls, chests or props.
public static partial class Enemies
{
    private sealed partial class Enemy
    {
        // The scale of this unit for the pilots near it, and when it was counted.
        public double DiffAt = double.MinValue;
        public float DiffHealthScale = 1f;
        public float DiffFireScale = 1f;
    }

    private sealed partial class Instance
    {
        // The settings of this instance (null = none), read again once a second.
        public DifficultySettings? Difficulty;
        public double DifficultyAt = double.MinValue;
    }

    private static DifficultySettings? DifficultyOf(Instance inst, double now)
    {
        if (now - inst.DifficultyAt >= 1.0)
        {
            inst.DifficultyAt = now;
            inst.Difficulty = ResolveDifficulty(inst);
        }
        return inst.Difficulty;
    }

    // The open world has its own settings (world.json), a dungeon those of its entry or of the whole file (dungeons.json); the tutorial,
    // the Combat Sim and the Nexus have none.
    private static DifficultySettings? ResolveDifficulty(Instance inst)
    {
        string role = inst.Role.Trim('[', ']');
        if (role == WorldServer.Role)
        {
            DifficultySettings world = WorldSettingsFile.Current.Difficulty;
            return DifficultyRules.IsActive(world) ? world : null;
        }
        if (role == DungeonServer.Role) return DungeonCatalog.DifficultyOf(DungeonServer.TerrainOf(inst.Connection));
        return null;
    }

    private static bool DifficultyApplies(Enemy enemy) =>
        enemy.Team == EnemyTeam && enemy.AllyKind == 0 && !enemy.Model.Wall && !enemy.Invulnerable && enemy.Type.OpensAfterHitSeconds <= 0f;

    private static int PilotsNear(Instance inst, float x, float y, float radius)
    {
        float r2 = radius * radius;
        int count = 0;
        foreach (PlayerTrack track in inst.Tracks.Values)
        {
            if (!track.Has || !track.Alive) continue;
            float dx = track.X - x, dy = track.Y - y;
            if (dx * dx + dy * dy <= r2) count++;
        }
        return count;
    }

    // Counts the pilots near the unit again when the last count is a second old.
    private static void RefreshDifficulty(Instance inst, Enemy enemy, DifficultySettings settings, double now)
    {
        if (now - enemy.DiffAt < 1.0) return;
        enemy.DiffAt = now;
        int pilots = PilotsNear(inst, enemy.X, enemy.Y, settings.Radius);
        enemy.DiffHealthScale = DifficultyRules.HealthScale(settings, pilots);
        enemy.DiffFireScale = DifficultyRules.FireRateScale(settings, pilots);
    }

    // The share of a hit that gets through (1 = all of it).
    private static float DifficultyDamageShare(Instance inst, Enemy enemy, double now)
    {
        DifficultySettings? settings = DifficultyOf(inst, now);
        if (settings == null || !DifficultyApplies(enemy)) return 1f;
        RefreshDifficulty(inst, enemy, settings, now);
        return enemy.DiffHealthScale > 1f ? 1f / enemy.DiffHealthScale : 1f;
    }

    // The factor of the unit's rate of fire.
    private static float DifficultyFireRate(Instance inst, Enemy enemy, double now)
    {
        DifficultySettings? settings = DifficultyOf(inst, now);
        if (settings == null || settings.FireRatePerPlayer <= 0f || !DifficultyApplies(enemy)) return 1f;
        RefreshDifficulty(inst, enemy, settings, now);
        return enemy.DiffFireScale;
    }
}
