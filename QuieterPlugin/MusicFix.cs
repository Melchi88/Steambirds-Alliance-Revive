using System;
using System.Reflection;
using BepInEx.Logging;
using DarkTonic.MasterAudio;
using HarmonyLib;
using SpryFox.Common;
using UnityEngine;

// 1.26.0: the game's own SteambirdsAudioMixer picks a track every frame (title screen, the server role,
// the terrain, a boss nearby) and plays it on the PlaylistControllers "GeneralMusic" and "Ambient".
// The tracks are the game's (sounds config: music_rebelcitylayer_general_loop, music_overworld_general_loop,
// music_dungeon_general_loop, music_dungeon_boss_loop, music_trailmini_vibey_loop, the Meowza tracks, ...).
// HandlePlaylistsBasedOnLocation throws while the config or the terrain is still missing, and the old patch
// swallowed that, so a frame that threw never started the song. This runs the same choice with those nulls
// skipped. It also raises the general music from the menu volume once play starts outside a building: the
// mixer only does that fade when insideBuilding changes, and a world or dungeon entered directly never does.
public static class MusicFix
{
    private static ManualLogSource log;
    private static Type mixerType;
    private static FieldInfo menuVolumeField;
    private static FieldInfo gameVolumeField;
    private static FieldInfo insideBuildingField;
    private static FieldInfo bossFightField;
    private static FieldInfo musicOverrideField;

    private static bool loggedMissingController;
    private static float missingSince = -1f;
    private static bool loggedException;
    private static string lastMusic = "\0";
    private static string lastAmbient = "\0";
    private static string failedMusic;
    private static float retryMusicAt;
    private static string failedAmbient;
    private static float retryAmbientAt;

    public static bool Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        mixerType = AccessTools.TypeByName("SteambirdsAudioMixer");
        MethodInfo method = mixerType != null ? AccessTools.Method(mixerType, "HandlePlaylistsBasedOnLocation") : null;
        if (method == null)
        {
            log.LogWarning("Location music off: HandlePlaylistsBasedOnLocation not found.");
            return false;
        }
        menuVolumeField = AccessTools.Field(mixerType, "generalMusicMenuVolume");
        gameVolumeField = AccessTools.Field(mixerType, "generalMusicNotInMenuVolume");
        insideBuildingField = AccessTools.Field(mixerType, "insideBuilding");
        bossFightField = AccessTools.Field(mixerType, "bossFight");
        musicOverrideField = AccessTools.Field(mixerType, "musicTrackOverride");
        try
        {
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(MusicFix), nameof(Instead)));
        }
        catch (Exception e)
        {
            log.LogWarning("Location music off: " + e.GetType().Name + " " + e.Message);
            return false;
        }
        log.LogInfo("Location music on.");
        return true;
    }

    // Skip the original: it throws on a null config or terrain and then that frame plays nothing.
    private static bool Instead(object __instance)
    {
        try
        {
            Tick(__instance);
        }
        catch (Exception e)
        {
            if (!loggedException)
            {
                loggedException = true;
                log.LogWarning("Location music: " + e.GetType().Name + " " + e.Message);
            }
        }
        return false;
    }

    private static void Tick(object mixer)
    {
        PlaylistController music = PlaylistController.InstanceByName("GeneralMusic", false);
        PlaylistController ambient = PlaylistController.InstanceByName("Ambient", false);
        if (music == null || ambient == null)
        {
            if (missingSince < 0f) missingSince = Time.unscaledTime;
            if (!loggedMissingController && Time.unscaledTime - missingSince > 5f)
            {
                loggedMissingController = true;
                log.LogWarning("Location music: PlaylistController " +
                    (music == null ? "GeneralMusic " : "") + (ambient == null ? "Ambient " : "") + "is not in the scene.");
            }
            return;
        }
        missingSince = -1f;

        SoundConfig sounds = SBConfig.Instance != null ? SBConfig.Instance.GetSoundsConfig() : null;
        if (sounds == null) return;

        GameClient client = GameClient.Instance;
        bool menu = client != null && (
            client.ClientUIState == GameClient.ClientUIStateEnum.Initial ||
            client.ClientUIState == GameClient.ClientUIStateEnum.JoiningServer ||
            client.ClientUIState == GameClient.ClientUIStateEnum.LoggingIn ||
            client.ClientUIState == GameClient.ClientUIStateEnum.EarlyAccessMessage ||
            client.ClientUIState == GameClient.ClientUIStateEnum.EventsAndNews);
        if (client == null || !client.IsConnectedToServer() || menu)
        {
            MaybePlay(music, Track(sounds.customMusicTracks, "TitleScreen"), ref failedMusic, ref retryMusicAt, ref lastMusic, "Music");
            Pause(ambient);
            Note(ref lastAmbient, "", "Ambient");
            return;
        }

        string clip = Track(sounds.generalMusicTracks, client.ConnectedServerRole);
        string overrideTrack = musicOverrideField != null ? musicOverrideField.GetValue(null) as string : null;
        TerrainConfig terrain = client.CurrentTerrainConfig;
        if (!string.IsNullOrEmpty(overrideTrack))
        {
            clip = overrideTrack;
        }
        else if (terrain != null)
        {
            if (!string.IsNullOrEmpty(terrain.musicTrack)) clip = terrain.musicTrack;
            bool boss = false;
            if (bossFightField != null && bossFightField.GetValue(null) is bool bossOn) boss = bossOn;
            if (boss)
            {
                string bossTrack = Track(sounds.bossFightMusicTracks, client.ConnectedServerRole);
                if (!string.IsNullOrEmpty(terrain.bossMusicTrack)) bossTrack = terrain.bossMusicTrack;
                if (!string.IsNullOrEmpty(bossTrack)) clip = bossTrack;
            }
        }
        MaybePlay(music, clip, ref failedMusic, ref retryMusicAt, ref lastMusic, "Music");
        RaiseVolumeOutside(mixer, music);

        string amb = Track(sounds.ambientTracks, client.ConnectedServerRole);
        if (terrain != null && !string.IsNullOrEmpty(terrain.ambientTrack)) amb = terrain.ambientTrack;
        MaybePlay(ambient, amb, ref failedAmbient, ref retryAmbientAt, ref lastAmbient, "Ambient");
    }

    // The mixer fades the general music up to the in-game volume only when insideBuilding changes. Starting
    // already outside (a dungeon or the world, with no hangar in between) leaves it at the menu volume.
    private static void RaiseVolumeOutside(object mixer, PlaylistController music)
    {
        if (mixer == null || music == null || !music.ControllerIsReady) return;
        GameClient client = GameClient.Instance;
        if (client == null || client.ClientUIState != GameClient.ClientUIStateEnum.PlayingGame) return;
        string inside = insideBuildingField != null ? insideBuildingField.GetValue(null) as string : null;
        if (inside != null && inside != "outside") return;
        if (MasterAudio.SafeInstance == null) return;

        float menuVolume = menuVolumeField != null ? (float)menuVolumeField.GetValue(mixer) : 0f;
        float gameVolume = gameVolumeField != null ? (float)gameVolumeField.GetValue(mixer) : 1f;
        if (gameVolume <= menuVolume + 0.05f) return;
        float master = MasterAudio.PlaylistMasterVolume;
        if (master <= 0.0001f) return;
        float linear = music.PlaylistVolume / master;
        if (linear <= menuVolume + 0.02f) music.PlaylistVolume = gameVolume;
    }

    private static string Track<TKey>(System.Collections.Generic.Dictionary<TKey, string> table, TKey key)
    {
        if (table == null) return null;
        return table.GetDefault(key, null);
    }

    private static void Pause(PlaylistController controller)
    {
        if (controller != null && controller.ControllerIsReady) controller.PausePlaylist();
    }

    private static void MaybePlay(PlaylistController controller, string clipName, ref string failed, ref float retryAt, ref string noted, string label)
    {
        if (controller == null) return;
        if (string.IsNullOrEmpty(clipName))
        {
            Pause(controller);
            Note(ref noted, "", label);
            return;
        }
        if (!controller.IsSongPlaying(clipName))
        {
            if (!controller.ControllerIsReady) return;
            if (failed == clipName && Time.unscaledTime < retryAt) return;
            if (!controller.TriggerPlaylistClip(clipName))
            {
                failed = clipName;
                retryAt = Time.unscaledTime + 2f;
                if (noted != "!" + clipName)
                {
                    noted = "!" + clipName;
                    log.LogWarning("Location music: no clip '" + clipName + "' on " + controller.ControllerName + ".");
                }
                return;
            }
            failed = null;
        }
        if (controller.PlaylistState == PlaylistController.PlaylistStates.Paused)
            controller.UnpausePlaylist();
        Note(ref noted, clipName, label);
    }

    private static void Note(ref string noted, string clipName, string label)
    {
        string shown = clipName ?? "";
        if (noted == shown) return;
        noted = shown;
        log.LogInfo(label + " " + (shown.Length == 0 ? "(paused)" : shown));
    }
}
