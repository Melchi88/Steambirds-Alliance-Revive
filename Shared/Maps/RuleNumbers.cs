namespace SteambirdsShared;

// Number helpers shared by the rule classes of this folder (difficulty, spawn pacing).
internal static class RuleNumbers
{
    // The value held between min and max, or the fallback when it is not a finite number (a hand-edited file can hold anything).
    public static float Clamp(float value, float fallback, float min, float max) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Clamp(value, min, max);
}
