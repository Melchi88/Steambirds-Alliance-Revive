using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using PathologicalGames;
using UnityEngine;

// Export mode, part 3: one picture of every looping visual effect of the client ("statefulEffects" of the configBinary:
// tankShield, detectionZone_1, enemyShieldZone_2, paladinSword_3...). The map editor and the Enemy AI editor show them
// next to the names, so the right effect is easy to pick.
//
// An effect is a prefab of the "PFX" pool (StatefulEffectConfig.loopPrefab) that the game parents to a unit while the effect
// lasts (StatefulEffectInstance.Start). It is mostly particle systems, so the pictures cannot be taken like the ones of the
// units (a still mesh): the prefab is spawned the same way, its particle systems are simulated for a moment and the frame
// is drawn with the same top camera. The picture is centered on the pivot of the unit that carries the effect, so "half"
// (half of the side in world units) also tells how big the effect is next to the unit.
//
// Unlike the units, the effects glow: most are additive. The picture is drawn over black and over white; the alpha is the
// larger of "what the white background shows through" (alpha blending) and "the brightest channel over black" (additive
// light), and the color is divided by that alpha, so a glow keeps its hue and fades out where it fades in the game.
public partial class GameFilesExport
{
    // Moments (seconds after the effect starts) the effect is drawn at. The one with the most light is kept: a ring that is
    // pulsing, or a burst that has not started yet, does not give a thumbnail that tells nothing.
    private static readonly float[] EffectMoments = { 0.7f, 1.4f, 2.2f, 3.2f };

    // Largest half side of an effect picture (world units). A beam longer than this is cropped.
    private const float EffectMaxHalf = 40f;
    private const float PfxPoolWaitSeconds = 30f;
    private const byte EffectInkThreshold = 6;

    private readonly SortedDictionary<string, float> effectHalves = new SortedDictionary<string, float>(StringComparer.Ordinal);
    private int effectTotal;

    private IEnumerator ExportEffects()
    {
        List<StatefulEffectConfig> effects = EffectList();
        effectTotal = effects.Count;
        if (effects.Count == 0)
        {
            AddProblem("the game has no statefulEffects: no effect pictures");
            yield break;
        }

        // The pool is made by the scene; it may be a moment later than the floor assets and the planes.
        float giveUp = Time.realtimeSinceStartup + PfxPoolWaitSeconds;
        SpawnPool pfx = FindPool("PFX");
        while (pfx == null && Time.realtimeSinceStartup < giveUp)
        {
            yield return null;
            pfx = FindPool("PFX");
        }
        if (pfx == null)
        {
            AddProblem("the PFX pool does not exist: no effect pictures");
            yield break;
        }

        Directory.CreateDirectory(Path.Combine(outputFolder, "effects"));
        for (int i = 0; i < effects.Count; i++)
        {
            ExportEffect(effects[i], pfx);
            Progress(3, "visual effects", i + 1, effects.Count, 68, 76);
            // A frame between effects keeps the window answering and lets the pool settle.
            yield return null;
        }
        Info("Export mode: " + effectHalves.Count + " of " + effectTotal + " effects drawn.");
    }

    private void ExportEffect(StatefulEffectConfig effect, SpawnPool pfx)
    {
        string key = effect.name.ToLowerInvariant();
        if (effectHalves.ContainsKey(key))
            return;
        if (string.IsNullOrEmpty(effect.loopPrefab))
        {
            AddProblem("effect " + effect.name + ": it has no loopPrefab");
            return;
        }
        if (!pfx.prefabs.ContainsKey(effect.loopPrefab))
        {
            AddProblem("effect " + effect.name + ": the prefab " + effect.loopPrefab + " is not in the PFX pool");
            return;
        }

        Transform prefab = pfx.prefabs[effect.loopPrefab];
        Transform instance = null;
        var layers = new Dictionary<GameObject, int>();
        ParticleSystem[] systems = new ParticleSystem[0];
        try
        {
            // The same calls as StatefulEffectInstance.Start.
            instance = pfx.Spawn(prefab, renderRoot);
            // A prefab with a FollowScript (the detection zones) is placed by that script, and the position saved in its asset is
            // where it was left while the game was made (7, -7.3...): the picture centers it on the unit.
            instance.localPosition = instance.GetComponent<FollowScript>() != null ? Vector3.zero : prefab.localPosition;
            instance.localRotation = prefab.localRotation;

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
                // The same random numbers every time, so the same effect gives the same picture.
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                system.useAutoRandomSeed = false;
                system.randomSeed = 20201219u;
            }

            Vector3 pivot = renderRoot.position;

            // Pass 1: the whole effect in a wide frame, to find how far it reaches from the pivot.
            float reach = 0f;
            foreach (float moment in EffectMoments)
            {
                SimulateEffect(systems, moment);
                Color32[] wide = CaptureEffect(pivot, EffectMaxHalf);
                reach = Mathf.Max(reach, ReachOf(wide, EffectMaxHalf));
            }
            if (reach <= 0f)
            {
                AddProblem("effect " + effect.name + ": nothing to draw (" + effect.loopPrefab + ")");
                return;
            }

            // Pass 2: a tight frame; keep the moment with the most light.
            float half = Mathf.Clamp(Mathf.Ceil(reach * 1.1f * 100f) / 100f, 0.5f, EffectMaxHalf);
            Color32[] best = null;
            long bestInk = -1;
            foreach (float moment in EffectMoments)
            {
                SimulateEffect(systems, moment);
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
                AddProblem("effect " + effect.name + ": the picture is empty (" + effect.loopPrefab + ")");
                return;
            }

            pictureTexture.SetPixels32(best);
            File.WriteAllBytes(Path.Combine(Path.Combine(outputFolder, "effects"), FileName(key)), pictureTexture.EncodeToPNG());
            effectHalves[key] = half;
        }
        catch (Exception e)
        {
            AddProblem("effect " + effect.name + ": " + e.GetType().Name + " " + e.Message);
        }
        finally
        {
            foreach (ParticleSystem system in systems)
            {
                try { if (system != null) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); } catch { }
            }
            // Pooled objects go back to the game with their own layers.
            foreach (KeyValuePair<GameObject, int> pair in layers)
            {
                if (pair.Key != null)
                    pair.Key.layer = pair.Value;
            }
            if (instance != null)
            {
                try { pfx.Despawn(instance); } catch { }
            }
        }
    }

    // Plays every particle system from the start up to "seconds" (the top ones; each takes its children along).
    private static void SimulateEffect(ParticleSystem[] systems, float seconds)
    {
        foreach (ParticleSystem system in systems)
        {
            if (system == null || !system.gameObject.activeInHierarchy)
                continue;
            Transform parent = system.transform.parent;
            if (parent != null && parent.GetComponentInParent<ParticleSystem>() != null)
                continue;
            system.Simulate(seconds, true, true, true);
        }
    }

    // One picture of the effect, centered on the pivot: "half" is half of its side in world units.
    private Color32[] CaptureEffect(Vector3 pivot, float half)
    {
        exportCamera.transform.position = new Vector3(pivot.x, pivot.y, pivot.z - 50f);
        exportCamera.transform.rotation = Quaternion.identity;
        exportCamera.orthographicSize = half;
        exportCamera.nearClipPlane = 1f;
        exportCamera.farClipPlane = 130f;

        Color32[] overBlack = Capture(new Color(0f, 0f, 0f, 0f));
        Color32[] overWhite = Capture(new Color(1f, 1f, 1f, 0f));
        return CombineEffect(overBlack, overWhite);
    }

    // Alpha: the larger of what the white shows through and the brightest channel over black. Color: over black, divided by it.
    private static Color32[] CombineEffect(Color32[] overBlack, Color32[] overWhite)
    {
        const int scale = RenderSize / PictureSize;
        const float samples = scale * scale;
        var result = new Color32[PictureSize * PictureSize];
        for (int y = 0; y < PictureSize; y++)
        {
            for (int x = 0; x < PictureSize; x++)
            {
                float alpha = 0f, red = 0f, green = 0f, blue = 0f;
                for (int dy = 0; dy < scale; dy++)
                {
                    for (int dx = 0; dx < scale; dx++)
                    {
                        int i = (y * scale + dy) * RenderSize + x * scale + dx;
                        Color32 black = overBlack[i];
                        Color32 white = overWhite[i];
                        float seen = 1f - ((white.r - black.r) + (white.g - black.g) + (white.b - black.b)) / (3f * 255f);
                        float light = Mathf.Max(black.r, Mathf.Max(black.g, black.b)) / 255f;
                        float a = Mathf.Clamp01(Mathf.Max(seen, light));
                        // Premultiplied sums: the color over black already carries its alpha (or its light).
                        alpha += a;
                        red += black.r;
                        green += black.g;
                        blue += black.b;
                    }
                }
                alpha /= samples;
                red /= samples;
                green /= samples;
                blue /= samples;

                int o = y * PictureSize + x;
                if (alpha < 1f / 255f)
                {
                    result[o] = new Color32(0, 0, 0, 0);
                    continue;
                }
                result[o] = new Color32(ToByte(red / alpha), ToByte(green / alpha), ToByte(blue / alpha), ToByte(alpha * 255f));
            }
        }
        return result;
    }

    // How far (world units, either axis) the drawn pixels are from the center of a picture that is 2 * half wide.
    private static float ReachOf(Color32[] picture, float half)
    {
        int minX = PictureSize, minY = PictureSize, maxX = -1, maxY = -1;
        for (int y = 0; y < PictureSize; y++)
        {
            for (int x = 0; x < PictureSize; x++)
            {
                if (picture[y * PictureSize + x].a <= EffectInkThreshold)
                    continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0)
            return 0f;
        float center = PictureSize / 2f;
        float cells = Mathf.Max(Mathf.Max(center - minX, maxX + 1 - center), Mathf.Max(center - minY, maxY + 1 - center));
        return cells / center * half;
    }

    private static long InkOf(Color32[] picture)
    {
        long ink = 0;
        for (int i = 0; i < picture.Length; i++)
            ink += picture[i].a;
        return ink;
    }

    // Every effect of the game (SBConfig.statefulEffects), by name.
    private static List<StatefulEffectConfig> EffectList()
    {
        var list = new List<StatefulEffectConfig>();
        try
        {
            SBConfig config = SBConfig.Instance;
            if (config != null && config.statefulEffects != null)
            {
                foreach (KeyValuePair<short, StatefulEffectConfig> pair in config.statefulEffects)
                {
                    if (pair.Value != null && !string.IsNullOrEmpty(pair.Value.name))
                        list.Add(pair.Value);
                }
            }
        }
        catch (Exception e)
        {
            Warn("could not read the effects: " + e.GetType().Name + " " + e.Message);
        }
        list.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
        return list;
    }
}
