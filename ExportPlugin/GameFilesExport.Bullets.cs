using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PathologicalGames;
using SteambirdsShared;
using UnityEngine;

// Export mode, part 5 (1.36.0): how the game draws a shot, for the Enemy AI simulator.
//
// A bullet of the client is a sprite colored by a gradient shader ("Sprites/GradientMap": the red channel of the color picks
// the palette, the green one the hue) plus, when it carries an element, particles that follow it. A shot also flashes at the
// gun and throws sparks where it hits. All of it is drawn here by the game itself:
//   <output>\bullets\<config>~<palette>~<hue>.png   one picture per look used by a gun mount, at bullet size 1, nose up,
//                                                   centered on the bullet;
//   <output>\fx\<effect>_<frame>.png                frames of the muzzle flash, of the hits and of the element trails,
//                                                   centered on the bullet or the point of the hit.
// The names and the columns added to units_config.txt are in Shared\Bullets\BulletArt.cs, which the launcher reads too.
//
// The particles are not emitted by the game's ExplicitParticleManager, which shares one system for every bullet and runs on
// the game's clock: a copy of each system is made and fed by the same rules (by time, by distance or all at once), with a
// fixed seed and a fixed step, so the same export gives the same frames.
public partial class GameFilesExport
{
    private const float BulletMaxHalf = 20f;
    private const float FxMaxHalf = 24f;
    private const float FxStep = 1f / 60f;
    // Seconds a trail runs before its first frame: longer than the longest particle of a trail.
    private const float TrailWarmup = 1.7f;

    private sealed class BulletPicture
    {
        public float Half;
        public float Spin;
        public float Pulse;
        public float PulseRate;
        public bool Invisible;
    }

    private sealed class FxStrip
    {
        public float Half;
        public int Frames;
        public float Step;
        // The particles grow with the bullet's size (ExplicitParticlesHolder.doesScaleParticles).
        public bool Scales;
    }

    // One particle system of an effect, and how the game would feed it.
    private sealed class FxSource
    {
        public ParticleSystem Prefab;
        public ExplicitEmissionType EmitBy;
        // All at once: how many particles, and where the system sits and turns when they leave.
        public int Burst;
        public Vector3 Offset;
        public Quaternion Rotation = Quaternion.identity;
        // Follows a bullet and turns with it (fire).
        public bool TurnsWithBullet;
        public bool Scales;
    }

    private sealed class FxEmitter
    {
        public FxSource Source;
        public ParticleSystem System;
        public float NextTime;
        public Vector3 LastPlace;
    }

    private readonly SortedDictionary<string, BulletPicture> bulletPictures = new SortedDictionary<string, BulletPicture>(StringComparer.Ordinal);
    private readonly SortedDictionary<string, FxStrip> fxStrips = new SortedDictionary<string, FxStrip>(StringComparer.Ordinal);
    private int bulletTotal;

    // ------------------------------------------------------------------ the columns of units_config.txt

    // The columns a "gun" line gets after the older ones (each starts with a TAB).
    internal static string BulletColumns(GunMountInfo gmi, GunMountConfig gmc)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        try
        {
            BulletConfig bullet = gmi.bulletConfig;
            return "\t" + (bullet != null ? bullet.name : "") + "\t" + (gmi.bulletPalette ?? "") + "\t" + (gmi.bulletHue ?? "") +
                "\t" + gmi.bulletSize.ToString("R", inv) + "\t" + ElementOf(gmi) + "\t" + (gmc.isShowingFlash ? "1" : "0");
        }
        catch (Exception)
        {
            return "\t\t\t\t1\t\t1";
        }
    }

    // The element whose particles the bullets carry, by the name of the game's particle holder ("" = none). The same test as
    // BulletScript.EstablishParameters and SpawnParticles: an element that lasts no time, or does nothing, is not shown.
    private static string ElementOf(GunMountInfo gmi)
    {
        if (gmi.effectTime <= 0f || (gmi.effectAmount <= 0f && gmi.effectDamage <= 0f))
            return "";
        switch (gmi.effect)
        {
            case EffectType.Burn: return "fire";
            case EffectType.Slow: return "ice";
            case EffectType.Lightning: return "lightning";
            case EffectType.Water: return "water";
            case EffectType.Poison: return "poison";
            default: return "";
        }
    }

    // ------------------------------------------------------------------ the export

    private IEnumerator ExportBullets()
    {
        SpawnPool units = FindPool("Units");
        float giveUp = Time.realtimeSinceStartup + PfxPoolWaitSeconds;
        while (units == null && Time.realtimeSinceStartup < giveUp)
        {
            yield return null;
            units = FindPool("Units");
        }

        if (units == null || !units.prefabs.ContainsKey("bulletSpriteOnly"))
        {
            AddProblem("the Units pool has no bulletSpriteOnly: no bullet pictures");
        }
        else
        {
            Directory.CreateDirectory(Path.Combine(outputFolder, BulletArt.BulletFolder));
            SortedDictionary<string, KeyValuePair<BulletConfig, string[]>> looks = BulletLooks();
            bulletTotal = looks.Count;
            int done = 0;
            foreach (KeyValuePair<string, KeyValuePair<BulletConfig, string[]>> look in looks)
            {
                ExportBulletPicture(look.Key, look.Value.Key, look.Value.Value[0], look.Value.Value[1], units);
                Progress(5, "shots", ++done, looks.Count, 83, 99);
                if (done % ItemsPerFrame == 0)
                    yield return null;
            }
            Info("Export mode: " + bulletPictures.Count + " of " + bulletTotal + " bullet looks drawn.");
        }

        Directory.CreateDirectory(Path.Combine(outputFolder, BulletArt.EffectFolder));
        AllParticlesHolder holder = AllParticlesHolder.Instance;
        SpawnPool pfx = FindPool("PFX");
        if (holder == null || pfx == null)
        {
            AddProblem("the particle effects do not exist: no shot effects");
            yield break;
        }

        // The flash at the gun: the emitters of the prefab the client uses for every shot that is not the local player's.
        if (pfx.prefabs.ContainsKey(Magic.DEFAULT_MUZZLE_FLASH))
            ExportStrip(BulletArt.Muzzle, EmittersOf(pfx.prefabs[Magic.DEFAULT_MUZZLE_FLASH], true), 0f, 0f, 7, 0.045f);
        yield return null;

        // The plain spark of a hit is a prefab of its own, not one of the particle lists.
        ExplicitParticlesHolder spark = holder.Get(BulletArt.Spark);
        if (spark != null && spark.Prefab != null)
        {
            // The client's "BulletHit" is an animated mesh; a build with particle emitters in it is drawn like the others.
            List<FxSource> emitters = EmittersOf(spark.Prefab, false);
            if (emitters.Count > 0)
                ExportStrip(BulletArt.Spark, emitters, 0f, 0f, 8, 0.07f);
            else
                ExportAnimatedStrip(BulletArt.Spark, spark.Prefab, 8);
        }
        yield return null;

        foreach (string element in new[] { "fire", "ice", "lightning", "water", "poison" })
        {
            ExportStrip(element + BulletArt.HitSuffix, HolderSources(holder.Get(element + BulletArt.HitSuffix)), 0f, 0f, 8, 0.1f);
            yield return null;
            ExplicitParticlesHolder trail = holder.Get(element);
            ExportStrip(element, HolderSources(trail), BulletArt.TrailSpeed, TrailWarmup, 6, 0.1f);
            ExportStrip(element + BulletArt.StillSuffix, HolderSources(trail), 0f, TrailWarmup, 6, 0.1f);
            yield return null;
        }
        Info("Export mode: " + fxStrips.Count + " shot effects drawn.");
    }

    // Every look a gun mount of a unit fires: the bullet config, palette and hue the client would give it.
    private SortedDictionary<string, KeyValuePair<BulletConfig, string[]>> BulletLooks()
    {
        var looks = new SortedDictionary<string, KeyValuePair<BulletConfig, string[]>>(StringComparer.Ordinal);
        try
        {
            SBConfig config = SBConfig.Instance;
            foreach (var unit in config.GetAllUnitConfigs())
            {
                if (unit == null || unit.gunMounts == null)
                    continue;
                foreach (GunMountConfig mount in unit.gunMounts)
                {
                    if (mount == null)
                        continue;
                    GunMountInfo gmi = null;
                    try
                    {
                        gmi = GunMountInfo.Get(null, mount, config);
                        BulletConfig bullet = gmi.bulletConfig;
                        if (bullet == null)
                            continue;
                        string palette = gmi.bulletPalette ?? "";
                        string hue = gmi.bulletHue ?? "";
                        string key = BulletArt.Key(bullet.name, palette, hue);
                        if (!looks.ContainsKey(key))
                            looks[key] = new KeyValuePair<BulletConfig, string[]>(bullet, new[] { palette, hue });
                    }
                    catch (Exception)
                    {
                        // A mount with no gun: its line of units_config.txt says it was skipped.
                    }
                    finally
                    {
                        if (gmi != null)
                            GunMountInfo.Put(gmi);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Warn("could not read the gun mounts: " + e.GetType().Name + " " + e.Message);
        }
        return looks;
    }

    // One bullet, set up as BulletScript.ApplyConfig and RefreshPaletteAndHue do, at size 1.
    private void ExportBulletPicture(string key, BulletConfig bullet, string palette, string hue, SpawnPool units)
    {
        Sprite art = bullet.SpriteReference;
        if (art == null)
        {
            AddProblem("bullet " + key + ": no sprite " + bullet.sprite);
            return;
        }
        var picture = new BulletPicture
        {
            Spin = bullet.rotationPerSecond,
            Pulse = bullet.pulseScaleVariationPct,
            PulseRate = bullet.pulsesPerSecond
        };
        if (art.name == BulletArt.InvisibleSprite)
        {
            picture.Invisible = true;
            picture.Half = 0.5f;
            bulletPictures[key] = picture;
            return;
        }

        Transform instance = null;
        SpriteRenderer sprite = null;
        Sprite oldSprite = null;
        Color oldColor = Color.white;
        Vector3 oldScale = Vector3.one;
        int oldLayer = 0;
        try
        {
            instance = units.Spawn(units.prefabs["bulletSpriteOnly"], renderRoot);
            sprite = instance.GetComponent<SpriteRenderer>();
            oldSprite = sprite.sprite;
            oldColor = sprite.color;
            oldScale = instance.localScale;
            oldLayer = instance.gameObject.layer;

            instance.localPosition = new Vector3(bullet.spriteOffset.x, bullet.spriteOffset.y, 0f);
            instance.localRotation = Quaternion.identity;
            instance.localScale = new Vector3(bullet.spriteScale.x, bullet.spriteScale.y, 1f);
            sprite.sprite = art;
            Color color = bullet.spriteColor;
            SBConfig.GradientNames gradients = SBConfig.Instance.GetGradientNames();
            if (palette.Length > 0)
                color.r = gradients.PaletteFromName(palette) / 255f;
            if (hue.Length > 0)
                color.g = gradients.HueFromName(hue) / 255f;
            color.a = 1f;
            sprite.color = color;
            sprite.enabled = true;
            instance.gameObject.layer = ExportLayer;

            Vector3 pivot = renderRoot.position;
            Bounds bounds = sprite.bounds;
            float extent = Mathf.Max(
                Mathf.Max(Mathf.Abs(bounds.min.x - pivot.x), Mathf.Abs(bounds.max.x - pivot.x)),
                Mathf.Max(Mathf.Abs(bounds.min.y - pivot.y), Mathf.Abs(bounds.max.y - pivot.y)));
            if (extent < 0.01f)
            {
                AddProblem("bullet " + key + ": nothing to draw");
                return;
            }
            picture.Half = Mathf.Min(BulletMaxHalf, Mathf.Ceil(extent * 1.04f * 100f) / 100f);
            Color32[] pixels = CaptureEffect(pivot, picture.Half);
            if (InkOf(pixels) <= 0)
            {
                AddProblem("bullet " + key + ": the picture is empty");
                return;
            }
            pictureTexture.SetPixels32(pixels);
            File.WriteAllBytes(Path.Combine(Path.Combine(outputFolder, BulletArt.BulletFolder), FileName(key)), pictureTexture.EncodeToPNG());
            bulletPictures[key] = picture;
        }
        catch (Exception e)
        {
            AddProblem("bullet " + key + ": " + e.GetType().Name + " " + e.Message);
        }
        finally
        {
            // The pooled sprite goes back to the game as it was.
            if (sprite != null)
            {
                sprite.sprite = oldSprite;
                sprite.color = oldColor;
                instance.localScale = oldScale;
                instance.gameObject.layer = oldLayer;
            }
            if (instance != null)
            {
                try { units.Despawn(instance); } catch { }
            }
        }
    }

    // ------------------------------------------------------------------ particles

    // The emitters of a prefab that bursts when it spawns. "atBullet": the client emits them from the bullet's own transform
    // (the muzzle flash); else each emitter sits where it is in the prefab (the spark).
    private static List<FxSource> EmittersOf(Transform prefab, bool atBullet)
    {
        var sources = new List<FxSource>();
        foreach (InstantParticlesEmitter emitter in prefab.GetComponentsInChildren<InstantParticlesEmitter>(true))
        {
            if (emitter == null || emitter.Particles == null)
                continue;
            var source = new FxSource { Prefab = emitter.Particles, EmitBy = ExplicitEmissionType.Initial, Burst = emitter.NumParticles };
            if (!atBullet)
            {
                source.Offset = emitter.transform.position - prefab.position;
                source.Rotation = emitter.transform.rotation;
            }
            sources.Add(source);
        }
        return sources;
    }

    // The systems of an entry of AllParticlesHolder, fed as ExplicitParticlesHolder.OnEnable and TriggerInitial do.
    private static List<FxSource> HolderSources(ExplicitParticlesHolder particles)
    {
        var sources = new List<FxSource>();
        if (particles == null || particles.Systems == null)
            return sources;
        foreach (ParticleSystem system in particles.Systems)
        {
            if (system == null)
                continue;
            sources.Add(new FxSource
            {
                Prefab = system,
                EmitBy = particles.EmitBy,
                Burst = particles.numInitialParticles,
                TurnsWithBullet = particles.doesUseRotation,
                Scales = particles.doesScaleParticles
            });
        }
        return sources;
    }

    // Frames of an effect: a wide pass to see how far it reaches, then the frames at that size. "speed" moves the bullet up
    // while the particles leave it (the camera follows it), "warmup" runs the effect before the first frame.
    private void ExportStrip(string name, List<FxSource> sources, float speed, float warmup, int frames, float step)
    {
        if (sources.Count == 0)
            return;
        try
        {
            float reach = 0f;
            PlayEffect(sources, speed, warmup, frames, step, FxMaxHalf, (index, pixels) => reach = Mathf.Max(reach, ReachOf(pixels, FxMaxHalf)));
            // Nothing at all is normal: the poison trail of the client emits by distance with a rate of 0.
            if (reach <= 0f)
                return;
            float half = Mathf.Clamp(Mathf.Ceil(reach * 1.08f * 100f) / 100f, 0.25f, FxMaxHalf);
            string folder = Path.Combine(outputFolder, BulletArt.EffectFolder);
            PlayEffect(sources, speed, warmup, frames, step, half, (index, pixels) =>
            {
                pictureTexture.SetPixels32(pixels);
                File.WriteAllBytes(Path.Combine(folder, BulletArt.FrameFile(name, index)), pictureTexture.EncodeToPNG());
            });
            // A burst can be over before its last frame: those frames are empty pictures, which is what the game shows then.
            fxStrips[name] = new FxStrip { Half = half, Frames = frames, Step = step, Scales = sources[0].Scales };
        }
        catch (Exception e)
        {
            AddProblem("effect " + name + ": " + e.GetType().Name + " " + e.Message);
        }
    }

    // Frames of an effect that is an animated object instead of particles (the plain hit spark): its animator sampled and its
    // fire shader run along the seconds it lives (AutoDespawn).
    private void ExportAnimatedStrip(string name, Transform prefab, int frames)
    {
        try
        {
            AutoDespawn despawn = prefab.GetComponent<AutoDespawn>();
            float step = Mathf.Clamp(despawn != null ? despawn.lifetime : 0.5f, 0.1f, 2f) / frames;
            float reach = 0f;
            PlayAnimated(prefab, frames, step, FxMaxHalf, (index, pixels) => reach = Mathf.Max(reach, ReachOf(pixels, FxMaxHalf)));
            if (reach <= 0f)
            {
                AddProblem("effect " + name + ": nothing to draw (" + prefab.name + ")");
                return;
            }
            float half = Mathf.Clamp(Mathf.Ceil(reach * 1.08f * 100f) / 100f, 0.25f, FxMaxHalf);
            string folder = Path.Combine(outputFolder, BulletArt.EffectFolder);
            PlayAnimated(prefab, frames, step, half, (index, pixels) =>
            {
                pictureTexture.SetPixels32(pixels);
                File.WriteAllBytes(Path.Combine(folder, BulletArt.FrameFile(name, index)), pictureTexture.EncodeToPNG());
            });
            fxStrips[name] = new FxStrip { Half = half, Frames = frames, Step = step };
        }
        catch (Exception e)
        {
            AddProblem("effect " + name + ": " + e.GetType().Name + " " + e.Message);
        }
    }

    private void PlayAnimated(Transform prefab, int frames, float step, float half, Action<int, Color32[]> frame)
    {
        var copy = (GameObject)Instantiate(prefab.gameObject, renderRoot.position, Quaternion.identity);
        try
        {
            copy.SetActive(true);
            foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = ExportLayer;
            Animator[] animators = copy.GetComponentsInChildren<Animator>(true);
            FireShaderController[] fires = copy.GetComponentsInChildren<FireShaderController>(true);
            float shown = 0f;
            for (int i = 0; i < frames; i++)
            {
                float time = (i + 0.5f) * step;
                foreach (Animator animator in animators)
                {
                    if (animator == null || animator.runtimeAnimatorController == null)
                        continue;
                    animator.Rebind();
                    animator.Update(time);
                }
                foreach (FireShaderController fire in fires)
                    fire.UpdateShader(time - shown);
                shown = time;
                frame(i, CaptureEffect(renderRoot.position, half));
            }
        }
        finally
        {
            DestroyImmediate(copy);
        }
    }

    private void PlayEffect(List<FxSource> sources, float speed, float warmup, int frames, float step, float half, Action<int, Color32[]> frame)
    {
        var emitters = new List<FxEmitter>();
        Vector3 start = renderRoot.position;
        try
        {
            foreach (FxSource source in sources)
                emitters.Add(Emitter(source, start));

            float time = 0f;
            int next = 0;
            // The first frame is half a step after the start (a burst has nothing to show at the very instant it leaves).
            while (next < frames)
            {
                Vector3 bullet = start + Vector3.up * (speed * time);
                foreach (FxEmitter emitter in emitters)
                    Feed(emitter, bullet, time);
                foreach (FxEmitter emitter in emitters)
                    emitter.System.Simulate(FxStep, false, false, false);
                time += FxStep;
                if (time >= warmup + (next + 0.5f) * step)
                {
                    frame(next, CaptureEffect(start + Vector3.up * (speed * time), half));
                    next++;
                }
            }
        }
        finally
        {
            foreach (FxEmitter emitter in emitters)
            {
                if (emitter.System != null)
                    DestroyImmediate(emitter.System.gameObject);
            }
        }
    }

    // A copy of the system, as ExplicitParticleManager.GetGlobalSystem makes: its own emission off, fed by hand.
    private static FxEmitter Emitter(FxSource source, Vector3 start)
    {
        var copy = (GameObject)Instantiate(source.Prefab.gameObject, start + source.Offset, Quaternion.identity);
        ParticleSystem system = copy.GetComponent<ParticleSystem>();
        copy.SetActive(true);
        // The systems under this one have entries of their own.
        foreach (Transform child in copy.transform)
            child.gameObject.SetActive(false);
        copy.layer = ExportLayer;
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        system.useAutoRandomSeed = false;
        system.randomSeed = 20201219u;
        var main = system.main;
        main.maxParticles = 1000;
        var emission = system.emission;
        emission.enabled = false;
        system.Simulate(0f, false, true, false);
        return new FxEmitter { Source = source, System = system, LastPlace = start };
    }

    // The particles that leave at this step, by the rules of ExplicitParticleManager.Update.
    private static void Feed(FxEmitter emitter, Vector3 bullet, float time)
    {
        FxSource source = emitter.Source;
        Transform place = emitter.System.transform;
        switch (source.EmitBy)
        {
            case ExplicitEmissionType.Initial:
                if (time > 0f || source.Burst <= 0)
                    return;
                place.position = bullet + source.Offset;
                place.rotation = source.Rotation * source.Prefab.transform.rotation;
                emitter.System.Emit(source.Burst);
                return;
            case ExplicitEmissionType.Time:
                float rate = source.Prefab.emission.rateOverTime.constant;
                if (rate <= 0f || time < emitter.NextTime)
                    return;
                emitter.NextTime = time + 1f / rate;
                place.position = bullet;
                // ExplicitParticleManager.Make2D, on a bullet that flies up.
                if (source.TurnsWithBullet)
                    place.rotation = Quaternion.Euler(90f, 0f, 0f);
                emitter.System.Emit(1);
                return;
            case ExplicitEmissionType.Distance:
                float perUnit = source.Prefab.emission.rateOverDistance.constant;
                if (perUnit <= 0f)
                    return;
                float gap = 1f / perUnit;
                float moved = Vector3.Distance(bullet, emitter.LastPlace);
                if (moved <= gap)
                    return;
                int count = Math.Min(4, Mathf.RoundToInt(moved / gap));
                Vector3 back = (emitter.LastPlace - bullet) / moved * gap;
                for (int i = 0; i < count; i++)
                {
                    place.position = emitter.LastPlace + i * back;
                    emitter.System.Emit(1);
                }
                emitter.LastPlace = bullet;
                return;
        }
    }

    // ------------------------------------------------------------------ thumbs.json

    private void AppendBulletSections(StringBuilder json)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        json.Append(" \"").Append(BulletArt.BulletFolder).Append("\": {");
        bool first = true;
        foreach (KeyValuePair<string, BulletPicture> pair in bulletPictures)
        {
            json.Append(first ? "\n" : ",\n");
            first = false;
            BulletPicture picture = pair.Value;
            json.Append("  \"").Append(JsonEscape(pair.Key)).Append("\": {\"half\": ").Append(picture.Half.ToString("0.0#", inv));
            if (picture.Spin != 0f)
                json.Append(", \"spin\": ").Append(picture.Spin.ToString("0.###", inv));
            if (picture.Pulse != 0f && picture.PulseRate != 0f)
                json.Append(", \"pulse\": ").Append(picture.Pulse.ToString("0.###", inv)).Append(", \"pulseRate\": ").Append(picture.PulseRate.ToString("0.###", inv));
            if (picture.Invisible)
                json.Append(", \"invisible\": true");
            json.Append('}');
        }
        json.Append(first ? "},\n" : "\n },\n");

        json.Append(" \"").Append(BulletArt.EffectFolder).Append("\": {");
        first = true;
        foreach (KeyValuePair<string, FxStrip> pair in fxStrips)
        {
            json.Append(first ? "\n" : ",\n");
            first = false;
            json.Append("  \"").Append(JsonEscape(pair.Key)).Append("\": {\"half\": ").Append(pair.Value.Half.ToString("0.0#", inv))
                .Append(", \"frames\": ").Append(pair.Value.Frames.ToString(inv))
                .Append(", \"step\": ").Append(pair.Value.Step.ToString("0.###", inv));
            if (pair.Value.Scales)
                json.Append(", \"scales\": true");
            json.Append('}');
        }
        json.Append(first ? "}" : "\n }");
    }
}
