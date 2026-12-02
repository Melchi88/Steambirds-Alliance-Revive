using System;
using System.Globalization;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

public static class MapTestCheats
{
    private const float MaximumSpeedMultiplier = 5f;
    private static bool godMode;
    private static float speedMultiplier = 1f;
    private static ManualLogSource log;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        if (!string.Equals(Environment.GetEnvironmentVariable("STEAMBIRDS_MAPTEST"), "1", StringComparison.Ordinal))
            return;
        godMode = ReadGodMode();
        speedMultiplier = ReadSpeedMultiplier();
        if (!godMode && speedMultiplier <= 1f) return;

        if (godMode)
        {
            MethodInfo takeDamage = AccessTools.Method(typeof(UnitScript), "takeDamage");
            if (Patch(harmony, takeDamage, nameof(BeforeTakeDamage), "God mode"))
                logger.LogInfo("Map test God mode on.");
        }

        if (speedMultiplier > 1f)
        {
            MethodInfo getMaxSpeed = AccessTools.PropertyGetter(typeof(UnitScript), "maxSpeed");
            if (Patch(harmony, getMaxSpeed, nameof(AfterGetMaxSpeed), "Plane speed multiplier"))
                logger.LogInfo("Map test plane speed multiplier: " + speedMultiplier.ToString(CultureInfo.InvariantCulture) + "x.");
        }
    }

    private static bool ReadGodMode()
    {
        string value = Environment.GetEnvironmentVariable("STEAMBIRDS_MAPTEST_GODMODE") ?? "";
        if (value.Length == 0) return false;
        if (bool.TryParse(value, out bool enabled)) return enabled;
        log.LogWarning("Map test God mode setting is invalid; it is disabled.");
        return false;
    }

    private static float ReadSpeedMultiplier()
    {
        string value = Environment.GetEnvironmentVariable("STEAMBIRDS_MAPTEST_SPEED_MULTIPLIER") ?? "";
        if (value.Length == 0) return 1f;
        if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float multiplier) &&
            !float.IsNaN(multiplier) && !float.IsInfinity(multiplier) && multiplier >= 1f && multiplier <= MaximumSpeedMultiplier)
            return multiplier;
        log.LogWarning("Map test speed multiplier is invalid; the normal speed is used.");
        return 1f;
    }

    private static bool Patch(Harmony harmony, MethodInfo target, string patchName, string feature)
    {
        if (target == null)
        {
            log.LogWarning(feature + " is off: client method not found.");
            return false;
        }
        try
        {
            if (patchName == nameof(BeforeTakeDamage))
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(MapTestCheats), patchName));
            else
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(MapTestCheats), patchName));
            return true;
        }
        catch (Exception e)
        {
            log.LogWarning(feature + " is off: " + e.GetType().Name + " " + e.Message);
            return false;
        }
    }

    private static bool BeforeTakeDamage(UnitScript __instance) =>
        !(__instance.isLocalPlayerPlane && godMode);

    private static void AfterGetMaxSpeed(UnitScript __instance, ref float __result)
    {
        if (__instance.isLocalPlayerPlane) __result *= speedMultiplier;
    }
}
