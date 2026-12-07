using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// 1.31.0: switches the game's GIF recorder on. The client has a whole recorder (Moments.Recorder, a component of the Main Camera that
// keeps the last seconds of the picture in a ring of render textures and encodes them as a GIF on request: GameClient.SaveGif, the
// Capture GIF key = Rewired action 72, the clip of a bug or abuse report, the "tutorial_gif" hint), but build 201219 ships the
// component with m_Enabled = 0 on the Main Camera prefab (sharedassets1.assets). GameClient.Recorder returns null while the component
// is disabled, so every GIF path of the client is dead until something enables it. Nothing in the client does, and nothing but the
// client can: it is a flag of the camera's own component, not a config value, a map or a server message.
//
// The settings are the ones in the prefab: 450 px wide (height follows the screen), 8 frames a second, the last 7 seconds (56 frames),
// quality 50, the file loops. The client starts the recording itself once the machine can take it (graphics memory over 900 MB and
// more than 30 fps) and saves to Application.persistentDataPath\GifCapture-<yyyyMMddHHmmssffff>.gif
// (%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\), saying so in the chat.
//
// The camera can be replaced when a scene loads, so the check runs every two seconds: a Recorder that is found disabled is enabled.
//
// Saving is guarded here too (BeforeSaveGif). Recorder.Save returns without a word when the recorder is not recording or has no picture
// yet (a key press a moment after another clip: the recorder was just emptied and is recording again). The game's code around it then never
// hears back: the flag GameClient.isUserTriggeredGifCapturingRunning stays set for good (no clip, and the Capture GIF key dead too), and
// the callback it left on Recorder.OnFileSaved fires later with the next clip's file. So when the recorder cannot save, the game's callback
// is called at once with no file (the key says "could not capture") and Save is not called. A flag that stays set while the recorder is
// idle is cleared too (Watchdog). The GIF of a death does not go through SaveGif since 1.31.1: GifClips.cs copies the recorder's pictures
// itself. What happens to a clip that was saved is in GifClips.cs.
public static class GifRecorder
{
    private const float CheckEvery = 2f;

    // A save in progress also keeps the flag set while the recorder already records again, so only a long stretch counts as stuck.
    private const float StuckAfter = 60f;

    private static ManualLogSource log;
    private static bool wanted;
    private static float nextCheck;
    private static bool announced;
    private static bool warned;
    private static float stuckFor;

    private static FieldInfo framesField;    // Moments.Recorder.m_Frames, the ring of captured pictures
    private static FieldInfo runningField;   // GameClient.isUserTriggeredGifCapturingRunning

    public static void Configure(ManualLogSource logger, bool enabled)
    {
        log = logger;
        wanted = enabled;
    }

    // Guards every save of the game and keeps what the game saves (GifClips). Only when the recorder is switched on (Configure).
    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            framesField = AccessTools.Field(typeof(Moments.Recorder), "m_Frames");
            runningField = AccessTools.Field(typeof(GameClient), "isUserTriggeredGifCapturingRunning");
            MethodInfo method = AccessTools.Method(typeof(GameClient), "SaveGif");
            if (method == null)
            {
                log.LogWarning("GIF clips: GameClient.SaveGif not found, the clips are not kept with their details.");
                return;
            }
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(GifRecorder), nameof(BeforeSaveGif)));
            GifClips.Apply(harmony, log);
        }
        catch (Exception e)
        {
            log.LogWarning("GIF clips: not applied: " + e.GetType().Name + " " + e.Message);
        }
    }

    // False = the game does not call Recorder.Save.
    private static bool BeforeSaveGif(GameClient __instance, ref Action<string> finalCallback)
    {
        string why = null;
        try
        {
            why = WhyNot();
            if (why == null) GifClips.Wrap(__instance, ref finalCallback);
        }
        catch (Exception e)
        {
            log.LogWarning("GIF save not checked: " + e.GetType().Name + " " + e.Message);
        }
        if (why == null) return true;

        log.LogInfo("No GIF saved: " + why + ".");
        Action<string> callback = finalCallback;
        if (callback != null) callback(null);
        return false;
    }

    // Null when the recorder can save a GIF right now, else what is missing.
    private static string WhyNot()
    {
        Camera camera = Camera.main;
        Moments.Recorder recorder = camera != null ? camera.GetComponent<Moments.Recorder>() : null;
        if (recorder == null || !recorder.isActiveAndEnabled) return "the recorder is off";
        if (recorder.State != Moments.RecorderState.Recording) return "the recorder is " + recorder.State.ToString().ToLowerInvariant();

        Queue<RenderTexture> frames = framesField != null ? framesField.GetValue(recorder) as Queue<RenderTexture> : null;
        if (frames != null && frames.Count == 0) return "the recorder has no picture yet";
        return null;
    }

    // Called from QuieterPlugin.Update.
    public static void Tick()
    {
        if (!wanted || Time.realtimeSinceStartup < nextCheck) return;
        nextCheck = Time.realtimeSinceStartup + CheckEvery;

        try
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            Moments.Recorder recorder = camera.GetComponent<Moments.Recorder>();
            if (recorder == null) return;
            if (recorder.enabled)
            {
                Watchdog(recorder);
                return;
            }

            recorder.enabled = true;
            if (!announced)
            {
                announced = true;
                log.LogInfo("GIF recorder on: the Moments.Recorder of the Main Camera was disabled, now enabled (about " +
                            recorder.EstimatedMemoryUse.ToString("0") + " MB of video memory once its buffer is full).");
            }
        }
        catch (Exception e)
        {
            if (warned) return;
            warned = true;
            log.LogWarning("GIF recorder not turned on: " + e.GetType().Name + " " + e.Message);
        }
    }

    // A "saving a GIF" flag that has stayed set for a minute while the recorder records is a save that never reported back: clear it.
    private static void Watchdog(Moments.Recorder recorder)
    {
        GameClient client = GameClient.Instance;
        if (client == null || runningField == null) return;
        if (!(bool)runningField.GetValue(client) || recorder.State != Moments.RecorderState.Recording)
        {
            stuckFor = 0f;
            return;
        }
        stuckFor += CheckEvery;
        if (stuckFor < StuckAfter) return;
        stuckFor = 0f;
        runningField.SetValue(client, false);
        log.LogWarning("A GIF save never reported back; the flag that blocks the next GIF was cleared.");
    }
}
