using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Steamworks;

// 1.27.0: this client always builds ExternalAuthServiceSteam, and IsActive is hardcoded true, so the
// username and password screen never opens. A game whose Steam API did not start used to call
// GetAuthSessionTicket anyway (and GetCurrentGameLanguage throws before that). With Steam not running,
// the plugin skips the relaunch through Steam, answers the Steam calls the load makes, and reports
// IsActive false so the game shows its own login screen. The server accepts that login with or without
// network.json passwordLogin (that switch only forces a new Steam player to register).
public static class NonSteamLogin
{
    private static ManualLogSource log;
    private static bool announced;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        Patch(harmony, AccessTools.Method(typeof(SteamAPI), nameof(SteamAPI.RestartAppIfNecessary)), nameof(SkipRelaunchWhenSteamIsClosed));
        Patch(harmony, AccessTools.PropertyGetter(typeof(ExternalAuthServiceSteam), "IsActive"), nameof(PasswordLoginWhenSteamIsOff));
        Patch(harmony, AccessTools.Method(typeof(SteamApps), nameof(SteamApps.GetCurrentGameLanguage)), nameof(EmptyLanguageWithoutSteam));
        Patch(harmony, AccessTools.Method(typeof(SteamApps), nameof(SteamApps.GetCurrentBetaName)), nameof(NoBetaWithoutSteam));
        logger.LogInfo("Username and password login when Steam is not running.");
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix)
    {
        if (target == null)
        {
            log.LogWarning("Password login " + prefix + " off: method not found.");
            return;
        }
        try
        {
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(NonSteamLogin), prefix));
        }
        catch (Exception e)
        {
            log.LogWarning("Password login " + prefix + " off: " + e.GetType().Name + " " + e.Message);
        }
    }

    // SteamManager.Awake calls RestartAppIfNecessary(AppId_t.Invalid). Without a running Steam client that
    // relaunches the game through Steam and then quits. Skipping it lets Init fail and the game continue.
    private static bool SkipRelaunchWhenSteamIsClosed(ref bool __result)
    {
        try
        {
            if (SteamAPI.IsSteamRunning()) return true;
        }
        catch (Exception e)
        {
            log.LogWarning("Could not ask whether Steam is running (" + e.GetType().Name + "). The game decides.");
            return true;
        }
        __result = false;
        return false;
    }

    // The original getter returns true. False sends LoginStateMachine to the username and password screen.
    private static bool PasswordLoginWhenSteamIsOff(ref bool __result)
    {
        if (SteamIsReady()) return true;
        if (!announced)
        {
            announced = true;
            log.LogInfo("Steam is not running: the game's username and password screen is used.");
        }
        __result = false;
        return false;
    }

    // TextMachine.Init calls this when no language was chosen. Without Steam it throws and the load stops.
    private static bool EmptyLanguageWithoutSteam(ref string __result)
    {
        if (SteamIsReady()) return true;
        __result = "";
        return false;
    }

    private static bool NoBetaWithoutSteam(ref bool __result, ref string pchName)
    {
        if (SteamIsReady()) return true;
        pchName = null;
        __result = false;
        return false;
    }

    private static bool SteamIsReady()
    {
        try
        {
            return SteamManager.Initialized;
        }
        catch
        {
            return false;
        }
    }
}
