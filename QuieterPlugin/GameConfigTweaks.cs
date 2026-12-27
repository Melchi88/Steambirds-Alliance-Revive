using System;
using BepInEx.Logging;
using UnityEngine;

// 1.31.0: values of the game's own config that this server wants different. They are numbers and switches, not behavior, so they
// are changed once on the loaded config (checked again once a second, so a config read again is fixed too) instead of patching the
// code that reads them. This replaces IslandMission.cs and WorldPlayerRadar.cs, which patched methods that run every frame.
//
//  - Island mission (config global.completelyDisableIslandQuests, true in build 201219). The client still has the whole mission
//    (ActiveQuestUI.SetupIslandQuest, QuestPopupUI.ShowIslandQuest, the quest_island_* texts), but with the flag on
//    QuestManager.GetConnectedIslandQuestId returns null, the welcome skips the "new mission" notice and
//    ClientReceiveIslandQuestNotification is ignored. Nothing else in the client reads the flag. The server sends the count
//    (Server\World\WorldServer.Meowza.cs) and makes the mission the active quest in the world welcome.
//  - (1.31.1: the death GIF switch global.captureAndUploadDeathGif is no longer set: GifClips.cs makes the GIF of a death itself.)
//  - Legacy speed engines (items engine_speed_1..10). Build 201219 marks them as obsolete tier 999, which blocks normal engines
//    from replacing them in auto-equip and inventory comparisons. They are put back as tier 1..10, not obsolete, with the old
//    superspeed curve of the older depots (0.11.1).
//  - (1.32.0) The pre-release plane classes: hidden until unlocked, each with its own unlock item (PreReleasePlanes.Tick).
public static class GameConfigTweaks
{
    private static ManualLogSource log;
    private static bool islandMission;
    private static float nextCheck;
    private static bool enginesDone;
    private static bool enginesWarned;
    private static bool islandAnnounced;

    public static void Configure(ManualLogSource logger, bool island)
    {
        log = logger;
        islandMission = island;
        DigMissionQuest.Configure(logger);
    }

    // Called from QuieterPlugin.Update: once a second until the config is there, then only to keep the values.
    public static void Tick()
    {
        if (Time.realtimeSinceStartup < nextCheck) return;
        nextCheck = Time.realtimeSinceStartup + (enginesDone ? 1f : 2f);

        SBConfig config = SBConfig.Instance;
        if (config == null) return;

        try
        {
            GlobalConfig global = config.GetGlobalConfig();
            if (global != null)
            {
                if (islandMission && global.completelyDisableIslandQuests)
                {
                    global.completelyDisableIslandQuests = false;
                    if (!islandAnnounced)
                    {
                        islandAnnounced = true;
                        log.LogInfo("Island mission on: completelyDisableIslandQuests was true, now false.");
                    }
                }
            }
        }
        catch (Exception e)
        {
            log.LogWarning("Game config tweak skipped this time: " + e.GetType().Name + " " + e.Message);
        }

        if (!enginesDone)
            RestoreLegacySpeedEngines(config);

        PreReleasePlanes.Tick(config);
        DigMissionQuest.Tick();
    }

    private static void RestoreLegacySpeedEngines(SBConfig config)
    {
        try
        {
            // All ten or none: the configs may still be loading.
            var items = new ItemConfig[10];
            for (int tier = 1; tier <= 10; tier++)
            {
                items[tier - 1] = config.GetItemConfig("engine_speed_" + tier);
                if (items[tier - 1] == null) return;
            }

            for (int tier = 1; tier <= 10; tier++)
            {
                ItemConfig item = items[tier - 1];
                item.tier = tier;
                item.obsolete = false;
                item.obsoleteMigrateTo = "";
                item.statMods = new[]
                {
                    new StatMod
                    {
                        name = "superspeedFactor",
                        amount = 1f + 0.07f * tier,
                        math = StatModMath.Multiply,
                        leveling = false,
                        levelingSource = StatMod.LevelingSource.Context
                    }
                };
            }

            enginesDone = true;
            log.LogInfo("Legacy speed engines restored: 10 item configs patched (tier 1..10, superspeed x1.07..x1.70).");
        }
        catch (Exception e)
        {
            if (enginesWarned) return;
            enginesWarned = true;
            log.LogWarning("Legacy speed engines not restored yet: " + e.GetType().Name + " " + e.Message);
        }
    }
}
