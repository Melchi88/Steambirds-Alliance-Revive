using static SteambirdsShared.RuleNumbers;

namespace SteambirdsShared;

// Difficulty scaling: the enemies get tougher when more pilots fly together (world.json "difficulty" for the open world; dungeons.json
// "difficulty" for every dungeon, and an entry of "dungeons" may carry its own). Off by default.
//
// RECONSTRUCTION. The game has the shape of this system but no numbers: the client has the classes DifficultyConfig (difficultyRadius 16,
// levelWeight, rankWeight, absorptionTables with a damageScales list per difficulty, playercountDifficultyModifiers) and every unit names
// a difficultyTable ("default"), but the "difficulty" file of the configBinary is empty in all 122 builds checked and the server code
// that computed the local difficulty (GameServer.ServerCalcBaseDifficulty) is an empty method. What is rebuilt here follows that shape:
//   - the players counted are the ones within a radius of the enemy (the game's difficultyRadius);
//   - the enemy's health goes up by absorbing damage, as the game's absorption tables did (a hit takes health / scale off), so the
//     health bar and the pilot's share of the damage stay in step; it follows the pilots as they come and go;
//   - the game never scaled by the number of followers or by the rate of fire; they are added because they are what a host can feel.
// The damage an enemy bullet does is taken off the plane by the player's own game, so it cannot be scaled here: the rate of fire stands
// for it. The speed of an enemy belongs to its AI file and is left alone.
// The server (Enemies.Difficulty.cs, WorldServer.Difficulty.cs) and the launcher (Server > Open world > Difficulty, Server > Maps and
// dungeons > Difficulty) both use this file, so the preview in the launcher is what the server does.
public sealed class DifficultySettings
{
    // false: no scaling.
    public bool Enabled { get; set; }
    // Pilots within this many units of an enemy count.
    public float Radius { get; set; } = DifficultyRules.RadiusDefault;
    // For each pilot beyond the first: extra health (0.5 = +50%), rate of fire and followers in a group (open world only).
    public float HealthPerPlayer { get; set; } = DifficultyRules.HealthPerPlayerDefault;
    public float FireRatePerPlayer { get; set; } = DifficultyRules.FireRatePerPlayerDefault;
    public float GroupSizePerPlayer { get; set; } = DifficultyRules.GroupSizePerPlayerDefault;
    // The most each stat grows to (4 = four times the normal value).
    public float MaxHealthScale { get; set; } = DifficultyRules.MaxHealthScaleDefault;
    public float MaxFireRateScale { get; set; } = DifficultyRules.MaxFireRateScaleDefault;
    public float MaxGroupScale { get; set; } = DifficultyRules.MaxGroupScaleDefault;
}

public static class DifficultyRules
{
    public const float RadiusDefault = 60f;
    public const float RadiusMin = 10f;
    public const float RadiusMax = 300f;

    public const float HealthPerPlayerDefault = 0.5f;
    public const float FireRatePerPlayerDefault = 0.1f;
    public const float GroupSizePerPlayerDefault = 0.5f;
    // 0 to 500% for each extra pilot.
    public const float PerPlayerMax = 5f;

    public const float MaxHealthScaleDefault = 4f;
    public const float MaxFireRateScaleDefault = 2f;
    public const float MaxGroupScaleDefault = 2f;
    public const float MaxScaleMin = 1f;
    public const float MaxScaleMax = 10f;

    // Most followers a scaled group may have, whatever the scale says.
    public const int GroupSizeLimit = 12;

    // The settings with every number put in its range (a hand-edited file may hold anything). null becomes the defaults.
    public static DifficultySettings Fixed(DifficultySettings? s)
    {
        s ??= new DifficultySettings();
        s.Radius = Clamp(s.Radius, RadiusDefault, RadiusMin, RadiusMax);
        s.HealthPerPlayer = Clamp(s.HealthPerPlayer, HealthPerPlayerDefault, 0f, PerPlayerMax);
        s.FireRatePerPlayer = Clamp(s.FireRatePerPlayer, FireRatePerPlayerDefault, 0f, PerPlayerMax);
        s.GroupSizePerPlayer = Clamp(s.GroupSizePerPlayer, GroupSizePerPlayerDefault, 0f, PerPlayerMax);
        s.MaxHealthScale = Clamp(s.MaxHealthScale, MaxHealthScaleDefault, MaxScaleMin, MaxScaleMax);
        s.MaxFireRateScale = Clamp(s.MaxFireRateScale, MaxFireRateScaleDefault, MaxScaleMin, MaxScaleMax);
        s.MaxGroupScale = Clamp(s.MaxGroupScale, MaxGroupScaleDefault, MaxScaleMin, MaxScaleMax);
        return s;
    }

    // Does it change anything? (on, and at least one stat grows)
    public static bool IsActive(DifficultySettings? s) =>
        s != null && s.Enabled && (s.HealthPerPlayer > 0f || s.FireRatePerPlayer > 0f || s.GroupSizePerPlayer > 0f);

    // The multiplier of a stat with this many pilots near: 1 for one pilot (or none), then +perPlayer for each one more, up to the cap.
    public static float Scale(float perPlayer, float cap, int players) =>
        players <= 1 || perPlayer <= 0f ? 1f : Math.Clamp(1f + perPlayer * (players - 1), 1f, Math.Max(1f, cap));

    public static float HealthScale(DifficultySettings s, int players) => Scale(s.HealthPerPlayer, s.MaxHealthScale, players);
    public static float FireRateScale(DifficultySettings s, int players) => Scale(s.FireRatePerPlayer, s.MaxFireRateScale, players);
    public static float GroupScale(DifficultySettings s, int players) => Scale(s.GroupSizePerPlayer, s.MaxGroupScale, players);

    // The share of each hit that gets through: the health of the enemy is the scale times higher, so a hit takes 1 / scale of it.
    public static float DamageShare(DifficultySettings s, int players) => 1f / HealthScale(s, players);

    // How many units a group of this size has with this many pilots near (a group of 1 stays alone).
    public static int GroupSize(DifficultySettings s, int size, int players)
    {
        if (size <= 1) return size;
        float scale = GroupScale(s, players);
        if (scale <= 1f) return size;
        return Math.Clamp((int)MathF.Round(size * scale), size, Math.Max(size, GroupSizeLimit));
    }
}
