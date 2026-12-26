using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// 1.44.0: draws the look an AI state gives an enemy: its size, opacity and tint (docs\enemy-ai.md, "Look of a state"). The server sends them
// as the game's own unit fields SCALE, ALPHA and COLOR, and the stock client reads them and does nothing: Entity.SyncScale only stores a
// number, SyncAlpha and SyncColor are empty and the art's shaders have no opacity at all. The three Sync methods are patched here.
//
//  - Size: artParent is scaled to the unit type's artScale x the look's multiple, which is what UnitScript.SetupArt does for the type's own
//    size. The hit box (colliderObject) is left alone: the server decides every distance, and does not follow a look's size.
//  - Opacity and tint: the art's own shaders (SBA/Plane and its kin) are opaque and have no colour to multiply by, only _AddTint (a mix
//    toward a colour, the hit flash). While a look needs it the unit's mesh materials are swapped for copies of the game's own see-through
//    ones, one copy per renderer so each has its own _Color (EntityLook.Paint.cs). The picture then goes back to the stock materials.
//  - Radar name (NAME) and the turret's direction (AIM) are already read by the stock client, so nothing is added for them.
//
// The client calls these Sync methods for every unit that was ever told the field, on every update (the update collection keeps the union of
// what it has received), so each patch only records the goal: EntityLook's easing (UnitLookMath.cs) glides the shown values between the
// server's steps and a value that did not change costs a comparison. No patch throws: a failure leaves the unit drawn as the game draws it.
public static partial class EntityLook
{
    private static ManualLogSource log;
    private static AccessTools.FieldRef<Entity, float> currentScale;
    private static int problems;
    private const int MaxLoggedProblems = 8;

    private static readonly ConditionalWeakTable<UnitScript, LookState> states = new ConditionalWeakTable<UnitScript, LookState>();
    private static readonly ConditionalWeakTable<UnitScript, LookState>.CreateValueCallback makeState = unit => new LookState();

    // What one unit shows of its look, and what of it is on its renderers.
    private sealed class LookState
    {
        public readonly UnitLookEase Ease = new UnitLookEase();
        public int ShortId = int.MinValue;       // the unit this belongs to: a pooled UnitScript comes back as another unit
        public Transform Art;                    // the art object the paint is on
        public bool Painted;                     // the materials of Art were swapped (or looked at: Slots may be empty)
        public Slot[] Slots;
        public float ShownRed = -1f, ShownGreen = -1f, ShownBlue = -1f, ShownAlpha = -1f;
        public bool Broken;                      // something threw: this unit is left as the game draws it
    }

    // A renderer the look paints: a mesh whose materials were swapped for clones of ours (Clones[k] is the clone of its material k, null where
    // the stock material stayed), or a sprite whose colour is multiplied.
    private sealed class Slot
    {
        public Renderer Mesh;
        public Material[] Clones;
        public SpriteRenderer Sprite;
        public Color Original;
    }

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        MethodInfo syncScale = AccessTools.Method(typeof(Entity), "SyncScale", new[] { typeof(float) });
        MethodInfo syncAlpha = AccessTools.Method(typeof(Entity), "SyncAlpha", new[] { typeof(Color) });
        MethodInfo syncColor = AccessTools.Method(typeof(Entity), "SyncColor", new[] { typeof(Color) });
        MethodInfo despawnArt = AccessTools.Method(typeof(Entity), "DespawnCompositeArt", Type.EmptyTypes);
        MethodInfo artTint = AccessTools.Method(typeof(Entity), "ApplyArtTint", new[] { typeof(Color) });
        MethodInfo setupArt = AccessTools.Method(typeof(Entity), "SetupArtObject", new[] { typeof(string), typeof(string) });
        if (syncScale == null || syncAlpha == null || syncColor == null || despawnArt == null)
        {
            logger.LogWarning("Unit look off: Entity.SyncScale, SyncAlpha, SyncColor or DespawnCompositeArt was not found.");
            return;
        }
        try
        {
            currentScale = AccessTools.FieldRefAccess<Entity, float>("_currentScale");
        }
        catch (Exception)
        {
            currentScale = null;
        }
        try
        {
            // The first patch is the one that puts the stock materials back, so a unit never leaves its picture painted in the pool.
            harmony.Patch(despawnArt, prefix: new HarmonyMethod(typeof(EntityLook), nameof(BeforeDespawnArt)));
            harmony.Patch(syncScale, postfix: new HarmonyMethod(typeof(EntityLook), nameof(AfterScale)));
            harmony.Patch(syncAlpha, postfix: new HarmonyMethod(typeof(EntityLook), nameof(AfterAlpha)));
            harmony.Patch(syncColor, postfix: new HarmonyMethod(typeof(EntityLook), nameof(AfterColor)));
            if (artTint != null) harmony.Patch(artTint, postfix: new HarmonyMethod(typeof(EntityLook), nameof(AfterFlash)));
            if (setupArt != null) harmony.Patch(setupArt, postfix: new HarmonyMethod(typeof(EntityLook), nameof(AfterSetupArt)));
            logger.LogInfo("Unit look on (the size, opacity and tint an AI state asks for).");
        }
        catch (Exception e)
        {
            logger.LogWarning("Unit look off: " + e.GetType().Name + " " + e.Message);
        }
    }

    // The patches. Each one records the goal and refreshes the unit; a unit that is not an enemy-like UnitScript is left alone.
    private static void AfterScale(Entity __instance, float scale)
    {
        UnitScript unit = __instance as UnitScript;
        if (unit == null) return;
        LookState s = StateOf(unit);
        if (s.Broken) return;
        try
        {
            s.Ease.SetScale(scale);
            Refresh(unit, s);
        }
        catch (Exception e)
        {
            Fail(unit, s, "size", e);
        }
    }

    // ALPHA carries only the opacity (the colour of that update is not set: the client's own "unset" marker sits there).
    private static void AfterAlpha(Entity __instance, Color c)
    {
        UnitScript unit = __instance as UnitScript;
        if (unit == null) return;
        LookState s = StateOf(unit);
        if (s.Broken) return;
        try
        {
            s.Ease.SetAlpha(c.a);
            Refresh(unit, s);
        }
        catch (Exception e)
        {
            Fail(unit, s, "opacity", e);
        }
    }

    // COLOR carries the tint and the opacity together.
    private static void AfterColor(Entity __instance, Color c)
    {
        UnitScript unit = __instance as UnitScript;
        if (unit == null) return;
        LookState s = StateOf(unit);
        if (s.Broken) return;
        try
        {
            s.Ease.SetAlpha(c.a);
            s.Ease.SetTint(c.r, c.g, c.b);
            Refresh(unit, s);
        }
        catch (Exception e)
        {
            Fail(unit, s, "tint", e);
        }
    }

    // The game flashes a unit it hits (white, 50%, for a twentieth of a second) with _AddTint, which the see-through materials do not have:
    // while a look is painted the flash is folded into the tint instead.
    private static void AfterFlash(Entity __instance, Color color)
    {
        UnitScript unit = __instance as UnitScript;
        LookState s;
        if (unit == null || !states.TryGetValue(unit, out s) || s.Broken || !s.Painted || s.ShortId != unit.shortId) return;
        try
        {
            s.Ease.SetFlash(color.r, color.g, color.b, color.a);
            Refresh(unit, s);
        }
        catch (Exception e)
        {
            Fail(unit, s, "flash", e);
        }
    }

    // The art goes back to the pool: its materials must be the game's again before another unit gets it.
    private static void BeforeDespawnArt(Entity __instance)
    {
        UnitScript unit = __instance as UnitScript;
        LookState s;
        if (unit == null || !states.TryGetValue(unit, out s)) return;
        try
        {
            if (s.Painted) Restore(s);
            s.Art = null;
        }
        catch (Exception e)
        {
            Fail(unit, s, "release", e);
        }
    }

    // A picture just taken from the pool: it must not carry a see-through material of ours (it would if a unit left without the patch above).
    private static void AfterSetupArt(Entity __instance)
    {
        try
        {
            if (originalOf.Count > 0) Sanitize(__instance.artInfo);
        }
        catch (Exception e)
        {
            Warn("a new picture could not be checked: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static LookState StateOf(UnitScript unit)
    {
        LookState s = states.GetValue(unit, makeState);
        Transform art = unit.artObject;
        if (s.ShortId != unit.shortId || s.Art != art)
        {
            // A pooled unit comes back as another unit, or this one got another picture: nothing of the last look is on this one
            // (the picture that had it was given back to the pool by DespawnCompositeArt, which put its materials right).
            s.ShortId = unit.shortId;
            s.Ease.Reset();
            s.Art = art;
            s.Painted = false;
            s.Slots = null;
            s.ShownRed = s.ShownGreen = s.ShownBlue = s.ShownAlpha = -1f;
            s.Broken = false;
        }
        return s;
    }

    private static void Refresh(UnitScript unit, LookState s)
    {
        if (!unit.DoesShowArt()) return;
        s.Ease.Step(Time.unscaledTime);
        if (s.Ease.HasScale) ApplySize(unit, s);
        if (s.Art != null) ApplyColor(unit, s);
    }

    // artParent is where SetupArt puts the type's art scale. The hit box (colliderObject) stays as the game made it. _currentScale is what
    // the game reads as the unit's size (particles, the sparks of a bash) and after SyncScale it holds the server's multiple: set it right.
    private static void ApplySize(UnitScript unit, LookState s)
    {
        Transform parent = unit.artParent;
        if (parent == null) return;
        float size = UnitLookMath.ArtSize(unit.artScale, s.Ease.Scale);
        Vector3 have = parent.localScale;
        if (Mathf.Abs(have.x - size) > 0.0005f || Mathf.Abs(have.y - size) > 0.0005f || Mathf.Abs(have.z - size) > 0.0005f)
            parent.localScale = new Vector3(size, size, size);
        if (currentScale != null) currentScale(unit) = size;
    }

    private static void ApplyColor(UnitScript unit, LookState s)
    {
        UnitLookEase ease = s.Ease;
        if (ease.IsPlain)
        {
            if (s.Painted) Restore(s);
            return;
        }
        if (!s.Painted)
        {
            Paint(unit, s);
            s.ShownAlpha = -1f;
        }
        float red, green, blue, alpha;
        ease.Shown(out red, out green, out blue, out alpha);
        if (Mathf.Abs(red - s.ShownRed) < 0.002f && Mathf.Abs(green - s.ShownGreen) < 0.002f &&
            Mathf.Abs(blue - s.ShownBlue) < 0.002f && Mathf.Abs(alpha - s.ShownAlpha) < 0.002f) return;
        s.ShownRed = red;
        s.ShownGreen = green;
        s.ShownBlue = blue;
        s.ShownAlpha = alpha;
        Write(s, red, green, blue, alpha);
    }

    private static void Fail(UnitScript unit, LookState s, string what, Exception e)
    {
        s.Broken = true;
        Warn("the " + what + " of a unit could not be drawn: " + e.GetType().Name + " " + e.Message);
        try
        {
            if (s.Painted) Restore(s);
        }
        catch (Exception)
        {
            s.Painted = false;
            s.Slots = null;
        }
    }

    private static void Warn(string message)
    {
        if (log == null || problems >= MaxLoggedProblems) return;
        problems++;
        log.LogWarning("Unit look: " + message + (problems == MaxLoggedProblems ? " (no more of these are logged)" : ""));
    }
}
