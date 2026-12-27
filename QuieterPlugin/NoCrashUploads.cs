using System;
using BepInEx.Logging;
using HarmonyLib;

// 1.46.0: the client sends every error and exception, and the game's own bug and abuse reports, to the original developer's
// Sentry project. Nothing leaves this PC any more: the one place that opens the request is skipped. The game still writes the
// errors in Player.log, and the logs it uploads go to the server the player is on.
public static class NoCrashUploads
{
    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        try
        {
            var send = AccessTools.Method(AccessTools.TypeByName("Unity3DRavenCS.Unity3DRavenCS"), "Send");
            if (send == null)
            {
                logger.LogWarning("Crash report uploads not blocked: client method not found.");
                return;
            }
            harmony.Patch(send, prefix: new HarmonyMethod(typeof(NoCrashUploads), nameof(Skip)));
            logger.LogInfo("Crash report uploads off.");
        }
        catch (Exception e)
        {
            logger.LogWarning("Crash report uploads not blocked: " + e.GetType().Name + " " + e.Message);
        }
    }

    // Returning false skips the original method.
    private static bool Skip()
    {
        return false;
    }
}
