using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// 1.23.0: class ability fixes that only the client can do. The server side is in Server\Skills (CloudDamage.cs,
// CloudEffectMessage.cs) and Server\Game.Shots.cs (HandleManeuverDamage).
//  - Yellow numbers: the hits of shots fired by a boosted plane use the game's own highlighted number (isCrit: yellow and
//    bigger). The game gives it by itself only to the boosted shots of elemental guns.
//  - Poison numbers: ClientCloudEffect(poison) is ignored for 3 seconds after each one on the same unit (CLOUD_EFFECT_TIMEOUT),
//    damage number included. Inside that time the number is shown here, without the effect.
//  - Bash: BashColliderScript shows its damage but reports 0 (ServerReportUnitDamage). The number shown goes in the report.
// The damage boost, shield and resistance of the clouds need nothing here: the server sends the clouds with their velocity
// (1.46.0), so the game applies them itself.
public static class CloudEffectFixes
{
    private static readonly MethodInfo onTimeoutMethod = AccessTools.Method(typeof(GameClient), "IsEntityOnEffectTimeOut");

    // Bullets in flight that were fired by a boosted plane. Bullets are pooled: every reuse adds or removes its entry.
    private static readonly HashSet<BulletScript> boostedBullets = new HashSet<BulletScript>();

    private static bool hitIsBoosted;
    private static float bashDamage;
    private static ManualLogSource log;
    private static bool warned;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        Patch(harmony, AccessTools.Method(typeof(GameClient), "ClientCloudEffect"), nameof(BeforeCloudEffect), null, null);
        Patch(harmony, AccessTools.Method(typeof(BulletScript), "EstablishParameters"), null, nameof(AfterBulletFired), null);
        Patch(harmony, AccessTools.Method(typeof(BulletScript), "ExplodeBulletOn"), nameof(BeforeBulletHit), null, nameof(EndBulletHit));
        Patch(harmony, AccessTools.Method(typeof(UnitScript), "ShowDamageTaken"), nameof(BeforeDamageShown), null, null);
        Patch(harmony, AccessTools.Method(typeof(BashColliderScript), "OnTriggerEnter2D"), nameof(BeforeBash), null, nameof(EndBash));
        Patch(harmony, AccessTools.Method(typeof(GeneratedDispatcher), "Pack_ServerReportUnitDamage"), nameof(BeforeReportUnitDamage), null, null);
        logger.LogInfo("Class ability fixes on.");
    }

    // One patch that fails (another build of the game) does not take the others with it.
    private static void Patch(Harmony harmony, MethodInfo target, string prefix, string postfix, string finalizer)
    {
        string name = prefix ?? postfix;
        if (target == null)
        {
            log.LogWarning("Class ability fix " + name + " off: method not found.");
            return;
        }
        try
        {
            harmony.Patch(target,
                prefix: prefix != null ? new HarmonyMethod(typeof(CloudEffectFixes), prefix) : null,
                postfix: postfix != null ? new HarmonyMethod(typeof(CloudEffectFixes), postfix) : null,
                finalizer: finalizer != null ? new HarmonyMethod(typeof(CloudEffectFixes), finalizer) : null);
        }
        catch (Exception e)
        {
            log.LogWarning("Class ability fix " + name + " off: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static UnitScript UnitById(int shortId)
    {
        GameClient client = GameClient.Instance;
        if (client == null || client.EntHand == null || shortId == 0) return null;
        return client.EntHand._lookupUnitNoRequest(shortId) as UnitScript;
    }

    // ------------------------------------------------------------------ poison numbers

    private static void BeforeCloudEffect(GameClient __instance, UnitScript.CloudType cloudType, float physicalDamage,
        EffectType elementType, float elementalDamage, int shortId, Vector3 position)
    {
        try
        {
            if (cloudType != UnitScript.CloudType.poison) return;
            if (physicalDamage + elementalDamage <= 0f || onTimeoutMethod == null) return;
            if (!(bool)onTimeoutMethod.Invoke(__instance, new object[] { shortId })) return;   // the game shows this one
            UnitScript unit = UnitById(shortId);
            if (unit != null)
                unit.ShowDamageTaken(unit, physicalDamage, elementType, elementalDamage, unit.currentVelocity, true, position, false);
        }
        catch (Exception e)
        {
            WarnOnce(e);
        }
    }

    // ------------------------------------------------------------------ yellow numbers

    private static void AfterBulletFired(BulletScript __instance, BulletParameters parameters)
    {
        try
        {
            UnitScript owner = UnitById(parameters.ownerId);
            if (owner != null && owner.isLocalPlayerPlane && owner.isDamageBoosted()) boostedBullets.Add(__instance);
            else boostedBullets.Remove(__instance);
        }
        catch (Exception e)
        {
            WarnOnce(e);
        }
    }

    private static void BeforeBulletHit(BulletScript __instance)
    {
        hitIsBoosted = boostedBullets.Contains(__instance);
    }

    private static void EndBulletHit()
    {
        hitIsBoosted = false;
    }

    private static void BeforeDamageShown(bool damagerIsLocalPlayer, ref bool isCrit)
    {
        if (hitIsBoosted && damagerIsLocalPlayer) isCrit = true;
    }

    // ------------------------------------------------------------------ bash

    private static void BeforeBash(BashColliderScript __instance)
    {
        bashDamage = 0f;
        try
        {
            UnitScript plane = __instance.unitScript;
            if (plane != null && plane.isLocalPlayerPlane)
                bashDamage = __instance.Damage * plane.gunDamageMod * plane.bashDamageMod;
        }
        catch (Exception e)
        {
            WarnOnce(e);
        }
    }

    private static void EndBash()
    {
        bashDamage = 0f;
    }

    private static void BeforeReportUnitDamage(ref float effectDamage)
    {
        if (bashDamage > 0f && effectDamage <= 0f) effectDamage = bashDamage;
    }

    private static void WarnOnce(Exception e)
    {
        if (warned) return;
        warned = true;
        log.LogWarning("Class ability fix failed: " + e.GetType().Name + " " + e.Message);
    }
}
