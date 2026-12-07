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
//  - Radar (global.radarPlayerCutoff, radarPlayersSoftCap, radarPlayersNonFriendsMin). The radar drops a player farther than the
//    cutoff and keeps only a few of the rest, which hides almost everyone on the open world. The squad rule of the radar
//    (squad.showNonSquadPlayersInRadar is false in the game's config) is not touched here: the server puts the players of a room in
//    one squad (Server\Social\Squads.cs), which is the game's own way to mark them. A friend keeps the game's star and a flockmate
//    keeps the game's other color.
//  - Death GIFs (global.captureAndUploadDeathGif, false in build 201219). The client then saves a GIF of the last seconds when the
//    plane is destroyed (GameClient.OnPlayerPlaneDied -> TriggerDeathGif) and uploads it; GifClips.cs keeps the file on this PC and sends
//    a copy to the server. Only while the GIF recorder is on.
//  - Legacy speed engines (items engine_speed_1..10). Build 201219 marks them as obsolete tier 999, which blocks normal engines
//    from replacing them in auto-equip and inventory comparisons. They are put back as tier 1..10, not obsolete, with the old
//    superspeed curve of the older depots (0.11.1).
public static class GameConfigTweaks
{
    // Farther than any open world the server builds (the client's own radius is 650, and a wider one is still a few thousand).
    // Squared inside the radar, so it stays well under the float range.
    private const float UnlimitedCutoff = 1000000f;
    private const int UnlimitedCount = 100000;

    private static ManualLogSource log;
    private static bool islandMission;
    private static bool playerRadar;
    private static bool deathGif;
    private static float nextCheck;
    private static bool enginesDone;
    private static bool enginesWarned;
    private static bool islandAnnounced;
    private static bool radarAnnounced;
    private static bool deathGifAnnounced;

    public static void Configure(ManualLogSource logger, bool island, bool radar, bool deathClips)
    {
        log = logger;
        islandMission = island;
        playerRadar = radar;
        deathGif = deathClips;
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
                if (deathGif && !global.captureAndUploadDeathGif)
                {
                    global.captureAndUploadDeathGif = true;
                    if (!deathGifAnnounced)
                    {
                        deathGifAnnounced = true;
                        log.LogInfo("Death GIFs on: captureAndUploadDeathGif was false, now true (GifClips.cs keeps the clip and sends a copy).");
                    }
                }
                if (playerRadar && (global.radarPlayerCutoff != UnlimitedCutoff || global.radarPlayersSoftCap != UnlimitedCount ||
                                    global.radarPlayersNonFriendsMin != UnlimitedCount))
                {
                    global.radarPlayerCutoff = UnlimitedCutoff;
                    global.radarPlayersSoftCap = UnlimitedCount;
                    global.radarPlayersNonFriendsMin = UnlimitedCount;
                    if (!radarAnnounced)
                    {
                        radarAnnounced = true;
                        log.LogInfo("Player radar on: every other player, any distance.");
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
