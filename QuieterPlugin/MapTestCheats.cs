using System;
using System.Globalization;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

public static class MapTestCheats
{
    private const float MaximumSpeedMultiplier = 5f;
    private static float speedMultiplier = 1f;
    private static ManualLogSource log;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        if (!string.Equals(Environment.GetEnvironmentVariable("STEAMBIRDS_MAPTEST"), "1", StringComparison.Ordinal))
            return;
        speedMultiplier = ReadSpeedMultiplier();
        if (speedMultiplier <= 1f) return;

        MethodInfo getMaxSpeed = AccessTools.PropertyGetter(typeof(UnitScript), "maxSpeed");
        if (getMaxSpeed == null)
        {
            logger.LogWarning("Plane speed multiplier is off: client method not found.");
            return;
        }
        try
        {
            harmony.Patch(getMaxSpeed, postfix: new HarmonyMethod(typeof(MapTestCheats), nameof(AfterGetMaxSpeed)));
            logger.LogInfo("Map test plane speed multiplier: " + speedMultiplier.ToString(CultureInfo.InvariantCulture) + "x.");
        }
        catch (Exception e)
        {
            logger.LogWarning("Plane speed multiplier is off: " + e.GetType().Name + " " + e.Message);
        }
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

    private static void AfterGetMaxSpeed(UnitScript __instance, ref float __result)
    {
        if (__instance.isLocalPlayerPlane) __result *= speedMultiplier;
    }
}
