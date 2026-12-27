using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using PathologicalGames;
using UnityEngine;

// Export mode, part 4 (1.34.0): one picture of every quick chat the game draws over a unit ("quick_chat" of the configBinary with a
// prefabName: Enemy_Exclamation, Warning, ThumbsUp...). The Enemy AI editor shows them next to the ids of a state's
// "Icon over the head" (the emote an enemy shows, sent by the server as ClientProximityChat from the unit).
//
// A quick chat is a prefab of the "UI" pool (QuickChatConfig.prefabName) that SpeechBubbleManager.LateUpdate spawns, takes out of
// the canvas when isInUILayer is false, and hands to its FollowScript, which keeps it on the unit. The ones drawn on the screen
// canvas (isInUILayer true: RRR) are not over a unit and are skipped. The prefab is spawned the same way under the render root,
// its particle systems are simulated and its animations sampled at a few moments, and the moment with the most ink is kept, drawn
// with the effects' camera and blending (GameFilesExport.Effects.cs) into <output>\emotes\<id>.png.
public partial class GameFilesExport
{
    // Seconds after the quick chat appears. Most pop in, so the first moments can be small or empty.
    private static readonly float[] EmoteMoments = { 0.4f, 0.8f, 1.3f, 2f, 3f };
    private const float EmoteMaxHalf = 20f;

    private readonly SortedDictionary<string, float> emoteHalves = new SortedDictionary<string, float>(StringComparer.Ordinal);
    private int emoteTotal;

    private IEnumerator ExportEmotes()
    {
        List<QuickChatConfig> emotes = EmoteList();
        emoteTotal = emotes.Count;
        if (emotes.Count == 0)
        {
            AddProblem("the game has no quick chat drawn over a unit: no icon pictures");
            yield break;
        }

        SpawnPool ui = FindPool("UI");
        float giveUp = Time.realtimeSinceStartup + PfxPoolWaitSeconds;
        while (ui == null && Time.realtimeSinceStartup < giveUp)
        {
            yield return null;
            ui = FindPool("UI");
        }
        if (ui == null)
        {
            AddProblem("the UI pool does not exist: no icon pictures");
            yield break;
        }

        Directory.CreateDirectory(Path.Combine(outputFolder, "emotes"));
        for (int i = 0; i < emotes.Count; i++)
        {
            ExportEmote(emotes[i], ui);
            Progress(4, "icons", i + 1, emotes.Count, 76, 83);
            yield return null;
        }
        Info("Export mode: " + emoteHalves.Count + " of " + emoteTotal + " icons drawn.");
    }

    private void ExportEmote(QuickChatConfig emote, SpawnPool ui)
    {
        string id = emote.humanReadableID ?? "";
        string key = id.ToLowerInvariant();
        if (key.Length == 0 || emoteHalves.ContainsKey(key))
            return;
        if (!ui.prefabs.ContainsKey(emote.prefabName))
        {
            AddProblem("icon " + id + ": the prefab " + emote.prefabName + " is not in the UI pool");
            return;
        }

        Transform prefab = ui.prefabs[emote.prefabName];
        Transform instance = null;
        var layers = new Dictionary<GameObject, int>();
        ParticleSystem[] systems = new ParticleSystem[0];
        Animator[] animators = new Animator[0];
        Animation[] animations = new Animation[0];
        try
        {
            // SpeechBubbleManager spawns it out of the canvas; its FollowScript (no unit to follow here) puts it on the pivot.
            instance = ui.Spawn(prefab, renderRoot);
            instance.localPosition = Vector3.zero;
            instance.localRotation = Quaternion.identity;

            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || layers.ContainsKey(child.gameObject))
                    continue;
                layers[child.gameObject] = child.gameObject.layer;
                child.gameObject.layer = ExportLayer;
            }

            systems = instance.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem system in systems)
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.useAutoRandomSeed = false;
                system.randomSeed = 20201219u;
            }
            animators = instance.GetComponentsInChildren<Animator>(true);
            animations = instance.GetComponentsInChildren<Animation>(true);

            Vector3 pivot = renderRoot.position;

            // Pass 1: a wide frame, to find how far it reaches from the pivot (a quick chat floats above the unit).
            float reach = 0f;
            foreach (float moment in EmoteMoments)
            {
                PlayEmote(systems, animators, animations, moment);
                Color32[] wide = CaptureEffect(pivot, EmoteMaxHalf);
                reach = Mathf.Max(reach, ReachOf(wide, EmoteMaxHalf));
            }
            if (reach <= 0f)
            {
                AddProblem("icon " + id + ": nothing to draw (" + emote.prefabName + ")");
                return;
            }

            // Pass 2: a tight frame; keep the moment with the most ink.
            float half = Mathf.Clamp(Mathf.Ceil(reach * 1.1f * 100f) / 100f, 0.5f, EmoteMaxHalf);
            Color32[] best = null;
            long bestInk = -1;
            foreach (float moment in EmoteMoments)
            {
                PlayEmote(systems, animators, animations, moment);
                Color32[] picture = CaptureEffect(pivot, half);
                long ink = InkOf(picture);
                if (ink > bestInk)
                {
                    bestInk = ink;
                    best = picture;
                }
            }
            if (best == null || bestInk <= 0)
            {
                AddProblem("icon " + id + ": the picture is empty (" + emote.prefabName + ")");
                return;
            }

            pictureTexture.SetPixels32(best);
            File.WriteAllBytes(Path.Combine(Path.Combine(outputFolder, "emotes"), FileName(key)), pictureTexture.EncodeToPNG());
            emoteHalves[key] = half;
        }
        catch (Exception e)
        {
            AddProblem("icon " + id + ": " + e.GetType().Name + " " + e.Message);
        }
        finally
        {
            foreach (ParticleSystem system in systems)
            {
                try { if (system != null) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); } catch { }
            }
            foreach (KeyValuePair<GameObject, int> pair in layers)
            {
                if (pair.Key != null)
                    pair.Key.layer = pair.Value;
            }
            if (instance != null)
            {
                try { ui.Despawn(instance); } catch { }
            }
        }
    }

    // The quick chat as it looks "seconds" after it appears: particles simulated from the start, animations sampled at that time.
    private static void PlayEmote(ParticleSystem[] systems, Animator[] animators, Animation[] animations, float seconds)
    {
        SimulateEffect(systems, seconds);
        foreach (Animator animator in animators)
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
                continue;
            try
            {
                animator.Rebind();
                animator.Update(seconds);
            }
            catch
            {
                // Drawn as it is.
            }
        }
        foreach (Animation animation in animations)
        {
            if (animation == null || !animation.isActiveAndEnabled || animation.clip == null)
                continue;
            try
            {
                AnimationState state = animation[animation.clip.name];
                if (state == null)
                    continue;
                animation.Play(animation.clip.name);
                state.time = Mathf.Min(seconds, state.length);
                animation.Sample();
            }
            catch
            {
                // Drawn as it is.
            }
        }
    }

    // Every quick chat drawn over a unit (a prefabName, not on the screen canvas), by id.
    private static List<QuickChatConfig> EmoteList()
    {
        var list = new List<QuickChatConfig>();
        try
        {
            SBConfig config = SBConfig.Instance;
            if (config != null && config.QuickChatConfigs != null && config.QuickChatConfigs.configsByStringId != null)
            {
                foreach (KeyValuePair<string, QuickChatConfig> pair in config.QuickChatConfigs.configsByStringId)
                {
                    QuickChatConfig emote = pair.Value;
                    if (emote == null || string.IsNullOrEmpty(emote.prefabName) || emote.isInUILayer)
                        continue;
                    if (string.IsNullOrEmpty(emote.humanReadableID))
                        emote.humanReadableID = pair.Key;
                    list.Add(emote);
                }
            }
        }
        catch (Exception e)
        {
            Warn("could not read the quick chats: " + e.GetType().Name + " " + e.Message);
        }
        list.Sort((a, b) => string.Compare(a.humanReadableID, b.humanReadableID, StringComparison.OrdinalIgnoreCase));
        return list;
    }
}
