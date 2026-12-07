using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using SteambirdsShared;

// 1.32.0: the game's pre-release plane classes, Big Bird and Angler, can be flown on a server whose host unlocks them.
//
// Every client build from 190426 to 201219 has them in "playerclasses" with preRelease true, and the client drops them while it
// loads its config: SBConfig.SetupPlayerClassConfigs removes every preRelease class when SBConfig.IsPreReleaseContentRestricted
// says so, and that method returns a constant true (ClientPreferences.DoesShowPreReleaseNow and IsPrereleaseOptionAvailable are
// constant false too). Both checks are patched here, before the configs load (Awake), so the two classes load like the others.
// The same switch also loads the two pre-release items (anchor_0, Angler's secondary weapon, and charge_0) and lets the client's
// own store code see the pre-release products; the server still decides what it sells and drops.
//
// Once the classes are loaded (Tick, from GameConfigTweaks), each pre-release class gets:
//  - hideIfLocked = true: the hangar's new plane list and the Pilot School only show it to an account that has its unlock item,
//    so a host who gives nothing sees no change;
//  - its own unlock item, "playerclass_" + id (Shared\Classes\PreReleaseClasses.cs, the rule the server and the launcher use).
//    The game gives Big Bird "playerclass_daggerknight", so every Dagger Knight pilot would see Big Bird.
//
// Every client of a room needs this: PlayerScript.ApplyEntOptions reads another player's class by its network id and throws when
// the client does not know the class. The patch is always on (no setting) for that reason.
//
// They are prototypes the original game never finished: Big Bird has Raptor's model and Dagger Knight's portrait, Angler has
// Engineer's model and portrait, and Angler's anchor only spawns an invisible ally with a gun that does no damage.
public static class PreReleasePlanes
{
    private static readonly FieldInfo classesField = AccessTools.Field(typeof(SBConfig), "playerClassConfigs");

    private static ManualLogSource log;
    private static bool patched;
    private static bool announced;
    private static bool warned;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        MethodInfo restricted = AccessTools.Method(typeof(SBConfig), "IsPreReleaseContentRestricted");
        MethodInfo showing = AccessTools.Method(typeof(SBConfig), "IsShowingPreleaseContent");
        if (restricted == null || showing == null)
        {
            logger.LogWarning("Pre-release planes: SBConfig.IsPreReleaseContentRestricted or IsShowingPreleaseContent not found.");
            return;
        }
        try
        {
            harmony.Patch(restricted, prefix: new HarmonyMethod(typeof(PreReleasePlanes), nameof(NotRestricted)));
            harmony.Patch(showing, prefix: new HarmonyMethod(typeof(PreReleasePlanes), nameof(Showing)));
            patched = true;
            logger.LogInfo("Pre-release planes: the client loads Big Bird and Angler (hidden until the account unlocks them).");
        }
        catch (Exception e)
        {
            logger.LogWarning("Pre-release planes not patched: " + e.GetType().Name + " " + e.Message);
        }
    }

    // Prefix of SBConfig.IsPreReleaseContentRestricted(bool): never restricted.
    private static bool NotRestricted(ref bool __result)
    {
        __result = false;
        return false;
    }

    // Prefix of SBConfig.IsShowingPreleaseContent(): always showing. It only calls the method above, which a JIT may have inlined.
    private static bool Showing(ref bool __result)
    {
        __result = true;
        return false;
    }

    // Called once a second by GameConfigTweaks.Tick while the config exists. Cheap: a handful of classes, fields set only when they differ.
    public static void Tick(SBConfig config)
    {
        if (!patched || classesField == null) return;
        try
        {
            var container = classesField.GetValue(config) as NetIdentifiedContainer<PlayerClassConfig>;
            if (container == null || container.configsByStringId == null) return;

            List<string> changed = null;
            foreach (KeyValuePair<string, PlayerClassConfig> pair in container.configsByStringId)
            {
                PlayerClassConfig cls = pair.Value;
                if (cls == null || !cls.preRelease) continue;
                string unlock = PreReleaseClasses.UnlockItem(cls.id ?? pair.Key, cls.unlockItemId, true);
                if (cls.hideIfLocked && cls.unlockItemId == unlock) continue;
                cls.hideIfLocked = true;
                cls.unlockItemId = unlock;
                if (changed == null) changed = new List<string>();
                changed.Add(pair.Key + " (" + unlock + ")");
            }

            if (changed != null && !announced)
            {
                announced = true;
                log.LogInfo("Pre-release planes loaded, hidden until unlocked: " + string.Join(", ", changed.ToArray()) + ".");
            }
        }
        catch (Exception e)
        {
            if (warned) return;
            warned = true;
            log.LogWarning("Pre-release planes not set up yet: " + e.GetType().Name + " " + e.Message);
        }
    }
}
