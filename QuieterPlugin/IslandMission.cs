using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

// 1.29.0: the open world's island mission shows again ("Free <zone> from Imperial control", "Kill N remaining bosses guarding
// Meowza", "Take down the Great Leader Meowza").
//
// The client still has the whole mission (ActiveQuestUI.SetupIslandQuest, QuestPopupUI.ShowIslandQuest, the quest_island_*
// texts), but the global config of this build (201219) sets completelyDisableIslandQuests to true. With it,
// QuestManager.GetConnectedIslandQuestId returns null, the welcome skips the "new mission" notice and
// ClientReceiveIslandQuestNotification is ignored, so the mission never shows. Nothing else in the client reads that flag.
// This sets it to false on the config the game hands out (SBConfig.GetGlobalConfig, also when the config is read again).
// The server sends the count (Server\World\WorldServer.Meowza.cs) and makes the mission the active quest in the world welcome.
public static class IslandMission
{
    private static ManualLogSource log;
    private static bool announced;

    public static void Apply(Harmony harmony, ManualLogSource logger, bool enabled)
    {
        log = logger;
        if (!enabled) return;
        MethodInfo target = AccessTools.Method(typeof(SBConfig), "GetGlobalConfig");
        if (target == null)
        {
            logger.LogWarning("Island mission off: SBConfig.GetGlobalConfig was not found.");
            return;
        }
        try
        {
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(IslandMission), nameof(AfterGetGlobalConfig)));
            logger.LogInfo("Island mission on: completelyDisableIslandQuests is turned off.");
        }
        catch (Exception e)
        {
            logger.LogWarning("Island mission off: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static void AfterGetGlobalConfig(GlobalConfig __result)
    {
        if (__result == null || !__result.completelyDisableIslandQuests) return;
        __result.completelyDisableIslandQuests = false;
        if (announced) return;
        announced = true;
        log.LogInfo("Island mission: the game's completelyDisableIslandQuests was true, now false.");
    }
}
